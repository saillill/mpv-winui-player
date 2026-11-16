// The blurred backdrop for the music page.
//
// The reference player this page is modelled on lays the sleeve behind the whole
// surface, blurred until it is no longer a picture but a field of light. That is
// what makes the page read as belonging to the album, and it is the thing the
// flat wash in this project never achieved.
//
// The blur is done by Win2D's GaussianBlurEffect, which is the Direct2D
// implementation of a true Gaussian, not the hand rolled box blur that used to
// guess at one. The work happens once per track, on a deliberately tiny target:
// a blur destroys detail by definition, so rendering the source at two hundred
// pixels wide loses nothing the eye can find, and it keeps the cost far below
// the threshold where a user would notice the page assembling.

using System;
using System.Threading.Tasks;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace mpv_winui.Domains.Playback.Audio
{
    /// <summary>
    /// The blurred backdrop plus what it measures.
    ///
    /// The luminance figures are the wall's own range after the scrim is
    /// composited over it, not an estimate from the cover's average. A blurred
    /// sleeve is not uniform - the picture above measured 0.33 at the top and
    /// 0.66 in the middle - so a single mean cannot describe the surface text
    /// actually lands on. The range is what lets the palette solve against the
    /// worst end instead of the middle.
    /// </summary>
    /// <param name="Source">The bitmap to hand to an Image element.</param>
    /// <param name="DarkestLuminance">Lowest relative luminance on the wall.</param>
    /// <param name="BrightestLuminance">Highest relative luminance on the wall.</param>
    internal readonly record struct BackdropResult(
        SoftwareBitmapSource Source,
        double DarkestLuminance,
        double BrightestLuminance,
        byte[] Pixels,
        int Width,
        int Height,
        Windows.UI.Color Scrim,
        double ScrimOpacity)
    {
        /// <summary>Where the wall sits on the black-and-white axis.</summary>
        public double Midpoint => (DarkestLuminance + BrightestLuminance) * 0.5;

        /// <summary>
        /// The end of the wall that is hardest to read against, given which way
        /// the text has to go: light text loses first on the brightest patch,
        /// dark text on the darkest one.
        /// </summary>
        public double WorstCase =>
            Midpoint < 0.179 ? BrightestLuminance : DarkestLuminance;

        /// <summary>
        /// The luminance range of one rectangle of the wall, in fractions of the
        /// wall's own width and height.
        ///
        /// A whole-wall range answers the wrong question once the wall is a picture:
        /// this sleeve ran from 0.02 in the corner to 0.5 in the sky, and no single
        /// text colour clears 4.5:1 across that spread. What the text actually sits
        /// on is one column of it, and that column is narrow enough to have an
        /// answer. Measuring the rect the text occupies is therefore the only
        /// version of this that can be right.
        /// </summary>
        public (double Darkest, double Brightest) Measure(double left, double top, double right, double bottom)
        {
            var x0 = Math.Clamp((int)Math.Floor(Math.Min(left, right) * Width), 0, Width - 1);
            var x1 = Math.Clamp((int)Math.Ceiling(Math.Max(left, right) * Width), x0 + 1, Width);
            var y0 = Math.Clamp((int)Math.Floor(Math.Min(top, bottom) * Height), 0, Height - 1);
            var y1 = Math.Clamp((int)Math.Ceiling(Math.Max(top, bottom) * Height), y0 + 1, Height);

            return CoverBackdrop.MeasureWall(Pixels, Width, x0, y0, x1, y1, Scrim, ScrimOpacity);
        }
    }

    /// <summary>
    /// Renders the current cover art into a soft, full bleed backdrop.
    /// </summary>
    internal static class CoverBackdrop
    {
        /// <summary>
        /// How wide the blurred copy is rendered. Everything downstream stretches
        /// it to the window, so this only has to be big enough that the blur has
        /// something to average.
        /// </summary>
        private const int RenderWidth = 200;

        /// <summary>
        /// Blur strength as a fraction of the rendered width. Expressed this way
        /// so the picture stays equally soft at every render size, instead of
        /// getting sharper as the target grows.
        /// </summary>
        private const float BlurFraction = 0.06f;

        /// <summary>
        /// Blurs the cover behind the page. Returns null when there is no cover,
        /// or when Win2D cannot render, in which case the caller keeps its flat
        /// theme brush.
        /// </summary>
        /// <param name="stream">The embedded picture, read from the start.</param>
        /// <param name="aspectRatio">Width over height of the area to fill.</param>
        /// <param name="scrim">The colour laid over the wall.</param>
        /// <param name="scrimOpacity">How much of the scrim covers the wall.</param>
        public static async Task<BackdropResult?> CreateAsync(
            IRandomAccessStream stream,
            double aspectRatio,
            Windows.UI.Color scrim,
            double scrimOpacity)
        {
            if (stream is null || stream.Size == 0)
            {
                return null;
            }

            var aspect = aspectRatio;

            if (!(aspect > 0) || double.IsInfinity(aspect) || double.IsNaN(aspect))
            {
                aspect = 16.0 / 9.0;
            }

            // The render is small but not square: matching the window's shape here
            // means the cover is cropped once, by us, instead of being stretched
            // by the Image element afterwards.
            var width = RenderWidth;
            var height = Math.Max(1, (int)Math.Round(width / aspect));

            try
            {
                stream.Seek(0);

                var device = CanvasDevice.GetSharedDevice();

                using var source = await CanvasBitmap.LoadAsync(device, stream);
                using var sharp = new CanvasRenderTarget(device, width, height, 96f);

                using (var session = sharp.CreateDrawingSession())
                {
                    session.Clear(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                    session.DrawImage(source, new Windows.Foundation.Rect(0, 0, width, height), CropToFill(source, aspect));
                }

                using var blur = new GaussianBlurEffect
                {
                    Source = sharp,
                    BlurAmount = width * BlurFraction,
                    BorderMode = EffectBorderMode.Hard,
                    Optimization = EffectOptimization.Speed,
                };

                using var soft = new CanvasRenderTarget(device, width, height, 96f);

                using (var session = soft.CreateDrawingSession())
                {
                    session.Clear(Windows.UI.Color.FromArgb(255, 0, 0, 0));
                    session.DrawImage(blur);
                }

                var pixels = soft.GetPixelBytes();

                var (darkest, brightest) = MeasureWall(pixels, width, 0, 0, width, height, scrim, scrimOpacity);

                var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                    Windows.Security.Cryptography.CryptographicBuffer.CreateFromByteArray(pixels),
                    BitmapPixelFormat.Bgra8,
                    width,
                    height,
                    BitmapAlphaMode.Premultiplied);

                var target = new SoftwareBitmapSource();

                await target.SetBitmapAsync(bitmap);

                return new BackdropResult(target, darkest, brightest, pixels, width, height, scrim, scrimOpacity);
            }
            catch (Exception)
            {
                // A backdrop is decoration. If the device is lost, the picture is
                // in a format Win2D cannot take, or the decode fails, the page
                // still has its palette and its artwork; it simply loses the wash.
                return null;
            }
        }

        /// <summary>
        /// The darkest and brightest relative luminance of the wall as it will be
        /// painted, which is the blurred picture with the scrim composited over it.
        ///
        /// Compositing has to happen in sRGB, one channel at a time, before the
        /// luminance is taken - blending the two luminances directly would treat
        /// sRGB as linear and land on a number nothing on screen has.
        /// </summary>
        internal static (double Darkest, double Brightest) MeasureWall(
            byte[] bgra,
            int width,
            int x0,
            int y0,
            int x1,
            int y1,
            Windows.UI.Color scrim,
            double scrimOpacity)
        {
            var mix = double.IsNaN(scrimOpacity) ? 0.0 : Math.Clamp(scrimOpacity, 0.0, 1.0);
            var keep = 1.0 - mix;

            var darkest = 1.0;
            var brightest = 0.0;

            for (var y = y0; y < y1; y++)
            {
                var row = y * width * 4;

                for (var x = x0; x < x1; x++)
                {
                    var i = row + (x * 4);

                    var blue = (bgra[i] * keep) + (scrim.B * mix);
                    var green = (bgra[i + 1] * keep) + (scrim.G * mix);
                    var red = (bgra[i + 2] * keep) + (scrim.R * mix);

                    var luminance =
                        (0.2126 * ToLinear(red)) +
                        (0.7152 * ToLinear(green)) +
                        (0.0722 * ToLinear(blue));

                    darkest = Math.Min(darkest, luminance);
                    brightest = Math.Max(brightest, luminance);
                }
            }

            return (darkest, brightest);
        }

        private static double ToLinear(double channel)
        {
            var value = channel / 255.0;

            return value <= 0.04045
                ? value / 12.92
                : Math.Pow((value + 0.055) / 1.055, 2.4);
        }

        /// <summary>
        /// The centred rectangle of the source that fills a box of the given
        /// aspect without distorting it.
        /// </summary>
        private static Windows.Foundation.Rect CropToFill(CanvasBitmap source, double aspect)
        {
            var sourceWidth = source.SizeInPixels.Width;
            var sourceHeight = source.SizeInPixels.Height;

            if (sourceWidth <= 0 || sourceHeight <= 0)
            {
                return new Windows.Foundation.Rect(0, 0, 0, 0);
            }

            var sourceAspect = (double)sourceWidth / sourceHeight;

            if (sourceAspect > aspect)
            {
                var croppedWidth = sourceHeight * aspect;

                return new Windows.Foundation.Rect(
                    (sourceWidth - croppedWidth) / 2,
                    0,
                    croppedWidth,
                    sourceHeight);
            }

            var croppedHeight = sourceWidth / aspect;

            return new Windows.Foundation.Rect(
                0,
                (sourceHeight - croppedHeight) / 2,
                sourceWidth,
                croppedHeight);
        }
    }
}
