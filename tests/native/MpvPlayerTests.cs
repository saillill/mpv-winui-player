using mpv_winrt;

namespace mpv_winrt_test
{
    /// <summary>
    /// The drive-the-real-component suite: initialise, batch command semantics,
    /// real playback callbacks and property observation.
    ///
    /// The file was called UnitTest1.cs and the class Tests -- the template's
    /// default names, kept while it accumulated six real tests. A name that says
    /// "unfinished" is how a suite gets mistaken for a placeholder and skipped.
    /// </summary>
    [Parallelizable(ParallelScope.Self)]
    [TestFixture]
    public class MpvPlayerTests
    {
        [Test]
        public void MpvInitialize()
        {
            var volume = 30;
            MpvPlayer mpvPlayer = new();
            mpvPlayer.Initialize("", 1, 1, volume, DisplayColorKind.SDR, 60);

            Assert.That(mpvPlayer.Volume(), Is.EqualTo(volume));
        }

        [Test]
        public void PropertyReadDistinguishesAnEmptyFilterChainFromAnUnavailableProperty()
        {
            MpvPlayer player = new();
            player.Initialize("", 1, 1, 30, DisplayColorKind.SDR, 60);
            player.Command(new List<string> { "set", "af", "" });

            Assert.That(player.TryGetPropertyString("af", out var chain), Is.True);
            Assert.That(chain, Is.Empty);
            Assert.That(player.TryGetPropertyString("mpvw-nonexistent-test-property", out _), Is.False);
            Assert.That(player.TrySetFileOption("speed", "1.5"), Is.False);
        }

        [Test]
        public async Task ApplyCommandStringsRunsInOrderAndToleratesErrors()
        {
            MpvPlayer mpvPlayer = new();
            mpvPlayer.Initialize("", 1, 1, 30, DisplayColorKind.SDR, 60);

            // An invalid option in the middle must not abort the batch; the
            // final volume proves ordering was preserved.
            mpvPlayer.ApplyCommandStrings(
                new List<string> { "set volume 42", "set no-such-option x", "set volume 43" });
            await Task.Delay(500);

            Assert.That(mpvPlayer.Volume(), Is.EqualTo(43.0).Within(0.5));
        }

        [Test]
        public async Task TimePosObservationRaisesPositionChanged()
        {
            var dir = Path.Combine(AppContext.BaseDirectory, "mpv-winrt-test-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                // A tiny PCM WAV keeps the test self-contained (no network,
                // no lavfi protocol in this build); ao=null avoids needing an
                // audio device in the test environment.
                File.WriteAllText(Path.Combine(dir, "mpv.conf"), "ao=null\n");
                var wav = CreateToneWav(Path.Combine(dir, "tone.wav"));

                MpvPlayer mpvPlayer = new();
                mpvPlayer.Initialize(dir, 1, 1, 30, DisplayColorKind.SDR, 60);

                var tcs = new TaskCompletionSource<double>();
                mpvPlayer.PositionChanged += args =>
                {
                    if (args.Position > 0.01)
                    {
                        tcs.TrySetResult(args.Position);
                    }
                };

                mpvPlayer.LoadFile(wav, 0);
                var completed = await Task.WhenAny(tcs.Task, Task.Delay(10000));
                Assert.That(completed, Is.SameAs(tcs.Task), "PositionChanged never fired for a playing WAV");
            }
            finally
            {
                try
                {
                    Directory.Delete(dir, true);
                }
                catch
                {
                }
            }
        }

        [Test]
        public async Task ObservePropertyRaisesHandlerOnPropertyChange()
        {
            MpvPlayer mpvPlayer = new();
            mpvPlayer.Initialize("", 1, 1, 30, DisplayColorKind.SDR, 60);

            // Registration itself fires an initial report with the current
            // value, so collect everything and assert on the change arriving.
            var received = new List<(string Name, string Value)>();
            var handle = mpvPlayer.ObserveProperty("volume", (name, value) =>
            {
                lock (received)
                {
                    received.Add((name, value));
                    Console.WriteLine($"OBS name='{name}' value-len={value?.Length.ToString() ?? "null"} bytes={string.Join(',', System.Text.Encoding.UTF8.GetBytes(value ?? ""))}");
                }
            });

            mpvPlayer.CommandString("set volume 55");
            var deadline = Task.Delay(5000);
            bool got55 = false;
            while (!got55)
            {
                if (await Task.WhenAny(Task.Delay(100), deadline) == deadline)
                {
                    Assert.Fail("no volume=55 callback within 5s");
                }
                lock (received)
                {
                    got55 = received.Any(r => r.Name == "volume" && Math.Abs(double.Parse(r.Value) - 55) < 0.5);
                }
            }

            mpvPlayer.UnobserveProperty(handle);
            mpvPlayer.CommandString("set volume 60");
            await Task.Delay(700);
            lock (received)
            {
                Assert.That(received.Any(r => r.Name == "volume" && Math.Abs(double.Parse(r.Value) - 60) < 0.5),
                    Is.False, "handler fired after UnobserveProperty");
            }
        }

        [Test]
        public async Task TakeScreenshotReturnsDecodableNewFileAndProtectsExistingImage()
        {
            var dir = Path.Combine(Path.GetTempPath(), "mpvw-native-screenshot-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            MpvPlayer? player = null;
            try
            {
                File.WriteAllText(Path.Combine(dir, "mpv.conf"),
                    "vo=null\nao=null\nload-scripts=no\ninput-default-bindings=no\nosc=no\n");
                var header = System.Text.Encoding.ASCII.GetBytes("P6\n4 4\n255\n");
                var ppm = new byte[header.Length + 4 * 4 * 3];
                Buffer.BlockCopy(header, 0, ppm, 0, header.Length);
                for (var i = header.Length; i < ppm.Length; i++)
                {
                    ppm[i] = (byte)(i % 251);
                }
                var image = Path.Combine(dir, "pixel.ppm");
                File.WriteAllBytes(image, ppm);

                player = new MpvPlayer();
                player.Initialize(dir, 4, 4, 30, DisplayColorKind.SDR, 60);
                player.SetLogLevel("no");
                player.Command(new List<string> { "set", "screenshot-directory", dir });
                player.Command(new List<string> { "set", "screenshot-format", "png" });
                player.Command(new List<string> { "set", "screenshot-template", "NATIVE-SHOT-%n" });
                player.LoadFile(image, 0);

                var returnCode = -1;
                var fileName = string.Empty;
                var error = string.Empty;
                var deadline = DateTime.UtcNow.AddSeconds(8);
                while (DateTime.UtcNow < deadline)
                {
                    returnCode = player.TakeScreenshot("video", out fileName, out error);
                    if (returnCode >= 0)
                    {
                        break;
                    }
                    await Task.Delay(50);
                }

                Assert.That(returnCode, Is.GreaterThanOrEqualTo(0), error);
                Assert.That(fileName, Is.Not.Empty);
                Assert.That(File.Exists(fileName), Is.True, fileName);
                var png = File.ReadAllBytes(fileName);
                Assert.That(png.Take(8), Is.EqualTo(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }));

                player.Command(new List<string> { "set", "screenshot-template", "NATIVE-SAME" });
                var first = player.TakeScreenshot("video", out var fixedName, out var fixedError);
                Assert.That(first, Is.GreaterThanOrEqualTo(0), fixedError);
                var before = File.ReadAllBytes(fixedName);
                var second = player.TakeScreenshot("video", out var duplicateName, out var duplicateError);
                Assert.That(second, Is.LessThan(0));
                Assert.That(duplicateName, Is.Empty);
                Assert.That(duplicateError, Is.Not.Empty);
                Assert.That(File.ReadAllBytes(fixedName), Is.EqualTo(before));

                var window = player.TakeScreenshot("window", out var windowName, out var windowError);
                Assert.That(window, Is.LessThan(0));
                Assert.That(windowName, Is.Empty);
                Assert.That(windowError, Is.Not.Empty);

                Assert.That(player.TakeScreenshot("video-window", out _, out _), Is.LessThan(0));
            }
            finally
            {
                player?.Destroy();
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Test]
        public void TakeScreenshotOnDestroyedPlayerFailsWithoutThrowing()
        {
            var player = new MpvPlayer();
            var rc = player.TakeScreenshot("video", out var fileName, out var error);
            Assert.That(rc, Is.LessThan(0));
            Assert.That(fileName, Is.Empty);
            Assert.That(error, Is.Not.Empty);
        }

        private static string CreateToneWav(string path)
        {
            const int sampleRate = 8000;
            const int seconds = 2;
            var sampleCount = sampleRate * seconds;
            var dataSize = sampleCount * 2;

            using var fs = File.Create(path);
            using var writer = new BinaryWriter(fs);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            writer.Write(36 + dataSize);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            writer.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            writer.Write(16);
            writer.Write((short)1);
            writer.Write((short)1);
            writer.Write(sampleRate);
            writer.Write(sampleRate * 2);
            writer.Write((short)2);
            writer.Write((short)16);
            writer.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            writer.Write(dataSize);
            for (int i = 0; i < sampleCount; i++)
            {
                var sample = (short)(Math.Sin(2 * Math.PI * 440 * i / sampleRate) * 5000);
                writer.Write(sample);
            }
            return path;
        }

        [Test]
        public void SetLogLevelDoesNotThrow()
        {
            MpvPlayer mpvPlayer = new();
            mpvPlayer.Initialize("", 1, 1, 30, DisplayColorKind.SDR, 60);

            mpvPlayer.SetLogLevel("warn");
            mpvPlayer.SetLogLevel("no");
        }

        [Test]
        public async Task SpeedChangedFiresOnPropertySet()
        {
            MpvPlayer mpvPlayer = new();
            mpvPlayer.Initialize("", 1, 1, 30, DisplayColorKind.SDR, 60);

            var tcs = new TaskCompletionSource<double>();
            mpvPlayer.SpeedChanged += args => tcs.TrySetResult(args.Speed);

            mpvPlayer.PlaybackSpeed(1.5);
            var completed = await Task.WhenAny(tcs.Task, Task.Delay(5000));
            Assert.That(completed, Is.SameAs(tcs.Task), "SpeedChanged never fired for speed=1.5");
            Assert.That(await tcs.Task, Is.EqualTo(1.5).Within(0.01));
        }
    }
}
