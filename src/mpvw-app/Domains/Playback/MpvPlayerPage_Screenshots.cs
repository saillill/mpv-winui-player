using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.SettingsModel;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Windows.Graphics.Imaging;

namespace mpv_winui.Domains.Playback
{
    public sealed partial class MpvPlayerPage
    {
        private readonly SemaphoreSlim _screenshotGate = new(1, 1);

        private MenuFlyoutSubItem CreateScreenshotMenu()
        {
            var lang = AppContext.AppLang;
            var menu = new MenuFlyoutSubItem { Text = lang.FileScreenshot };

            void Add(string text, string mode)
            {
                var item = new MenuFlyoutItem { Text = text };
                item.Click += async (_, _) => await TakeScreenshotAsync(mode);
                menu.Items.Add(item);
            }

            Add(lang.ScreenshotWithSubtitles, ScreenshotModes.Subtitles);
            Add(lang.ScreenshotWithoutSubtitles, ScreenshotModes.Video);
            menu.Items.Add(new MenuFlyoutSeparator());
            Add(lang.ScreenshotWindow, ScreenshotModes.Window);
            Add(lang.ScreenshotVideoFrame, ScreenshotModes.Video);
            return menu;
        }

        /// <summary>
        /// All screenshot entries (file menu, player context menu and the bottom
        /// bar submenu) use this one executor. It relies on mpv's configured
        /// directory, template, format and quality, reads the actual result from
        /// the native synchronous command and decodes exactly that returned file.
        /// </summary>
        private async Task TakeScreenshotAsync(string mode)
        {
            if (!ScreenshotModes.IsSupported(mode))
            {
                ReportScreenshotFailure(mode, null, "unsupported screenshot mode");
                return;
            }

            var entered = false;
            string? actualFormat = null;
            try
            {
                await _screenshotGate.WaitAsync();
                entered = true;

                var player = _mediaPlayer
                    ?? throw new InvalidOperationException("Player unavailable.");

                var capture = await Task.Run(() =>
                {
                    var returnCode = player.TakeScreenshot(mode, out var fileName, out var error);
                    var format = player.TryGetPropertyString("screenshot-format", out var current)
                        ? current
                        : string.Empty;
                    return (returnCode, fileName, error, format);
                });
                actualFormat = capture.format;

                var nativeProblem = ScreenshotCaptureContract.ValidateNativeResult(
                    capture.returnCode, capture.fileName, capture.error);
                if (nativeProblem is not null)
                {
                    ReportScreenshotFailure(mode, capture.returnCode, nativeProblem, actualFormat);
                    return;
                }

                string path;
                try
                {
                    path = Path.GetFullPath(capture.fileName!);
                }
                catch (Exception ex)
                {
                    ReportScreenshotFailure(mode, capture.returnCode, "invalid returned path: " + ex.Message,
                        actualFormat, ex);
                    return;
                }

                var decodeProblem = await VerifyScreenshotAsync(path);
                if (decodeProblem is not null)
                {
                    ReportScreenshotFailure(mode, capture.returnCode, decodeProblem, actualFormat);
                    return;
                }

                AppContext.AppLogger.Info(
                    "screenshot saved mode={} rc={} format={} path={}",
                    mode, capture.returnCode, actualFormat, path);
                ShowPlaybackInfoBar(
                    InfoBarSeverity.Success,
                    AppContext.AppLang.ScreenshotSucceededTitle,
                    string.Format(AppContext.AppLang.ScreenshotSucceededDetail, path));
            }
            catch (Exception ex)
            {
                ReportScreenshotFailure(mode, null, ex.Message, actualFormat, ex);
            }
            finally
            {
                if (entered)
                {
                    _screenshotGate.Release();
                }
            }
        }

        private static async Task<string?> VerifyScreenshotAsync(string path)
        {
            if (!File.Exists(path))
            {
                return $"the returned file does not exist: {path}";
            }

            var info = new FileInfo(path);
            if (info.Length <= 0)
            {
                return "the returned screenshot is empty";
            }

            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                var length = file.Length;
                using var stream = file.AsRandomAccessStream();
                var decoder = await BitmapDecoder.CreateAsync(stream);
                using var bitmap = await decoder.GetSoftwareBitmapAsync();
                if (bitmap.PixelWidth <= 0 || bitmap.PixelHeight <= 0)
                {
                    return "the decoded screenshot has no pixels";
                }

                AppContext.AppLogger.Info(
                    "screenshot decoded path={} width={} height={} bytes={}",
                    path, bitmap.PixelWidth, bitmap.PixelHeight, length);
                return null;
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "screenshot decode failed path={}", path);
                return "the saved image could not be decoded: " + ex.Message;
            }
        }

        private void ReportScreenshotFailure(
            string mode, int? returnCode, string? detail,
            string? actualFormat = null, Exception? exception = null)
        {
            var lang = AppContext.AppLang;
            var modeLabel = mode switch
            {
                ScreenshotModes.Subtitles => lang.ScreenshotWithSubtitles,
                ScreenshotModes.Video => lang.ScreenshotWithoutSubtitles,
                ScreenshotModes.Window => lang.ScreenshotWindow,
                _ => mode,
            };
            var formatText = string.IsNullOrWhiteSpace(actualFormat)
                ? AppContext.AppSetting.ScreenshotFormat
                : actualFormat;
            var format = (formatText ?? string.Empty).Trim().ToUpperInvariant();
            if (format.Length == 0)
            {
                format = "?";
            }

            var parts = new List<string> { modeLabel, format };
            if (returnCode is int code)
            {
                parts.Add($"rc={code.ToString(CultureInfo.InvariantCulture)}");
            }
            if (!string.IsNullOrWhiteSpace(detail))
            {
                parts.Add(detail.Trim());
            }

            var message = $"{lang.ScreenshotFailedDetail} [{string.Join(" | ", parts)}]";
            if (exception is null)
            {
                AppContext.AppLogger.Warn(
                    "screenshot failed mode={} rc={} format={} detail={}",
                    mode, returnCode, format, detail);
            }
            else
            {
                AppContext.AppLogger.Error(
                    exception, "screenshot failed mode={} rc={} format={} detail={}",
                    mode, returnCode, format, detail);
            }

            ShowPlaybackInfoBar(InfoBarSeverity.Error, lang.ScreenshotFailedTitle, message);
        }
    }
}
