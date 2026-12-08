using Microsoft.Windows.Storage.Pickers;
using mpv_winrt;
using System;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private volatile bool _discMenuActive = false;

        /// <summary>
        /// Where the Blu-ray that is playing now came from, or null when what is
        /// playing is not a disc.
        ///
        /// <para><b>Why the app has to remember this.</b> The device is handed to
        /// mpv as a <i>per-file option</i> on the loadfile, so it is file-local:
        /// mpv restores it when the file ends, and reading the
        /// <c>bluray-device</c> property while a disc plays returns nothing. That
        /// is exactly what makes two discs in a row safe, but it also means the
        /// title list and the progress-bar preview cannot ask mpv where the disc
        /// is. The one place that knows is the code that opened it.</para>
        ///
        /// <para>Cleared whenever a file that is not a disc starts, so a title
        /// menu built after switching to an ordinary film has nothing to offer
        /// and cannot re-open a disc that is no longer playing.</para>
        /// </summary>
        private string? _bluRayDevicePath;

        private void MpvPlayerPage_DiscMenuActiveChanged(bool isActive)
        {
            _discMenuActive = isActive;

            if (_logger.IsDebugEnabled)
            {
                _logger.Debug("Disc Menu Active Changed, isActive={}", isActive);
            }
        }

        private async Task OpenDvdAsync()
        {
            var picker = new FolderPicker(_appWindow.Id);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await _mediaPlayer.OpenDvdAsync(path);
            }
        }

        /// <summary>
        /// "Open Blu-ray": pick a disc folder and play its main title.
        ///
        /// The picker still only returns one folder, but what it returns is no
        /// longer passed through unchanged. A person can reasonably pick the
        /// disc root, the `BDMV` directory, or the folder that contains the disc;
        /// all three are the same disc, and only one of them used to work.
        /// <see cref="BluRayDisc.Classify"/> answers which disc a path denotes,
        /// and a path that denotes none is reported instead of being handed to
        /// mpv to fail on.
        /// </summary>
        private async Task OpenBdAsync()
        {
            var picker = new FolderPicker(_appWindow.Id);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await OpenBluRayPathAsync(path);
            }
        }

        /// <summary>
        /// Opens a path the user asked for AS a Blu-ray.
        ///
        /// Separate from <see cref="OpenBdImgAsync"/>'s picker only by where the
        /// path came from: both end here, so there is one place that decides what
        /// counts as a disc and one place that starts playback.
        /// </summary>
        private async Task OpenBluRayPathAsync(string path)
        {
            var kind = BluRayDisc.Classify(path, out var discRoot);
            if (kind == BluRayDisc.PathKind.NotDisc || discRoot is null)
            {
                // Explicitly asked for a Blu-ray and this is not one. Saying so is
                // the whole point: handing it to the disc opener produces
                // "couldn't open Blu-ray device" from libmpv, which reads like a
                // broken disc rather than a wrong folder.
                ShowPlaybackInfoBar(
                    Microsoft.UI.Xaml.Controls.InfoBarSeverity.Warning,
                    AppContext.AppLang.FileOpenBd,
                    AppContext.AppLang.BluRayNotADisc);
                return;
            }

            _bluRayDevicePath = discRoot;
            ShowVideoForNextOpen();
            await _mediaPlayer.OpenBluRayAsync(discRoot);
        }

        /// <summary>
        /// "Open BD Img": .iso / .img, as an explicit Blu-ray.
        ///
        /// The image is handed to libmpv as the disc device and libmpv decides
        /// whether it is a disc at all — which is the only authority there is.
        /// That is deliberately NOT done for the ordinary Open dialog: an ISO
        /// there keeps whatever the core already auto-detects (Blu-ray, DVD,
        /// UDF data), because forcing every ISO through the Blu-ray opener would
        /// break DVD images.
        /// </summary>
        private async Task OpenBdImgAsync()
        {
            var picker = new FileOpenPicker(_appWindow.Id);
            picker.FileTypeFilter.Add(".img");
            picker.FileTypeFilter.Add(".iso");
            var file = await picker.PickSingleFileAsync();
            if (file?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await OpenBluRayImageAsync(path);
            }
        }

        private async Task OpenBluRayImageAsync(string path)
        {
            // An image is a disc as far as the device option is concerned, so it
            // is remembered the same way: a title switch on an ISO re-opens the
            // ISO.
            _bluRayDevicePath = path;
            ShowVideoForNextOpen();
            await _mediaPlayer.OpenBluRayAsync(path);
        }

        private async Task OpenDvdaAsync()
        {
            var picker = new FolderPicker(_appWindow.Id);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await _mediaPlayer.OpenDvdaAsync(path);
            }
        }

        private async Task OpenCddaAsync()
        {
            var picker = new FolderPicker(_appWindow.Id);
            var folder = await picker.PickSingleFolderAsync();
            if (folder?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await _mediaPlayer.OpenCddaAsync(path);
            }
        }

        private async Task OpenCdImgAsync()
        {
            var picker = new FileOpenPicker(_appWindow.Id);
            picker.FileTypeFilter.Add(".bin");
            var file = await picker.PickSingleFileAsync();
            if (file?.Path is string path && !string.IsNullOrEmpty(path))
            {
                // TODO [cdda] Can't open CDDA device.
                path = path.Replace('\\', '/');

                await _mediaPlayer.OpenCddaAsync(path);
            }
        }

        private async Task OpenDvdImgAsync()
        {
            var picker = new FileOpenPicker(_appWindow.Id);
            picker.FileTypeFilter.Add(".img");
            picker.FileTypeFilter.Add(".iso");
            var file = await picker.PickSingleFileAsync();
            if (file?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await _mediaPlayer.OpenDvdAsync(path);
            }
        }

        private async Task OpenDvdaImgAsync()
        {
            var picker = new FileOpenPicker(_appWindow.Id);
            picker.FileTypeFilter.Add(".img");
            picker.FileTypeFilter.Add(".iso");
            var file = await picker.PickSingleFileAsync();
            if (file?.Path is string path && !string.IsNullOrEmpty(path))
            {
                await _mediaPlayer.OpenDvdaAsync(path);
            }
        }

        public static bool TryGetDiscType(string path, out DiscType? discType)
        {
            if (path.StartsWith("dvd://", StringComparison.Ordinal))
            {
                discType = DiscType.Dvd;
                return true;
            }
            if (path.StartsWith("bd://", StringComparison.Ordinal) || path.StartsWith("bluray://", StringComparison.Ordinal))
            {
                discType = DiscType.Bd;
                return true;
            }
            if (path.StartsWith("dvda://", StringComparison.Ordinal))
            {
                discType = DiscType.Dvda;
                return true;
            }
            if (path.StartsWith("cdda://", StringComparison.Ordinal))
            {
                discType = DiscType.Cdda;
                return true;
            }
            discType = default;
            return false;
        }
    }
}
