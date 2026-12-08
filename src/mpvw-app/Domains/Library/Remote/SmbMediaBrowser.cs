using System;
using System.Collections.Generic;
using System.IO;
using System.Security;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Library.Remote;

/// <summary>
/// Reads a UNC share the way Explorer does: with the Windows logon session, no
/// credentials of its own, no drive mapping and no child process.
///
/// <para><b>Why no credentials.</b> A stored password would have to live in the
/// configuration file, the log or the process command line - three places this
/// feature must not put one. The Windows redirector already holds whatever
/// session the person established by opening the share; reusing it is both the
/// smallest surface and the only one that still works when the share is joined to
/// a domain.</para>
///
/// <para><b>The deadline covers the wait, not the I/O.</b> SMB enumeration is
/// blocking, unmanaged I/O: there is no cancellation token that reaches into it.
/// So the caller's deadline releases the CALLER - the UI moves on and reports
/// "no answer" - while the enumeration thread finishes in its own time and gives
/// its slot back then. That is why
/// <see cref="MaxConcurrentOperations"/> exists: a share that hangs must not be
/// able to start an unbounded number of further attempts behind it.</para>
///
/// <para><b>Concurrency, and why 2.</b> The scan runs one source at a time anyway
/// (the page starts them together, they queue here), and two is enough that a
/// healthy share does not wait behind a slow one; a larger cap would multiply the
/// threads a single dead host can hold hostage. Every start goes through one
/// semaphore, so the number of live enumerations on the machine - not per page,
/// not per section - is that cap.</para>
/// </summary>
internal static class SmbMediaBrowser
{
    /// <summary>
    /// How many UNC enumerations may be in flight at once, machine-wide.
    ///
    /// <para>Read by the settings surface and by the tests rather than being a
    /// literal at the semaphore, so the number has one definition. Raising it
    /// raises the worst case for a host that never answers: each hung share keeps
    /// a pool thread until the redirector gives up.</para>
    /// </summary>
    internal const int MaxConcurrentOperations = 2;

    /// <summary>
    /// How long a "test connection" may take before it reports no answer.
    ///
    /// <para>Shorter than a full scan's deadline on purpose: a probe asks for one
    /// entry, so a share that cannot answer that in six seconds is not slow, it is
    /// not there. One definition, read by the dialog that shows the result.</para>
    /// </summary>
    internal static readonly TimeSpan ProbeTimeout = TimeSpan.FromSeconds(6);

    private static readonly SemaphoreSlim Gate = new(MaxConcurrentOperations, MaxConcurrentOperations);

    /// <summary>
    /// Lists every media-looking file under <paramref name="root"/>.
    ///
    /// <para>Recursive, because a media folder is normally organised one folder per
    /// album or series; a non-recursive scan would show only the handful of files
    /// at the top. The enumeration skips hidden, system and reparse-point entries,
    /// the same three the local scan skips, so an SMB source and a local folder
    /// show the same files.</para>
    ///
    /// <para>Throws <see cref="OperationCanceledException"/> when
    /// <paramref name="token"/> is cancelled - that is the caller withdrawing, and
    /// the caller decides what it means. Everything the file system does wrong is
    /// reported as a status instead.</para>
    /// </summary>
    internal static async Task<SmbScanResult> ScanAsync(
        string? root,
        bool recursive,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(root) || !RemoteMediaSource.TryNormalizeUnc(root, out var unc))
            return SmbScanResult.Unavailable();

        if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
            return SmbScanResult.TimedOut();

        // One deadline covers both the queue wait for a slot and the scan itself:
        // a share that is unreachable must not cost the caller the wait plus the
        // timeout, and the caller is told "no answer" either way.
        using var deadline = new CancellationTokenSource();
        deadline.CancelAfter(timeout);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var scanToken = linked.Token;

        var scanTask = Task.Run(
            async () =>
            {
                // The slot is taken inside the task, so a queued attempt that the
                // caller abandons never occupies one.
                await Gate.WaitAsync(scanToken).ConfigureAwait(false);

                try
                {
                    return ScanCore(unc, recursive, scanToken);
                }
                finally
                {
                    // Held until the blocking enumeration really ends, which can be
                    // after the caller has already been told it timed out.
                    Gate.Release();
                }
            },
            CancellationToken.None);

        try
        {
            // WaitAsync lets the caller leave on time; see the class comment.
            return await scanTask.WaitAsync(scanToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Observe(scanTask);
            throw;
        }
        catch (OperationCanceledException)
        {
            Observe(scanTask);

            return SmbScanResult.TimedOut();
        }
        catch (UnauthorizedAccessException)
        {
            return SmbScanResult.Denied();
        }
        catch (Exception ex) when (ex is IOException or SecurityException or DirectoryNotFoundException)
        {
            return SmbScanResult.Unavailable();
        }
    }

    /// <summary>
    /// Answers "can this root be read right now?" without listing it.
    ///
    /// <para>Takes the first entry and stops, so a share holding fifty thousand
    /// files costs one round trip. An empty share answers <see cref="SmbScanStatus.Available"/>:
    /// the share is there and readable, it simply holds nothing - which is a
    /// different answer from "cannot reach it" and gets a different sentence.</para>
    /// </summary>
    internal static async Task<SmbScanResult> ProbeAsync(
        string? root,
        TimeSpan timeout,
        CancellationToken token = default)
    {
        if (string.IsNullOrWhiteSpace(root) || !RemoteMediaSource.TryNormalizeUnc(root, out var unc))
            return SmbScanResult.Unavailable();

        if (timeout <= TimeSpan.Zero && timeout != Timeout.InfiniteTimeSpan)
            return SmbScanResult.TimedOut();

        using var deadline = new CancellationTokenSource();
        deadline.CancelAfter(timeout);

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token, deadline.Token);
        var probeToken = linked.Token;

        var probeTask = Task.Run(
            async () =>
            {
                await Gate.WaitAsync(probeToken).ConfigureAwait(false);

                try
                {
                    return ProbeCore(unc, probeToken);
                }
                finally
                {
                    Gate.Release();
                }
            },
            CancellationToken.None);

        try
        {
            return await probeTask.WaitAsync(probeToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            Observe(probeTask);
            throw;
        }
        catch (OperationCanceledException)
        {
            Observe(probeTask);

            return SmbScanResult.TimedOut();
        }
        catch (UnauthorizedAccessException)
        {
            return SmbScanResult.Denied();
        }
        catch (Exception ex) when (ex is IOException or SecurityException or DirectoryNotFoundException)
        {
            return SmbScanResult.Unavailable();
        }
    }

    private static SmbScanResult ProbeCore(string root, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = false,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.None,
            ReturnSpecialDirectories = false,
        };

        try
        {
            using var entries = Directory.EnumerateFileSystemEntries(root, "*", options).GetEnumerator();

            token.ThrowIfCancellationRequested();

            // One item is the whole answer; the enumerator is disposed here rather
            // than drained.
            _ = entries.MoveNext();

            return SmbScanResult.Ok([]);
        }
        catch (UnauthorizedAccessException)
        {
            return SmbScanResult.Denied();
        }
        catch (Exception ex) when (ex is IOException or SecurityException or ArgumentException or NotSupportedException)
        {
            return SmbScanResult.Unavailable();
        }
    }

    private static SmbScanResult ScanCore(string root, bool recursive, CancellationToken token)
    {
        var options = new EnumerationOptions
        {
            RecurseSubdirectories = recursive,
            IgnoreInaccessible = false,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
            ReturnSpecialDirectories = false,
        };

        var paths = new List<string>();

        try
        {
            foreach (var path in Directory.EnumerateFiles(root, "*", options))
            {
                token.ThrowIfCancellationRequested();
                paths.Add(path);
            }
        }
        catch (UnauthorizedAccessException)
        {
            return SmbScanResult.Denied();
        }
        catch (Exception ex) when (ex is IOException or SecurityException or ArgumentException or NotSupportedException)
        {
            return SmbScanResult.Unavailable();
        }

        return SmbScanResult.Ok(paths);
    }

    /// <summary>
    /// Attaches a continuation so an abandoned attempt's exception is not left
    /// unobserved. Nothing is done with it: the caller has already been told the
    /// attempt timed out or was withdrawn.
    /// </summary>
    private static void Observe(Task task) => _ = task.ContinueWith(
        static t => _ = t.Exception,
        CancellationToken.None,
        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
        TaskScheduler.Default);
}
