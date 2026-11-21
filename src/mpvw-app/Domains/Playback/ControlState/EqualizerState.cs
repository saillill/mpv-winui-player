using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The equalizer as it exists in mpv's one <c>af</c> filter graph.
///
/// <para>The quick panel and the bar equalizer both edit this state. Keeping
/// the parse/compose pair pure prevents either surface from inventing a flat
/// curve when the live graph says otherwise.</para>
/// </summary>
internal sealed class EqualizerState
{
    private const string Label = "@mpvw-eq:";
    private static readonly int[] Frequencies = [31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000];
    private static readonly Regex SuperEqualizerPattern = new(
        @"^(?:volume=[+\-]?[0-9]+(?:\.[0-9]+)?dB,)?superequalizer@eq:(?<gains>[0-9.:+\-]+)$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex PreampPattern = new(
        @"(?<![A-Za-z])volume=(?<db>[+\-]?[0-9]+(?:\.[0-9]+)?)dB",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private static readonly Regex BandPattern = new(
        @"^equalizer=f=(?<frequency>[0-9]+):t=o:w=1:g=(?<gain>[+\-]?[0-9]+(?:\.[0-9]+)?)$",
        RegexOptions.CultureInvariant);

    public static readonly double[] FlatGains = [0, 0, 0, 0, 0, 0, 0, 0, 0, 0];

    internal EqualizerState(double preamp, IReadOnlyList<double> gains, bool foundFilter = true)
    {
        Preamp = preamp;
        Gains = gains;
        FoundFilter = foundFilter;
    }

    public double Preamp { get; }

    public IReadOnlyList<double> Gains { get; }

    /// <summary>False when the graph exists but carries no superequalizer.</summary>
    public bool FoundFilter { get; }

    public static EqualizerState Flat { get; } = new(
        QuickControlDefaults.EqualizerPreamp,
        FlatGains,
        foundFilter: false);

    public static EqualizerState Parse(string? af)
    {
        if (string.IsNullOrWhiteSpace(af))
        {
            return Flat;
        }

        var managed = MpvFilterChain.Split(af).FirstOrDefault(OwnsFilter);
        if (managed?.StartsWith($"{Label}!", StringComparison.Ordinal) == true)
        {
            return Flat;
        }
        var graph = managed is not null ? MpvFilterChain.Graph(managed) : af;
        var filter = SuperEqualizerPattern.Match(graph);
        var gains = (double[])FlatGains.Clone();
        var found = filter.Success;
        if (filter.Success)
        {
            var rawGains = filter.Groups["gains"].Value.Split(':');
            for (var i = 0; i < Math.Min(gains.Length, rawGains.Length); i++)
            {
                var result = ControlValueCodec.ReadDouble(rawGains[i]);
                if (result.IsKnown)
                {
                    gains[i] = result.Value;
                }
            }
        }
        else
        {
            foreach (var segment in graph.Split(','))
            {
                var band = BandPattern.Match(segment);
                if (band.Success && int.TryParse(band.Groups["frequency"].Value, out var frequency)
                    && Array.IndexOf(Frequencies, frequency) is var index && index >= 0)
                {
                    var result = ControlValueCodec.ReadDouble(band.Groups["gain"].Value);
                    if (result.IsKnown)
                    {
                        gains[index] = result.Value;
                        found = true;
                    }
                }
            }
        }

        if (!found && managed is null)
        {
            return Flat;
        }

        var preampMatch = PreampPattern.Match(graph);
        var preamp = preampMatch.Success
            && double.TryParse(
                preampMatch.Groups["db"].Value,
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out var parsedPreamp)
            ? parsedPreamp
            : QuickControlDefaults.EqualizerPreamp;

        return new EqualizerState(preamp, gains, foundFilter: true);
    }

    public string Compose()
    {
        var bands = string.Join(",", Frequencies.Select((frequency, index) =>
            $"equalizer=f={frequency}:t=o:w=1:g={ControlValueCodec.FormatDouble(Gains[index])}"));
        return Math.Abs(Preamp) < 0.05
            ? bands
            : $"volume={ControlValueCodec.FormatDouble(Preamp)}dB,{bands}";
    }

    public static string UpdateChain(string live, EqualizerState? state)
    {
        var filters = MpvFilterChain.Split(live).Where(filter => filter.Length > 0).ToList();
        var index = filters.FindIndex(OwnsFilter);
        filters.RemoveAll(OwnsFilter);
        if (state is not null)
        {
            filters.Insert(index < 0 ? filters.Count : index, $"{Label}lavfi=[{state.Compose()}]");
        }
        return string.Join(",", filters);
    }

    private static bool OwnsFilter(string filter) =>
        filter.StartsWith(Label, StringComparison.Ordinal)
        || (filter.StartsWith("lavfi=", StringComparison.Ordinal)
            && SuperEqualizerPattern.IsMatch(MpvFilterChain.Graph(filter)));

    public bool GainsEqual(IReadOnlyList<double> other)
    {
        if (other.Count != Gains.Count)
        {
            return false;
        }

        for (var i = 0; i < Gains.Count; i++)
        {
            if (Math.Abs(Gains[i] - other[i]) > 0.001)
            {
                return false;
            }
        }

        return true;
    }
}
