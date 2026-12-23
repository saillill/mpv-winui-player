using mpv_winui.Domains.MpvConf;
using mpv_winui.Domains.SettingsModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;
using Microsoft.Win32;
using mpv_winui.Platform.Activation;
using mpv_winui.Platform.AppModel;
using mpv_winui.Infrastructure.Common.Utils;
using mpv_winui.Platform.FileSystem;
using mpv_winui.Lexicon.Language;
using mpv_winui.Domains.Playback;
using mpv_winui.Domains.Settings.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Windows.Storage;
using Microsoft.Windows.Storage.Pickers;

namespace mpv_winui.Domains.Settings;

public sealed partial class SettingsPage
{
private static readonly System.Collections.Generic.HashSet<string> NoCustomOptions = new(StringComparer.Ordinal)
    {
        nameof(AppContext.AppSetting.ThemeType),
        nameof(AppContext.AppSetting.BackdropType),
        nameof(AppContext.AppSetting.CurrentLanguage),
        nameof(AppContext.AppSetting.KeepOpen),
        nameof(AppContext.AppSetting.LoopPlaylist),
        nameof(AppContext.AppSetting.CacheEnabled),
        nameof(AppContext.AppSetting.DirectoryMode),
        nameof(AppContext.AppSetting.Deinterlace),
        nameof(AppContext.AppSetting.VideoDecodeDirect),
        nameof(AppContext.AppSetting.VideoUnscaled),
        nameof(AppContext.AppSetting.VideoRotate),
        nameof(AppContext.AppSetting.VideoOutputLevels),
        nameof(AppContext.AppSetting.DitherDepth),
        nameof(AppContext.AppSetting.AudioFileAuto),
        nameof(AppContext.AppSetting.AudioGapless),
        nameof(AppContext.AppSetting.AudioDisplay),
        nameof(AppContext.AppSetting.SubAuto),
        nameof(AppContext.AppSetting.SubAssOverride),
        nameof(AppContext.AppSetting.SubAssUseVideoData),
        nameof(AppContext.AppSetting.SubAssVsfilterColorCompat),
        nameof(AppContext.AppSetting.BlendSubtitles),
        nameof(AppContext.AppSetting.SubFallback),
        nameof(AppContext.AppSetting.ScreenshotFormat),
        nameof(AppContext.AppSetting.D3d11OutputCsp),
        nameof(AppContext.AppSetting.TargetColorspaceHint),
        nameof(AppContext.AppSetting.TargetColorspaceHintMode),
        nameof(AppContext.AppSetting.OsdOnSeek),
        nameof(AppContext.AppSetting.HdrAutoMode),
        nameof(AppContext.AppSetting.WindowPiPSize),
        nameof(AppContext.AppSetting.ControlBarLayout),
    };

    /// <summary>Options whose help text only restates the title (Windows Settings style: no redundant description).</summary>
    private static readonly System.Collections.Generic.HashSet<string> RedundantDescriptions = new(StringComparer.Ordinal)
    {
        nameof(AppContext.AppSetting.AudioLanguage),
        nameof(AppContext.AppSetting.SubtitleLanguage),
        nameof(AppContext.AppSetting.KeepOpen),
        nameof(AppContext.AppSetting.Speed),
        nameof(AppContext.AppSetting.Deinterlace),
        nameof(AppContext.AppSetting.AspectRatio),
        nameof(AppContext.AppSetting.CorrectDownscaling),
        nameof(AppContext.AppSetting.VideoRotate),
        nameof(AppContext.AppSetting.DitherDepth),
        nameof(AppContext.AppSetting.AudioChannels),
        nameof(AppContext.AppSetting.AudioPitchCorrection),
        nameof(AppContext.AppSetting.AudioNormalizeDownmix),
        nameof(AppContext.AppSetting.AudioFileAuto),
        nameof(AppContext.AppSetting.CacheEnabled),
        nameof(AppContext.AppSetting.DirectoryMode),
        nameof(AppContext.AppSetting.AutoCreatePlaylist),
        nameof(AppContext.AppSetting.HdrAutoMode),
        nameof(AppContext.AppSetting.AudioDisplay),
        nameof(AppContext.AppSetting.SubAssUseVideoData),
        nameof(AppContext.AppSetting.SubAssVsfilterColorCompat),
        nameof(AppContext.AppSetting.TargetColorspaceHintMode),
        nameof(AppContext.AppSetting.OsdOnSeek),
        nameof(AppContext.AppSetting.SubFontSize),
        nameof(AppContext.AppSetting.SubDelay),
        nameof(AppContext.AppSetting.SubPos),
        nameof(AppContext.AppSetting.SubBlur),
        nameof(AppContext.AppSetting.SubAuto),
        nameof(AppContext.AppSetting.SubFont),
        nameof(AppContext.AppSetting.SubCodePage),
        nameof(AppContext.AppSetting.SubOutlineSize),
        nameof(AppContext.AppSetting.SubShadowOffset),
        nameof(AppContext.AppSetting.SavePositionOnQuit),
        nameof(AppContext.AppSetting.ScreenshotDirectory),
        nameof(AppContext.AppSetting.ScreenshotFormat),
        nameof(AppContext.AppSetting.ScreenshotTagColorspace),
    };

    private static readonly Dictionary<string, List<OptionChoice>> FontChoicesCache = new(StringComparer.Ordinal);

    private static List<OptionChoice> SubtitleFontChoices(AppLang lang)
    {
        // The same list feeds the UI font, OSD font and subtitle font options
        // on every settings build; scanning the font directory three times per
        // navigation is wasted I/O. Cache per language + selected font file.
        var cacheKey = AppContext.AppSetting.CurrentLanguage + "|" + (AppContext.AppSetting.SubFontFile ?? string.Empty);
        if (FontChoicesCache.TryGetValue(cacheKey, out var cachedChoices))
        {
            return cachedChoices;
        }

        var list = new List<OptionChoice>
        {
            new("sans-serif", lang.OptionValueFontDefault),
        };
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "sans-serif" };

        void Add(string value, string label)
        {
            if (seen.Add(value))
            {
                list.Add(new OptionChoice(value, label));
            }
        }

        // Lead with the common fonts of the current UI language, so each
        // language gets its own familiar font set (and default).
        switch (AppContext.AppSetting.CurrentLanguage)
        {
            case "zh-CN":
                Add("Microsoft YaHei", "微软雅黑");
                Add("SimSun", "宋体");
                Add("DengXian", "等线");
                Add("SimHei", "黑体");
                Add("KaiTi", "楷体");
                break;
            case "zh-TW":
                Add("Microsoft JhengHei", "微軟正黑體");
                Add("PMingLiU", "新細明體");
                Add("DFKai-SB", "標楷體");
                break;
            case "ja-JP":
                Add("Yu Gothic UI", "Yu Gothic UI");
                Add("Yu Gothic", "Yu Gothic");
                Add("Meiryo", "Meiryo");
                Add("MS Gothic", "MS Gothic");
                Add("MS PGothic", "MS PGothic");
                break;
            case "ko-KR":
                Add("Malgun Gothic", "맑은 고딕");
                Add("Gulim", "굴림");
                Add("Batang", "바탕");
                Add("Dotum", "돋움");
                break;
            case "ru-RU":
                Add("Segoe UI", "Segoe UI");
                Add("Arial", "Arial");
                Add("Times New Roman", "Times New Roman");
                Add("Georgia", "Georgia");
                break;
            default:
                Add("Segoe UI", "Segoe UI");
                Add("Arial", "Arial");
                Add("Calibri", "Calibri");
                Add("Times New Roman", "Times New Roman");
                Add("Verdana", "Verdana");
                Add("Georgia", "Georgia");
                break;
        }

        if (AppContext.AppSetting.SubFontFile is { Length: > 0 } fontFile && File.Exists(fontFile))
        {
            var fontDir = Path.GetDirectoryName(fontFile);
            if (!string.IsNullOrWhiteSpace(fontDir) && Directory.Exists(fontDir))
            {
                foreach (var file in Directory.GetFiles(fontDir).Where(f =>
                             f.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
                             || f.EndsWith(".ttc", StringComparison.OrdinalIgnoreCase)))
                {
                    Add(Path.GetFileNameWithoutExtension(file), Path.GetFileNameWithoutExtension(file));
                }
            }
        }

        Add("Consolas", "Consolas");
        Add("Source Han Sans SC", "Source Han Sans SC");
        Add("LXGW WenKai Mono Lite", "LXGW WenKai Mono Lite");
        FontChoicesCache[cacheKey] = list;
        return list;
    }

    private static List<OptionChoice> LanguageChoices(bool includeAuto)
    {
        var codes = new[]
        {
            "eng", "chi", "jpn", "kor", "deu", "fra", "spa", "rus", "ita", "por",
            "ara", "hin", "tha", "vie", "ind", "tur", "nld", "pol", "swe", "dan",
            "nor", "fin", "ces", "hun", "ukr", "ell", "ron", "bul",
        };

        var list = new List<OptionChoice>();
        if (includeAuto)
        {
            list.Add(new OptionChoice("", AppContext.AppLang.OptionValueAuto));
        }
        list.AddRange(codes.Select(code => new OptionChoice(code, AppLang.LanguageCodeName(code))));
        return list;
    }

    private static async Task ApplyLocalShaderChainAsync(string value)
    {
        try { await AppContext.Components.ApplyLocalShadersAsync(value); }
        catch (Exception ex) { AppContext.AppLogger.Warn(ex, "Local shader chain could not be applied"); }
    }

    private void ApplyMpv(string key, object value)
    {
        // A hand-written mpv.conf line owns this option, so the file's value is
        // already in effect and sending ours would undo the user's edit. The
        // row is disabled in this state (ComputeEnabled), so this is the guard
        // for paths that bypass the UI, not the normal case.
        var ownedByConfig = IsOverriddenByConfigFile(key);

        if (!ownedByConfig && key == nameof(AppSettings.GlslShaders))
        {
            _ = ApplyLocalShaderChainAsync((string)value);
        }
        else if (!ownedByConfig && MpvSettings.ToCommand(key, value) is { } cmd)
        {
            AppContext.SendMpvCommand(cmd);
        }

        // Persist to mpv.conf: the window is its editor, so a change has to
        // survive the session, not just reach the running player. The writer
        // skips options a hand edit owns, so this is safe to call regardless.
        //
        // The re-evaluation is chained onto the write rather than run now: a
        // write can newly discover that the file has been edited behind us
        // (the mpv.conf escape hatch is a live editor), and that verdict is what
        // decides both the badge and whether a row is editable.
        _ = AppContext.WriteManagedMpvConfig()
            .ContinueWith(
                _ => DispatcherQueue.TryEnqueue(RefreshWarningsAndEnabled),
                TaskScheduler.Default);

        // Only settings that feed warning/visibility/enabled rules require the
        // full O(N) re-evaluation; everything else skips it (audit A1).
        if (WarningDependencyKeys.Contains(key))
        {
            RefreshWarningsAndEnabled();
        }
    }

    /// <summary>AppSettings keys whose change can alter warnings/visibility/enabled state.</summary>
    private static readonly HashSet<string> WarningDependencyKeys = new(StringComparer.Ordinal)
    {
        nameof(AppSettings.VideoSync),
        nameof(AppSettings.Interpolation),
        nameof(AppSettings.Hwdec),
        nameof(AppSettings.LinearUpscaling),
        nameof(AppSettings.SigmoidUpscaling),
        nameof(AppSettings.ResumePlayback),
        nameof(AppSettings.BlendSubtitles),
        nameof(AppSettings.SubtitleLanguage),
        nameof(AppSettings.VsrAutoEnabled),
        nameof(AppSettings.HdrAutoMode),
        // AccentColor is only applicable in the custom accent-color mode; toggling
        // the mode must re-run ComputeVisible so the designed row follows it.
        nameof(AppSettings.AccentColorMode),
        // ThemeType and BackdropType are deliberately NOT here: no rule reads
        // them, so listing them only made a refresh produce identical results.
        // tools/check-conflict-rules.py fails if this set drifts from the rules.
        nameof(AppSettings.WindowPiP),
        nameof(AppSettings.ScreenshotFormat),
    };

    /// <summary>Re-evaluates yellow warnings and disabled states after any option changes.</summary>
    private void RefreshWarningsAndEnabled()
    {
        _appearancePreview?.Refresh();
        var s = AppContext.AppSetting;
        var changed = false;
        foreach (var option in Settings)
        {
            var warning = ComputeWarning(option, s);
            var enabled = ComputeEnabled(option, s);

            // ComputeVisible answers "is this row applicable right now", which is
            // a different question from "did the user set this row aside" -- and
            // the user's answer is recorded in the same IsVisible flag (see
            // Option.IsHiddenByUser). Writing the applicability verdict straight
            // back therefore un-hid everything the user had hidden: the row, and
            // every row of a hidden folder, reappeared on the next refresh, which
            // runs at the end of every rebuild. The user's hide is not the app's
            // to undo; only the app's own visibility rules may be recomputed here.
            var applicable = ComputeVisible(option, s);
            var visible = option.IsHiddenByUser ? false : applicable;

            changed |= option.Warning != warning;
            changed |= option.IsEnabled != enabled;
            changed |= option.IsVisible != visible;
            option.Warning = warning;
            option.IsEnabled = enabled;
            option.IsVisible = visible;
        }
        if (changed)
        {
            OptionsControl.Refresh();
        }
    }

    private static string? ComputeWarning(Option option, AppSettings s)
    {
        var lang = AppContext.AppLang;
        var stateWarning = option.Key switch
        {
            nameof(AppSettings.Interpolation) when s.VideoSync != "display-resample" => lang.WarningInterpolationVideoSync,
            nameof(AppSettings.Tscale) when !s.Interpolation => lang.WarningTscaleInterpolation,
            nameof(AppSettings.HrSeekFramedrop) when s.Interpolation => lang.WarningHrSeekFramedrop,
            nameof(AppSettings.Deband) when s.Hwdec != "no" => lang.WarningDebandHwdec,
            nameof(AppSettings.SigmoidUpscaling) when s.LinearUpscaling => lang.WarningLinearUpscalingSigmoid,
            nameof(AppSettings.SavePositionOnQuit) when !s.ResumePlayback => lang.WarningSaveWithoutResume,
            nameof(AppSettings.SubUseMargins) when s.BlendSubtitles != "no" => lang.WarningBlendSubtitlesMargins,
            nameof(AppSettings.SubAssForceMargins) when s.BlendSubtitles != "no" => lang.WarningBlendSubtitlesMargins,
            nameof(AppSettings.SubFallback) when string.IsNullOrWhiteSpace(s.SubtitleLanguage) => lang.WarningSubFallbackNoLanguage,
            nameof(AppSettings.SeekHoldEnabled) when !s.VsrAutoEnabled && s.HdrAutoMode == "off" => lang.WarningSeekHoldInactive,
            // Explains why the file association checklist is disabled.
            FileAssociationCheckListKey when PackageHelper.IsPackaged => lang.SettingsAssociatePackaged,
            _ => null,
        };
        if (stateWarning is not null)
        {
            return IsOverriddenByConfigFile(option.Key)
                ? $"{lang.WarningOverriddenByMpvConf}\n{stateWarning}" : stateWarning;
        }

        // The window now persists its own values into mpv.conf, so "the file
        // names this option" is true for almost every row and says nothing. The
        // row is only overridden when the file owns the option by hand - a line
        // the app did not write. That is also exactly the set the runtime apply
        // skips, so the badge and the behaviour come from one verdict
        // (docs/mpv-conf.md).
        return IsOverriddenByConfigFile(option.Key) ? lang.WarningOverriddenByMpvConf : null;
    }

    /// <summary>True when a hand-written mpv.conf line owns this row's option,
    /// so the window neither writes nor sends its own value.</summary>
    private static bool IsOverriddenByConfigFile(string optionKey) =>
        MpvConfOverrides.IsUserOwned(MpvSettings.ToMpvOptionName(optionKey))
        || optionKey == nameof(AppSettings.GlslShaders) && MpvConfOverrides.IsUserOwned("glsl-shaders-append");

    private static bool ComputeVisible(Option option, AppSettings s)
    {
        return option.Key switch
        {
            nameof(AppSettings.AccentColor) when s.AccentColorMode != "custom" => false,
            // PiP size only applies while the mini player is enabled.
            nameof(AppSettings.WindowPiPSize) when !s.WindowPiP => false,
            // Format-specific screenshot options only appear for the active format.
            nameof(AppSettings.ScreenshotJpegQuality) when s.ScreenshotFormat != "jpg" => false,
            nameof(AppSettings.ScreenshotJpegSourceChroma) when s.ScreenshotFormat != "jpg" => false,
            nameof(AppSettings.ScreenshotPngCompression) when s.ScreenshotFormat != "png" => false,
            nameof(AppSettings.ScreenshotPngFilter) when s.ScreenshotFormat != "png" => false,
            nameof(AppSettings.ScreenshotWebpQuality) when s.ScreenshotFormat != "webp" => false,
            nameof(AppSettings.ScreenshotWebpLossless) when s.ScreenshotFormat != "webp" => false,
            nameof(AppSettings.ScreenshotWebpCompression) when s.ScreenshotFormat != "webp" => false,
            nameof(AppSettings.ScreenshotJxlDistance) when s.ScreenshotFormat != "jxl" => false,
            nameof(AppSettings.ScreenshotJxlEffort) when s.ScreenshotFormat != "jxl" => false,
            nameof(AppSettings.ScreenshotAvifEncoder) when s.ScreenshotFormat != "avif" => false,
            // mpv only writes high-bit-depth screenshots for PNG, JXL and AVIF
            // (image_writer_high_depth); WebP ignores this option.
            nameof(AppSettings.ScreenshotHighBitDepth) when s.ScreenshotFormat is not ("png" or "jxl" or "avif") => false,
            nameof(AppSettings.ScreenshotTagColorspace) when s.ScreenshotFormat == "jpg" => false,
            _ => true,
        };
    }

    private static bool ComputeEnabled(Option option, AppSettings s)
    {
        // A hand-written mpv.conf line owns this option. The row shows the
        // badge explaining why, so leaving it interactive would be a control
        // that accepts input and changes nothing.
        if (IsOverriddenByConfigFile(option.Key))
        {
            return false;
        }

        return option.Key switch
        {
            // mpv: sub-ass-force-margins is ignored when blend-subtitles=yes/video.
            nameof(AppSettings.SubAssForceMargins) when s.BlendSubtitles != "no" => false,
            // mpv: linear-upscaling and sigmoid-upscaling are mutually exclusive.
            nameof(AppSettings.LinearUpscaling) when s.SigmoidUpscaling => false,
            // A packaged build answers file activation from its appx manifest,
            // so this checklist cannot change what Windows does. Disable it
            // instead of letting a click look like it worked.
            FileAssociationCheckListKey when PackageHelper.IsPackaged => false,
            _ => true,
        };
    }

    private void UpdateTheme(string theme)
    {
        DispatcherQueue.RunAsync(() =>
        {
            if (App.Window is MainWindow mainWindow)
            {
                mainWindow.UpdateTheme();
            }
            SettingsWindow.Instance?.UpdateTheme();
        });
    }

    /// <summary>Option key of the file-association checklist card.</summary>
    private const string FileAssociationCheckListKey = "FileAssociationCheckList";

    /// <summary>
    /// Video first, then audio, which is the order the checklist shows them in.
    ///
    /// The two lists themselves live in <see cref="MediaKinds"/>, because the
    /// library groups the same files by the same rule.
    /// </summary>
    private static readonly string[] AssociationExtensions =
    [
        .. MediaKinds.VideoExtensions,
        .. MediaKinds.AudioExtensions,
    ];

    private static List<OptionCheckItem> BuildAssociationItems()
    {
        var selected = ParseTokenList(AppContext.AppSetting.FileAssociationExts);
        var lang = AppContext.AppLang;
        return AssociationExtensions
            .Select(ext => new OptionCheckItem(
                ext,
                ext,
                selected.Contains(ext, StringComparer.OrdinalIgnoreCase),
                MediaKinds.IsVideo(ext) ? "\uE714" : "\uE8D6",
                MediaKinds.IsVideo(ext) ? lang.FileAssociationGroupVideo : lang.FileAssociationGroupAudio))
            .ToList();
    }

    private static void UpdateAssociationSelection(string extension, bool isChecked)
    {
        var list = ParseTokenList(AppContext.AppSetting.FileAssociationExts).ToList();
        if (isChecked)
        {
            if (!list.Contains(extension, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(extension);
            }
        }
        else
        {
            list.RemoveAll(x => string.Equals(x, extension, StringComparison.OrdinalIgnoreCase));
        }

        AppContext.AppSetting.FileAssociationExts = string.Join(';', list);
    }

    private void ApplyAssociations()
    {
        _ = ApplyAssociationsAsync();
    }

    private async Task ApplyAssociationsAsync()
    {
        try
        {
            // A packaged build answers file activation from its package
            // manifest: ActivationRegistrationManager does nothing there, so
            // this used to report success while Windows never learned about the
            // selection. The checkbox state is still persisted (it is what the
            // unpackaged build and the exit-time review read), but the result
            // has to be stated honestly instead of claiming "created".
            if (PackageHelper.IsPackaged)
            {
                SetActionStatus(FileAssociationCheckListKey, AppContext.AppLang.SettingsAssociatePackaged);
                return;
            }

            var service = ActivationRegistrationService.Instance;
            var selected = ParseTokenList(AppContext.AppSetting.FileAssociationExts).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var toRegister = AssociationExtensions.Where(selected.Contains).ToList();
            var toUnregister = AssociationExtensions.Where(ext => !selected.Contains(ext)).ToList();

            if (toRegister.Count > 0)
            {
                await service.RegisterAsync(toRegister);
            }

            // Nothing ticked means "associate nothing", which is the same end
            // state as unassociating everything -- but the checks below only ask
            // whether the extensions that were SUPPOSED to register did, and an
            // empty list trivially passes. That is how an empty selection came
            // back reporting "file associations created." while Windows had
            // never been told about anything. Say what actually happened.
            if (toRegister.Count == 0)
            {
                SetActionStatus(FileAssociationCheckListKey, AppContext.AppLang.SettingsUnassociateDone);
                return;
            }

            if (toUnregister.Count > 0)
            {
                await service.UnregisterAsync(toUnregister);
            }

            // Keep the protocol association while any file association is
            // active; remove it when the user clears the whole checklist. The
            // scheme is read from ActivationService, which is also what parses
            // it - these two used to disagree, so the association this code
            // turned on was one the app itself could not handle.
            if (selected.Count == 0)
            {
                await service.UnregisterProtocolAsync(MpvProtocolUri.Scheme);
            }
            else
            {
                await service.RegisterProtocolAsync(MpvProtocolUri.Scheme);
            }

            // Registering is not proof of success: WindowsAppSDK can leave the
            // ProgId without a usable shell verb (Windows then lists the player
            // but cannot start it from a file), and an extension can fail on
            // its own. Read the real state back; when the shell verb is missing,
            // run the HKCU repair once and verify again before failing.
            var registered = await service.GetRegisteredExtensionsAsync();
            var missing = toRegister
                .Where(ext => !registered.Contains(ext, StringComparer.OrdinalIgnoreCase))
                .ToList();
            var shellOk = ActivationRegistrationService.HasUsableShellCommand();

            if (missing.Count > 0 || !shellOk)
            {
                ActivationRegistrationService.RepairShellCommand();
                registered = await service.GetRegisteredExtensionsAsync();
                missing = toRegister
                    .Where(ext => !registered.Contains(ext, StringComparer.OrdinalIgnoreCase))
                    .ToList();
                shellOk = ActivationRegistrationService.HasUsableShellCommand();
            }

            if (missing.Count > 0 || !shellOk)
            {
                AppContext.AppLogger.Warn(
                    "file association apply incomplete, missing={} systemShell={}",
                    string.Join(",", missing),
                    ActivationRegistrationService.HasUsableShellCommand());
                SetActionStatus(FileAssociationCheckListKey, AppContext.AppLang.SettingsAssociateFailed);
            }
            else
            {
                SetActionStatus(FileAssociationCheckListKey, AppContext.AppLang.SettingsAssociateDone);
            }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "file association apply failed");
            SetActionStatus(FileAssociationCheckListKey, AppContext.AppLang.SettingsAssociateFailed);
        }
    }

    private void UnassociateFiles()
    {
        _ = UnassociateFilesAsync();
    }

    private async Task UnassociateFilesAsync()
    {
        try
        {
            // Same packaged-build caveat as ApplyAssociationsAsync: the
            // registration API has no effect, so only the stored selection can
            // be cleared here.
            if (PackageHelper.IsPackaged)
            {
                AppContext.AppSetting.FileAssociationExts = string.Empty;
                SetActionStatus("ActionUnassociateFiles", AppContext.AppLang.SettingsAssociatePackaged);
                return;
            }

            var extensions = ParseTokenList(AppContext.AppSetting.FileAssociationExts).ToList();
            if (extensions.Count > 0)
            {
                await ActivationRegistrationService.Instance.UnregisterAsync(extensions);
            }

            await ActivationRegistrationService.Instance.UnregisterProtocolAsync(MpvProtocolUri.Scheme);
            AppContext.AppSetting.FileAssociationExts = string.Empty;
            SetActionStatus("ActionUnassociateFiles", AppContext.AppLang.SettingsUnassociateDone);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "file association unregister failed");
            SetActionStatus("ActionUnassociateFiles", AppContext.AppLang.SettingsAssociateFailed);
        }
    }

    private static IEnumerable<string> ParseTokenList(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        return value
            .Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(x => x.Length > 0);
    }

    private static List<OptionCheckItem> BuildControlBarIconItems(string settingKey)
    {
        var lang = AppContext.AppLang;
        var hiddenValue = settingKey == nameof(AppSettings.ControlBarHiddenIconsModernX)
            ? AppContext.AppSetting.ControlBarHiddenIconsModernX
            : AppContext.AppSetting.ControlBarHiddenIconsClassic;
        var hidden = ParseTokenList(hiddenValue).ToHashSet(StringComparer.OrdinalIgnoreCase);
        (string Value, string Label, string Glyph)[] items =
        [
            ("volume", lang.ControlBarIconVolume, "\uE995"),
            ("tracks", lang.ControlBarIconTracks, "\uED1F"),
            ("random", lang.ControlBarIconPlaybackMode, ControlBarIcons.Shuffle),
            ("speed", lang.ControlBarIconSpeed, "\uEC4A"),
            ("aspect", lang.ControlBarIconAspect, "\uE799"),
            ("fullwindow", lang.ControlBarIconFullWindow, ControlBarIcons.FullWindow),
            ("fullscreen", lang.ControlBarIconFullScreen, "\uE740"),
            ("pip", lang.ControlBarIconPiP, ControlBarIcons.PictureInPicture),
        ];
        // A checked box means "show this button"; an unchecked box hides it.
        return items
            .Select(x => new OptionCheckItem(x.Value, x.Label, !hidden.Contains(x.Value), x.Item3, target: settingKey))
            .ToList();
    }

    private static void ApplyControlBarIcon(string value, bool isChecked, string? targetKey)
    {
        var key = targetKey ?? (NormalizeControlBarLayout(AppContext.AppSetting.ControlBarLayout) == "modernx"
            ? nameof(AppSettings.ControlBarHiddenIconsModernX)
            : nameof(AppSettings.ControlBarHiddenIconsClassic));
        var current = key == nameof(AppSettings.ControlBarHiddenIconsModernX)
            ? AppContext.AppSetting.ControlBarHiddenIconsModernX
            : AppContext.AppSetting.ControlBarHiddenIconsClassic;
        var list = ParseTokenList(current).ToList();
        if (isChecked)
        {
            list.RemoveAll(x => string.Equals(x, value, StringComparison.OrdinalIgnoreCase));
        }
        else
        {
            if (!list.Contains(value, StringComparer.OrdinalIgnoreCase))
            {
                list.Add(value);
            }
        }

        var joined = string.Join(',', list);
        if (key == nameof(AppSettings.ControlBarHiddenIconsModernX))
        {
            AppContext.AppSetting.ControlBarHiddenIconsModernX = joined;
            AppContext.NotifySettingChanged(key, joined);
        }
        else
        {
            AppContext.AppSetting.ControlBarHiddenIconsClassic = joined;
            AppContext.NotifySettingChanged(key, joined);
        }
    }

    private static string NormalizeControlBarLayout(string? value)
    {
        return value switch
        {
            "modernx" or "center" or "right" => "modernx",
            _ => "classic",
        };
    }

}
