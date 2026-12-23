using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The bridge as a process: one probe invocation, or one long-lived `serve`
/// session that frames are pushed through.
///
/// <para>**Why out of process.** The kernels behind this bridge belong to
/// someone else and are allowed to be absent, crash, or reject a device. Running
/// them in the player would turn any of those into a dead window; running them
/// here turns them into a status line and a fallback, which is what the card
/// promises.</para>
///
/// <para>**Why the protocol is a line plus a payload.** The header has to be
/// readable in a log and the payload must not be copied twice, so each message
/// is one JSON line and then exactly the number of bytes it announced. A reader
/// that sees a truncated payload fails the frame instead of desynchronising the
/// stream for every frame after it.</para>
/// </summary>
internal sealed class Dlss5BridgeSession : IDisposable
{
    /// <summary>The name the bridge is deployed under, next to mpvw.exe.</summary>
    internal const string ExecutableName = "dlss5-bridge.exe";

    /// <summary>An override for tests and for a bridge kept outside the app folder.</summary>
    internal const string PathOverrideVariable = "MPVW_DLSS5_BRIDGE";

    private readonly Process _process;
    private readonly Stream _stdout;
    private readonly Stream _stdin;
    private readonly LineReader _lines;
    private readonly string _backend;
    private bool _disposed;

    private Dlss5BridgeSession(Process process, string backend)
    {
        _process = process;
        _stdout = process.StandardOutput.BaseStream;
        _stdin = process.StandardInput.BaseStream;
        _lines = new LineReader(_stdout);
        _backend = backend;
    }

    /// <summary>Which backend this session asked the bridge to run.</summary>
    internal string Backend => _backend;

    /// <summary>
    /// Where the bridge lives: the environment override first (tests point it at
    /// the build output), then the application folder, which is where the deploy
    /// puts it.
    /// </summary>
    internal static string ResolveExecutable()
    {
        var fromEnvironment = Environment.GetEnvironmentVariable(PathOverrideVariable);
        if (!string.IsNullOrWhiteSpace(fromEnvironment) && File.Exists(fromEnvironment))
        {
            return fromEnvironment;
        }

        var beside = Path.Combine(System.AppContext.BaseDirectory, ExecutableName);
        return File.Exists(beside) ? beside : string.Empty;
    }

    /// <summary>Ends a process the bridge started, whatever state it is in.</summary>
    private static void TryKill(Process? process)
    {
        try
        {
            if (process is { HasExited: false })
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception
                                       or NotSupportedException)
        {
            // Nothing left to kill, or it is already gone.
        }
    }

    /// <summary>
    /// Runs `probe` once. Never throws for a bridge that is missing or answers
    /// badly: the caller needs the fact, and the card has a line for it.
    /// </summary>
    internal static Dlss5BridgeProbe Probe(string runtimeFolder, TimeSpan timeout, out string error) =>
        Probe(runtimeFolder, timeout, out error, string.Empty);

    /// <summary>
    /// The same probe with arguments a test needs (the contract stub's core
    /// override). The player never passes any: a production probe must look at
    /// the driver's own core.
    /// </summary>
    internal static Dlss5BridgeProbe Probe(string runtimeFolder, TimeSpan timeout, out string error,
                                           string extraArguments)
    {
        error = string.Empty;
        var executable = ResolveExecutable();
        if (string.IsNullOrEmpty(executable))
        {
            error = "dlss5-bridge.exe is not deployed";
            return Dlss5BridgeProbe.Missing;
        }

        var arguments = new StringBuilder("probe");
        if (!string.IsNullOrWhiteSpace(runtimeFolder))
        {
            arguments.Append(" --runtime ").Append(Quote(runtimeFolder));
        }
        if (!string.IsNullOrWhiteSpace(extraArguments))
        {
            arguments.Append(' ').Append(extraArguments);
        }

        try
        {
            using var process = StartProcess(executable, arguments.ToString());
            var line = ReadLine(new LineReader(process.StandardOutput.BaseStream), timeout);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                TryKill(process);
                error = "the probe did not exit in time";
                return Dlss5BridgeProbe.Missing;
            }
            if (string.IsNullOrEmpty(line))
            {
                error = $"the probe exited with code {process.ExitCode} and printed nothing";
                return Dlss5BridgeProbe.Missing;
            }
            return Dlss5BridgeSupport.Parse(line);
        }
        catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            error = ex.Message;
            return Dlss5BridgeProbe.Missing;
        }
    }

    /// <summary>
    /// Opens a `serve` session. The ready line carries the adapter the bridge
    /// actually opened, so a failure to create a device is a start failure with
    /// its own message rather than a frame that never comes back.
    /// </summary>
    internal static Dlss5BridgeSession? Start(string runtimeFolder, int strength, TimeSpan timeout,
                                              out string error, string backend = "fixture")
    {
        error = string.Empty;
        var executable = ResolveExecutable();
        if (string.IsNullOrEmpty(executable))
        {
            error = "dlss5-bridge.exe is not deployed";
            return null;
        }

        var arguments = new StringBuilder("serve");
        arguments.Append(" --backend ").Append(backend);
        arguments.Append(" --strength ").Append(Dlss5BridgeSupport.ClampStrength(strength));
        if (!string.IsNullOrWhiteSpace(runtimeFolder))
        {
            arguments.Append(" --runtime ").Append(Quote(runtimeFolder));
        }

        Process? process = null;
        try
        {
            process = StartProcess(executable, arguments.ToString());
            var line = ReadLine(new LineReader(process.StandardOutput.BaseStream), timeout);
            if (string.IsNullOrEmpty(line))
            {
                error = "the bridge closed its output before sending a ready line";
                TryKill(process);
                process.Dispose();
                return null;
            }
            using var document = JsonDocument.Parse(line);
            var root = document.RootElement;
            var ok = root.TryGetProperty("ok", out var okValue)
                && okValue.ValueKind == JsonValueKind.True;
            var announced = root.TryGetProperty("backend", out var backendValue)
                && backendValue.ValueKind == JsonValueKind.String
                    ? backendValue.GetString() ?? string.Empty
                    : string.Empty;
            if (!ok)
            {
                error = root.TryGetProperty("error", out var errorValue)
                    && errorValue.ValueKind == JsonValueKind.String
                        ? errorValue.GetString() ?? "the bridge refused to start"
                        : "the bridge refused to start";
                TryKill(process);
                process.Dispose();
                return null;
            }
            if (!string.Equals(announced, backend, StringComparison.Ordinal))
            {
                // The bridge must not answer an NGX request with the fixture
                // backend. If the versions ever drift, this is a refusal rather
                // than a frame labelled with the wrong name.
                error = $"the bridge announced the '{announced}' backend for a '{backend}' request";
                TryKill(process);
                process.Dispose();
                return null;
            }

            return new Dlss5BridgeSession(process, announced);
        }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            error = ex.Message;
            if (process is not null)
            {
                TryKill(process);
                process.Dispose();
            }
            return null;
        }
    }

    /// <summary>
    /// Pushes one tightly packed BGRA frame and waits for the processed one.
    /// Returns false with <paramref name="error"/> set for every failure, so the
    /// caller's fallback is one branch rather than a guess.
    /// </summary>
    internal bool TryProcess(byte[] frame, int width, int height, TimeSpan timeout,
                             out byte[] output, out double gpuMilliseconds, out string error)
    {
        output = Array.Empty<byte>();
        gpuMilliseconds = 0;
        error = string.Empty;

        if (_disposed)
        {
            error = "the session is closed";
            return false;
        }
        if (frame.Length != width * height * 4)
        {
            error = "frame is not width*height*4 BGRA";
            return false;
        }

        try
        {
            var header = string.Format(
                System.Globalization.CultureInfo.InvariantCulture,
                "{{\"cmd\":\"frame\",\"w\":{0},\"h\":{1},\"pitch\":{2},\"bytes\":{3}}}",
                width, height, width * 4, frame.Length);
            WriteLine(header);
            _stdin.Write(frame, 0, frame.Length);
            _stdin.Flush();

            var responseLine = ReadLine(_lines, timeout);
            if (string.IsNullOrEmpty(responseLine))
            {
                error = "the bridge stopped answering";
                return false;
            }

            using var document = JsonDocument.Parse(responseLine);
            var root = document.RootElement;
            var ok = root.TryGetProperty("ok", out var okValue) && okValue.ValueKind == JsonValueKind.True;
            if (!ok)
            {
                error = root.TryGetProperty("error", out var errorValue)
                    && errorValue.ValueKind == JsonValueKind.String
                        ? errorValue.GetString() ?? "the bridge rejected the frame"
                        : "the bridge rejected the frame";
                return false;
            }

            if (string.Equals(_backend, "ngx", StringComparison.Ordinal))
            {
                if (root.TryGetProperty("backend", out var backendValue)
                    && backendValue.ValueKind == JsonValueKind.String
                    && !string.Equals(backendValue.GetString(), "ngx", StringComparison.Ordinal))
                {
                    error = "the bridge answered an NGX frame with another backend";
                    return false;
                }
                if (root.TryGetProperty("feature", out var featureValue)
                    && featureValue.TryGetInt32(out var feature)
                    && feature != 18)
                {
                    error = $"the bridge answered feature {feature}, not feature 18";
                    return false;
                }
            }

            var bytes = root.TryGetProperty("bytes", out var bytesValue) && bytesValue.TryGetInt32(out var announced)
                ? announced
                : 0;
            var outWidth = root.TryGetProperty("w", out var widthValue) && widthValue.TryGetInt32(out var w) ? w : 0;
            var outHeight = root.TryGetProperty("h", out var heightValue) && heightValue.TryGetInt32(out var h) ? h : 0;
            if (bytes <= 0 || outWidth <= 0 || outHeight <= 0 || bytes != outWidth * outHeight * 4)
            {
                error = "the bridge announced an inconsistent frame";
                return false;
            }

            var buffer = new byte[bytes];
            var read = 0;
            while (read < bytes)
            {
                var got = ReadWithTimeout(_stdout, buffer, read, bytes - read, timeout);
                if (got <= 0)
                {
                    error = "the frame payload was truncated";
                    return false;
                }
                read += got;
            }

            gpuMilliseconds = root.TryGetProperty("gpu_ms", out var gpuValue)
                && gpuValue.ValueKind == JsonValueKind.Number
                && gpuValue.TryGetDouble(out var gpu)
                    ? gpu
                    : 0;

            output = buffer;
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or ObjectDisposedException)
        {
            error = ex.Message;
            return false;
        }
    }

    /// <summary>Changes the strength on the live session, so a slider does not restart the device.</summary>
    internal bool TrySetStrength(int strength, out string error)
    {
        error = string.Empty;
        if (_disposed)
        {
            error = "the session is closed";
            return false;
        }

        try
        {
            WriteLine("{\"cmd\":\"config\",\"strength\":" + Dlss5BridgeSupport.ClampStrength(strength) + "}");
            var line = ReadLine(_lines, TimeSpan.FromSeconds(5));
            if (string.IsNullOrEmpty(line))
            {
                error = "the bridge stopped answering";
                return false;
            }
            return line.Contains("\"ok\":true", StringComparison.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException)
        {
            error = ex.Message;
            return false;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            if (!_process.HasExited)
            {
                WriteLine("{\"cmd\":\"quit\"}");
                if (!_process.WaitForExit(1500))
                {
                    TryKill(_process);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException or ObjectDisposedException)
        {
            TryKill(_process);
        }
        finally
        {
            _process.Dispose();
        }
    }

    private static Process StartProcess(string executable, string arguments) =>
        Process.Start(new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        }) ?? throw new InvalidOperationException("the bridge process did not start");

    private static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";

    /// <summary>One JSON line to the bridge, LF-terminated, UTF-8, no BOM.</summary>
    private void WriteLine(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        _stdin.Write(bytes, 0, bytes.Length);
        _stdin.Flush();
    }

    /// <summary>
    /// Reads one LF-terminated line, or an empty string on timeout or EOF.
    ///
    /// <para>Bytes are accumulated and decoded once, at the end. Casting each
    /// byte to a char would corrupt every non-ASCII path the probe echoes back
    /// -- the runtime folder is a Windows path and the user's own -- and the
    /// result would be a JSON parse error rather than a wrong path.</para>
    /// </summary>
    private static string ReadLine(LineReader reader, TimeSpan timeout)
    {
        var buffer = new System.Collections.Generic.List<byte>(256);
        var deadline = DateTime.UtcNow + timeout;
        while (DateTime.UtcNow < deadline)
        {
            var status = reader.ReadByte(TimeSpan.FromMilliseconds(250), out var value);
            if (status == LineReader.ReadStatus.Pending)
            {
                continue;
            }
            if (status == LineReader.ReadStatus.EndOfStream)
            {
                return buffer.Count == 0 ? string.Empty : Encoding.UTF8.GetString(buffer.ToArray());
            }
            if (value == (byte)'\n')
            {
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
            if (value != (byte)'\r')
            {
                buffer.Add(value);
            }
            if (buffer.Count > 64 * 1024)
            {
                // A bridge that never sends a newline is not answering; returning
                // the fragment lets the caller's parser reject it with a message.
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }
        return string.Empty;
    }

    /// <summary>
    /// One-byte reader that never abandons a read in flight.
    ///
    /// <para>**Why this type exists.** The first version waited 250 ms on
    /// <c>ReadAsync</c> and, on timeout, started another read. The abandoned
    /// read had already consumed a byte, so the next one began at the second
    /// character of the ready line: the JSON started at <c>"ready":</c> and
    /// failed to parse with a message that pointed at the parser instead of at
    /// the reader. Keeping the pending task and re-waiting it is the fix, and
    /// the failure it prevents is silent data loss rather than a hang.</para>
    /// </summary>
    private sealed class LineReader
    {
        internal enum ReadStatus
        {
            Byte,
            Pending,
            EndOfStream,
        }

        private readonly Stream _stream;
        private readonly byte[] _byte = new byte[1];
        private Task<int>? _pending;

        internal LineReader(Stream stream) => _stream = stream;

        internal ReadStatus ReadByte(TimeSpan timeout, out byte value)
        {
            value = 0;
            _pending ??= _stream.ReadAsync(_byte.AsMemory(0, 1)).AsTask();
            if (!_pending.IsCompleted && !_pending.Wait(timeout))
            {
                return ReadStatus.Pending;
            }

            int got;
            try
            {
                got = _pending.Result;
            }
            catch (AggregateException ex) when (ex.InnerException is IOException or ObjectDisposedException)
            {
                _pending = null;
                return ReadStatus.EndOfStream;
            }

            _pending = null;
            if (got <= 0)
            {
                return ReadStatus.EndOfStream;
            }
            value = _byte[0];
            return ReadStatus.Byte;
        }
    }

    /// <summary>
    /// Reads up to `count` bytes with a deadline.
    ///
    /// <para>The read goes through the async API and is waited on with a
    /// timeout because a synchronous read on a redirected pipe blocks until the
    /// other side writes: a bridge that hangs would hang the caller with it, and
    /// "the preview stops responding" is exactly the failure this class exists to
    /// keep out of the player. A timed-out read is terminal -- the caller drops
    /// the session rather than reading from a stream with a read still in
    /// flight.</para>
    /// </summary>
    private static int ReadWithTimeout(Stream stream, byte[] buffer, int offset, int count, TimeSpan timeout)
    {
        var read = stream.ReadAsync(buffer.AsMemory(offset, count)).AsTask();
        try
        {
            if (!read.Wait(timeout))
            {
                return -1;
            }
            return read.Result;
        }
        catch (AggregateException ex) when (ex.InnerException is IOException or ObjectDisposedException)
        {
            return 0;
        }
    }
}
