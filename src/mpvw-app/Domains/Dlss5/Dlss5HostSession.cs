using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// The host as a process: one probe run, or one long-lived session that frames
/// are pushed through.
///
/// <para>**Why the same shape as the bridge it replaces.** One JSON line, then
/// exactly the number of bytes that line announced, both ways. A truncated
/// payload fails that frame instead of desynchronising every frame after it, and
/// a bridge that stops answering becomes a status line rather than a hang. The
/// difference is what runs on the other side: a process that owns a ReShade
/// swap chain, not a bridge that called NGX itself.</para>
///
/// <para>**Why there is no queue.** One frame is in flight at a time. A queue of
/// frames would grow without bound whenever the host is slower than the player,
/// and a frame from before a seek would be shown after it. The caller drops what
/// it cannot process and asks for the next one.</para>
/// </summary>
internal sealed class Dlss5HostSession : IDisposable
{
    private readonly Process _process;
    private readonly Stream _stdout;
    private readonly Stream _stdin;
    private readonly LineReader _lines;
    private readonly string _folder;
    private readonly bool _hdr;
    private bool _disposed;

    private byte[] _receive = Array.Empty<byte>();

    private Dlss5HostSession(Process process, string folder, bool hdr)
    {
        _process = process;
        _folder = folder;
        _hdr = hdr;
        _stdout = process.StandardOutput.BaseStream;
        _stdin = process.StandardInput.BaseStream;
        _lines = new LineReader(_stdout);
    }

    /// <summary>The folder the frames go through, which is also where the logs land.</summary>
    internal string Folder => _folder;

    /// <summary>What the host reported about itself on the ready line.</summary>
    internal Dlss5HostReady Ready { get; private set; } = new(string.Empty, 0, 0);

    /// <summary>One frame's timing and count, from the host's own clock.</summary>
    internal readonly record struct FrameResult(int Width, int Height, int PresentCount,
                                               double UploadMs, double PresentMs, double ReadMs);

    /// <summary>The ready line, as values.</summary>
    internal sealed record Dlss5HostReady(string Adapter, int MaxWidth, int MaxHeight);

    /// <summary>True when the session is alive and the last frame was accepted.</summary>
    internal bool IsAlive => !_disposed && _process is { HasExited: false };

    /// <summary>
    /// Runs `dlss5-host.exe --probe`: the host creates its device, reports the
    /// adapter it opened and whether its own nvngx files carry the entry points,
    /// and exits. Nothing is presented, so this is not a frame and not evidence
    /// of one.
    /// </summary>
    internal static Dlss5HostFolder.HostProbeLine? RunProbe(string folder, TimeSpan timeout, out string error)
    {
        error = string.Empty;
        var executable = Dlss5HostFolder.ExecutablePath(folder);
        if (!File.Exists(executable))
        {
            error = "dlss5-host.exe is not deployed";
            return null;
        }

        try
        {
            using var process = StartProcess(executable, folder, "--probe");
            var line = ReadLine(new LineReader(process.StandardOutput.BaseStream), timeout);
            if (!process.WaitForExit((int)timeout.TotalMilliseconds))
            {
                TryKill(process);
                error = "the probe did not exit in time";
                return null;
            }
            var parsed = Dlss5HostFolder.ParseProbeLine(line);
            if (parsed is null)
            {
                error = string.IsNullOrEmpty(line)
                    ? $"the probe exited with code {process.ExitCode} and printed nothing"
                    : $"the probe did not answer with a ready line: {line}";
            }
            return parsed;
        }
        catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException
                                       or System.ComponentModel.Win32Exception)
        {
            error = ex.Message;
            return null;
        }
    }

    /// <summary>
    /// Opens a session. The ready line carries the adapter the host actually
    /// opened, so a device that was refused is a start failure with its own
    /// message instead of a frame that never comes back.
    /// </summary>
    internal static Dlss5HostSession? Start(string folder, TimeSpan timeout, out string error) =>
        Start(folder, timeout, hdr: false, out error);

    /// <summary>Opens a session in the same colour domain the player captured.</summary>
    internal static Dlss5HostSession? Start(string folder, TimeSpan timeout, bool hdr, out string error)
    {
        error = string.Empty;
        var executable = Dlss5HostFolder.ExecutablePath(folder);
        if (!File.Exists(executable))
        {
            error = "dlss5-host.exe is not deployed";
            return null;
        }

        // The add-ons append to their own logs and ReShade rewrites its ini on
        // first run; starting from an empty log is what makes this session's
        // evidence this session's. Failures are ignored: a log another process
        // holds is not a reason to refuse to start.
        ClearLogs(folder);

        Process? process = null;
        try
        {
            process = StartProcess(executable, folder,
                                   "--max-width 1920 --max-height 1080" + (hdr ? " --hdr" : string.Empty));
            var line = ReadLine(new LineReader(process.StandardOutput.BaseStream), timeout);
            if (string.IsNullOrEmpty(line))
            {
                error = "the host closed its output before sending a ready line";
                TryKill(process);
                process.Dispose();
                return null;
            }

            var ok = false;
            var adapter = string.Empty;
            var maxWidth = 0;
            var maxHeight = 0;
            try
            {
                using var document = JsonDocument.Parse(line);
                var root = document.RootElement;
                ok = root.TryGetProperty("ok", out var okValue) && okValue.ValueKind == JsonValueKind.True;
                if (root.TryGetProperty("adapter", out var adapterValue) && adapterValue.ValueKind == JsonValueKind.String)
                {
                    adapter = adapterValue.GetString() ?? string.Empty;
                }
                if (root.TryGetProperty("max_w", out var widthValue) && widthValue.TryGetInt32(out var width))
                {
                    maxWidth = width;
                }
                if (root.TryGetProperty("max_h", out var heightValue) && heightValue.TryGetInt32(out var height))
                {
                    maxHeight = height;
                }
            }
            catch (JsonException)
            {
                ok = false;
            }

            if (!ok)
            {
                error = "the host refused to start";
                TryKill(process);
                process.Dispose();
                return null;
            }

            return new Dlss5HostSession(process, folder, hdr) { Ready = new Dlss5HostReady(adapter, maxWidth, maxHeight) };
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
    /// The returned pixels are the buffer the host read back <em>after</em> its
    /// swap chain present, so they are what ReShade, Feeder and RenoDX did to
    /// the frame, not the frame that was uploaded.
    /// </summary>
    internal bool TryProcess(byte[] frame, int width, int height, TimeSpan timeout,
                             out byte[] output, out FrameResult result, out string error,
                             bool hdr = false)
    {
        output = Array.Empty<byte>();
        result = default;
        error = string.Empty;

        if (_disposed)
        {
            error = "the session is closed";
            return false;
        }
        if (frame is null || width <= 0 || height <= 0 || frame.Length != width * height * 4)
        {
            error = "frame is not width*height*4 BGRA";
            return false;
        }

        try
        {
            if (hdr != _hdr)
            {
                error = "the session and the frame disagree about HDR";
                return false;
            }

            var header = string.Format(
                CultureInfo.InvariantCulture,
                "{{\"cmd\":\"frame\",\"w\":{0},\"h\":{1},\"pitch\":{2},\"bytes\":{3},\"hdr\":{4}}}",
                width, height, width * 4, frame.Length, hdr ? 1 : 0);
            WriteLine(header);
            _stdin.Write(frame, 0, frame.Length);
            _stdin.Flush();

            var responseLine = ReadLine(_lines, timeout);
            if (string.IsNullOrEmpty(responseLine))
            {
                error = "the host stopped answering";
                return false;
            }

            int outWidth;
            int outHeight;
            int bytes;
            int presents;
            double uploadMs;
            double presentMs;
            double readMs;
            using (var document = JsonDocument.Parse(responseLine))
            {
                var root = document.RootElement;
                if (!(root.TryGetProperty("ok", out var okValue) && okValue.ValueKind == JsonValueKind.True))
                {
                    error = root.TryGetProperty("error", out var errorValue) && errorValue.ValueKind == JsonValueKind.String
                        ? errorValue.GetString() ?? "the host rejected the frame"
                        : "the host rejected the frame";
                    return false;
                }
                outWidth = ReadInt(root, "w");
                outHeight = ReadInt(root, "h");
                bytes = ReadInt(root, "bytes");
                presents = ReadInt(root, "present");
                uploadMs = ReadDouble(root, "in_ms");
                presentMs = ReadDouble(root, "present_ms");
                readMs = ReadDouble(root, "read_ms");
            }

            if (bytes <= 0 || outWidth <= 0 || outHeight <= 0 || bytes != outWidth * outHeight * 4)
            {
                error = "the host announced an inconsistent frame";
                return false;
            }

            if (_receive.Length != bytes)
            {
                _receive = new byte[bytes];
            }

            var read = 0;
            while (read < bytes)
            {
                var got = ReadWithTimeout(_stdout, _receive, read, bytes - read, timeout);
                if (got <= 0)
                {
                    error = "the frame payload was truncated";
                    return false;
                }
                read += got;
            }

            output = _receive;
            result = new FrameResult(outWidth, outHeight, presents, uploadMs, presentMs, readMs);
            return true;
        }
        catch (Exception ex) when (ex is IOException or JsonException or ObjectDisposedException)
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
                if (!_process.WaitForExit(2000))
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

    /// <summary>Deletes this host folder's own logs, so evidence cannot be a leftover of another run.</summary>
    private static void ClearLogs(string folder)
    {
        foreach (var name in new[] { "ReShade.log", "dlss5-feed.log", "RenoDX-DLSS5-crash.log" })
        {
            try
            {
                var path = Path.Combine(folder, name);
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // A log held open by something else is not a reason to fail the start.
            }
        }
    }

    private static int ReadInt(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetInt32(out var number)
                ? number
                : 0;

    private static double ReadDouble(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out var number)
                ? number
                : 0;

    private static Process StartProcess(string executable, string workingDirectory, string arguments) =>
        Process.Start(new ProcessStartInfo(executable, arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
        }) ?? throw new InvalidOperationException("the host process did not start");

    /// <summary>Ends a process this class started, whatever state it is in.</summary>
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

    /// <summary>One JSON line to the host, LF-terminated, UTF-8, no BOM.</summary>
    private void WriteLine(string line)
    {
        var bytes = Encoding.UTF8.GetBytes(line + "\n");
        _stdin.Write(bytes, 0, bytes.Length);
        _stdin.Flush();
    }

    /// <summary>Reads one LF-terminated line, or an empty string on timeout or EOF.</summary>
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
                return Encoding.UTF8.GetString(buffer.ToArray());
            }
        }
        return string.Empty;
    }

    /// <summary>Reads with a deadline; a timed-out read is terminal for the caller.</summary>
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

    /// <summary>
    /// One-byte reader that never abandons a read in flight: a pending read that
    /// is dropped would consume a byte and shift every line after it.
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
}
