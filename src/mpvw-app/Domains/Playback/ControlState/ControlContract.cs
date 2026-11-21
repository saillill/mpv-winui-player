using System;
using System.Globalization;

namespace mpv_winui.Domains.Playback;

/// <summary>Which lifetime a control edits.</summary>
internal enum ControlScope
{
    CurrentFile,
    PlaybackSession,
    Default,
}

/// <summary>Where the displayed value comes from.</summary>
internal enum ControlSource
{
    MpvProperty,
    AppSetting,
    Composite,
}

/// <summary>
/// A value read from the live player.
///
/// <para>Unknown is a real state. An empty mpv property is not permission to
/// show zero, a minimum, or the first choice in a list.</para>
/// </summary>
internal readonly record struct FieldReadResult<T>(
    bool IsKnown,
    T Value,
    string? UnknownReason)
{
    public static FieldReadResult<T> Known(T value) => new(true, value, null);

    public static FieldReadResult<T> Unknown(string reason) =>
        new(false, default!, reason);

    public FieldReadResult<TResult> Select<TResult>(Func<T, TResult> map) =>
        IsKnown ? FieldReadResult<TResult>.Known(map(Value))
            : FieldReadResult<TResult>.Unknown(UnknownReason ?? "property unavailable");
}

/// <summary>Contract shared by current-session controls and settings adapters.</summary>
internal sealed record ControlDescriptor<T>(
    string Key,
    ControlScope Scope,
    ControlSource Source,
    Func<FieldReadResult<T>> ReadCurrent,
    FieldReadResult<T> NeutralValue,
    Func<FieldReadResult<T>> ReadDefault,
    Action<T> SetCommand,
    bool IsAdvanced,
    Func<bool> IsMpvConfManaged)
{
    public FieldReadResult<T> CurrentValue => ReadCurrent();
    public FieldReadResult<T> DefaultValue => ReadDefault();

    public void ResetCommand()
    {
        if (NeutralValue.IsKnown && CurrentValue.IsKnown)
        {
            SetCommand(NeutralValue.Value);
        }
    }
}

/// <summary>Values used by current-file controls when the user resets them.</summary>
internal static class QuickControlDefaults
{
    public const double Speed = 1.0;
    public const double SubtitlePosition = 100.0;
    public const double SubtitleMarginX = 0.0;
    public const double AudioDelay = 0.0;
    public const double SubDelay = 0.0;
    public const double PictureTrim = 0.0;
    public const double EqualizerPreamp = 0.0;
}

/// <summary>
/// Parsers for mpv property strings. No WinUI or player types, so the exact
/// source is linked into the configuration test project.
/// </summary>
internal static class ControlValueCodec
{
    public static FieldReadResult<double> ReadDouble(
        string? raw,
        double? emptyValue = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return emptyValue is { } value
                ? FieldReadResult<double>.Known(value)
                : FieldReadResult<double>.Unknown("property unavailable");
        }

        return double.TryParse(
            raw.Trim(),
            NumberStyles.Float,
            CultureInfo.InvariantCulture,
                out var parsed) && double.IsFinite(parsed)
            ? FieldReadResult<double>.Known(parsed)
            : FieldReadResult<double>.Unknown($"not a number: {raw}");
    }

    public static FieldReadResult<int> ReadInt(
        string? raw,
        int? emptyValue = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return emptyValue is { } value
                ? FieldReadResult<int>.Known(value)
                : FieldReadResult<int>.Unknown("property unavailable");
        }

        return int.TryParse(
            raw.Trim(),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? FieldReadResult<int>.Known(parsed)
            : FieldReadResult<int>.Unknown($"not an integer: {raw}");
    }

    public static FieldReadResult<bool> ReadBool(
        string? raw,
        bool? emptyValue = null)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return emptyValue is { } value
                ? FieldReadResult<bool>.Known(value)
                : FieldReadResult<bool>.Unknown("property unavailable");
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "yes" or "true" or "1" => FieldReadResult<bool>.Known(true),
            "no" or "false" or "0" => FieldReadResult<bool>.Known(false),
            _ => FieldReadResult<bool>.Unknown($"not a boolean: {raw}"),
        };
    }

    public static FieldReadResult<string> ReadChoice(
        string? raw,
        bool emptyIsValue = false)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return emptyIsValue
                ? FieldReadResult<string>.Known(string.Empty)
                : FieldReadResult<string>.Unknown("property unavailable");
        }

        return FieldReadResult<string>.Known(raw.Trim());
    }

    public static FieldReadResult<bool> ReadLoop(string raw) =>
        raw.Trim() switch
        {
            "no" or "0" => FieldReadResult<bool>.Known(false),
            "inf" or "force" or "yes" => FieldReadResult<bool>.Known(true),
            var count when int.TryParse(count, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
                && value > 0 => FieldReadResult<bool>.Known(true),
            _ => FieldReadResult<bool>.Unknown("loop option unavailable"),
        };

    public static string FormatDouble(double value) =>
        value == 0d
            ? "0"
            : value.ToString("0.#", CultureInfo.InvariantCulture);

    public static string FormatNumber(double value) =>
        value.ToString("G", CultureInfo.InvariantCulture);
}
