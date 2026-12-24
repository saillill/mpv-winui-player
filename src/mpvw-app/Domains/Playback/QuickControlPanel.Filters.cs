using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using mpv_winui.Domains.MpvConf;
using System;
using System.Collections.Generic;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// The quick panel's filters page. Every gesture here edits a file-local mpv
/// option for the file that is playing now; mpv discards those overrides when
/// the next file starts. The saved defaults live in Settings, and the shader
/// list offers a direct route there instead of duplicating its editor.
/// </summary>
public sealed partial class QuickControlPanel
{
    private sealed record ShaderToggleRow(ToggleSwitch Toggle, ShaderChainEntry Entry);

    private readonly List<ShaderToggleRow> _shaderRows = [];
    private bool _filterUpdating;

    private static string FilterScopeText => AppContext.AppLang.QuickFilterScope;

    internal void BuildFilters(StackPanel root)
    {
        var lang = AppContext.AppLang;
        _shaderRows.Clear();
        FooterRow.Text = FilterScopeText;

        // The detailed effect toggles belong behind the same shared filter page;
        // all four stay visible because each is one real, independently useful
        // filter rather than a preset of another.
        FieldReadResult<bool> ReadEffect(VideoFilterMode effect) =>
            ReadProperty(MediaPlayer, "vf", raw =>
            {
                var mode = VideoFilterSnapshot.Parse(raw).Mode;
                return FieldReadResult<bool>.Known(mode == effect || mode == VideoFilterMode.SharpenAndBlur);
            });

        ControlDescriptor<bool> Effect(VideoFilterMode effect) =>
            new(effect == VideoFilterMode.Sharpen ? "sharpen" : "blur",
                ControlScope.CurrentFile, ControlSource.Composite,
                () => ReadEffect(effect),
                FieldReadResult<bool>.Known(false),
                () => ReadProperty(MediaPlayer, "option-info/vf/default-value", raw =>
                {
                    var mode = VideoFilterSnapshot.Parse(raw).Mode;
                    return FieldReadResult<bool>.Known(mode == effect || mode == VideoFilterMode.SharpenAndBlur);
                }),
                on => WriteEffect(effect, on),
                true,
                () => MpvConfOverrides.IsUserOwned("vf"));

        var sharpen = Effect(VideoFilterMode.Sharpen);
        var blur = Effect(VideoFilterMode.Blur);
        var deband = FilterToggleOption("deband");
        var deinterlace = FilterToggleOption("deinterlace", deinterlace: true);

        ToggleButton? sharpenButton = null;
        ToggleButton? blurButton = null;
        ToggleButton? debandButton = null;
        ToggleButton? deinterlaceButton = null;
        void RefreshFilters()
        {
            RefreshToggle(sharpenButton!, sharpen.CurrentValue);
            RefreshToggle(blurButton!, blur.CurrentValue);
            RefreshToggle(debandButton!, deband.CurrentValue);
            RefreshToggle(deinterlaceButton!, deinterlace.CurrentValue);
        }

        sharpenButton = PanelToggleButton(lang.PanelSharpen, "\uF47D", sharpen, RefreshFilters);
        blurButton = PanelToggleButton(lang.PanelBlur, "\uF8FB", blur, RefreshFilters);
        debandButton = PanelToggleButton(lang.PanelPost, "\uF489", deband, RefreshFilters);
        deinterlaceButton = PanelToggleButton(lang.SettingsDeinterlace, "\uF2BE", deinterlace, RefreshFilters);
        AutomationProperties.SetAutomationId(sharpenButton, "PlaybackFilterSharpen");
        AutomationProperties.SetAutomationId(blurButton, "PlaybackFilterBlur");
        AutomationProperties.SetAutomationId(debandButton, "PlaybackFilterDeband");
        AutomationProperties.SetAutomationId(deinterlaceButton, "PlaybackFilterDeinterlace");

        root.Children.Add(PanelOptionCard(PanelButtonRow(sharpenButton, blurButton)));
        root.Children.Add(PanelOptionCard(PanelButtonRow(debandButton, deinterlaceButton)));
        BuildFilterShaders(root);
        BuildQualityPresets(root);
        root.Children.Add(PanelCompareButton());
    }

    private static FieldReadResult<bool> ParseFilterToggle(string raw, bool deinterlace)
    {
        if (!deinterlace)
        {
            return ControlValueCodec.ReadBool(raw);
        }

        return raw.Trim().ToLowerInvariant() switch
        {
            "yes" or "auto" => FieldReadResult<bool>.Known(true),
            "no" => FieldReadResult<bool>.Known(false),
            _ => FieldReadResult<bool>.Unknown($"not a deinterlace mode: {raw}"),
        };
    }

    private FieldReadResult<bool> ReadFilterToggle(string property, bool deinterlace) =>
        MediaPlayer is not null && MediaPlayer.TryGetPropertyString(property, out var raw)
            ? ParseFilterToggle(raw, deinterlace)
            : FieldReadResult<bool>.Unknown($"{property} unavailable");

    private ControlDescriptor<bool> FilterToggleOption(string property, bool deinterlace = false) =>
        new(property, ControlScope.CurrentFile, ControlSource.MpvProperty,
            () => ReadFilterToggle(property, deinterlace),
            FieldReadResult<bool>.Known(false),
            () =>
            {
                if (MpvConfOverrides.ReadConfiguredValue(property) is { } configured)
                {
                    return ParseFilterToggle(configured, deinterlace);
                }

                return MediaPlayer is not null
                    && MediaPlayer.TryGetPropertyString($"option-info/{property}/default-value", out var fallback)
                    ? ParseFilterToggle(fallback, deinterlace)
                    : FieldReadResult<bool>.Unknown($"{property} default unavailable");
            },
            on => WriteFilterToggle(property, deinterlace, on),
            true,
            () => MpvConfOverrides.IsUserOwned(property));

    /// <summary>Writes one file-local boolean filter option and verifies the readback.</summary>
    private bool WriteFilterToggle(string property, bool deinterlace, bool on)
    {
        if (MediaPlayer is null)
        {
            return false;
        }

        var before = MediaPlayer.TryGetPropertyString(property, out var raw) ? raw : string.Empty;
        var desired = on ? "yes" : "no";
        var ok = MediaPlayer.TrySetFileOption(property, desired);
        if (ok)
        {
            ok = MediaPlayer.TryGetPropertyString(property, out var after)
                && ParseFilterToggle(after, deinterlace) is { IsKnown: true } parsed
                && parsed.Value == on;
        }

        if (!ok)
        {
            MediaPlayer.TrySetFileOption(property, before);
            FooterRow.Text = AppContext.AppLang.QuickFilterFailed;
            return false;
        }

        FooterRow.Text = FilterScopeText;
        return true;
    }

    /// <summary>
    /// Changes sharpen/blur inside the single mpv vf chain. Existing filters,
    /// including hand-written and externally added ones, are preserved verbatim.
    /// After a failed write or a mismatching readback the old raw chain returns.
    /// </summary>
    private bool WriteEffect(VideoFilterMode effect, bool on)
    {
        if (MediaPlayer is null)
        {
            return false;
        }

        var before = MediaPlayer.TryGetPropertyString("vf", out var raw) ? raw : string.Empty;
        var snapshot = VideoFilterSnapshot.Parse(before);
        return SetFilterMode(before, snapshot, snapshot.Toggle(effect, on));
    }

    /// <summary>Applies one built-in sharpen/blur mode for the current file, preserving external filters.</summary>
    private bool SetFilterMode(VideoFilterMode target)
    {
        if (MediaPlayer is null)
        {
            return false;
        }

        var before = MediaPlayer.TryGetPropertyString("vf", out var raw) ? raw : string.Empty;
        var snapshot = VideoFilterSnapshot.Parse(before);
        return SetFilterMode(before, snapshot, target);
    }

    private bool SetFilterMode(string before, VideoFilterSnapshot snapshot, VideoFilterMode target)
    {
        if (MediaPlayer is null)
        {
            return false;
        }

        if (snapshot.Mode == target)
        {
            FooterRow.Text = FilterScopeText;
            return true;
        }

        var written = snapshot.Compose(target);
        var ok = MediaPlayer.TrySetFileOption("vf", written);
        if (ok)
        {
            ok = MediaPlayer.TryGetPropertyString("vf", out var after)
                && VideoFilterSnapshot.Parse(after).Mode == target;
        }

        if (!ok)
        {
            MediaPlayer.TrySetFileOption("vf", before);
            FooterRow.Text = AppContext.AppLang.QuickFilterFailed;
            return false;
        }

        FooterRow.Text = FilterScopeText;
        return true;
    }

    internal string? ReadFilterRaw(string property) =>
        MediaPlayer is not null && MediaPlayer.TryGetPropertyString(property, out var raw) ? raw : null;

    private static TextBlock FilterCaption(string text) => new()
    {
        Text = text,
        TextWrapping = TextWrapping.Wrap,
        Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
    };

    /// <summary>
    /// The added-shader group. It reads mpv's live glsl-shaders chain, keeps the
    /// order and every entry the catalogue does not know, and only flips the
    /// enabled flag of the clicked entry file-locally. Adding, removing and
    /// saving the chain remain in Settings, reached through the manage button.
    /// </summary>
    private void BuildFilterShaders(StackPanel root)
    {
        var lang = AppContext.AppLang;
        var configOwned = MpvConfOverrides.IsUserOwned("glsl-shaders")
            || MpvConfOverrides.IsUserOwned("glsl-shaders-append");
        var title = configOwned ? $"{lang.ShellShaderChainTitle} (mpv.conf)" : lang.ShellShaderChainTitle;
        var body = new StackPanel { Spacing = PopupMetric("MpvSpaceCompact") };

        string? shaderRaw = null;
        var known = MediaPlayer is not null && MediaPlayer.TryGetPropertyString("glsl-shaders", out shaderRaw);
        var chain = ShaderChainSnapshot.Parse(known ? shaderRaw : null);
        if (!known)
        {
            body.Children.Add(FilterCaption(lang.QuickShaderUnknown));
        }
        else if (chain.Count == 0)
        {
            body.Children.Add(FilterCaption(lang.QuickShaderEmpty));
        }
        else
        {
            for (var i = 0; i < chain.Count; i++)
            {
                var index = i;
                var entry = chain.Entries[i];
                var display = ShaderChainSnapshot.DisplayName(entry.Path);
                var toggle = new ToggleSwitch
                {
                    MinWidth = 0,
                    OnContent = string.Empty,
                    OffContent = string.Empty,
                    IsOn = entry.Enabled,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Right,
                };
                AutomationProperties.SetName(toggle, display);
                AutomationProperties.SetAutomationId(toggle, $"PlaybackShaderToggle{index}");
                var help = $"{entry.Path}\n{FilterScopeText}";
                if (configOwned)
                {
                    help += "\n" + lang.PanelMpvConfSource;
                }
                ToolTipService.SetToolTip(toggle, help);
                toggle.Toggled += (_, _) =>
                {
                    if (_filterUpdating)
                    {
                        return;
                    }

                    _filterUpdating = true;
                    try
                    {
                        WriteShaderEntry(index, toggle.IsOn);
                    }
                    finally
                    {
                        _filterUpdating = false;
                        RefreshShaderToggles();
                    }
                };

                var label = new TextBlock
                {
                    Text = display,
                    TextWrapping = TextWrapping.Wrap,
                    MaxLines = 2,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                var row = new Grid
                {
                    ColumnSpacing = PopupMetric("MpvSpaceS"),
                    HorizontalAlignment = HorizontalAlignment.Stretch,
                };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(label);
                Grid.SetColumn(toggle, 1);
                row.Children.Add(toggle);
                _shaderRows.Add(new ShaderToggleRow(toggle, entry));
                body.Children.Add(row);
            }
        }

        var manage = new Button
        {
            Content = new TextBlock { Text = lang.QuickShaderManage, TextWrapping = TextWrapping.Wrap },
            HorizontalAlignment = HorizontalAlignment.Stretch,
            MinHeight = 36,
        };
        DescribeField(manage, lang.QuickShaderManage, false);
        AutomationProperties.SetAutomationId(manage, "PlaybackFiltersManage");
        manage.Click += (_, _) => FilterShadersSettingsRequested?.Invoke();
        body.Children.Add(manage);

        root.Children.Add(PanelGroupWithCard(title, PanelOptionCard(body)));
    }

    /// <summary>Writes the live glsl-shaders list with one entry's enabled flag changed.</summary>
    private bool WriteShaderEntry(int index, bool enabled)
    {
        if (MediaPlayer is null)
        {
            return false;
        }

        var before = MediaPlayer.TryGetPropertyString("glsl-shaders", out var raw) ? raw : string.Empty;
        var current = ShaderChainSnapshot.Parse(before);
        if (index < 0 || index >= current.Count)
        {
            FooterRow.Text = AppContext.AppLang.QuickShaderFailed;
            return false;
        }

        var next = current.WithEnabled(index, enabled);
        var written = next.Compose();
        var ok = MediaPlayer.TrySetFileOption("glsl-shaders", written);
        if (ok)
        {
            ok = MediaPlayer.TryGetPropertyString("glsl-shaders", out var after)
                && ShaderChainSnapshot.Parse(after).SameEntries(next);
        }

        if (!ok)
        {
            MediaPlayer.TrySetFileOption("glsl-shaders", before);
            FooterRow.Text = AppContext.AppLang.QuickShaderFailed;
            return false;
        }

        FooterRow.Text = FilterScopeText;
        return true;
    }

    private void RefreshShaderToggles()
    {
        if (_shaderRows.Count == 0)
        {
            return;
        }

        string? shaderRaw = null;
        var known = MediaPlayer is not null && MediaPlayer.TryGetPropertyString("glsl-shaders", out shaderRaw);
        var chain = ShaderChainSnapshot.Parse(known ? shaderRaw : null);
        _filterUpdating = true;
        try
        {
            for (var i = 0; i < _shaderRows.Count && i < chain.Count; i++)
            {
                _shaderRows[i].Toggle.IsOn = chain.Entries[i].Enabled;
            }
        }
        finally
        {
            _filterUpdating = false;
        }
    }
}
