using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace mpv_winui.Domains.Dlss5;

/// <summary>
/// What the host's own logs say about the effect chain, read as values.
///
/// <para>**Why the logs and not a field in the protocol.** Feature 18 is created
/// and evaluated by RenoDX inside ReShade's present hook; the host's frame loop
/// cannot see that, and asking it to would mean duplicating someone else's
/// bookkeeping. The add-ons already record exactly the two facts that matter —
/// `feature 18 created` and `inline feature 18 evaluation succeeded (count=N)` —
/// and the verdict line carries the ratio of successful evaluations to presents.
/// Reading them is what lets the card say "feature 18 ran" only when it did.</para>
///
/// <para>**Why a fresh log per session.** A log that survives the process that
/// wrote it would let a session claim an earlier session's success, which is the
/// same false-evidence shape the card exists to prevent. The session deletes the
/// logs before it starts the host.</para>
/// </summary>
internal readonly record struct Dlss5HostEvidence(
    bool DlaaReady,
    int Width,
    int Height,
    bool Feature18Created,
    int Feature18Evals,
    string NrState,
    int NrEvals,
    int NrPresents,
    bool NrActive)
{
    internal static readonly Dlss5HostEvidence Empty = new(false, 0, 0, false, 0, string.Empty, 0, 0, false);

    /// <summary>
    /// True when the effect chain has reported a created feature 18 and at least
    /// one successful evaluation of it. That is the point at which the frames
    /// coming back are RenoDX's neural output, not Feeder's pass-through.
    /// </summary>
    internal bool Feature18Ran => Feature18Created && Feature18Evals > 0;

    /// <summary>
    /// True when the last verdict line says RenoDX is still engaged. A frame
    /// that came out once is not a reason to cover the video forever: the gate
    /// that hides third-party startup UI also asks that the state is still
    /// ENGAGED when it opens.
    /// </summary>
    internal bool IsEngaged => string.Equals(NrState, "ENGAGED", StringComparison.Ordinal);

    /// <summary>
    /// A freshly recreated runtime reports feature-18 creation, feed readiness
    /// and NR-CARD active/NR pass 1 without necessarily reprinting the periodic
    /// "inline feature 18 evaluation succeeded" line. That live activation is
    /// sufficient reload evidence together with the matching shape and the
    /// presenter's real final-backbuffer check.
    /// </summary>
    internal bool RuntimeActive => DlaaReady && Feature18Created && NrActive;

    /// <summary>
    /// The one predicate shared by "verified" and TryOpenDisplayGate. Initial
    /// startup still needs a real inline evaluation; a recreated runtime may
    /// prove itself with live NR-CARD/NR-pass activity and no repeated
    /// inline-success line.
    /// </summary>
    internal bool CanDisplay => Feature18Ran || RuntimeActive;

    internal string Describe() =>
        string.Format(CultureInfo.InvariantCulture, "feature 18, {0}x{1}, evals {2}/{3}, presents {4}, NR {5}",
                      Width, Height, Feature18Evals, Math.Max(Feature18Evals, NrEvals), NrPresents,
                      (string.IsNullOrEmpty(NrState) ? "unknown" : NrState)
                      + (NrActive ? "/active" : string.Empty));
}

/// <summary>Reads <see cref="Dlss5HostEvidence"/> out of a host folder's logs.</summary>
internal static class Dlss5HostEvidenceReader
{
    internal const string ReShadeLog = "ReShade.log";
    internal const string FeederLog = "dlss5-feed.log";

    internal static Dlss5HostEvidence Read(string folder)
    {
        return ReadSnapshot(folder).Evidence;
    }

    internal readonly record struct Snapshot(Dlss5HostEvidence Evidence, int RuntimeEpoch);

    internal static Snapshot ReadSnapshot(string folder)
    {
        var reshade = ReadText(Path.Combine(folder, ReShadeLog));
        var feeder = ReadText(Path.Combine(folder, FeederLog));
        return new Snapshot(ParseLatest(reshade, feeder), RuntimeEpochOf(reshade, feeder));
    }

    /// <summary>
    /// Counts runtime birth/death markers in the append-only logs. A resize
    /// recreates the runtime and increments it, so evidence from an earlier
    /// runtime cannot be mistaken for fresh evidence even if the window goes
    /// back to its old shape before the new runtime has finished compiling.
    /// </summary>
    internal static int RuntimeEpochOf(string? reshadeLog, string? feederLog)
    {
        var epoch = 0;
        if (!string.IsNullOrEmpty(reshadeLog))
        {
            foreach (var line in reshadeLog.Split('\n'))
            {
                if (line.Contains("Destroyed runtime environment", StringComparison.Ordinal)
                    || line.Contains("Recreated runtime environment", StringComparison.Ordinal))
                {
                    epoch++;
                }
            }
        }
        if (!string.IsNullOrEmpty(feederLog))
        {
            foreach (var line in feederLog.Split('\n'))
            {
                if (line.Contains("effect runtime", StringComparison.Ordinal)
                    && line.Contains("destroyed", StringComparison.Ordinal))
                {
                    epoch++;
                }
            }
        }
        return epoch;
    }

    /// <summary>
    /// Parses only the runtime that is alive now. ReShade recreates its runtime
    /// environment when the host swap chain changes size (window resize,
    /// maximize, fullscreen or restore); the old runtime's feature-18 lines
    /// remain in the append-only logs and must not verify the new one.
    /// </summary>
    internal static Dlss5HostEvidence ParseLatest(string? reshadeLog, string? feederLog)
    {
        return Parse(TailAfterLastRuntimeReset(reshadeLog), TailAfterLastRuntimeReset(feederLog));
    }

    private static string? TailAfterLastRuntimeReset(string? log)
    {
        if (string.IsNullOrEmpty(log))
        {
            return log;
        }
        var lines = log.Split('\n');
        var cut = -1;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if ((line.Contains("Destroyed runtime environment", StringComparison.Ordinal))
                || (line.Contains("effect runtime", StringComparison.Ordinal)
                    && line.Contains("destroyed", StringComparison.Ordinal)))
            {
                cut = i;
            }
        }
        if (cut < 0)
        {
            return log;
        }
        return string.Join('\n', lines[(cut + 1)..]);
    }

    /// <summary>
    /// Parses the two logs. Kept pure so a test can pin the exact lines this
    /// machine produced in round 14-B/15 without a GPU, a host or a driver.
    /// </summary>
    internal static Dlss5HostEvidence Parse(string? reshadeLog, string? feederLog)
    {
        var evidence = Dlss5HostEvidence.Empty;
        if (!string.IsNullOrEmpty(feederLog))
        {
            var lines = feederLog.Split('\n');
            foreach (var line in lines)
            {
                var at = line.IndexOf("feature ready:", StringComparison.Ordinal);
                if (at < 0)
                {
                    continue;
                }
                var tail = line.Substring(at + "feature ready:".Length).Trim();
                var x = tail.IndexOf('x');
                if (x <= 0)
                {
                    continue;
                }
                if (int.TryParse(tail.AsSpan(0, x), NumberStyles.Integer, CultureInfo.InvariantCulture, out var width))
                {
                    var rest = tail.Substring(x + 1);
                    var space = rest.IndexOf(' ');
                    var heightText = space > 0 ? rest.Substring(0, space) : rest;
                    if (int.TryParse(heightText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var height)
                        && tail.Contains("DLAA", StringComparison.Ordinal))
                    {
                        evidence = evidence with { DlaaReady = true, Width = width, Height = height };
                    }
                }
            }
        }

        if (!string.IsNullOrEmpty(reshadeLog))
        {
            var lines = reshadeLog.Split('\n');
            foreach (var line in lines)
            {
                if (line.IndexOf("feature 18 created", StringComparison.Ordinal) >= 0)
                {
                    evidence = evidence with { Feature18Created = true };
                }

                var countAt = line.IndexOf("inline feature 18 evaluation succeeded (count=", StringComparison.Ordinal);
                if (countAt >= 0)
                {
                    var numberAt = countAt + "inline feature 18 evaluation succeeded (count=".Length;
                    var comma = line.IndexOfAny(new[] { ',', ')' }, numberAt);
                    var text = comma > numberAt ? line.Substring(numberAt, comma - numberAt) : string.Empty;
                    if (int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count))
                    {
                        evidence = evidence with { Feature18Evals = Math.Max(evidence.Feature18Evals, count) };
                    }
                }

                var verdictAt = line.IndexOf("NR-VERDICT v3 state=", StringComparison.Ordinal);
                if (verdictAt >= 0)
                {
                    var stateAt = verdictAt + "NR-VERDICT v3 state=".Length;
                    var end = stateAt;
                    while (end < line.Length && !char.IsWhiteSpace(line[end]))
                    {
                        end++;
                    }
                    var state = line.Substring(stateAt, end - stateAt);
                    evidence = evidence with
                    {
                        NrState = state,
                        NrEvals = Math.Max(evidence.NrEvals, ReadField(line, "evals=")),
                        NrPresents = Math.Max(evidence.NrPresents, ReadField(line, "presents=")),
                    };
                }

                if (line.Contains("NR-CARD v1 card=", StringComparison.Ordinal))
                {
                    if (line.Contains("card=active", StringComparison.Ordinal))
                    {
                        evidence = evidence with { NrActive = true };
                    }
                    else if (line.Contains("card=waiting_for_dlss", StringComparison.Ordinal)
                             || line.Contains("card=inactive", StringComparison.Ordinal))
                    {
                        evidence = evidence with { NrActive = false };
                    }
                }
                if (line.Contains("NR pass 1 model:", StringComparison.Ordinal))
                {
                    evidence = evidence with { NrActive = true };
                }
            }
        }

        return evidence;
    }

    private static int ReadField(string line, string key)
    {
        var at = line.IndexOf(key, StringComparison.Ordinal);
        if (at < 0)
        {
            return 0;
        }
        var start = at + key.Length;
        var end = start;
        while (end < line.Length && char.IsAsciiDigit(line[end]))
        {
            end++;
        }
        return end > start && int.TryParse(line.AsSpan(start, end - start), NumberStyles.Integer,
                                          CultureInfo.InvariantCulture, out var value)
            ? value
            : 0;
    }

    /// <summary>
    /// Reads a log a writer still holds open. ReShade and the add-ons keep their
    /// files open for the life of the process, so a reader that asked for
    /// exclusive access would never see anything.
    /// </summary>
    private static string? ReadText(string path)
    {
        try
        {
            if (!File.Exists(path))
            {
                return null;
            }
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                                              FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
