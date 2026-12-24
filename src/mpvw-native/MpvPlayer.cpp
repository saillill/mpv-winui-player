#include "pch.h"
#include "MpvPlayer.h"
#include "MpvPlayer.g.cpp"
#include "Events/MediaInfoChangedEventArgs.h"
#include "Types/MpvAudioDevice.h"
#include "Types/MpvChapter.h"
#include "Types/MpvProfile.h"
#include "Types/MpvEdition.h"
#include "Types/MpvGpuAdapter.h"
#include "Events/MpvLogEventArgs.h"
#include "Types/MpvMenuItem.h"
#include "Types/MpvPlaylistItem.h"
#include "Types/MpvTrack.h"
#include "Events/PlaybackFailedEventArgs.h"
#include "Events/NetworkInfoChangedEventArgs.h"
#include "Events/FileFailedEventArgs.h"
#include "Events/PlaybackStateChangedEventArgs.h"
#include "Events/PositionChangedEventArgs.h"
#include "Events/SpeedChangedEventArgs.h"
#include "Events/VolumeChangedEventArgs.h"
#include "Events/WindowChangedEventArgs.h"
#include <vector>
#include <algorithm>
#include <utility>
#include <dxgi1_2.h>
#include <d3dcompiler.h>
#include <winrt/Windows.Security.Cryptography.h>
#include <winrt/Windows.Storage.Streams.h>
#include <winrt/Windows.Foundation.Collections.h>
#include <winrt/Microsoft.UI.Xaml.Controls.h>
#include <microsoft.ui.xaml.media.dxinterop.h>
#include <mmdeviceapi.h>

using namespace winrt;
using namespace Microsoft::UI::Xaml::Controls;
using namespace Windows::Foundation::Collections;

#ifdef max
#undef max
#endif
#ifdef min
#undef min
#endif

#pragma comment(lib, "d3d11.lib")
#pragma comment(lib, "dxgi.lib")
#pragma comment(lib, "d3dcompiler.lib")

namespace winrt::mpv_winrt::implementation
{
    namespace
    {
        // The only way to reach the bytes behind an IBuffer. Same declaration
        // MpvPreviewer uses; the interface is not projected by C++/WinRT.
        struct __declspec(uuid("905a0fef-bc53-11df-8c49-001e4fc686da")) IBufferByteAccess : ::IUnknown
        {
            virtual HRESULT __stdcall Buffer(BYTE** value) = 0;
        };

        // ---- MediaInfo, loaded on demand -----------------------------------
        //
        // Not linked. MediaInfo.dll is a runtime payload beside mpvw.exe
        // (mpv-winui.csproj copies it) and ARM64 has no builder for it, so a
        // lazy LoadLibrary means the music page loses its cover on such a build
        // instead of the player failing to start.
        //
        // The wide entry points, and the only ones that work here.
        //
        // MediaInfoA decodes the path it is given with the process ANSI codepage.
        // Paths reach this file as UTF-8 (winrt::to_string), so any non-ASCII
        // directory name - which is most of a Chinese music library - is handed
        // over as bytes that cannot resolve: Open returns 0 and the file looks
        // untagged. Measured on this machine: the same file opens and returns a
        // 110536-character cover through MediaInfo_Open and fails through
        // MediaInfoA_Open.
        //
        // The A variants also return ANSI bytes, which is a second, quieter
        // failure: a tag of "打上花火" came back as 8 bytes that decode to
        // mojibake, so a library of Chinese titles would lose every name even
        // once the cover started working. Both directions are UTF-16 here.
        struct MediaInfoApi
        {
            HMODULE Module{nullptr};
            void* (__stdcall* New)(){nullptr};
            void (__stdcall* Delete)(void*){nullptr};
            size_t(__stdcall* Open)(void*, const wchar_t*){nullptr};
            void (__stdcall* Close)(void*){nullptr};
            const wchar_t* (__stdcall* Get)(void*, int, size_t, const wchar_t*, int, int){nullptr};
            const wchar_t* (__stdcall* Option)(void*, const wchar_t*, const wchar_t*){nullptr};

            bool Ready() const
            {
                return Module && New && Delete && Open && Close && Get && Option;
            }
        };

        MediaInfoApi& MediaInfoInstance()
        {
            static MediaInfoApi api = []
            {
                MediaInfoApi a;
                a.Module = ::LoadLibraryW(L"MediaInfo.dll");
                if (!a.Module)
                {
                    return a;
                }

                a.New = reinterpret_cast<decltype(a.New)>(::GetProcAddress(a.Module, "MediaInfo_New"));
                a.Delete = reinterpret_cast<decltype(a.Delete)>(::GetProcAddress(a.Module, "MediaInfo_Delete"));
                a.Open = reinterpret_cast<decltype(a.Open)>(::GetProcAddress(a.Module, "MediaInfo_Open"));
                a.Close = reinterpret_cast<decltype(a.Close)>(::GetProcAddress(a.Module, "MediaInfo_Close"));
                a.Get = reinterpret_cast<decltype(a.Get)>(::GetProcAddress(a.Module, "MediaInfo_Get"));
                a.Option = reinterpret_cast<decltype(a.Option)>(::GetProcAddress(a.Module, "MediaInfo_Option"));
                return a;
            }();

            return api;
        }

        // MediaInfo_stream_C / MediaInfo_info_C, from MediaInfo_Const.h.
        constexpr int kStreamGeneral = 0;
        constexpr int kInfoText = 1;

        // A cover larger than this is not a cover; the cap stops a corrupt tag
        // from making the decode allocate gigabytes.
        constexpr size_t kMaxCoverArtBytes = 32u * 1024u * 1024u;

        // Raw bytes as a random-access stream XAML can hand to a BitmapImage.
        //
        // There is deliberately no DataWriter here. A projected DataWriter closes
        // the stream it wraps when it is destroyed, and its local dies at the end
        // of this function - after the caller already owns the stream - which
        // surfaced as ObjectDisposedException (0x80000013) on every successful
        // call. DataWriter offers no way to hand ownership off (there is no
        // Detach on it), so the bytes go through an IBuffer instead: nothing
        // except this function ever holds the stream, so nothing can close it.
        winrt::Windows::Storage::Streams::IRandomAccessStream
            StreamFromBytes(const std::vector<uint8_t>& bytes)
        {
            auto memory = winrt::Windows::Storage::Streams::InMemoryRandomAccessStream();

            const auto buffer =
                winrt::Windows::Security::Cryptography::CryptographicBuffer::CreateFromByteArray(bytes);

            memory.WriteAsync(buffer).get();

            // Hand it back at the start: the caller is going to read a picture
            // from it, and the write above left the position at the end.
            memory.Seek(0);
            return memory;
        }

        // One General-stream field, or an empty wstring when absent.
        //
        // Wide in, wide out: the caller hands these strings to winrt::hstring,
        // which expects UTF-16, and MediaInfo returns what it was asked in.
        std::wstring ReadMediaInfoField(void* handle, const wchar_t* field)
        {
            const wchar_t* value = MediaInfoInstance().Get(handle, kStreamGeneral, 0, field, kInfoText, 0);
            return value ? std::wstring(value) : std::wstring();
        }

        // MediaInfo returns Cover_Data as base64.
        std::vector<uint8_t> DecodeBase64(const std::string& text)
        {
            const auto digit = [](char c) -> int
            {
                if (c >= 'A' && c <= 'Z') return c - 'A';
                if (c >= 'a' && c <= 'z') return c - 'a' + 26;
                if (c >= '0' && c <= '9') return c - '0' + 52;
                if (c == '+') return 62;
                if (c == '/') return 63;
                return -1;
            };

            std::vector<uint8_t> out;
            out.reserve(text.size() * 3 / 4);

            uint32_t accumulator = 0;
            int bits = 0;
            for (const char c : text)
            {
                const int value = digit(c);
                if (value < 0)
                {
                    if (c == '=')
                    {
                        break;
                    }

                    continue;
                }

                accumulator = (accumulator << 6) | static_cast<uint32_t>(value);
                bits += 6;
                if (bits >= 8)
                {
                    bits -= 8;
                    out.push_back(static_cast<uint8_t>((accumulator >> bits) & 0xFF));
                }
            }

            return out;
        }

        // mpv_node -> flat string for the generic ObserveProperty surface.
        // Nested maps/arrays and NONE (property unavailable) render empty.
        winrt::hstring NodeToHString(const mpv_node* node)
        {
            if (!node)
            {
                return winrt::hstring{};
            }
            switch (node->format)
            {
                case MPV_FORMAT_STRING:
                    return node->u.string ? winrt::to_hstring(node->u.string) : winrt::hstring{};
                case MPV_FORMAT_FLAG:
                    return winrt::hstring(node->u.flag != 0 ? L"yes" : L"no");
                case MPV_FORMAT_INT64:
                    return winrt::to_hstring(node->u.int64);
                case MPV_FORMAT_DOUBLE:
                    return winrt::to_hstring(node->u.double_);
                default:
                    return winrt::hstring{};
            }
        }
    }

    MpvPlayer::MpvPlayer()
    {
    }

    MpvPlayer::~MpvPlayer()
    {
        std::lock_guard shaderLock(m_shaderMutex);
        if (m_mpv)
        {
            StopEventThread();
            mpv_terminate_destroy(m_mpv);
            m_mpv = nullptr;
            m_swapChain = nullptr;
        }
        {
            std::lock_guard lock(m_targetPanelMutex);
            m_targetPanel = nullptr;
            m_targetPanelDispatcher = nullptr;
        }
    }

    void MpvPlayer::CreateContext()
    {
        m_mpv = mpv_create();
        if (!m_mpv)
        {
            throw hresult_error(E_FAIL, L"Failed to create mpv context");
        }
    }

    void MpvPlayer::Destroy()
    {
        StopEventThread();
        DetachDlss5HdrPreview();
        std::lock_guard shaderLock(m_shaderMutex);
        if (m_mpv)
        {
            mpv_terminate_destroy(m_mpv);
            m_mpv = nullptr;
        }
        m_swapChain.store(nullptr);
        m_initialized.store(false);
        {
            std::lock_guard lock(m_targetPanelMutex);
            m_targetPanel = nullptr;
            m_targetPanelDispatcher = nullptr;
        }
        {
            std::lock_guard lock(m_observersMutex);
            m_propertyObservers.clear();
        }
    }

    void MpvPlayer::Initialize(hstring const& configPath, uint32_t width, uint32_t height, int32_t volume, winrt::mpv_winrt::DisplayColorKind colorKind, int32_t refreshRate)
    {
        CreateContext();
        SetOption("config", "yes");
        SetOption("config-dir", to_string(configPath));

        SetOption("gpu-shader-cache-dir", "~~/cache/shaders_cache");
        SetOption("screenshot-dir", "~~/screenshots");
        SetOption("osc", "no");
        SetOption("idle", "yes");

        SetOption("script-opts", "select-populate_menu_data=yes");
        SetOption("load-select", "yes");
        SetOption("input-default-bindings", "yes");
        // SetOption("input-vo-keyboard", "yes");
        SetOption("input-media-keys", "yes");
        SetOption("media-controls", "yes");

        SetOption("reset-on-next-file", "pause,ab-loop-a,ab-loop-b");
        // SetOption("ao", "wasapi"); // Use WASAPI audio output for Windows
        SetOption("volume", std::to_string(volume));

        SetOption("user-agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
        SetOption("gpu-api", "d3d11");
        SetOption("d3d11-output-mode", "composition");
        SetOption("auto-window-resize", "no");
        SetOption("force-window", "yes");
        SetOption("d3d11-composition-size", std::to_string(width) + "x" + std::to_string(height));
        // override-display-fps is a startup-only option in this mpv build
        // (runtime "set" fails), so it must be applied before mpv_initialize.
        UpdateDisplayRefreshRate(refreshRate);

        if (mpv_initialize(m_mpv) < 0)
        {
            throw hresult_error(E_FAIL, L"Failed to initialize mpv");
        }
        m_initialized.store(true);

        // The vo options have to be re-applied AFTER mpv_initialize, and this is
        // measured, not defensive.
        //
        // mpv reads its config files during mpv_initialize, and the values it
        // reads there REPLACE what mpv_set_option_string stored before the call.
        // The repository believed the opposite (docs/runtime-facts.md section 1:
        // "the app settings override the config file"), which is why nobody went
        // looking when the video rendered into a second top-level window instead
        // of the app. Measured on this build with the pipe probe:
        //
        //   config=yes + force-window=no set before init  -> force-window reads true
        //   config=no  + force-window=no set before init  -> force-window reads false
        //
        // The second line is the control: the option itself is accepted either
        // way, and data/mpv.conf:35 (force-window = yes) is what wins.
        //
        // Re-setting here costs nothing when the config agrees with us, and
        // makes the app the authority over the four options that decide whether
        // the video can be embedded at all. Everything else in the config layer
        // (529 options in the deployed file) is untouched.
        //
        // mpv_set_option_string is a no-op once mpv_initialize has run (options
        // are locked), so this half has to go through the property API; it is
        // the same path UpdateSize already takes for d3d11-composition-size.
        SetPropertyString("gpu-api", "d3d11");
        SetPropertyString("d3d11-output-mode", "composition");
        SetPropertyString("auto-window-resize", "no");
        SetPropertyString("force-window", "yes");
        SetPropertyString("d3d11-composition-size", std::to_string(width) + "x" + std::to_string(height));

        // Forward mpv's own log messages (shader compile failures, config
        // warnings, ...) to the app as a WinRT event. Default to warn so the
        // per-message cross-thread forwarding cost stays low; the app raises
        // the level to info when debug logging is enabled.
        mpv_request_log_messages(m_mpv, "warn");

        UpdateDisplayColorInfo(colorKind);
        // The pre-init call above could only set override-display-fps: a
        // user-data key does not exist before mpv_initialize(), so the
        // refresh-rate property has to be published now that the core is up.
        UpdateDisplayRefreshRate(refreshRate);

        // idle-active is the only property that says "nothing is loaded". It
        // used to be unobserved while the PlaybackStateChanged handler below
        // still had a CoreIdle case, so IsIdle was hard-coded false and the app
        // never learned that playback had started. Registered before Pause so
        // the idle report arrives first on a load.
        mpv_observe_property(m_mpv, MpvObserveId::CoreIdle, "idle-active", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::Pause, "pause", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::PausedForCache, "paused-for-cache", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::Duration, "duration", MPV_FORMAT_DOUBLE);
        mpv_observe_property(m_mpv, MpvObserveId::TimePos, "time-pos", MPV_FORMAT_DOUBLE);

        mpv_observe_property(m_mpv, MpvObserveId::LoopFile, "loop-file", MPV_FORMAT_STRING);
        mpv_observe_property(m_mpv, MpvObserveId::LoopPlaylist, "loop-playlist", MPV_FORMAT_STRING);
        mpv_observe_property(m_mpv, MpvObserveId::Shuffle, "shuffle", MPV_FORMAT_STRING);
        mpv_observe_property(m_mpv, MpvObserveId::Playlist, "playlist", MPV_FORMAT_NODE);

        mpv_observe_property(m_mpv, MpvObserveId::Speed, "speed", MPV_FORMAT_DOUBLE);

        // Audio properties
        mpv_observe_property(m_mpv, MpvObserveId::Volume, "volume", MPV_FORMAT_DOUBLE);
        mpv_observe_property(m_mpv, MpvObserveId::Mute, "mute", MPV_FORMAT_FLAG);

        mpv_observe_property(m_mpv, MpvObserveId::MediaTitle, "media-title", MPV_FORMAT_STRING);

        mpv_observe_property(m_mpv, MpvObserveId::Fullscreen, "fullscreen", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::Ontop, "ontop", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::WindowMinimized, "window-minimized", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::WindowMaximized, "window-maximized", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::TitleBar, "title-bar", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::Border, "border", MPV_FORMAT_FLAG);
        mpv_observe_property(m_mpv, MpvObserveId::DiscMenuActive, "disc-menu-active", MPV_FORMAT_FLAG);

        // Generic observers registered before Initialize could run.
        StartPropertyObservers();

        StartEventThread();
    }

    void MpvPlayer::InitializeForPreview(uint32_t width, uint32_t height)
    {
        CreateContext();

        SetOption("config", "no");
        SetOption("msg-level", "all=no");
        SetOption("profile", "fast");
        SetOption("osc", "no");
        SetOption("load-scripts", "no");
        SetOption("idle", "yes");
        SetOption("keep-open", "yes");
        SetOption("pause", "yes");
        SetOption("really-quiet", "yes");
        SetOption("load-stats-overlay", "no");
        SetOption("load-stats-console", "no");
        SetOption("load-auto-profiles", "no");
        SetOption("sub", "no");
        SetOption("hr-seek", "no");
        SetOption("audio", "no");
        SetOption("input-default-bindings", "no");
        SetOption("input-media-keys", "no");
        SetOption("media-controls", "no");
        SetOption("terminal", "no");
        SetOption("cache", "no");

        SetOption("force-window", "yes");
        SetOption("gpu-api", "d3d11");
        SetOption("d3d11-output-mode", "composition");
        SetOption("auto-window-resize", "no");
        SetOption("d3d11-composition-size", std::to_string(width) + "x" + std::to_string(height));


        if (mpv_initialize(m_mpv) < 0)
        {
            throw hresult_error(E_FAIL, L"Failed to initialize mpv for preview");
        }

        StartEventThread();
    }

    void MpvPlayer::StartEventThread()
    {
        if (m_eventThreadRunning.load())
        {
            return;
        }

        m_eventThreadRunning.store(true);
        m_eventThread = std::thread([this]()
        { ProcessEvents(); });
    }

    void MpvPlayer::StopEventThread()
    {
        if (!m_eventThreadRunning.load())
        {
            return;
        }

        m_eventThreadRunning.store(false);

        if (m_mpv)
        {
            mpv_wakeup(m_mpv);
        }

        if (m_eventThread.joinable())
        {
            m_eventThread.join();
        }
    }

    void MpvPlayer::ProcessEvents()
    {
        while (m_eventThreadRunning.load())
        {
            if (!m_mpv)
            {
                break;
            }

            mpv_event* event = mpv_wait_event(m_mpv, 1.0); // Wait up to 1 second
            if (event->event_id == MPV_EVENT_NONE)
            {
                continue;
            }

            if (event->event_id == MPV_EVENT_SHUTDOWN)
            {
                break;
            }

            HandleMpvEvent(event);
        }
    }

    void MpvPlayer::EmitPlayChainEvent(wchar_t const* name)
    {
        if (!m_logMessageEvent)
        {
            return;
        }

        // Info, through the same LogMessage channel mpv's own lines use, so it
        // lands in the one file a bug report already points at. The "play-chain:"
        // prefix is what ties it to the C# side's lines: the native half proves the
        // event reached HandleMpvEvent, the C# half proves a handler ran. A gap
        // between them localises the break to the event projection.
        std::wstring text = L"play-chain: mpv raised ";
        text += name;
        auto message = winrt::make<implementation::MpvLogEventArgs>(
            L"info",
            L"mpv-winrt",
            winrt::hstring(text));
        m_logMessageEvent(message);
    }

    void MpvPlayer::EmitDlss5Log(std::wstring const& text)
    {
        if (!m_logMessageEvent)
        {
            return;
        }
        m_logMessageEvent(winrt::make<implementation::MpvLogEventArgs>(
            L"info", L"mpv-winrt", winrt::hstring(text)));
    }

    void MpvPlayer::HandleMpvEvent(mpv_event* event)
    {
        switch (event->event_id)
        {
            case MPV_EVENT_START_FILE:
                {
                    EmitPlayChainEvent(L"start-file");
                    m_fileStartedEvent();
                    break;
                }

            case MPV_EVENT_FILE_LOADED:
                {
                    EmitPlayChainEvent(L"file-loaded");
                    m_fileLoadedEvent();
                    break;
                }

            case MPV_EVENT_PLAYBACK_RESTART:
                {
                    m_playbackRestartedEvent();
                    break;
                }

            case MPV_EVENT_END_FILE:
                {
                    auto end_file = static_cast<mpv_event_end_file*>(event->data);
                    if (end_file->reason == MPV_END_FILE_REASON_EOF)
                    {
                        m_fileEndedEvent();
                    }
                    else if (end_file->reason == MPV_END_FILE_REASON_ERROR)
                    {
                        auto args = winrt::make<implementation::FileFailedEventArgs>(
                            winrt::to_hstring(mpv_error_string(end_file->error)));
                        m_fileFailedEvent(args);
                    }
                    else if (end_file->reason == MPV_END_FILE_REASON_STOP)
                    {
                        m_fileStoppedEvent();
                    }
                    break;
                }

            case MPV_EVENT_LOG_MESSAGE:
                {
                    auto log = static_cast<mpv_event_log_message*>(event->data);
                    if (!log || !log->text)
                    {
                        break;
                    }
                    auto args = winrt::make<implementation::MpvLogEventArgs>(
                        winrt::to_hstring(log->level),
                        winrt::to_hstring(log->prefix),
                        winrt::to_hstring(log->text));
                    m_logMessageEvent(args);
                    break;
                }

            case MPV_EVENT_SEEK:
                {
                    m_seekStartedEvent();
                    break;
                }

            case MPV_EVENT_VIDEO_RECONFIG:
                {
                    IDXGISwapChain* swapChain = nullptr;
                    mpv_get_property(m_mpv, "display-swapchain", MPV_FORMAT_INT64, &swapChain);
                    if (swapChain != m_swapChain.load())
                    {
                        m_swapChain.store(swapChain);
                        m_swapChainChangedEvent();
                    }
                    // A panel recorded by AttachSwapChain while the vo had no
                    // chain (startup race, PiP enter before the first frame)
                    // is attached here once the chain exists — the caller does
                    // not have to re-drive the attach around vo readiness.
                    CompletePendingSwapChainAttach();
                    // Video dimensions are only current at this point: the
                    // media-title property change fires at start-file, before
                    // the new video is configured, so the PiP window would
                    // keep the previous file's aspect when only observing
                    // media-title. Re-raise the info event here with the
                    // current dwidth/dheight.
                    auto args = winrt::make<implementation::MediaInfoChangedEventArgs>(
                        GetHStringProperty("filename"),
                        GetHStringProperty("media-title"),
                        static_cast<float>(GetInt64Property("dwidth")),
                        static_cast<float>(GetInt64Property("dheight")));
                    m_mediaInfoChangedEvent(args);
                    break;
                }

            case MPV_EVENT_PROPERTY_CHANGE:
                {
                    auto prop = static_cast<mpv_event_property*>(event->data);
                    if (!prop)
                    {
                        break;
                    }

                    switch (event->reply_userdata)
                    {
                        case MpvObserveId::CoreIdle:
                            {
                                // The transition the app switches pages on.
                                // prop->data is null while a property is
                                // unavailable (right after the observe and
                                // during teardown), which reads as "not idle"
                                // rather than as a spurious idle report.
                                int idle = prop->format == MPV_FORMAT_FLAG && prop->data
                                    ? *static_cast<int*>(prop->data)
                                    : 0;
                                int paused = 0;
                                mpv_get_property(m_mpv, "pause", MPV_FORMAT_FLAG, &paused);
                                auto args = winrt::make<implementation::PlaybackStateChangedEventArgs>(paused != 0, idle != 0);
                                m_playbackStateChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::PausedForCache:
                            {
                                int buffering = prop->data ? *static_cast<int*>(prop->data) : 0;
                                m_bufferingChangedEvent(buffering != 0);
                                break;
                            }
                        case MpvObserveId::Pause:
                            {
                                int video_paused = prop->data ? *static_cast<int*>(prop->data) : 0;
                                int idle = 0;
                                mpv_get_property(m_mpv, "idle-active", MPV_FORMAT_FLAG, &idle);
                                auto args = winrt::make<implementation::PlaybackStateChangedEventArgs>(video_paused, idle != 0);
                                m_playbackStateChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::Volume:
                        case MpvObserveId::Mute:
                            {
                                double volume = GetDoubleProperty("volume");
                                bool isMuted = IsStringPropertyEqual("mute", "yes");
                                auto args = winrt::make<implementation::VolumeChangedEventArgs>(volume, isMuted);
                                m_volumeChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::TimePos:
                        case MpvObserveId::Duration:
                            {
                                // Use the observed event payload instead of
                                // re-reading time-pos/percent-pos on every
                                // frame; duration only changes on file load,
                                // so a cached value is enough between events.
                                double observed = prop->format == MPV_FORMAT_DOUBLE && prop->data
                                    ? *static_cast<double*>(prop->data)
                                    : 0.0;
                                double position;
                                double duration;
                                if (event->reply_userdata == MpvObserveId::Duration)
                                {
                                    m_lastDuration = observed;
                                    duration = observed;
                                    position = GetDoubleProperty("time-pos");
                                }
                                else
                                {
                                    position = observed;
                                    duration = m_lastDuration;
                                }
                                double percentPos = duration > 0.0 ? (position / duration) * 100.0 : 0.0;
                                auto args = winrt::make<implementation::PositionChangedEventArgs>(
                                    position, duration, percentPos);
                                m_positionChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::Speed:
                            {
                                double speed = GetDoubleProperty("speed");
                                auto args = winrt::make<implementation::SpeedChangedEventArgs>(speed);
                                m_speedChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::MediaTitle:
                            {
                                auto args = winrt::make<implementation::MediaInfoChangedEventArgs>(
                                    GetHStringProperty("filename"),
                                    GetHStringProperty("media-title"),
                                    static_cast<float>(GetInt64Property("dwidth")),
                                    static_cast<float>(GetInt64Property("dheight")));
                                m_mediaInfoChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::LoopFile:
                            {
                                m_loopFileChangedEvent();
                                break;
                            }

                        case MpvObserveId::LoopPlaylist:
                            {
                                m_loopPlaylistChangedEvent();
                                break;
                            }

                        case MpvObserveId::Shuffle:
                            {
                                m_shuffleChangedEvent();
                                break;
                            }

                        case MpvObserveId::Playlist:
                            {
                                m_playlistChangedEvent();
                                break;
                            }

                        case MpvObserveId::Fullscreen:
                        case MpvObserveId::Ontop:
                        case MpvObserveId::WindowMinimized:
                        case MpvObserveId::WindowMaximized:
                        case MpvObserveId::TitleBar:
                        case MpvObserveId::Border:
                            {
                                bool value = prop->data ? *static_cast<int*>(prop->data) != 0 : false;
                                auto args = winrt::make<implementation::WindowChangedEventArgs>(
                                    winrt::to_hstring(prop->name), static_cast<int32_t>(event->reply_userdata), value);
                                m_windowChangedEvent(args);
                                break;
                            }

                        case MpvObserveId::DiscMenuActive:
                            {
                                bool active = prop->data ? *static_cast<int*>(prop->data) != 0 : false;
                                m_discMenuActiveChangedEvent(active);
                                break;
                            }

                        default:
                            // Generic ObserveProperty subscriptions: handles
                            // are allocated above every MpvObserveId value.
                            if (event->reply_userdata >= kDynamicObserveBase)
                            {
                                std::pair<winrt::hstring, winrt::mpv_winrt::MpvPropertyChangedEventHandler> entry;
                                {
                                    std::lock_guard lock(m_observersMutex);
                                    auto it = m_propertyObservers.find(event->reply_userdata);
                                    if (it != m_propertyObservers.end())
                                    {
                                        entry = it->second;
                                    }
                                }
                                if (entry.second)
                                {
                                    // MPV_FORMAT_NODE keeps the event data
                                    // self-describing: mpv degrades the format
                                    // to NONE (data invalid) when the property
                                    // is unavailable, which NodeToHString
                                    // renders as an empty string.
                                    winrt::hstring value = NodeToHString(static_cast<const mpv_node*>(prop->data));
                                    entry.second(entry.first, value);
                                }
                            }
                            break;
                    }
                    break;
                }
        }
    }

    winrt::event_token MpvPlayer::FileStarted(winrt::mpv_winrt::FileStartedEventHandler const& handler)
    {
        return m_fileStartedEvent.add(handler);
    }

    void MpvPlayer::FileStarted(winrt::event_token const& token) noexcept
    {
        m_fileStartedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::FileEnded(winrt::mpv_winrt::FileEndedEventHandler const& handler)
    {
        return m_fileEndedEvent.add(handler);
    }

    void MpvPlayer::FileEnded(winrt::event_token const& token) noexcept
    {
        m_fileEndedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::FileFailed(winrt::mpv_winrt::FileFailedEventHandler const& handler)
    {
        return m_fileFailedEvent.add(handler);
    }

    void MpvPlayer::FileFailed(winrt::event_token const& token) noexcept
    {
        m_fileFailedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::SeekStarted(winrt::mpv_winrt::SeekStartedEventHandler const& handler)
    {
        return m_seekStartedEvent.add(handler);
    }

    void MpvPlayer::SeekStarted(winrt::event_token const& token) noexcept
    {
        m_seekStartedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::FileLoaded(winrt::mpv_winrt::FileLoadedEventHandler const& handler)
    {
        return m_fileLoadedEvent.add(handler);
    }

    void MpvPlayer::FileLoaded(winrt::event_token const& token) noexcept
    {
        m_fileLoadedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::FileStopped(winrt::mpv_winrt::FileStoppedEventHandler const& handler)
    {
        return m_fileStoppedEvent.add(handler);
    }

    void MpvPlayer::FileStopped(winrt::event_token const& token) noexcept
    {
        m_fileStoppedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::PlaybackRestarted(winrt::mpv_winrt::PlaybackRestartedEventHandler const& handler)
    {
        return m_playbackRestartedEvent.add(handler);
    }

    void MpvPlayer::PlaybackRestarted(winrt::event_token const& token) noexcept
    {
        m_playbackRestartedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::TrackChanged(winrt::mpv_winrt::TrackChangedEventHandler const& handler)
    {
        return m_trackChangedEvent.add(handler);
    }

    void MpvPlayer::TrackChanged(winrt::event_token const& token) noexcept
    {
        m_trackChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::BufferingChanged(winrt::mpv_winrt::BufferingChangedEventHandler const& handler)
    {
        return m_bufferingChangedEvent.add(handler);
    }

    void MpvPlayer::BufferingChanged(winrt::event_token const& token) noexcept
    {
        m_bufferingChangedEvent.remove(token);
    }



    winrt::event_token MpvPlayer::PlaybackStateChanged(
        winrt::mpv_winrt::PlaybackStateChangedEventHandler const& handler)
    {
        return m_playbackStateChangedEvent.add(handler);
    }

    void MpvPlayer::PlaybackStateChanged(winrt::event_token const& token) noexcept
    {
        m_playbackStateChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::VolumeChanged(winrt::mpv_winrt::VolumeChangedEventHandler const& handler)
    {
        return m_volumeChangedEvent.add(handler);
    }

    void MpvPlayer::VolumeChanged(winrt::event_token const& token) noexcept
    {
        m_volumeChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::PositionChanged(winrt::mpv_winrt::PositionChangedEventHandler const& handler)
    {
        return m_positionChangedEvent.add(handler);
    }

    void MpvPlayer::PositionChanged(winrt::event_token const& token) noexcept
    {
        m_positionChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::SpeedChanged(winrt::mpv_winrt::SpeedChangedEventHandler const& handler)
    {
        return m_speedChangedEvent.add(handler);
    }

    void MpvPlayer::SpeedChanged(winrt::event_token const& token) noexcept
    {
        m_speedChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::MediaInfoChanged(winrt::mpv_winrt::MediaInfoChangedEventHandler const& handler)
    {
        return m_mediaInfoChangedEvent.add(handler);
    }

    void MpvPlayer::MediaInfoChanged(winrt::event_token const& token) noexcept
    {
        m_mediaInfoChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::NetworkInfoChanged(winrt::mpv_winrt::NetworkInfoChangedEventHandler const& handler)
    {
        return m_networkInfoChangedEvent.add(handler);
    }

    void MpvPlayer::NetworkInfoChanged(winrt::event_token const& token) noexcept
    {
        m_networkInfoChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::TrackListChanged(winrt::mpv_winrt::TrackListChangedEventHandler const& handler)
    {
        return m_trackListChangedEvent.add(handler);
    }

    void MpvPlayer::TrackListChanged(winrt::event_token const& token) noexcept
    {
        m_trackListChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::TrackListCountChanged(
        winrt::mpv_winrt::TrackListCountChangedEventHandler const& handler)
    {
        return m_trackListCountChangedEvent.add(handler);
    }

    void MpvPlayer::TrackListCountChanged(winrt::event_token const& token) noexcept
    {
        m_trackListCountChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::SwapChainChanged(winrt::mpv_winrt::SwapChainChangedEventHandler const& handler)
    {
        return m_swapChainChangedEvent.add(handler);
    }

    void MpvPlayer::SwapChainChanged(winrt::event_token const& token) noexcept
    {
        m_swapChainChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::WindowChanged(winrt::mpv_winrt::WindowChangedEventHandler const& handler)
    {
        return m_windowChangedEvent.add(handler);
    }

    void MpvPlayer::WindowChanged(winrt::event_token const& token) noexcept
    {
        m_windowChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::DiscMenuActiveChanged(winrt::mpv_winrt::DiscMenuActiveChangedEventHandler const& handler)
    {
        return m_discMenuActiveChangedEvent.add(handler);
    }

    void MpvPlayer::DiscMenuActiveChanged(winrt::event_token const& token) noexcept
    {
        m_discMenuActiveChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::LoopFileChanged(winrt::mpv_winrt::LoopFileChangedEventHandler const& handler)
    {
        return m_loopFileChangedEvent.add(handler);
    }

    void MpvPlayer::LoopFileChanged(winrt::event_token const& token) noexcept
    {
        m_loopFileChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::LoopPlaylistChanged(winrt::mpv_winrt::LoopPlaylistChangedEventHandler const& handler)
    {
        return m_loopPlaylistChangedEvent.add(handler);
    }

    void MpvPlayer::LoopPlaylistChanged(winrt::event_token const& token) noexcept
    {
        m_loopPlaylistChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::ShuffleChanged(winrt::mpv_winrt::ShuffleChangedEventHandler const& handler)
    {
        return m_shuffleChangedEvent.add(handler);
    }

    void MpvPlayer::ShuffleChanged(winrt::event_token const& token) noexcept
    {
        m_shuffleChangedEvent.remove(token);
    }

    winrt::event_token MpvPlayer::PlaylistChanged(winrt::mpv_winrt::PlaylistChangedEventHandler const& handler)
    {
        return m_playlistChangedEvent.add(handler);
    }

    void MpvPlayer::PlaylistChanged(winrt::event_token const& token) noexcept
    {
        m_playlistChangedEvent.remove(token);
    }
    namespace
    {
        // One row of RGB0/RGBA into BGRA, which is what the overlay takes.
        void CopySwapRedBlue(const BYTE* row, BYTE* out, int width)
        {
            for (int x = 0; x < width; ++x)
            {
                out[x * 4 + 0] = row[x * 4 + 2];
                out[x * 4 + 1] = row[x * 4 + 1];
                out[x * 4 + 2] = row[x * 4 + 0];
                out[x * 4 + 3] = 0xFF;
            }
        }

        // Which HDR transfer function the video output is using, or empty for
        // SDR. Read from mpv's own video-out-params text rather than assumed:
        // the same player runs in SDR or HDR depending on the filters and the
        // display, and the frames differ accordingly.
        std::string OutputTransferOf(const std::string& outputParams)
        {
            const auto key = outputParams.find("\"gamma\"");
            if (key == std::string::npos)
            {
                return {};
            }
            const auto colon = outputParams.find('"', key + 7);
            if (colon == std::string::npos)
            {
                return {};
            }
            const auto end = outputParams.find('"', colon + 1);
            if (end == std::string::npos || end - colon > 12)
            {
                return {};
            }
            const std::string gamma = outputParams.substr(colon + 1, end - colon - 1);
            if (gamma == "pq" || gamma == "st2084")
            {
                return "PQ";
            }
            if (gamma == "hlg")
            {
                return "HLG";
            }
            return {};
        }

        // Area-average reduction of an 8-bit 4-channel image. Spans are integer
        // source ranges, so the common case (a 2x upscaled output) is an exact
        // 2x2 box: no aliasing, no colour shift, and the result is what the
        // picture at this size has, not a resampled guess.
        void DownscaleAreaBgra(const BYTE* source, int sourceWidth, int sourceHeight, int sourceStride,
                               BYTE* destination, int destinationWidth, int destinationHeight, bool swapRedBlue)
        {
            std::vector<uint32_t> xStart(static_cast<size_t>(destinationWidth));
            std::vector<uint32_t> xCount(static_cast<size_t>(destinationWidth));
            for (int x = 0; x < destinationWidth; ++x)
            {
                uint32_t begin = static_cast<uint32_t>((static_cast<uint64_t>(x) * sourceWidth) / destinationWidth);
                uint32_t end = static_cast<uint32_t>((static_cast<uint64_t>(x + 1) * sourceWidth) / destinationWidth);
                if (end <= begin)
                {
                    end = begin + 1;
                }
                xStart[x] = begin;
                xCount[x] = end - begin;
            }

            std::vector<uint32_t> columns(static_cast<size_t>(sourceWidth) * 3);
            for (int y = 0; y < destinationHeight; ++y)
            {
                uint32_t rowBegin = static_cast<uint32_t>((static_cast<uint64_t>(y) * sourceHeight) / destinationHeight);
                uint32_t rowEnd = static_cast<uint32_t>((static_cast<uint64_t>(y + 1) * sourceHeight) / destinationHeight);
                if (rowEnd <= rowBegin)
                {
                    rowEnd = rowBegin + 1;
                }

                std::fill(columns.begin(), columns.end(), 0u);
                for (uint32_t sy = rowBegin; sy < rowEnd; ++sy)
                {
                    const BYTE* row = source + static_cast<size_t>(sy) * sourceStride;
                    uint32_t* acc = columns.data();
                    for (int x = 0; x < sourceWidth; ++x)
                    {
                        acc[x * 3 + 0] += row[x * 4 + 0];
                        acc[x * 3 + 1] += row[x * 4 + 1];
                        acc[x * 3 + 2] += row[x * 4 + 2];
                    }
                }

                BYTE* out = destination + static_cast<size_t>(y) * destinationWidth * 4;
                for (int x = 0; x < destinationWidth; ++x)
                {
                    uint64_t sum[3] = {0, 0, 0};
                    for (uint32_t k = 0; k < xCount[x]; ++k)
                    {
                        const uint32_t* acc = columns.data() + static_cast<size_t>(xStart[x] + k) * 3;
                        sum[0] += acc[0];
                        sum[1] += acc[1];
                        sum[2] += acc[2];
                    }
                    const uint64_t samples = static_cast<uint64_t>(xCount[x]) * (rowEnd - rowBegin);
                    const uint64_t half = samples / 2;
                    // Source order is B,G,R for bgr0/bgra and R,G,B for rgb0/rgba;
                    // the destination is always B,G,R,A.
                    const int red = swapRedBlue ? 0 : 2;
                    const int blue = swapRedBlue ? 2 : 0;
                    out[x * 4 + 0] = static_cast<BYTE>((sum[blue] + half) / samples);
                    out[x * 4 + 1] = static_cast<BYTE>((sum[1] + half) / samples);
                    out[x * 4 + 2] = static_cast<BYTE>((sum[red] + half) / samples);
                    out[x * 4 + 3] = 0xFF;
                }
            }
        }
    }

    // One presented frame, read out of mpv in process and delivered in the size
    // and layout the caller asked for.
    //
    // Why screenshot-raw and not the file command the DLSS 5 preview used to
    // use: "screenshot-to-file" plus PNG encoding and decoding costs tens of
    // milliseconds per frame at 1080p and writes to disk at playback rate.
    // mpv_command_node keeps the frame in memory and hands back a byte array.
    //
    // Why "subtitles": mpv draws subtitles into its own video output, so they
    // are part of the picture the user sees. The processed frame replaces that
    // picture, therefore it has to carry them; the app's UI never is (this mode
    // excludes the OSD, and the capture happens inside mpv, not on the screen).
    //
    // Why a target size, and why the frame is inspected before it is copied:
    // a screenshot is whatever the video output is currently producing, not what
    // the source file contains. With the player's own chain mounted - NVIDIA VSR
    // upscaling and RTX HDR are two d3d11vpp filters - that output is 3840x2160
    // in PQ (BT.2020), i.e. four times the pixels and in a transfer function an
    // 8-bit SDR overlay cannot show. Copying it as if it were 1920x1080 BGRA is
    // exactly the defect that made round 15's picture stripe and wash out, so:
    // the reported size is what was copied, HDR output is refused rather than
    // shown as SDR, and a larger frame is reduced to the requested size here
    // instead of being handed on under a wrong label.
    bool MpvPlayer::TryGrabPicture(winrt::Windows::Storage::Streams::IBuffer const& destination,
                                   bool includeSubtitles, uint32_t targetWidth, uint32_t targetHeight,
                                   uint32_t& width, uint32_t& height, winrt::hstring& error)
    {
        width = 0;
        height = 0;
        error = L"";
        if (!m_mpv)
        {
            error = L"mpv is not running";
            return false;
        }
        if (!destination)
        {
            error = L"no destination buffer";
            return false;
        }

        mpv_node items[2]{};
        mpv_node_list list{};
        mpv_node args{};
        items[0].format = MPV_FORMAT_STRING;
        items[0].u.string = const_cast<char*>("screenshot-raw");
        items[1].format = MPV_FORMAT_STRING;
        items[1].u.string = const_cast<char*>(includeSubtitles ? "subtitles" : "video");
        list.num = 2;
        list.values = items;
        list.keys = nullptr;
        args.format = MPV_FORMAT_NODE_ARRAY;
        args.u.list = &list;

        mpv_node result{};
        int rc = mpv_command_node(m_mpv, &args, &result);
        if (rc < 0)
        {
            error = winrt::to_hstring(mpv_error_string(rc));
            return false;
        }

        int frameWidth = 0;
        int frameHeight = 0;
        int frameStride = 0;
        std::string frameFormat;
        void* frameData = nullptr;
        size_t frameDataBytes = 0;
        if (result.format == MPV_FORMAT_NODE_MAP && result.u.list)
        {
            auto* map = result.u.list;
            for (int i = 0; i < map->num; ++i)
            {
                const char* key = map->keys ? map->keys[i] : "";
                mpv_node& value = map->values[i];
                if (!strcmp(key, "w") && value.format == MPV_FORMAT_INT64)
                {
                    frameWidth = static_cast<int>(value.u.int64);
                }
                else if (!strcmp(key, "h") && value.format == MPV_FORMAT_INT64)
                {
                    frameHeight = static_cast<int>(value.u.int64);
                }
                else if (!strcmp(key, "stride") && value.format == MPV_FORMAT_INT64)
                {
                    frameStride = static_cast<int>(value.u.int64);
                }
                else if (!strcmp(key, "format") && value.format == MPV_FORMAT_STRING)
                {
                    frameFormat = value.u.string ? value.u.string : "";
                }
                else if (!strcmp(key, "data") && value.format == MPV_FORMAT_BYTE_ARRAY && value.u.ba)
                {
                    frameData = value.u.ba->data;
                    frameDataBytes = value.u.ba->size;
                }
            }
        }

        const bool straightBgra = frameFormat == "bgr0" || frameFormat == "bgra";
        const bool straightRgba = frameFormat == "rgb0" || frameFormat == "rgba";
        if (frameWidth <= 0 || frameHeight <= 0 || frameStride < frameWidth * 4 || !frameData
            || frameDataBytes < static_cast<size_t>(frameStride) * static_cast<size_t>(frameHeight)
            || !(straightBgra || straightRgba))
        {
            error = winrt::to_hstring("screenshot-raw returned an unusable frame (" + frameFormat + ")");
            mpv_free_node_contents(&result);
            return false;
        }

        // The output's transfer function decides whether these bytes are a
        // picture this overlay can show. mpv reports the whole output state in
        // video-out-params; a PQ or HLG transfer means the 8-bit screenshot is
        // HDR-encoded and would read as a washed-out picture, so it is refused
        // instead of displayed under a wrong label.
        std::string outputState;
        if (char* value = mpv_get_property_string(m_mpv, "video-out-params"))
        {
            outputState = value;
            mpv_free(value);
        }
        const auto transfer = OutputTransferOf(outputState);
        if (!transfer.empty())
        {
            error = winrt::to_hstring("mpv is outputting " + transfer + " (HDR); the enhancement needs an SDR frame");
            mpv_free_node_contents(&result);
            return false;
        }

        // Never upscale here: mpv already scaled the picture. A caller asking for
        // more than the frame has gets the frame's own size instead of a padded
        // or stretched copy.
        int dstWidth = static_cast<int>(targetWidth);
        int dstHeight = static_cast<int>(targetHeight);
        if (dstWidth <= 0 || dstHeight <= 0 || dstWidth > frameWidth || dstHeight > frameHeight)
        {
            dstWidth = frameWidth;
            dstHeight = frameHeight;
        }

        const uint64_t needed = static_cast<uint64_t>(dstWidth) * dstHeight * 4;
        if (destination.Capacity() < needed)
        {
            error = winrt::to_hstring("the destination buffer is too small for " + std::to_string(dstWidth)
                                      + "x" + std::to_string(dstHeight));
            mpv_free_node_contents(&result);
            return false;
        }

        BYTE* target = nullptr;
        auto byteAccess = destination.as<IBufferByteAccess>();
        if (FAILED(byteAccess->Buffer(&target)) || !target)
        {
            error = L"the destination buffer has no storage";
            mpv_free_node_contents(&result);
            return false;
        }

        const BYTE* source = static_cast<const BYTE*>(frameData);
        if (dstWidth == frameWidth && dstHeight == frameHeight)
        {
            for (int y = 0; y < frameHeight; ++y)
            {
                const BYTE* row = source + static_cast<size_t>(y) * frameStride;
                BYTE* out = target + static_cast<size_t>(y) * frameWidth * 4;
                if (straightBgra)
                {
                    memcpy(out, row, static_cast<size_t>(frameWidth) * 4);
                    if (frameFormat == "bgr0")
                    {
                        // bgr0's fourth byte is padding, not alpha: an overlay
                        // drawn from it must not inherit whatever mpv left there.
                        for (int x = 0; x < frameWidth; ++x)
                        {
                            out[x * 4 + 3] = 0xFF;
                        }
                    }
                }
                else
                {
                    CopySwapRedBlue(row, out, frameWidth);
                }
            }
        }
        else
        {
            DownscaleAreaBgra(source, frameWidth, frameHeight, frameStride, target, dstWidth, dstHeight,
                              straightRgba);
        }

        destination.Length(static_cast<uint32_t>(needed));
        mpv_free_node_contents(&result);
        width = static_cast<uint32_t>(dstWidth);
        height = static_cast<uint32_t>(dstHeight);
        return true;
    }

    void MpvPlayer::UpdateSize(uint32_t width, uint32_t height)
    {
        if (!m_mpv)
        {
            return;
        }
        std::string size = std::to_string(width) + "x" + std::to_string(height);
        if (m_initialized.load())
        {
            // After init mpv_set_option_string is a no-op (options are locked);
            // the live size must go through the property instead.
            mpv_set_property_string(m_mpv, "d3d11-composition-size", size.c_str());
        }
        else
        {
            mpv_set_option_string(m_mpv, "d3d11-composition-size", size.c_str());
        }
    }

    void MpvPlayer::LoadFile(hstring const& url, double position)
    {
        if (!m_mpv)
        {
            return;
        }

        std::string path = winrt::to_string(url);
        int64_t startSeconds = static_cast<int64_t>(position);
        if (startSeconds > 0)
        {
            const std::chrono::hh_mm_ss time{std::chrono::seconds(startSeconds)};
            const std::string formatted = std::format("start={:02}:{:02}:{:02}",
                                                      time.hours().count(),
                                                      time.minutes().count(),
                                                      time.seconds().count());
            const char* args[] = {"loadfile", path.c_str(), "replace", "0", formatted.c_str(), nullptr};
            mpv_command(m_mpv, args);
        }
        else
        {
            const char* args[] = {"loadfile", path.c_str(), nullptr};
            mpv_command(m_mpv, args);
        }
    }

    void MpvPlayer::Play()
    {
        if (!m_mpv)
        {
            return;
        }
        const char* args[] = {"set", "pause", "no", nullptr};
        mpv_command(m_mpv, args);
    }

    void MpvPlayer::Pause()
    {
        if (!m_mpv)
        {
            return;
        }
        const char* args[] = {"set", "pause", "yes", nullptr};
        mpv_command(m_mpv, args);
    }

    void MpvPlayer::Stop()
    {
        if (!m_mpv)
        {
            return;
        }
        const char* args[] = {"stop", nullptr};
        mpv_command(m_mpv, args);
    }

    void MpvPlayer::Command(IVector<hstring> const& args)
    {
        if (!m_mpv)
        {
            return;
        }

        if (!args)
        {
            return;
        }

        const size_t count = args.Size();

        // Convert to UTF-8 first, then take the pointers.
        //
        // **The defect this fixes.** The previous version interleaved them:
        //
        //     utf8Args.reserve(count);
        //     for (auto const& item : args) {
        //         utf8Args.push_back(to_string(item));
        //         cArgs.push_back(utf8Args.back().c_str());   // pointer into utf8Args
        //     }
        //
        // `reserve(count)` does not prevent reallocation here, because `to_string`
        // of a non-ASCII hstring produces MORE than one byte -- the vector grows,
        // every `c_str()` already stored in `cArgs` dangles, and mpv is handed
        // pointers into freed storage. mpv_command still returns 0 (it accepts the
        // command), and then reads a path of garbage: no START_FILE, no
        // FILE_LOADED, nothing. That is exactly the observed shape -- `loadfile
        // accepted (0)` followed by total silence -- for a path that is fine when
        // replayed over IPC.
        //
        // It only bites when a conversion reallocates, so an all-ASCII path could
        // get through by luck. Two-pass conversion removes the class of bug rather
        // than the instance: build every string, THEN collect the pointers, with the
        // vector final and never touched again.
        std::vector<std::string> utf8Args;
        std::vector<const char*> cArgs;
        utf8Args.reserve(count);
        for (auto const& item : args)
        {
            utf8Args.push_back(to_string(item));
        }

        cArgs.reserve(count + 1);
        for (auto const& converted : utf8Args)
        {
            cArgs.push_back(converted.c_str());
        }

        cArgs.push_back(nullptr);

        // Report the rejection instead of discarding it.
        //
        // This is the sibling of the fix already applied to CommandString below,
        // and its absence was the reason "the video does not play" had no evidence
        // anywhere: every playback command in this app goes through Command
        // (loadfile, set, seek, playlist-*), and a refusal from mpv was thrown away
        // silently. CommandString had already been taught to report, which made the
        // two disagree -- a rejected settings line left a log entry and a rejected
        // loadfile left nothing at all.
        //
        // Measured consequence: a file whose path mpv could not open produced
        // `play-chain: loadfile sent`, no `file-loaded`, and no explanation.
        const int result = mpv_command(m_mpv, cArgs.data());
        if (result < 0 && m_logMessageEvent)
        {
            std::string joined;
            for (size_t i = 0; i < count; ++i)
            {
                if (i > 0)
                {
                    joined += ' ';
                }
                joined += utf8Args[i];
            }

            auto message = winrt::make<implementation::MpvLogEventArgs>(
                L"warn",
                L"mpv-winrt",
                winrt::to_hstring("Command rejected (" + std::to_string(result) + "): " + joined));
            m_logMessageEvent(message);
        }
        else if (count > 1 && utf8Args[1] == "loadfile" && m_logMessageEvent)
        {
            // Report the accepted case too, and report what mpv's own state says
            // about it one instruction later.
            //
            // The app logged `loadfile accepted (0)` with a correct argv and then
            // mpv raised no START_FILE at all. The question that splits the two
            // remaining explanations -- "mpv swallowed the command" versus "mpv
            // took it and did not start" -- is answerable in this one line: read
            // the properties back immediately.
            //
            //   path changed        -> mpv took it; the defect is downstream
            //   path unchanged      -> mpv did not act on it
            //   playlist-count > 0  -> mpv already held something before the call
            char* pathNow = nullptr;
            mpv_get_property(m_mpv, "path", MPV_FORMAT_STRING, &pathNow);
            int64_t playlistCount = 0;
            mpv_get_property(m_mpv, "playlist-count", MPV_FORMAT_INT64, &playlistCount);
            int idleNow = -1;
            mpv_get_property(m_mpv, "idle-active", MPV_FORMAT_FLAG, &idleNow);
            const std::wstring state =
                std::wstring(L"path=") + (pathNow ? winrt::to_hstring(pathNow).c_str() : L"<null>")
                + L" playlist-count=" + std::to_wstring(playlistCount)
                + L" idle=" + std::to_wstring(idleNow);
            if (pathNow)
            {
                mpv_free(pathNow);
            }

            auto message = winrt::make<implementation::MpvLogEventArgs>(
                L"info",
                L"mpv-winrt",
                winrt::hstring(std::wstring(L"play-chain: loadfile accepted (")
                    + std::to_wstring(result) + L") argv=[" +
                    [&] {
                        std::wstring joined;
                        for (size_t i = 0; i < count; ++i)
                        {
                            if (i) { joined += L" | "; }
                            joined += winrt::to_hstring(utf8Args[i]).c_str();
                        }
                        return joined;
                    }() + L"] immediately: " + state));
            m_logMessageEvent(message);
        }
    }

    int32_t MpvPlayer::TakeScreenshot(hstring const& mode, winrt::hstring& fileName, winrt::hstring& error)
    {
        fileName = {};
        error = {};

        if (!m_mpv || !m_initialized.load())
        {
            error = L"mpv is not running";
            return MPV_ERROR_UNINITIALIZED;
        }

        const std::string modeUtf8 = winrt::to_string(mode);
        if (modeUtf8 != "subtitles" && modeUtf8 != "video" && modeUtf8 != "window")
        {
            error = L"unsupported screenshot mode";
            return MPV_ERROR_INVALID_PARAMETER;
        }

        // "sync" makes mpv complete the screenshot before returning, so the
        // result node's filename names the file this call actually wrote.
        const char* args[] = {"sync", "screenshot", modeUtf8.c_str(), nullptr};
        mpv_node result{};
        const int rc = mpv_command_ret(m_mpv, args, &result);
        if (rc < 0)
        {
            const char* reason = mpv_error_string(rc);
            error = reason ? winrt::to_hstring(reason) : L"mpv screenshot failed";
            return rc;
        }

        std::string returned;
        if (result.format == MPV_FORMAT_STRING && result.u.string)
        {
            returned = result.u.string;
        }
        else if (result.format == MPV_FORMAT_NODE_MAP && result.u.list)
        {
            for (int i = 0; i < result.u.list->num; ++i)
            {
                const char* key = result.u.list->keys ? result.u.list->keys[i] : nullptr;
                if (!key || std::string_view(key) != "filename")
                {
                    continue;
                }

                const mpv_node& value = result.u.list->values[i];
                if (value.format == MPV_FORMAT_STRING && value.u.string)
                {
                    returned = value.u.string;
                }
                break;
            }
        }

        mpv_free_node_contents(&result);
        if (!returned.empty())
        {
            fileName = winrt::to_hstring(returned);
        }
        else
        {
            error = L"mpv returned no screenshot filename";
        }
        return rc;
    }

    void MpvPlayer::CommandString(hstring const& cmd)
    {
        const auto args = winrt::to_string(cmd);
        // Check the result. This used to discard it, so a malformed line was
        // indistinguishable from a successful one; the startup settings batch
        // was rejected in full and the only evidence was mpv's own message that
        // the "command" named "no-osd set alang auto" did not exist.
        if (mpv_command_string(m_mpv, args.c_str()) < 0 && m_logMessageEvent)
        {
            auto message = winrt::make<implementation::MpvLogEventArgs>(
                L"warn",
                L"mpv-winrt",
                winrt::to_hstring("CommandString rejected: " + args));
            m_logMessageEvent(message);
        }
    }

    void MpvPlayer::ApplyCommandStrings(IVector<hstring> const& commands)
    {
        if (!m_mpv || !commands)
        {
            return;
        }

        // One ABI call for a batch of commands; mpv executes them in the
        // order they are queued here, and a failed command must not abort
        // the rest of the batch.
        for (auto const& item : commands)
        {
            std::string command = winrt::to_string(item);
            if (command.empty())
            {
                continue;
            }
            if (mpv_command_string(m_mpv, command.c_str()) < 0)
            {
                auto args = winrt::make<implementation::MpvLogEventArgs>(
                    L"warn",
                    L"mpv-winrt",
                    winrt::to_hstring("ApplyCommandStrings failed: " + command));
                m_logMessageEvent(args);
            }
        }
    }

    void MpvPlayer::SetLogLevel(hstring const& level)
    {
        if (!m_mpv || !m_initialized.load())
        {
            return;
        }
        mpv_request_log_messages(m_mpv, winrt::to_string(level).c_str());
    }

    winrt::hstring MpvPlayer::GetWatchHistoryPath()
    {
        if (!m_mpv)
        {
            return L"";
        }

        char* raw = nullptr;
        if (mpv_get_property(m_mpv, "watch-history-path", MPV_FORMAT_STRING, &raw) < 0 || !raw)
        {
            return L"";
        }

        const char* args[] = {"expand-path", raw, nullptr};
        mpv_node result{};
        if (mpv_command_ret(m_mpv, args, &result) < 0 || result.format != MPV_FORMAT_STRING || !result.u.string)
        {
            mpv_free(raw);
            mpv_free_node_contents(&result);
            return L"";
        }

        auto expanded = winrt::to_hstring(result.u.string);
        mpv_free(raw);
        mpv_free_node_contents(&result);
        return expanded;
    }

    winrt::hstring MpvPlayer::GetWatchLaterFolderPath()
    {
        return GetHStringProperty("current-watch-later-dir");
    }

    winrt::hstring MpvPlayer::GetCurrentFilePath()
    {
        return GetHStringProperty("path");
    }

    bool MpvPlayer::SaveWatchHistory()
    {
        return GetFlagProperty("save-watch-history", false);
    }

    winrt::hstring MpvPlayer::GetCurrentPath()
    {
        return GetHStringProperty("path");
    }

    bool MpvPlayer::IsPaused()
    {
        if (!m_mpv)
        {
            return true;
        }

        int idleActiveFlag = 0;
        if (mpv_get_property(m_mpv, "idle-active", MPV_FORMAT_FLAG, &idleActiveFlag) < 0 || idleActiveFlag != 0)
        {
            return true;
        }

        int pauseFlag = 0;
        if (mpv_get_property(m_mpv, "pause", MPV_FORMAT_FLAG, &pauseFlag) < 0)
        {
            return true;
        }
        return pauseFlag != 0;
    }

    float MpvPlayer::ReadAudioOutputPeak() noexcept
    {
        AudioSessionState state{};
        float peak{};
        if (m_outputMeter && SUCCEEDED(m_outputSession->GetState(&state))
            && state == AudioSessionStateActive && SUCCEEDED(m_outputMeter->GetPeakValue(&peak)))
        {
            return peak;
        }

        m_outputMeter = nullptr;
        m_outputSession = nullptr;
        const auto now = GetTickCount64();
        if (now < m_nextMeterLookup)
        {
            return -1.0f;
        }
        m_nextMeterLookup = now + 1200;

        winrt::com_ptr<IMMDeviceEnumerator> enumerator;
        winrt::com_ptr<IMMDeviceCollection> devices;
        UINT deviceCount{};
        if (FAILED(CoCreateInstance(__uuidof(MMDeviceEnumerator), nullptr, CLSCTX_INPROC_SERVER,
            __uuidof(IMMDeviceEnumerator), enumerator.put_void()))
            || FAILED(enumerator->EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, devices.put()))
            || FAILED(devices->GetCount(&deviceCount)))
        {
            return -1.0f;
        }

        for (UINT i = 0; i < deviceCount; ++i)
        {
            winrt::com_ptr<IMMDevice> device;
            winrt::com_ptr<IAudioSessionManager2> manager;
            winrt::com_ptr<IAudioSessionEnumerator> sessions;
            int count{};
            if (FAILED(devices->Item(i, device.put()))
                || FAILED(device->Activate(__uuidof(IAudioSessionManager2), CLSCTX_INPROC_SERVER, nullptr, manager.put_void()))
                || FAILED(manager->GetSessionEnumerator(sessions.put()))
                || FAILED(sessions->GetCount(&count)))
            {
                continue;
            }
            for (int j = 0; j < count; ++j)
            {
                winrt::com_ptr<IAudioSessionControl> session;
                if (FAILED(sessions->GetSession(j, session.put()))
                    || FAILED(session->GetState(&state)) || state != AudioSessionStateActive)
                {
                    continue;
                }
                const auto identified = session.try_as<IAudioSessionControl2>();
                DWORD process{};
                if (!identified || identified->GetProcessId(&process) != S_OK || process != GetCurrentProcessId())
                {
                    continue;
                }
                if (auto meter = session.try_as<IAudioMeterInformation>();
                    meter && SUCCEEDED(meter->GetPeakValue(&peak)))
                {
                    m_outputSession = std::move(session);
                    m_outputMeter = std::move(meter);
                    return peak;
                }
            }
        }
        return -1.0f;
    }

    void MpvPlayer::ResetAudioOutputMeter() noexcept
    {
        m_outputMeter = nullptr;
        m_outputSession = nullptr;
        m_nextMeterLookup = 0;
    }

    // Volume control methods
    double MpvPlayer::Volume()
    {
        if (!m_mpv)
        {
            return 0.0;
        }
        return GetDoubleProperty("volume");
    }

    void MpvPlayer::Volume(double value)
    {
        if (!m_mpv)
        {
            return;
        }

        if (value < 0)
        {
            value = 0;
        }
        if (value > 100)
        {
            value = 100;
        }
        SetDoubleProperty("volume", value);
    }

    bool MpvPlayer::IsMuted()
    {
        if (!m_mpv)
        {
            return false;
        }
        return IsStringPropertyEqual("mute", "yes");
    }

    void MpvPlayer::IsMuted(bool value)
    {
        if (!m_mpv)
        {
            return;
        }
        SetStringProperty("mute", value ? "yes" : "no");
    }

    double MpvPlayer::Position()
    {
        if (!m_mpv)
        {
            return 0.0;
        }
        return GetDoubleProperty("time-pos");
    }

    void MpvPlayer::Position(double value)
    {
        if (!m_mpv)
        {
            return;
        }
        SetDoubleProperty("time-pos", value);
    }

    double MpvPlayer::Duration()
    {
        if (!m_mpv)
        {
            return 0.0;
        }
        return GetDoubleProperty("duration");
    }

    double MpvPlayer::AbLoopA()
    {
        if (!m_mpv)
        {
            return -1.0;
        }
        double value = 0.0;
        if (mpv_get_property(m_mpv, "ab-loop-a", MPV_FORMAT_DOUBLE, &value) < 0)
        {
            return -1.0; // not set
        }
        return value;
    }

    double MpvPlayer::AbLoopB()
    {
        if (!m_mpv)
        {
            return -1.0;
        }
        double value = 0.0;
        if (mpv_get_property(m_mpv, "ab-loop-b", MPV_FORMAT_DOUBLE, &value) < 0)
        {
            return -1.0; // not set
        }
        return value;
    }

    int32_t MpvPlayer::CurrentVideoTrack()
    {
        if (!m_mpv)
        {
            return -1;
        }
        return static_cast<int32_t>(GetInt64Property("vid"));
    }

    void MpvPlayer::CurrentVideoTrack(int32_t value)
    {
        if (!m_mpv)
        {
            return;
        }

        SetInt64Property("vid", value);
    }

    int32_t MpvPlayer::CurrentAudioTrack()
    {
        if (!m_mpv)
        {
            return -1;
        }

        return static_cast<int32_t>(GetInt64Property("aid"));
    }

    void MpvPlayer::CurrentAudioTrack(int32_t value)
    {
        if (!m_mpv)
        {
            return;
        }

        SetInt64Property("aid", value);
    }

    int32_t MpvPlayer::CurrentSubtitleTrack()
    {
        if (!m_mpv)
        {
            return -1;
        }

        return static_cast<int32_t>(GetInt64Property("sid"));
    }

    void MpvPlayer::CurrentSubtitleTrack(int32_t value)
    {
        if (!m_mpv)
        {
            return;
        }
        if (value <= 0)
        {
            SetStringProperty("sid", "no");
        }
        else
        {
            SetInt64Property("sid", value);
        }
    }

    int32_t MpvPlayer::CurrentSecondSubtitleTrack()
    {
        if (!m_mpv)
        {
            return -1;
        }

        return static_cast<int32_t>(GetInt64Property("secondary-sid"));
    }

    void MpvPlayer::CurrentSecondSubtitleTrack(int32_t value)
    {
        if (!m_mpv)
        {
            return;
        }
        if (value <= 0)
        {
            SetStringProperty("secondary-sid", "no");
        }
        else
        {
            SetInt64Property("secondary-sid", value);
        }
    }

    void MpvPlayer::AddSubtitle(hstring const& url, bool const& selected, hstring const& title)
    {
        if (!m_mpv)
        {
            return;
        }

        auto u8Url = winrt::to_string(url);
        auto u8Title = winrt::to_string(title);
        const char* args[] = {"sub-add", u8Url.c_str(), selected ? "select" : "auto", u8Title.c_str(), nullptr};
        mpv_command(m_mpv, args);
    }

    double MpvPlayer::PlaybackSpeed()
    {
        if (!m_mpv)
        {
            return 1.0;
        }
        return GetDoubleProperty("speed");
    }

    void MpvPlayer::PlaybackSpeed(double value)
    {
        if (!m_mpv)
        {
            return;
        }
        SetDoubleProperty("speed", value);
    }

    bool MpvPlayer::LoopFile()
    {
        if (!m_mpv)
        {
            return false;
        }

        return !IsStringPropertyEqual("loop-file", "no");
    }

    void MpvPlayer::LoopFile(bool enabled)
    {
        if (!m_mpv)
        {
            return;
        }

        SetStringProperty("loop-file", enabled ? "inf" : "no");
    }

    void MpvPlayer::SetLoopPlaylist(bool enabled)
    {
        if (!m_mpv)
        {
            return;
        }

        SetStringProperty("loop-playlist", enabled ? "inf" : "no");
    }

    bool MpvPlayer::LoopPlaylist()
    {
        if (!m_mpv)
        {
            return false;
        }

        return !IsStringPropertyEqual("loop-playlist", "no");
    }

    void MpvPlayer::SetShuffle(bool enabled)
    {
        if (!m_mpv)
        {
            return;
        }
        SetStringProperty("shuffle", enabled ? "yes" : "no");
    }

    bool MpvPlayer::Shuffle()
    {
        if (!m_mpv)
        {
            return false;
        }

        return !IsStringPropertyEqual("shuffle", "no");
    }

    void MpvPlayer::PlaylistPlayIndex(int32_t index)
    {
        if (!m_mpv)
        {
            return;
        }

        const auto cmd = std::format("playlist-play-index {}", index);
        mpv_command_string(m_mpv, cmd.c_str());
    }

    void MpvPlayer::PlaylistMove(int32_t from, int32_t to)
    {
        if (!m_mpv || from == to || to < 0)
        {
            return;
        }

        const auto cmd = std::format("playlist-move {} {}", from, from < to ? to + 1 : to);
        mpv_command_string(m_mpv, cmd.c_str());
    }

    void MpvPlayer::PlaylistRemove(int32_t index)
    {
        if (!m_mpv)
        {
            return;
        }

        const auto cmd = std::format("playlist-remove {}", index);
        mpv_command_string(m_mpv, cmd.c_str());
    }

    void MpvPlayer::PlaylistNext()
    {
        if (m_mpv)
        {
            mpv_command_string(m_mpv, "playlist-next");
        }
    }

    void MpvPlayer::PlaylistPrevious()
    {
        if (m_mpv)
        {
            mpv_command_string(m_mpv, "playlist-prev");
        }
    }

    void MpvPlayer::PlaylistShuffle()
    {
        if (m_mpv)
        {
            mpv_command_string(m_mpv, "playlist-shuffle");
        }
    }

    void MpvPlayer::SetAspectRatio(hstring const& ratio)
    {
        if (!m_mpv)
        {
            return;
        }

        std::string aspectRatio = to_string(ratio);
        SetStringProperty("video-aspect-override", aspectRatio);
    }

    namespace
    {
        // Matrix + panel binding shared by the immediate and the deferred
        // attach paths; must run on the panel's UI thread.
        void SetSwapChainOnPanel(winrt::Microsoft::UI::Xaml::Controls::SwapChainPanel const& panel, IDXGISwapChain* swapChain)
        {
            if (swapChain)
            {
                winrt::com_ptr<IDXGISwapChain2> swapChain2{nullptr};
                if (S_OK == swapChain->QueryInterface(swapChain2.put()))
                {
                    DXGI_MATRIX_3X2_F inverseScale{};
                    inverseScale._11 = 1.0f / panel.CompositionScaleX();
                    inverseScale._22 = 1.0f / panel.CompositionScaleY();
                    swapChain2->SetMatrixTransform(&inverseScale);
                };
            }

            winrt::com_ptr<ISwapChainPanelNative> nativePanel{nullptr};
            if (panel.try_as(nativePanel))
            {
#pragma warning(suppress : 6387)
                nativePanel->SetSwapChain(swapChain);
            }
        }

        const char* kHdrPreviewShader = R"(
struct VSOut { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
VSOut VSMain(uint id : SV_VertexID)
{
    float2 uv = float2(id == 1 ? 2.0 : 0.0, id == 2 ? 2.0 : 0.0);
    VSOut o;
    o.pos = float4(uv.x * 2.0 - 1.0, 1.0 - uv.y * 2.0, 0.0, 1.0);
    o.uv = uv;
    return o;
}
Texture2D Source : register(t0);
SamplerState Linear : register(s0);
float4 PSMain(VSOut i) : SV_TARGET { return Source.Sample(Linear, i.uv); }
)";

        struct R10SampleStats
        {
            uint32_t max = 0;
            uint32_t min = 1023;
            uint32_t nonBlack = 0;
            uint32_t samples = 0;
            double mean = 0.0;
        };

        R10SampleStats SampleR10(const BYTE* pixels, int width, int height, int rowPitch)
        {
            R10SampleStats stats;
            if (!pixels || width <= 0 || height <= 0)
            {
                return stats;
            }
            const int stepX = std::max(1, width / 64);
            const int stepY = std::max(1, height / 36);
            uint64_t sum = 0;
            for (int y = 0; y < height; y += stepY)
            {
                const auto* row = reinterpret_cast<const uint32_t*>(
                    pixels + static_cast<size_t>(y) * rowPitch);
                for (int x = 0; x < width; x += stepX)
                {
                    const uint32_t value = row[x];
                    const uint32_t r = value & 0x3FFu;
                    const uint32_t g = (value >> 10) & 0x3FFu;
                    const uint32_t b = (value >> 20) & 0x3FFu;
                    const uint32_t pixelMax = std::max({r, g, b});
                    stats.max = std::max(stats.max, pixelMax);
                    stats.min = std::min(stats.min, pixelMax);
                    if (pixelMax > 4)
                    {
                        ++stats.nonBlack;
                    }
                    sum += r + g + b;
                    ++stats.samples;
                }
            }
            if (stats.samples > 0)
            {
                stats.mean = static_cast<double>(sum) / (static_cast<double>(stats.samples) * 3.0);
            }
            return stats;
        }

        std::wstring DescribeR10Stats(const R10SampleStats& stats)
        {
            wchar_t text[192]{};
            swprintf_s(text, L"min=%u max=%u mean=%.2f nonBlack=%u/%u",
                       stats.min, stats.max, stats.mean, stats.nonBlack, stats.samples);
            return text;
        }

        const wchar_t* SwapEffectName(DXGI_SWAP_EFFECT effect)
        {
            switch (effect)
            {
                case DXGI_SWAP_EFFECT_FLIP_DISCARD: return L"flip-discard";
                case DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL: return L"flip-sequential";
                case DXGI_SWAP_EFFECT_DISCARD: return L"discard";
                case DXGI_SWAP_EFFECT_SEQUENTIAL: return L"sequential";
                default: return L"other";
            }
        }

        std::string HdrGammaOf(const std::string& params)
        {
            const auto key = params.find("\"gamma\"");
            if (key == std::string::npos)
            {
                return {};
            }
            const auto colon = params.find('"', key + 7);
            if (colon == std::string::npos)
            {
                return {};
            }
            const auto end = params.find('"', colon + 1);
            if (end == std::string::npos)
            {
                return {};
            }
            return params.substr(colon + 1, end - colon - 1);
        }

        void DownscaleAreaR10(const BYTE* source, int sourceWidth, int sourceHeight, int sourceStride,
                              BYTE* destination, int destinationWidth, int destinationHeight)
        {
            for (int y = 0; y < destinationHeight; ++y)
            {
                const int y0 = static_cast<int>((static_cast<int64_t>(y) * sourceHeight) / destinationHeight);
                int y1 = static_cast<int>((static_cast<int64_t>(y + 1) * sourceHeight) / destinationHeight);
                if (y1 <= y0)
                {
                    y1 = y0 + 1;
                }

                for (int x = 0; x < destinationWidth; ++x)
                {
                    const int x0 = static_cast<int>((static_cast<int64_t>(x) * sourceWidth) / destinationWidth);
                    int x1 = static_cast<int>((static_cast<int64_t>(x + 1) * sourceWidth) / destinationWidth);
                    if (x1 <= x0)
                    {
                        x1 = x0 + 1;
                    }

                    uint64_t r = 0, g = 0, b = 0, a = 0;
                    uint64_t count = 0;
                    for (int sy = y0; sy < y1; ++sy)
                    {
                        const auto* row = reinterpret_cast<const uint32_t*>(
                            source + static_cast<size_t>(sy) * sourceStride);
                        for (int sx = x0; sx < x1; ++sx)
                        {
                            const uint32_t value = row[sx];
                            r += value & 0x3FFu;
                            g += (value >> 10) & 0x3FFu;
                            b += (value >> 20) & 0x3FFu;
                            a += (value >> 30) & 0x3u;
                            ++count;
                        }
                    }

                    const uint32_t outR = static_cast<uint32_t>((r + count / 2) / count);
                    const uint32_t outG = static_cast<uint32_t>((g + count / 2) / count);
                    const uint32_t outB = static_cast<uint32_t>((b + count / 2) / count);
                    const uint32_t outA = static_cast<uint32_t>((a + count / 2) / count);
                    auto* row = reinterpret_cast<uint32_t*>(
                        destination + static_cast<size_t>(y) * destinationWidth * 4);
                    row[x] = outR | (outG << 10) | (outB << 20) | (outA << 30);
                }
            }
        }

        void ForceOpaqueR10(BYTE* pixels, size_t pixelCount)
        {
            auto* words = reinterpret_cast<uint32_t*>(pixels);
            for (size_t i = 0; i < pixelCount; ++i)
            {
                words[i] |= 0xC0000000u;
            }
        }

        void ScaleR10Bilinear(const BYTE* source, int sourceWidth, int sourceHeight, int sourceStride,
                              BYTE* destination, int destinationWidth, int destinationHeight)
        {
            for (int y = 0; y < destinationHeight; ++y)
            {
                const double fy = ((y + 0.5) * sourceHeight / destinationHeight) - 0.5;
                const int y0 = std::clamp(static_cast<int>(std::floor(fy)), 0, sourceHeight - 1);
                const int y1 = std::clamp(y0 + 1, 0, sourceHeight - 1);
                const double wy = std::clamp(fy - y0, 0.0, 1.0);
                const auto* row0 = reinterpret_cast<const uint32_t*>(
                    source + static_cast<size_t>(y0) * sourceStride);
                const auto* row1 = reinterpret_cast<const uint32_t*>(
                    source + static_cast<size_t>(y1) * sourceStride);
                auto* out = reinterpret_cast<uint32_t*>(
                    destination + static_cast<size_t>(y) * destinationWidth * 4);
                for (int x = 0; x < destinationWidth; ++x)
                {
                    const double fx = ((x + 0.5) * sourceWidth / destinationWidth) - 0.5;
                    const int x0 = std::clamp(static_cast<int>(std::floor(fx)), 0, sourceWidth - 1);
                    const int x1 = std::clamp(x0 + 1, 0, sourceWidth - 1);
                    const double wx = std::clamp(fx - x0, 0.0, 1.0);
                    const uint32_t p00 = row0[x0], p10 = row0[x1], p01 = row1[x0], p11 = row1[x1];
                    uint32_t channels[3]{};
                    for (int c = 0; c < 3; ++c)
                    {
                        const double v00 = (p00 >> (c * 10)) & 0x3FFu;
                        const double v10 = (p10 >> (c * 10)) & 0x3FFu;
                        const double v01 = (p01 >> (c * 10)) & 0x3FFu;
                        const double v11 = (p11 >> (c * 10)) & 0x3FFu;
                        const double top = v00 + (v10 - v00) * wx;
                        const double bottom = v01 + (v11 - v01) * wx;
                        const double value = top + (bottom - top) * wy;
                        channels[c] = static_cast<uint32_t>(std::clamp(std::lround(value), 0L, 1023L));
                    }
                    out[x] = channels[0] | (channels[1] << 10) | (channels[2] << 20) | 0xC0000000u;
                }
            }
        }

        bool PanelPixelSize(winrt::Microsoft::UI::Xaml::Controls::SwapChainPanel const& panel,
                            int& width, int& height)
        {
            if (!panel)
            {
                return false;
            }
            const float dipWidth = static_cast<float>(panel.ActualWidth());
            const float dipHeight = static_cast<float>(panel.ActualHeight());
            const float scaleX = static_cast<float>(panel.CompositionScaleX());
            const float scaleY = static_cast<float>(panel.CompositionScaleY());
            if (!std::isfinite(dipWidth) || !std::isfinite(dipHeight)
                || !std::isfinite(scaleX) || !std::isfinite(scaleY)
                || dipWidth <= 0 || dipHeight <= 0 || scaleX <= 0 || scaleY <= 0)
            {
                return false;
            }
            width = std::max(1, static_cast<int>(std::lround(dipWidth * scaleX)));
            height = std::max(1, static_cast<int>(std::lround(dipHeight * scaleY)));
            return true;
        }

        bool EnsureHdrPreview(MpvPlayer::HdrPreviewState& preview,
                              int sourceWidth, int sourceHeight,
                              int targetWidth, int targetHeight)
        {
            if (preview.device && preview.swapChain
                && preview.sourceWidth == sourceWidth && preview.sourceHeight == sourceHeight
                && preview.targetWidth == targetWidth && preview.targetHeight == targetHeight)
            {
                return true;
            }

            const auto panel = preview.panel;
            preview = {};
            preview.panel = panel;
            D3D_FEATURE_LEVEL levels[] = {D3D_FEATURE_LEVEL_11_1, D3D_FEATURE_LEVEL_11_0};
            D3D_FEATURE_LEVEL got{};
            if (FAILED(D3D11CreateDevice(nullptr, D3D_DRIVER_TYPE_HARDWARE, nullptr,
                                         D3D11_CREATE_DEVICE_BGRA_SUPPORT, levels, 2,
                                         D3D11_SDK_VERSION, preview.device.put(), &got,
                                         preview.context.put())))
            {
                return false;
            }

            winrt::com_ptr<IDXGIDevice> dxgiDevice;
            winrt::com_ptr<IDXGIAdapter> adapter;
            winrt::com_ptr<IDXGIFactory2> factory;
            if (FAILED(preview.device->QueryInterface(IID_PPV_ARGS(dxgiDevice.put())))
                || FAILED(dxgiDevice->GetAdapter(adapter.put()))
                || FAILED(adapter->GetParent(IID_PPV_ARGS(factory.put()))))
            {
                return false;
            }

            DXGI_SWAP_CHAIN_DESC1 desc{};
            desc.Width = static_cast<UINT>(targetWidth);
            desc.Height = static_cast<UINT>(targetHeight);
            desc.Format = DXGI_FORMAT_R10G10B10A2_UNORM;
            desc.Stereo = FALSE;
            desc.SampleDesc.Count = 1;
            desc.BufferUsage = DXGI_USAGE_RENDER_TARGET_OUTPUT;
            desc.BufferCount = 2;
            desc.Scaling = DXGI_SCALING_STRETCH;
            desc.SwapEffect = DXGI_SWAP_EFFECT_FLIP_SEQUENTIAL;
            desc.AlphaMode = DXGI_ALPHA_MODE_IGNORE;
            if (FAILED(factory->CreateSwapChainForComposition(preview.device.get(), &desc, nullptr,
                                                              preview.swapChain.put())))
            {
                return false;
            }

            winrt::com_ptr<IDXGISwapChain3> swapChain3;
            if (SUCCEEDED(preview.swapChain->QueryInterface(IID_PPV_ARGS(swapChain3.put()))))
            {
                preview.colorSpaceResult =
                    swapChain3->SetColorSpace1(DXGI_COLOR_SPACE_RGB_FULL_G2084_NONE_P2020);
            }

            D3D11_TEXTURE2D_DESC td{};
            td.Width = static_cast<UINT>(targetWidth);
            td.Height = static_cast<UINT>(targetHeight);
            td.MipLevels = 1;
            td.ArraySize = 1;
            td.Format = DXGI_FORMAT_R10G10B10A2_UNORM;
            td.SampleDesc.Count = 1;
            td.Usage = D3D11_USAGE_DEFAULT;
            td.BindFlags = 0;
            if (FAILED(preview.device->CreateTexture2D(&td, nullptr, preview.blitTexture.put())))
            {
                return false;
            }

            D3D11_TEXTURE2D_DESC readbackDesc = td;
            readbackDesc.Usage = D3D11_USAGE_STAGING;
            readbackDesc.BindFlags = 0;
            readbackDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
            if (FAILED(preview.device->CreateTexture2D(&readbackDesc, nullptr,
                                                       preview.readbackTexture.put())))
            {
                return false;
            }
            D3D11_TEXTURE2D_DESC probeDesc = readbackDesc;
            probeDesc.Width = 64;
            probeDesc.Height = 64 * 5;
            if (FAILED(preview.device->CreateTexture2D(&probeDesc, nullptr,
                                                       preview.probeTexture.put())))
            {
                return false;
            }

            preview.cpuTarget.resize(static_cast<size_t>(targetWidth) * targetHeight * 4);
            preview.sourceWidth = sourceWidth;
            preview.sourceHeight = sourceHeight;
            preview.targetWidth = targetWidth;
            preview.targetHeight = targetHeight;
            return true;
        }
    }

    bool MpvPlayer::TryGrabHdrPicture(winrt::Windows::Storage::Streams::IBuffer const& destination,
                                      bool includeSubtitles, uint32_t targetWidth, uint32_t targetHeight,
                                      uint32_t& width, uint32_t& height, hstring& error)
    {
        (void)includeSubtitles; // mpv's display chain already contains its subtitle layer.
        width = 0;
        height = 0;
        error = L"";
        if (!m_mpv)
        {
            error = L"mpv is not running";
            return false;
        }
        IDXGISwapChain* chain = m_swapChain.load();
        if (!chain)
        {
            error = L"mpv has no display swap chain yet";
            return false;
        }

        std::string outputState;
        if (char* value = mpv_get_property_string(m_mpv, "video-out-params"))
        {
            outputState = value;
            mpv_free(value);
        }
        const auto gamma = HdrGammaOf(outputState);
        if (gamma == "hlg")
        {
            error = L"HLG output is not supported by the HDR preview; use PQ or SDR";
            return false;
        }
        if (gamma != "pq" && gamma != "st2084")
        {
            error = L"mpv is not outputting PQ HDR";
            return false;
        }

        DXGI_SWAP_CHAIN_DESC1 swapDesc{};
        winrt::com_ptr<IDXGISwapChain1> chain1;
        if (FAILED(chain->QueryInterface(IID_PPV_ARGS(chain1.put())))
            || FAILED(chain1->GetDesc1(&swapDesc)))
        {
            error = L"the display swap chain is unavailable";
            return false;
        }
        if (swapDesc.Format != DXGI_FORMAT_R10G10B10A2_UNORM)
        {
            error = L"the display swap chain is not 10-bit";
            return false;
        }

        UINT index = 0;
        winrt::com_ptr<IDXGISwapChain3> chain3;
        if (SUCCEEDED(chain->QueryInterface(IID_PPV_ARGS(chain3.put()))))
        {
            index = chain3->GetCurrentBackBufferIndex();
        }
        const UINT count = swapDesc.BufferCount > 0 ? swapDesc.BufferCount : 2;
        const UINT presented = (index + count - 1) % count;
        winrt::com_ptr<ID3D11Texture2D> frame;
        if (FAILED(chain->GetBuffer(presented, IID_PPV_ARGS(frame.put()))) || !frame)
        {
            error = L"the presented HDR buffer could not be read";
            return false;
        }

        D3D11_TEXTURE2D_DESC frameDesc{};
        frame->GetDesc(&frameDesc);
        winrt::com_ptr<ID3D11Device> device;
        frame->GetDevice(device.put());
        winrt::com_ptr<ID3D11DeviceContext> context;
        device->GetImmediateContext(context.put());
        if (!device || !context || frameDesc.Width == 0 || frameDesc.Height == 0)
        {
            error = L"the HDR frame has no display device";
            return false;
        }

        D3D11_TEXTURE2D_DESC stagingDesc = frameDesc;
        stagingDesc.BindFlags = 0;
        stagingDesc.Usage = D3D11_USAGE_STAGING;
        stagingDesc.CPUAccessFlags = D3D11_CPU_ACCESS_READ;
        winrt::com_ptr<ID3D11Texture2D> staging;
        if (FAILED(device->CreateTexture2D(&stagingDesc, nullptr, staging.put())))
        {
            error = L"the HDR readback texture could not be created";
            return false;
        }
        context->CopyResource(staging.get(), frame.get());
        D3D11_MAPPED_SUBRESOURCE map{};
        if (FAILED(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &map)))
        {
            error = L"the HDR frame could not be mapped";
            return false;
        }

        auto sourceStats = SampleR10(static_cast<const BYTE*>(map.pData),
                                     static_cast<int>(frameDesc.Width), static_cast<int>(frameDesc.Height),
                                     static_cast<int>(map.RowPitch));
        // FLIP_DISCARD does not define the buffer that was already presented.
        // If that buffer sampled black, try the current back buffer as the
        // second candidate before deciding this is a genuinely dark frame.
        bool usedFallback = false;
        if (sourceStats.max == 0 && index != presented)
        {
            context->Unmap(staging.get(), 0);
            winrt::com_ptr<ID3D11Texture2D> currentFrame;
            if (SUCCEEDED(chain->GetBuffer(index, IID_PPV_ARGS(currentFrame.put()))) && currentFrame)
            {
                usedFallback = true;
                context->CopyResource(staging.get(), currentFrame.get());
                if (SUCCEEDED(context->Map(staging.get(), 0, D3D11_MAP_READ, 0, &map)))
                {
                    sourceStats = SampleR10(static_cast<const BYTE*>(map.pData),
                                            static_cast<int>(frameDesc.Width), static_cast<int>(frameDesc.Height),
                                            static_cast<int>(map.RowPitch));
                }
                else
                {
                    error = L"the HDR fallback frame could not be mapped";
                    return false;
                }
            }
            else
            {
                error = L"the fallback HDR buffer could not be read";
                return false;
            }
        }
        const bool sourceBlack = sourceStats.max == 0;
        if (m_hdrCaptureLogCounter++ % 60 == 0 || sourceBlack != m_hdrLastSourceBlack)
        {
            wchar_t log[320]{};
            swprintf_s(log,
                       L"DLSS 5 HDR capture: effect=%s count=%u index=%u presented=%u fallback=%s size=%ux%u %s",
                       SwapEffectName(swapDesc.SwapEffect), count, index, presented,
                       usedFallback ? L"current" : L"none",
                       frameDesc.Width, frameDesc.Height, DescribeR10Stats(sourceStats).c_str());
            EmitDlss5Log(log);
        }
        m_hdrLastSourceBlack = sourceBlack;

        int dstWidth = static_cast<int>(targetWidth);
        int dstHeight = static_cast<int>(targetHeight);
        if (dstWidth <= 0 || dstHeight <= 0 || dstWidth > static_cast<int>(frameDesc.Width)
            || dstHeight > static_cast<int>(frameDesc.Height))
        {
            dstWidth = static_cast<int>(frameDesc.Width);
            dstHeight = static_cast<int>(frameDesc.Height);
        }
        const uint64_t needed = static_cast<uint64_t>(dstWidth) * dstHeight * 4;
        if (!destination || destination.Capacity() < needed)
        {
            context->Unmap(staging.get(), 0);
            error = L"the destination buffer is too small for the HDR frame";
            return false;
        }

        BYTE* target = nullptr;
        auto access = destination.as<IBufferByteAccess>();
        if (FAILED(access->Buffer(&target)) || !target)
        {
            context->Unmap(staging.get(), 0);
            error = L"the destination buffer has no storage";
            return false;
        }

        if (dstWidth == static_cast<int>(frameDesc.Width) && dstHeight == static_cast<int>(frameDesc.Height))
        {
            for (int y = 0; y < dstHeight; ++y)
            {
                memcpy(target + static_cast<size_t>(y) * dstWidth * 4,
                       static_cast<const BYTE*>(map.pData) + static_cast<size_t>(y) * map.RowPitch,
                       static_cast<size_t>(dstWidth) * 4);
            }
        }
        else
        {
            DownscaleAreaR10(static_cast<const BYTE*>(map.pData), static_cast<int>(frameDesc.Width),
                             static_cast<int>(frameDesc.Height), static_cast<int>(map.RowPitch),
                             target, dstWidth, dstHeight);
        }
        context->Unmap(staging.get(), 0);
        destination.Length(static_cast<uint32_t>(needed));
        width = static_cast<uint32_t>(dstWidth);
        height = static_cast<uint32_t>(dstHeight);
        return true;
    }

    bool MpvPlayer::AttachDlss5HdrPreview(SwapChainPanel const& panel, uint32_t width, uint32_t height)
    {
        std::lock_guard lock(m_hdrPreviewMutex);
        if (!panel || width == 0 || height == 0)
        {
            return false;
        }
        int targetWidth = static_cast<int>(width);
        int targetHeight = static_cast<int>(height);
        if (!PanelPixelSize(panel, targetWidth, targetHeight))
        {
            EmitDlss5Log(L"DLSS 5 HDR panel: size/scale not ready; falling back to frame size");
        }
        m_hdrPreview.panel = panel;
        if (!EnsureHdrPreview(m_hdrPreview, static_cast<int>(width), static_cast<int>(height),
                              targetWidth, targetHeight))
        {
            return false;
        }
        m_hdrPreview.panel = panel;
        SetSwapChainOnPanel(panel, m_hdrPreview.swapChain.get());
        wchar_t log[320]{};
        swprintf_s(log,
                   L"DLSS 5 HDR panel: source=%ux%u target=%dx%d panelDIP=%.1fx%.1f scale=%.3fx%.3f",
                   width, height, targetWidth, targetHeight, panel.ActualWidth(), panel.ActualHeight(),
                   panel.CompositionScaleX(), panel.CompositionScaleY());
        EmitDlss5Log(log);
        if (FAILED(m_hdrPreview.colorSpaceResult))
        {
            wchar_t csLog[128]{};
            swprintf_s(csLog, L"DLSS 5 HDR presenter: SetColorSpace1 failed 0x%08X",
                       static_cast<unsigned>(m_hdrPreview.colorSpaceResult));
            EmitDlss5Log(csLog);
        }
        return true;
    }

    bool MpvPlayer::PresentDlss5HdrFrame(winrt::Windows::Storage::Streams::IBuffer const& frame,
                                         uint32_t width, uint32_t height)
    {
        std::lock_guard lock(m_hdrPreviewMutex);
        if (!frame || width == 0 || height == 0)
        {
            return false;
        }
        int targetWidth = static_cast<int>(width);
        int targetHeight = static_cast<int>(height);
        if (PanelPixelSize(m_hdrPreview.panel, targetWidth, targetHeight))
        {
            // The panel is the authority, not the 1920x804 processing frame.
        }
        else
        {
            if (m_hdrPreview.targetWidth > 0 && m_hdrPreview.targetHeight > 0)
            {
                targetWidth = m_hdrPreview.targetWidth;
                targetHeight = m_hdrPreview.targetHeight;
            }
            else
            {
                EmitDlss5Log(L"DLSS 5 HDR panel: no usable panel size for present");
                return false;
            }
        }
        const bool swapChainChanged =
            !m_hdrPreview.swapChain
            || m_hdrPreview.sourceWidth != static_cast<int>(width)
            || m_hdrPreview.sourceHeight != static_cast<int>(height)
            || m_hdrPreview.targetWidth != targetWidth
            || m_hdrPreview.targetHeight != targetHeight;
        if (!EnsureHdrPreview(m_hdrPreview, static_cast<int>(width), static_cast<int>(height),
                              targetWidth, targetHeight))
        {
            return false;
        }
        if (swapChainChanged)
        {
            SetSwapChainOnPanel(m_hdrPreview.panel, m_hdrPreview.swapChain.get());
            wchar_t log[256]{};
            swprintf_s(log, L"DLSS 5 HDR panel: resized target=%dx%d", targetWidth, targetHeight);
            EmitDlss5Log(log);
            if (FAILED(m_hdrPreview.colorSpaceResult))
            {
                wchar_t csLog[128]{};
                swprintf_s(csLog, L"DLSS 5 HDR presenter: SetColorSpace1 failed 0x%08X",
                           static_cast<unsigned>(m_hdrPreview.colorSpaceResult));
                EmitDlss5Log(csLog);
            }
        }
        auto* preview = &m_hdrPreview;
        BYTE* pixels = nullptr;
        auto access = frame.as<IBufferByteAccess>();
        if (FAILED(access->Buffer(&pixels)) || !pixels)
        {
            EmitDlss5Log(L"DLSS 5 HDR present: frame has no storage");
            return false;
        }
        const auto outputStats = SampleR10(pixels, static_cast<int>(width), static_cast<int>(height),
                                           static_cast<int>(width) * 4);
        const int presentIndex = m_hdrPresentLogCounter++;
        if (presentIndex % 60 == 0)
        {
            EmitDlss5Log(L"DLSS 5 HDR output: " + DescribeR10Stats(outputStats));
        }
        const size_t targetBytes = static_cast<size_t>(targetWidth) * targetHeight * 4;
        if (targetWidth == static_cast<int>(width) && targetHeight == static_cast<int>(height))
        {
            // The app already prepared this exact target size on its frame-loop
            // thread. Keep the UI handoff to a direct upload + GPU copy; only
            // force opaque alpha in place (a small integer pass).
            ForceOpaqueR10(pixels, static_cast<size_t>(width) * height);
            preview->context->UpdateSubresource(preview->blitTexture.get(), 0, nullptr, pixels,
                                                width * 4, 0);
        }
        else
        {
            if (preview->cpuTarget.size() != targetBytes)
            {
                preview->cpuTarget.resize(targetBytes);
            }
            BYTE* target = preview->cpuTarget.data();
            if (targetWidth <= static_cast<int>(width)
                && targetHeight <= static_cast<int>(height))
            {
                DownscaleAreaR10(pixels, static_cast<int>(width), static_cast<int>(height),
                                 static_cast<int>(width) * 4, target, targetWidth, targetHeight);
            }
            else
            {
                ScaleR10Bilinear(pixels, static_cast<int>(width), static_cast<int>(height),
                                 static_cast<int>(width) * 4, target, targetWidth, targetHeight);
            }
            ForceOpaqueR10(target, static_cast<size_t>(targetWidth) * targetHeight);
            preview->context->UpdateSubresource(preview->blitTexture.get(), 0, nullptr, target,
                                                static_cast<UINT>(targetWidth) * 4, 0);
        }

        winrt::com_ptr<ID3D11Texture2D> backBuffer;
        if (FAILED(preview->swapChain->GetBuffer(0, IID_PPV_ARGS(backBuffer.put()))) || !backBuffer)
        {
            EmitDlss5Log(L"DLSS 5 HDR presenter: back buffer unavailable");
            return false;
        }
        preview->context->CopyResource(backBuffer.get(), preview->blitTexture.get());

        // Cheap per-frame probe of the real GPU back buffer before Present.
        // The full-frame staging Map was another UI-thread stall at 3168x1121;
        // keep five small probes every frame and a full readback only on
        // warm-up and low-frequency diagnostics. Sampling five regions avoids
        // mistaking a dark centre of a normal scene for an all-black buffer.
        const int probeWidth = std::min(64, targetWidth);
        const int probeHeight = std::min(64, targetHeight);
        const int probeCentersX[5] = {targetWidth / 2, targetWidth / 4, targetWidth / 4,
                                      targetWidth * 3 / 4, targetWidth * 3 / 4};
        const int probeCentersY[5] = {targetHeight / 2, targetHeight / 4, targetHeight * 3 / 4,
                                      targetHeight / 4, targetHeight * 3 / 4};
        for (int region = 0; region < 5; ++region)
        {
            D3D11_BOX probeBox{};
            probeBox.left = static_cast<UINT>(std::clamp(probeCentersX[region] - probeWidth / 2,
                                                         0, targetWidth - probeWidth));
            probeBox.top = static_cast<UINT>(std::clamp(probeCentersY[region] - probeHeight / 2,
                                                        0, targetHeight - probeHeight));
            probeBox.front = 0;
            probeBox.right = probeBox.left + static_cast<UINT>(probeWidth);
            probeBox.bottom = probeBox.top + static_cast<UINT>(probeHeight);
            probeBox.back = 1;
            preview->context->CopySubresourceRegion(preview->probeTexture.get(), 0, 0, region * 64, 0,
                                                    backBuffer.get(), 0, &probeBox);
        }
        D3D11_MAPPED_SUBRESOURCE probeMapped{};
        if (FAILED(preview->context->Map(preview->probeTexture.get(), 0, D3D11_MAP_READ,
                                         0, &probeMapped)))
        {
            EmitDlss5Log(L"DLSS 5 HDR presenter: final probe could not be mapped");
            return false;
        }
        const auto probeStats = SampleR10(static_cast<const BYTE*>(probeMapped.pData),
                                          probeWidth, 64 * 5, static_cast<int>(probeMapped.RowPitch));
        preview->context->Unmap(preview->probeTexture.get(), 0);
        auto finalBlack = probeStats.max == 0;
        if (finalBlack && outputStats.max > 0)
        {
            wchar_t log[256]{};
            swprintf_s(log, L"DLSS 5 HDR final probe black: target=%dx%d %s",
                       targetWidth, targetHeight, DescribeR10Stats(probeStats).c_str());
            EmitDlss5Log(log);
            EmitDlss5Log(L"DLSS 5 HDR presenter: final back buffer became black; holding original");
            return false;
        }

        const bool fullReadbackDue = preview->readbackCountdown > 0 || presentIndex % 60 == 0;
        if (preview->readbackCountdown > 0)
        {
            preview->readbackCountdown--;
        }
        if (fullReadbackDue)
        {
            // Full-frame diagnostic / long black-scene check, low-frequency
            // after warm-up. The 64x64 GPU probe above already guards each frame.
            preview->context->CopyResource(preview->readbackTexture.get(), backBuffer.get());
            D3D11_MAPPED_SUBRESOURCE mapped{};
            if (FAILED(preview->context->Map(preview->readbackTexture.get(), 0, D3D11_MAP_READ,
                                             0, &mapped)))
            {
                EmitDlss5Log(L"DLSS 5 HDR presenter: final back buffer could not be mapped");
                return false;
            }
            const auto finalStats = SampleR10(static_cast<const BYTE*>(mapped.pData),
                                              targetWidth, targetHeight, static_cast<int>(mapped.RowPitch));
            preview->context->Unmap(preview->readbackTexture.get(), 0);
            finalBlack = finalStats.max == 0;
            if (presentIndex < 2 || presentIndex % 60 == 0 || finalBlack != m_hdrLastFinalBlack)
            {
                wchar_t log[320]{};
                swprintf_s(log, L"DLSS 5 HDR final backbuffer: source=%s target=%dx%d %s",
                           outputStats.max > 0 ? L"nonblack" : L"black", targetWidth, targetHeight,
                           DescribeR10Stats(finalStats).c_str());
                EmitDlss5Log(log);
            }
        }
        m_hdrLastFinalBlack = finalBlack;
        if (outputStats.max > 0 && finalBlack)
        {
            EmitDlss5Log(L"DLSS 5 HDR presenter: final back buffer became black; holding original");
            return false;
        }
        const HRESULT presentResult = preview->swapChain->Present(0, 0);
        if (FAILED(presentResult))
        {
            wchar_t log[128]{};
            swprintf_s(log, L"DLSS 5 HDR present failed: 0x%08X", static_cast<unsigned>(presentResult));
            EmitDlss5Log(log);
            return false;
        }
        return true;
    }

    void MpvPlayer::DetachDlss5HdrPreview()
    {
        std::lock_guard lock(m_hdrPreviewMutex);
        if (m_hdrPreview.panel && m_hdrPreview.swapChain)
        {
            SetSwapChainOnPanel(m_hdrPreview.panel, nullptr);
        }
        m_hdrPreview = MpvPlayer::HdrPreviewState{};
    }

    void MpvPlayer::AttachSwapChain(SwapChainPanel const& panel)
    {
        if (!m_mpv)
        {
            return;
        }

        // Always record the target panel and its dispatcher first: when the
        // vo has not produced a swap chain yet (startup, PiP enter before the
        // first frame) the attach is completed by
        // CompletePendingSwapChainAttach on the next VIDEO_RECONFIG, so
        // callers never have to re-drive AttachSwapChain around vo readiness
        // themselves.
        {
            std::lock_guard lock(m_targetPanelMutex);
            m_targetPanel = panel;
            m_targetPanelDispatcher = panel.DispatcherQueue();
        }

        IDXGISwapChain* swapChain = nullptr;
        mpv_get_property(m_mpv, "display-swapchain", MPV_FORMAT_INT64, &swapChain);

        // Guard against attaching before the vo has produced a swap chain:
        // SetSwapChain(nullptr) would detach a currently attached chain and
        // leave the panel black. The deferred path above completes it.
        if (!swapChain)
        {
            return;
        }

        SetSwapChainOnPanel(panel, swapChain);
    }

    void MpvPlayer::CompletePendingSwapChainAttach()
    {
        if (!m_mpv)
        {
            return;
        }

        winrt::Microsoft::UI::Xaml::Controls::SwapChainPanel panel{nullptr};
        winrt::Microsoft::UI::Dispatching::DispatcherQueue dispatcher{nullptr};
        {
            std::lock_guard lock(m_targetPanelMutex);
            panel = m_targetPanel;
            dispatcher = m_targetPanelDispatcher;
        }
        if (!panel || !dispatcher)
        {
            return;
        }

        IDXGISwapChain* swapChain = nullptr;
        mpv_get_property(m_mpv, "display-swapchain", MPV_FORMAT_INT64, &swapChain);
        if (!swapChain)
        {
            return;
        }

        // The chain pointer lives inside mpv's vo: hold our own reference so
        // it cannot die between this event-thread call and the dispatched
        // lambda. TryEnqueue is safe from any thread; SetSwapChain runs on
        // the panel's UI thread.
        winrt::com_ptr<IDXGISwapChain> chainRef{nullptr};
        chainRef.copy_from(swapChain);
        dispatcher.TryEnqueue([panel, chainRef]()
        {
            SetSwapChainOnPanel(panel, chainRef.get());
        });
    }

    uint64_t MpvPlayer::ObserveProperty(hstring const& name, winrt::mpv_winrt::MpvPropertyChangedEventHandler const& handler)
    {
        uint64_t handle = m_nextObserverHandle.fetch_add(1);
        {
            std::lock_guard lock(m_observersMutex);
            m_propertyObservers.emplace(handle, std::make_pair(name, handler));
        }
        if (m_mpv)
        {
            mpv_observe_property(m_mpv, handle, winrt::to_string(name).c_str(), MPV_FORMAT_NODE);
        }
        return handle;
    }

    void MpvPlayer::UnobserveProperty(uint64_t handle)
    {
        {
            std::lock_guard lock(m_observersMutex);
            m_propertyObservers.erase(handle);
        }
        if (m_mpv)
        {
            mpv_unobserve_property(m_mpv, handle);
        }
    }

    void MpvPlayer::StartPropertyObservers()
    {
        // Registered while mpv was down: attach them now that the core exists.
        std::vector<std::pair<uint64_t, std::string>> pending;
        {
            std::lock_guard lock(m_observersMutex);
            pending.reserve(m_propertyObservers.size());
            for (auto const& [handle, entry] : m_propertyObservers)
            {
                pending.emplace_back(handle, winrt::to_string(entry.first));
            }
        }
        for (auto const& [handle, name] : pending)
        {
            mpv_observe_property(m_mpv, handle, name.c_str(), MPV_FORMAT_NODE);
        }
    }

    void MpvPlayer::UpdateSwapChainScale(float scaleX, float scaleY)
    {
        IDXGISwapChain* swapChain = nullptr;
        mpv_get_property(m_mpv, "display-swapchain", MPV_FORMAT_INT64, &swapChain);

        if (swapChain && scaleX > 0 && scaleY > 0)
        {
            winrt::com_ptr<IDXGISwapChain2> swapChain2{nullptr};
            if (S_OK == swapChain->QueryInterface(swapChain2.put()))
            {
                DXGI_MATRIX_3X2_F inverseScale{};
                inverseScale._11 = 1.0f / scaleX;
                inverseScale._22 = 1.0f / scaleY;
                swapChain2->SetMatrixTransform(&inverseScale);
            }
        }
    }

    double MpvPlayer::GetDoubleProperty(const char* name)
    {
        if (!m_mpv)
        {
            return 0.0;
        }

        double value = 0.0;
        mpv_get_property(m_mpv, name, MPV_FORMAT_DOUBLE, &value);
        return value;
    }

    int64_t MpvPlayer::GetInt64Property(const char* name)
    {
        if (!m_mpv)
        {
            return 0;
        }

        int64_t value = 0;
        mpv_get_property(m_mpv, name, MPV_FORMAT_INT64, &value);
        return value;
    }

    winrt::hstring MpvPlayer::GetHStringProperty(const char* name)
    {
        if (!m_mpv)
        {
            return L"";
        }

        char* value = nullptr;
        if (mpv_get_property(m_mpv, name, MPV_FORMAT_STRING, &value) >= 0 && value)
        {
            auto hstring = winrt::to_hstring(value);
            mpv_free(value);
            return hstring;
        }
        return L"";
    }

    bool MpvPlayer::GetFlagProperty(const char* name, bool defaultValue)
    {
        if (!m_mpv)
        {
            return defaultValue;
        }

        int flag = 0;
        if (mpv_get_property(m_mpv, name, MPV_FORMAT_FLAG, &flag) < 0)
        {
            return defaultValue;
        }
        return flag != 0;
    }

    bool MpvPlayer::IsStringPropertyEqual(const char* name, std::string_view expected)
    {
        if (!m_mpv)
        {
            return false;
        }

        char* value = nullptr;
        if (mpv_get_property(m_mpv, name, MPV_FORMAT_STRING, &value) < 0 || !value)
        {
            return false;
        }

        const bool isEqual = std::string_view(value) == expected;
        mpv_free(value);
        return isEqual;
    }

    void MpvPlayer::SetDoubleProperty(const char* name, double value)
    {
        if (!m_mpv)
        {
            return;
        }

        mpv_set_property(m_mpv, name, MPV_FORMAT_DOUBLE, &value);
    }

    void MpvPlayer::SetInt64Property(const char* name, int64_t value)
    {
        if (!m_mpv)
        {
            return;
        }
        mpv_set_property(m_mpv, name, MPV_FORMAT_INT64, &value);
    }

    void MpvPlayer::SetStringProperty(const char* name, const std::string& value)
    {
        if (!m_mpv)
        {
            return;
        }
        const char* str = value.c_str();
        mpv_set_property(m_mpv, name, MPV_FORMAT_STRING, &str);
    }

    // Publishes a user-data/<key> property.
    //
    // This MUST go through the command parser rather than mpv_set_property():
    // for a user-data key mpv_set_property() (MPV_FORMAT_STRING as well as
    // MPV_FORMAT_INT64) returns 0 but stores nothing. Verified against the
    // shipped mpv-2.dll - after the write the value reads back as garbage and
    // an MPV_FORMAT_NODE read returns MPV_ERROR_PROPERTY_UNAVAILABLE (-9),
    // while the same value written as "no-osd set user-data/..." reads back
    // correctly and immediately activates a profile whose profile-cond reads
    // it. That silent no-op is what left user-data/mpvw/color-kind unset, so
    // no [mpvw-*] output-colorspace profile ever activated and hdr_auto.lua
    // always concluded the display was not HDR - RTX Video HDR never engaged.
    //
    // Unlike a real option, a user-data key does not exist before
    // mpv_initialize(); writes are ignored until the core is up.
    void MpvPlayer::SetUserData(const char* key, const std::string& value)
    {
        if (!m_mpv || !m_initialized.load())
        {
            return;
        }

        // mpv_command_string() parses C-style escapes inside quotes, so a value
        // containing spaces or backslashes has to be escaped.
        std::string quoted;
        quoted.reserve(value.size() + 2);
        quoted += '"';
        for (const char ch : value)
        {
            if (ch == '\\' || ch == '"')
            {
                quoted += '\\';
            }
            quoted += ch;
        }
        quoted += '"';

        std::string command = "no-osd set user-data/";
        command += key;
        command += " ";
        command += quoted;
        mpv_command_string(m_mpv, command.c_str());
    }

    void MpvPlayer::SetPropertyString(std::string const& name, std::string const& value)
    {
        // The post-initialize counterpart of SetOption. Same contract: the
        // return value is reported rather than discarded, because an option
        // that silently did not apply is what hid the embedding defect.
        const int result = mpv_set_property_string(m_mpv, name.c_str(), value.c_str());
        if (result < 0 && m_logMessageEvent)
        {
            auto message = winrt::make<implementation::MpvLogEventArgs>(
                L"warn",
                L"mpv-winrt",
                winrt::to_hstring("property rejected (" + std::to_string(result) + ", "
                    + mpv_error_string(result) + "): " + name + "=" + value));
            m_logMessageEvent(message);
        }
    }

    void MpvPlayer::SetOption(std::string const& name, std::string const& value)
    {
        // The return value is the only evidence that an option applied, and it
        // used to be discarded. That made a rejected option indistinguishable
        // from an accepted one: the player came up with mpv's own default, the
        // app kept believing it had asked for something else, and nothing
        // anywhere said so. Measured on this build -- force-window,
        // gpu-api and d3d11-output-mode were each set here and each read back
        // as their default over IPC while a top-level mpv window rendered the
        // video outside the app.
        //
        // Warn rather than throw: mpv accepts a number of options only before or
        // only after mpv_initialize, and a hard failure here would turn one
        // wrong option into a dead player. The point is that the failure is
        // loud, not that it is fatal.
        const int result = mpv_set_option_string(m_mpv, name.c_str(), value.c_str());
        if (result < 0 && m_logMessageEvent)
        {
            auto message = winrt::make<implementation::MpvLogEventArgs>(
                L"warn",
                L"mpv-winrt",
                winrt::to_hstring("option rejected (" + std::to_string(result) + ", "
                    + mpv_error_string(result) + "): " + name + "=" + value));
            m_logMessageEvent(message);
        }
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvPlaylistItem> MpvPlayer::GetPlaylist()
    {
        auto items = winrt::single_threaded_vector<winrt::mpv_winrt::MpvPlaylistItem>();
        if (!m_mpv)
        {
            return items.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "playlist", MPV_FORMAT_NODE, &node) < 0)
        {
            return items.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                int32_t id = -1;
                std::string filename, title;
                bool isCurrent = false, isPlaying = false;
                double duration = -1.0;

                for (int j = 0; j < entry->u.list->num; j++)
                {
                    auto& key = entry->u.list->keys[j];
                    auto& value = entry->u.list->values[j];

                    if (strcmp(key, "id") == 0 && value.format == MPV_FORMAT_INT64)
                    {
                        id = static_cast<int32_t>(value.u.int64);
                    }
                    else if (strcmp(key, "filename") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        filename = value.u.string ? value.u.string : "";
                    }
                    else if (strcmp(key, "title") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        title = value.u.string ? value.u.string : "";
                    }
                    else if (strcmp(key, "current") == 0 && value.format == MPV_FORMAT_FLAG)
                    {
                        isCurrent = value.u.flag != 0;
                    }
                    else if (strcmp(key, "playing") == 0 && value.format == MPV_FORMAT_FLAG)
                    {
                        isPlaying = value.u.flag != 0;
                    }
                    else if (strcmp(key, "duration") == 0 && value.format == MPV_FORMAT_DOUBLE)
                    {
                        duration = value.u.double_;
                    }
                }

                // mpv's playlist node carries no per-entry duration and
                // playlist/N/duration is not a property; only the playing entry
                // can be filled from the global duration property.
                if (isCurrent && duration < 0)
                {
                    mpv_get_property(m_mpv, "duration", MPV_FORMAT_DOUBLE, &duration);
                }

                auto item = winrt::make<implementation::MpvPlaylistItem>(id, i, winrt::to_hstring(filename), winrt::to_hstring(title), isCurrent, isPlaying, duration);
                items.Append(item);
            }
        }

        mpv_free_node_contents(&node);
        return items.GetView();
    }

    mpv_node* MpvPlayer::FindMapField(mpv_node* map, const char* key)
    {
        if (!map || map->format != MPV_FORMAT_NODE_MAP)
        {
            return nullptr;
        }
        for (int i = 0; i < map->u.list->num; i++)
        {
            if (strcmp(map->u.list->keys[i], key) == 0)
            {
                return &map->u.list->values[i];
            }
        }
        return nullptr;
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvTrack> MpvPlayer::GetTracks(const char* type)
    {
        auto tracks = winrt::single_threaded_vector<winrt::mpv_winrt::MpvTrack>();
        if (!m_mpv)
        {
            return tracks.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "track-list", MPV_FORMAT_NODE, &node) < 0)
        {
            return tracks.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            int32_t index = 0;
            for (int i = 0; i < node.u.list->num; i++)
            {
                auto* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                auto* typeField = FindMapField(entry, "type");
                if (!typeField || typeField->format != MPV_FORMAT_STRING || !typeField->u.string)
                {
                    continue;
                }
                if (strcmp(typeField->u.string, type) != 0)
                {
                    continue;
                }

                index++;
                int32_t id = -1;
                std::string title, lang, codec;
                bool selected = false, isDefault = false;

                auto* idField = FindMapField(entry, "id");
                if (idField && idField->format == MPV_FORMAT_INT64)
                {
                    id = static_cast<int32_t>(idField->u.int64);
                }

                auto* titleField = FindMapField(entry, "title");
                if (titleField && titleField->format == MPV_FORMAT_STRING && titleField->u.string)
                {
                    title = titleField->u.string;
                }

                auto* langField = FindMapField(entry, "lang");
                if (langField && langField->format == MPV_FORMAT_STRING && langField->u.string)
                {
                    lang = langField->u.string;
                }

                auto* codecField = FindMapField(entry, "codec");
                if (codecField && codecField->format == MPV_FORMAT_STRING && codecField->u.string)
                {
                    codec = codecField->u.string;
                }

                auto* selectedField = FindMapField(entry, "selected");
                if (selectedField && selectedField->format == MPV_FORMAT_FLAG)
                {
                    selected = selectedField->u.flag != 0;
                }

                auto* defaultField = FindMapField(entry, "default");
                if (defaultField && defaultField->format == MPV_FORMAT_FLAG)
                {
                    isDefault = defaultField->u.flag != 0;
                }

                auto hTitle = winrt::to_hstring(title);
                auto hLang = winrt::to_hstring(lang);
                auto hCodec = winrt::to_hstring(codec);

                if (strcmp(type, "audio") == 0)
                {
                    int32_t demuxChannelCount = 0, demuxSamplerate = 0;
                    auto* ccField = FindMapField(entry, "demux-channel-count");
                    if (ccField && ccField->format == MPV_FORMAT_INT64)
                    {
                        demuxChannelCount = static_cast<int32_t>(ccField->u.int64);
                    }
                    auto* srField = FindMapField(entry, "demux-samplerate");
                    if (srField && srField->format == MPV_FORMAT_INT64)
                    {
                        demuxSamplerate = static_cast<int32_t>(srField->u.int64);
                    }

                    tracks.Append(winrt::make<implementation::MpvTrack>(
                        index, id, winrt::mpv_winrt::TrackType::Audio,
                        hTitle, hLang, selected, hCodec, isDefault,
                        demuxChannelCount, demuxSamplerate));
                }
                else if (strcmp(type, "video") == 0)
                {
                    int32_t demuxW = 0, demuxH = 0;
                    double demuxFps = 0;
                    auto* wField = FindMapField(entry, "demux-w");
                    if (wField && wField->format == MPV_FORMAT_INT64)
                    {
                        demuxW = static_cast<int32_t>(wField->u.int64);
                    }
                    auto* hField = FindMapField(entry, "demux-h");
                    if (hField && hField->format == MPV_FORMAT_INT64)
                    {
                        demuxH = static_cast<int32_t>(hField->u.int64);
                    }
                    auto* fpsField = FindMapField(entry, "demux-fps");
                    if (fpsField && fpsField->format == MPV_FORMAT_DOUBLE)
                    {
                        demuxFps = fpsField->u.double_;
                    }

                    tracks.Append(winrt::make<implementation::MpvTrack>(
                        index, id, winrt::mpv_winrt::TrackType::Video,
                        hTitle, hLang, selected, hCodec, isDefault,
                        demuxW, demuxH, demuxFps));
                }
                else if (strcmp(type, "sub") == 0)
                {
                    bool isForced = false, isExternal = false;
                    auto* forcedField = FindMapField(entry, "forced");
                    if (forcedField && forcedField->format == MPV_FORMAT_FLAG)
                    {
                        isForced = forcedField->u.flag != 0;
                    }
                    auto* extField = FindMapField(entry, "external");
                    if (extField && extField->format == MPV_FORMAT_FLAG)
                    {
                        isExternal = extField->u.flag != 0;
                    }

                    tracks.Append(winrt::make<implementation::MpvTrack>(
                        index, id, winrt::mpv_winrt::TrackType::Subtitle,
                        hTitle, hLang, selected, hCodec, isDefault,
                        isForced, isExternal));
                }
            }
        }

        mpv_free_node_contents(&node);
        return tracks.GetView();
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvTrack> MpvPlayer::GetAudioTracks()
    {
        return GetTracks("audio");
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvTrack> MpvPlayer::GetVideoTracks()
    {
        return GetTracks("video");
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvTrack> MpvPlayer::GetSubtitleTracks()
    {
        return GetTracks("sub");
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvChapter> MpvPlayer::GetChapters()
    {
        auto chapters = winrt::single_threaded_vector<winrt::mpv_winrt::MpvChapter>();
        if (!m_mpv)
        {
            return chapters.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "chapter-list", MPV_FORMAT_NODE, &node) < 0)
        {
            return chapters.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                int32_t id = i;
                std::string title;
                double time = 0;

                for (int j = 0; j < entry->u.list->num; j++)
                {
                    auto& key = entry->u.list->keys[j];
                    auto& value = entry->u.list->values[j];

                    if (strcmp(key, "title") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        title = value.u.string ? value.u.string : "";
                    }
                    else if (strcmp(key, "time") == 0 && value.format == MPV_FORMAT_DOUBLE)
                    {
                        time = value.u.double_;
                    }
                }

                auto chapter = winrt::make<implementation::MpvChapter>(id, winrt::to_hstring(title), time);
                chapters.Append(chapter);
            }
        }

        mpv_free_node_contents(&node);
        return chapters.GetView();
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvAudioDevice> MpvPlayer::GetAudioDevices()
    {
        auto devices = winrt::single_threaded_vector<winrt::mpv_winrt::MpvAudioDevice>();
        if (!m_mpv)
        {
            return devices.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "audio-device-list", MPV_FORMAT_NODE, &node) < 0)
        {
            return devices.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                std::string name, description;

                for (int j = 0; j < entry->u.list->num; j++)
                {
                    auto& key = entry->u.list->keys[j];
                    auto& value = entry->u.list->values[j];

                    if (strcmp(key, "name") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        name = value.u.string ? value.u.string : "";
                    }
                    else if (strcmp(key, "description") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        description = value.u.string ? value.u.string : "";
                    }
                }

                auto device = winrt::make<implementation::MpvAudioDevice>(
                    winrt::to_hstring(name), winrt::to_hstring(description));
                devices.Append(device);
            }
        }

        mpv_free_node_contents(&node);
        return devices.GetView();
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvGpuAdapter> MpvPlayer::GetGpuAdapters()
    {
        auto adapters = winrt::single_threaded_vector<winrt::mpv_winrt::MpvGpuAdapter>();

        winrt::com_ptr<IDXGIFactory1> factory;
        HRESULT hr = CreateDXGIFactory1(__uuidof(IDXGIFactory1), factory.put_void());
        if (FAILED(hr))
        {
            return adapters.GetView();
        }

        for (UINT index = 0; ; index++)
        {
            winrt::com_ptr<IDXGIAdapter1> adapter;
            hr = factory->EnumAdapters1(index, adapter.put());
            if (hr == DXGI_ERROR_NOT_FOUND)
            {
                break;
            }
            if (FAILED(hr))
            {
                continue;
            }

            DXGI_ADAPTER_DESC1 desc{};
            if (FAILED(adapter->GetDesc1(&desc)))
            {
                continue;
            }

            // Only adapters with at least one connected output can drive
            // d3d11 presentation; headless/disabled cards are skipped here.
            winrt::com_ptr<IDXGIOutput> output;
            if (adapter->EnumOutputs(0, output.put()) == DXGI_ERROR_NOT_FOUND)
            {
                continue;
            }

            auto name = winrt::hstring{ desc.Description };
            adapters.Append(winrt::make<implementation::MpvGpuAdapter>(name, name));
        }

        return adapters.GetView();
    }

    int32_t MpvPlayer::CurrentChapter()
    {
        return static_cast<int32_t>(GetInt64Property("chapter"));
    }

    int32_t MpvPlayer::CurrentEdition()
    {
        if (!m_mpv)
        {
            return -1;
        }

        int64_t value = -1;
        if (mpv_get_property(m_mpv, "current-edition", MPV_FORMAT_INT64, &value) < 0)
        {
            return -1;
        }
        return static_cast<int32_t>(value);
    }

    int32_t MpvPlayer::Edition()
    {
        return static_cast<int32_t>(GetInt64Property("edition"));
    }

    void MpvPlayer::Edition(int32_t value)
    {
        SetInt64Property("edition", value);
    }

    winrt::hstring MpvPlayer::GetDiscPath(winrt::mpv_winrt::DiscType type)
    {
        switch (type)
        {
            case winrt::mpv_winrt::DiscType::Dvd:
                return GetHStringProperty("dvd-device");
            case winrt::mpv_winrt::DiscType::Bd:
                return GetHStringProperty("bluray-device");
            case winrt::mpv_winrt::DiscType::Dvda:
                return GetHStringProperty("dvda-device");
            case winrt::mpv_winrt::DiscType::Cdda:
                return GetHStringProperty("cdda-device");
            default:
                return L"";
        }
    }

    void MpvPlayer::SetDiscPath(winrt::mpv_winrt::DiscType type, winrt::hstring const& path)
    {
        std::string pathStr = winrt::to_string(path);
        switch (type)
        {
            case winrt::mpv_winrt::DiscType::Dvd:
                SetStringProperty("dvd-device", pathStr);
                break;
            case winrt::mpv_winrt::DiscType::Bd:
                SetStringProperty("bluray-device", pathStr);
                break;
            case winrt::mpv_winrt::DiscType::Dvda:
                SetStringProperty("dvda-device", pathStr);
                break;
            case winrt::mpv_winrt::DiscType::Cdda:
                SetStringProperty("cdda-device", pathStr);
                break;
            default:
                break;
        }
    }

    static winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvMenuItem> ParseMenuNode(mpv_node* node)
    {
        auto items = winrt::single_threaded_vector<winrt::mpv_winrt::MpvMenuItem>();
        if (!node || node->format != MPV_FORMAT_NODE_ARRAY)
        {
            return items.GetView();
        }

        auto* list = node->u.list;
        for (int i = 0; i < list->num; i++)
        {
            auto* itemNode = &list->values[i];
            if (itemNode->format != MPV_FORMAT_NODE_MAP)
            {
                continue;
            }

            winrt::hstring title{L""};
            winrt::hstring command{L""};
            winrt::hstring type{L"command"};
            bool isChecked = false;
            bool isDisabled = false;
            bool isHidden = false;
            mpv_node* subItemsNode = nullptr;

            auto* itemList = itemNode->u.list;
            for (int j = 0; j < itemList->num; j++)
            {
                std::string key = itemList->keys[j];
                mpv_node* val = &itemList->values[j];

                if (key == "title" && val->format == MPV_FORMAT_STRING)
                {
                    title = winrt::to_hstring(val->u.string);
                }
                else if (key == "cmd" && val->format == MPV_FORMAT_STRING)
                {
                    command = winrt::to_hstring(val->u.string);
                }
                else if (key == "type" && val->format == MPV_FORMAT_STRING)
                {
                    type = winrt::to_hstring(val->u.string);
                }
                else if (key == "state" && val->format == MPV_FORMAT_NODE_ARRAY)
                {
                    auto* stateList = val->u.list;
                    for (int k = 0; k < stateList->num; k++)
                    {
                        if (stateList->values[k].format == MPV_FORMAT_STRING)
                        {
                            std::string s = stateList->values[k].u.string;
                            if (s == "checked")
                            {
                                isChecked = true;
                            }
                            if (s == "disabled")
                            {
                                isDisabled = true;
                            }
                            if (s == "hidden")
                            {
                                isHidden = true;
                            }
                        }
                    }
                }
                else if (key == "submenu")
                {
                    subItemsNode = val;
                }
            }

            auto subItems = subItemsNode
                ? ParseMenuNode(subItemsNode)
                : winrt::single_threaded_vector<winrt::mpv_winrt::MpvMenuItem>().GetView();

            items.Append(winrt::make<implementation::MpvMenuItem>(
                title, command, type, isChecked, isDisabled, isHidden, subItems));
        }

        return items.GetView();
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::hstring> MpvPlayer::GetSubtitleExtensions()
    {
        auto extensions = winrt::single_threaded_vector<winrt::hstring>();
        if (!m_mpv)
        {
            return extensions.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "sub-auto-exts", MPV_FORMAT_NODE, &node) < 0)
        {
            return extensions.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node& value = node.u.list->values[i];
                if (value.format != MPV_FORMAT_STRING || !value.u.string)
                {
                    continue;
                }

                const char* ext = value.u.string;
                if (ext[0] == '.')
                {
                    ext++;
                }
                extensions.Append(winrt::to_hstring(ext));
            }
        }

        mpv_free_node_contents(&node);
        return extensions.GetView();
    }

    winrt::hstring MpvPlayer::GetVersion()
    {
        return GetHStringProperty("mpv-version");
    }

    winrt::Windows::Foundation::Collections::IVector<winrt::hstring> MpvPlayer::GetShaderPaths()
    {
        std::lock_guard shaderLock(m_shaderMutex);
        auto result = winrt::single_threaded_vector<winrt::hstring>();
        mpv_node node{};
        if (!m_mpv || mpv_get_property(m_mpv, "glsl-shaders", MPV_FORMAT_NODE, &node) < 0)
            throw hresult_error(E_FAIL, L"Could not read the current shader list");
        if (node.format != MPV_FORMAT_NODE_ARRAY || !node.u.list)
        {
            mpv_free_node_contents(&node);
            throw hresult_error(E_FAIL, L"Invalid shader list returned by mpv");
        }
        if (node.format == MPV_FORMAT_NODE_ARRAY && node.u.list)
            for (int i = 0; i < node.u.list->num; ++i)
            {
                const auto& entry = node.u.list->values[i];
                if (entry.format == MPV_FORMAT_STRING && entry.u.string)
                    result.Append(winrt::to_hstring(entry.u.string));
            }
        mpv_free_node_contents(&node);
        return result;
    }

    bool MpvPlayer::SetShaderPaths(winrt::Windows::Foundation::Collections::IVector<winrt::hstring> const& paths)
    {
        std::lock_guard shaderLock(m_shaderMutex);
        if (!m_mpv || !paths) return false;
        std::vector<std::string> strings;
        strings.reserve(paths.Size());
        for (const auto& path : paths)
        {
            auto text = winrt::to_string(path);
            if (text.empty() || text.find_first_of("\r\n") != std::string::npos
                || text.find('\0') != std::string::npos) return false;
            strings.push_back(std::move(text));
        }
        std::vector<mpv_node> values(strings.size());
        for (size_t i = 0; i < strings.size(); ++i)
        {
            values[i].format = MPV_FORMAT_STRING;
            values[i].u.string = strings[i].data();
        }
        mpv_node_list list{};
        list.num = static_cast<int>(values.size());
        list.values = values.data();
        mpv_node node{};
        node.format = MPV_FORMAT_NODE_ARRAY;
        node.u.list = &list;
        return mpv_set_property(m_mpv, "glsl-shaders", MPV_FORMAT_NODE, &node) >= 0;
    }

    winrt::hstring MpvPlayer::GetPropertyString(winrt::hstring const& name)
    {
        winrt::hstring value;
        TryGetPropertyString(name, value);
        return value;
    }

    bool MpvPlayer::TryGetPropertyString(winrt::hstring const& name, winrt::hstring& value)
    {
        value = {};
        if (!m_mpv || name.empty())
        {
            return false;
        }

        char* raw = nullptr;
        if (mpv_get_property(m_mpv, winrt::to_string(name).c_str(), MPV_FORMAT_STRING, &raw) < 0)
        {
            return false;
        }

        if (raw)
        {
            value = winrt::to_hstring(raw);
            mpv_free(raw);
        }
        return true;
    }

    bool MpvPlayer::TrySetFileOption(winrt::hstring const& name, winrt::hstring const& value)
    {
        if (!m_mpv || name.empty())
        {
            return false;
        }

        auto property = "file-local-options/" + winrt::to_string(name);
        return mpv_set_property_string(m_mpv, property.c_str(), winrt::to_string(value).c_str()) >= 0;
    }

    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvMenuItem> MpvPlayer::GetMenu()
    {
        if (!m_mpv)
        {
            return winrt::single_threaded_vector<winrt::mpv_winrt::MpvMenuItem>().GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "menu-data", MPV_FORMAT_NODE, &node) < 0)
        {
            return winrt::single_threaded_vector<winrt::mpv_winrt::MpvMenuItem>().GetView();
        }

        auto result = ParseMenuNode(&node);
        mpv_free_node_contents(&node);
        return result;
    }

    void MpvPlayer::UpdateDisplayColorInfo(winrt::mpv_winrt::DisplayColorKind colorKind)
    {
        if (!m_mpv)
        {
            return;
        }

        const char* cs;
        switch (colorKind)
        {
            case winrt::mpv_winrt::DisplayColorKind::HDR:
                cs = "HDR";
                break;
            case winrt::mpv_winrt::DisplayColorKind::WCG:
                cs = "WCG";
                break;
            default:
                cs = "SDR";
                break;
        }
        // user-data, not a real option: SetStringProperty() would silently fail
        // here (see SetUserData).
        SetUserData("mpvw/color-kind", cs);
    }

    void MpvPlayer::UpdateDisplayRefreshRate(int32_t refreshRate)
    {
        if (!m_mpv)
        {
            return;
        }

        std::string rate = std::to_string(refreshRate);
        if (!m_initialized.load())
        {
            // Before init this is a real option; after init the option cannot
            // be changed at runtime, so only the user-data property is kept
            // up to date for profiles/scripts.
            SetOption("override-display-fps", rate);
        }
        SetUserData("mpvw/refresh-rate", rate);
    }
/* --- restored from upstream during the merge: the projection generated
   from the merged idl declares these members, our conflict resolution
   dropped their implementations --- */
    void MpvPlayer::LoadList(hstring const& url)
    {
        if (!m_mpv)
        {
            return;
        }

        std::string path = winrt::to_string(url);
        const char* args[] = {"loadlist", path.c_str(), nullptr};
        mpv_command(m_mpv, args);
    }
    void MpvPlayer::TogglePlayPause()
    {
        if (!m_mpv)
        {
            return;
        }
        const char* args[] = {"cycle", "pause", nullptr};
        mpv_command(m_mpv, args);
    }
    void MpvPlayer::SetHoverSec(double sec)
    {
        m_lastHoverSec = sec;
        SetDoubleProperty("user-data/osc/hover-sec", sec);
    }
    void MpvPlayer::SetDrawPreview(int32_t x, int32_t y, int32_t w, int32_t h)
    {
        if (!m_mpv)
        {
            return;
        }

        // The map is the request, in full. mpv moved hover-sec inside it
        // (59c91de, "osc: add back hover-sec in draw-preview") precisely so a
        // thumbnailer does not have to correlate two properties: if the
        // rectangle does not change, a separate hover-sec never fires the
        // observer that draws. SetHoverSec still writes the standalone
        // property, for mpv builds that predate the move.
        mpv_node node{};
        mpv_node_list list{};
        mpv_node values[5]{};
        const char* keyPtrs[5] = {"x", "y", "w", "h", "hover-sec"};

        values[0].format = MPV_FORMAT_INT64;
        values[0].u.int64 = static_cast<int64_t>(x);

        values[1].format = MPV_FORMAT_INT64;
        values[1].u.int64 = static_cast<int64_t>(y);

        values[2].format = MPV_FORMAT_INT64;
        values[2].u.int64 = static_cast<int64_t>(w);

        values[3].format = MPV_FORMAT_INT64;
        values[3].u.int64 = static_cast<int64_t>(h);

        values[4].format = MPV_FORMAT_DOUBLE;
        values[4].u.double_ = m_lastHoverSec;

        list.num = 5;
        list.keys = (char**)keyPtrs;
        list.values = values;

        node.format = MPV_FORMAT_NODE_MAP;
        node.u.list = &list;

        mpv_set_property(m_mpv, "user-data/osc/draw-preview", MPV_FORMAT_NODE, &node);
    }
    void MpvPlayer::ClearPreview()
    {
        if (!m_mpv)
        {
            return;
        }

        mpv_node null_node{};
        null_node.format = MPV_FORMAT_NONE;
        mpv_set_property(m_mpv, "user-data/osc/draw-preview", MPV_FORMAT_NODE, &null_node);
        mpv_del_property(m_mpv, "user-data/osc/hover-sec");
    }
    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvEdition> MpvPlayer::GetEditions()
    {
        auto editions = winrt::single_threaded_vector<winrt::mpv_winrt::MpvEdition>();
        if (!m_mpv)
        {
            return editions.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "edition-list", MPV_FORMAT_NODE, &node) < 0)
        {
            return editions.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                int32_t id = i;
                std::string title;

                for (int j = 0; j < entry->u.list->num; j++)
                {
                    auto& key = entry->u.list->keys[j];
                    auto& value = entry->u.list->values[j];

                    if (strcmp(key, "title") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        title = value.u.string ? value.u.string : "";
                    }
                }

                auto edition = winrt::make<implementation::MpvEdition>(id, winrt::to_hstring(title));
                editions.Append(edition);
            }
        }

        mpv_free_node_contents(&node);
        return editions.GetView();
    }
    winrt::Windows::Foundation::Collections::IVectorView<winrt::mpv_winrt::MpvProfile> MpvPlayer::GetProfiles()
    {
        auto profiles = winrt::single_threaded_vector<winrt::mpv_winrt::MpvProfile>();
        if (!m_mpv)
        {
            return profiles.GetView();
        }

        mpv_node node;
        if (mpv_get_property(m_mpv, "profile-list", MPV_FORMAT_NODE, &node) < 0)
        {
            return profiles.GetView();
        }

        if (node.format == MPV_FORMAT_NODE_ARRAY)
        {
            for (int i = 0; i < node.u.list->num; i++)
            {
                mpv_node* entry = &node.u.list->values[i];
                if (entry->format != MPV_FORMAT_NODE_MAP)
                {
                    continue;
                }

                std::string name;

                for (int j = 0; j < entry->u.list->num; j++)
                {
                    auto& key = entry->u.list->keys[j];
                    auto& value = entry->u.list->values[j];

                    if (strcmp(key, "name") == 0 && value.format == MPV_FORMAT_STRING)
                    {
                        name = value.u.string ? value.u.string : "";
                    }
                }

                auto profile = winrt::make<implementation::MpvProfile>(winrt::to_hstring(name));
                profiles.Append(profile);
            }
        }

        mpv_free_node_contents(&node);
        return profiles.GetView();
    }

    // Reads one file's tags and cover through MediaInfo and caches them.
    //
    // The cache key is the path, so a music-page switch costs one MediaInfo
    // open rather than one per getter. Returns false only when MediaInfo itself
    // is unusable; a file with no cover art caches an empty cover and reads back
    // as "no art", which is a designed outcome.
    bool MpvPlayer::ReadMediaInfoTags(const std::wstring& path)
    {
        auto& api = MediaInfoInstance();
        if (!api.Ready() || path.empty())
        {
            return false;
        }

        m_coverArtBase64 = winrt::hstring();
        m_coverArtMime = winrt::hstring();

        // The cache key is set on SUCCESS, never before the open.
        //
        // It used to be assigned here, above the options, and that is one of the
        // two reasons the first track of a session always showed the placeholder:
        // the path was recorded as cached while the read that was about to happen
        // could not possibly produce a picture, so TryGetCoverArt's string compare
        // said "already read this one" from then on and never retried.
        m_coverArtForPath = winrt::hstring();

        // Both options go on each handle BEFORE it is opened, and that order is
        // load-bearing rather than stylistic.
        //
        // MediaInfo parses the container when Open is called. Cover_Data is what
        // asks it to keep the embedded picture, and the request has no effect on
        // a file that has already been parsed: setting it afterwards leaves the
        // field present but empty for that open.
        //
        // Complete=1 is the neighbour with the same requirement: without it the
        // complete-info fields (and the cover among them) are not gathered.

        // Two attempts, each on its OWN handle, because one is not enough for the
        // first file of a session.
        //
        // The options below are process-wide and only bind to an Open that comes
        // after them. The very first Open in a process therefore parses the
        // container without them and reports no picture at all; the same file
        // opened again returns it in full. Measured: 0 base64 characters on the
        // first Open, 46888 on every later one.
        //
        // A fresh handle per attempt is not tidiness: a MediaInfo handle that has
        // been Closed does not Open again, so retrying on the same one fails
        // silently and looks exactly like a file with no picture. That is how the
        // first version of this retry managed to change nothing.
        bool parsed = false;

        for (int attempt = 0; attempt < 2; ++attempt)
        {
            void* handle = api.New();

            if (!handle)
            {
                break;
            }

            api.Option(handle, L"Complete", L"1");
            api.Option(handle, L"Cover_Data", L"base64");

            if (api.Open(handle, path.c_str()))
            {
                parsed = true;

                const auto coverField = ReadMediaInfoField(handle, L"Cover_Data");

                if (!coverField.empty() && coverField.size() <= kMaxCoverArtBytes * 4 / 3 + 4)
                {
                    m_coverArtBase64 = winrt::hstring(coverField);
                    m_coverArtMime = winrt::hstring(ReadMediaInfoField(handle, L"Cover_Mime"));

                    api.Close(handle);
                    api.Delete(handle);

                    break;
                }

                api.Close(handle);
            }

            api.Delete(handle);
        }

        // Only a successful parse earns the cache key. An unreadable file must
        // not be remembered as "read, no cover", or the next selection would skip
        // the retry that a transient failure needs.
        if (parsed)
        {
            m_coverArtForPath = winrt::hstring(path);
        }

        return parsed;
    }

    // The embedded picture as a stream XAML can decode.
    //
    // Decoded here rather than in C# because MediaInfo hands the payload back as
    // base64 text; the managed side would otherwise carry its own decoder just
    // to unwrap it.
    bool MpvPlayer::TryGetCoverArt(winrt::Windows::Storage::Streams::IRandomAccessStream& stream)
    {
        const auto path = GetCurrentPath();
        if (path.empty())
        {
            return false;
        }

        if (m_coverArtForPath != path)
        {
            if (!ReadMediaInfoTags(std::wstring(path)))
            {
                return false;
            }
        }

        if (m_coverArtBase64.empty())
        {
            return false;
        }

        const auto bytes = DecodeBase64(winrt::to_string(m_coverArtBase64));
        if (bytes.empty())
        {
            return false;
        }

        stream = StreamFromBytes(bytes);
        return true;
    }

    // The named file's cover, regardless of what is playing.
    //
    // The album page shows a whole album's art, and the file it wants a picture
    // from is usually not the one loaded. Shares the cache with TryGetCoverArt
    // through ReadMediaInfoTags: asking for a track that is already cached costs
    // a string compare.
    bool MpvPlayer::TryGetCoverArtForPath(
        winrt::hstring const& path,
        winrt::Windows::Storage::Streams::IRandomAccessStream& stream)
    {
        if (path.empty())
        {
            return false;
        }

        if (m_coverArtForPath != path)
        {
            if (!ReadMediaInfoTags(std::wstring(path)))
            {
                return false;
            }
        }

        if (m_coverArtBase64.empty())
        {
            return false;
        }

        const auto bytes = DecodeBase64(winrt::to_string(m_coverArtBase64));
        if (bytes.empty())
        {
            return false;
        }

        stream = StreamFromBytes(bytes);
        return true;
    }

    // The file's own tags, keyed the way mpv keys its metadata so the music page
    // has one vocabulary whether a value comes from here or from media-title.
    winrt::Windows::Foundation::Collections::IMap<winrt::hstring, winrt::hstring> MpvPlayer::GetMediaTags()
    {
        auto tags = winrt::single_threaded_map<winrt::hstring, winrt::hstring>();

        auto& api = MediaInfoInstance();
        const auto path = std::wstring(GetCurrentPath());
        if (!api.Ready() || path.empty())
        {
            return tags;
        }

        void* handle = api.New();
        if (!handle)
        {
            return tags;
        }

        if (api.Open(handle, path.c_str()))
        {
            api.Option(handle, L"Complete", L"1");

            const std::pair<const wchar_t*, const wchar_t*> fields[] = {
                {L"Title", L"title"},
                {L"Performer", L"artist"},
                {L"Album", L"album"},
                {L"Album/Performer", L"album_artist"},
                {L"Genre", L"genre"},
                {L"Recorded_Date", L"date"},
                {L"Duration", L"duration_ms"},
            };

            for (const auto& [field, key] : fields)
            {
                const auto value = ReadMediaInfoField(handle, field);
                if (!value.empty())
                {
                    tags.Insert(winrt::hstring(key), winrt::hstring(value));
                }
            }

            api.Close(handle);
        }

        api.Delete(handle);
        return tags;
    }

    winrt::hstring MpvPlayer::GetCoverArtMimeType()
    {
        return m_coverArtMime;
    }
} // namespace winrt::mpv_winrt::implementation
