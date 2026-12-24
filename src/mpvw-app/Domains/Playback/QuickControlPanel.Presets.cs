using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;
using mpv_winui.Domains.Settings.Shell;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Playback;

/// <summary>
/// Independent user quality presets on the filter page. A preset captures
/// only portable filter choices plus references to installed shader presets;
/// applying one is a current-file change and never writes mpv.conf. Missing
/// shader components are reported and the shader chain is left untouched.
/// </summary>
public sealed partial class QuickControlPanel
{
    private ComboBox? _presetList;
    private TextBox? _presetNameBox;
    private Button? _presetCopyButton;
    private Button? _presetRenameButton;
    private Button? _presetDeleteButton;
    private Button? _presetExportButton;
    private List<QualityPreset> _presets = [];
    private bool _presetUpdating;
    private string? _pendingPresetDeleteId;
    private int _presetGeneration;

    private QualityPreset? SelectedPreset =>
        _presetList?.SelectedItem is ComboBoxItem { Tag: string id }
            ? _presets.FirstOrDefault(preset => preset.Id == id)
            : null;

    private void BuildQualityPresets(StackPanel root)
    {
        var lang = AppContext.AppLang;
        _presetGeneration++;
        _pendingPresetDeleteId = null;
        _presets = new List<QualityPreset>(QualityPresetStore.Load());

        var content = new StackPanel { Spacing = PopupMetric("MpvSpaceCompact") };
        _presetList = new ComboBox
        {
            MinWidth = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = lang.QuickPresetNone,
        };
        AutomationProperties.SetName(_presetList, lang.QuickPresetsTitle);
        AutomationProperties.SetAutomationId(_presetList, "PlaybackPresetList");
        ToolTipService.SetToolTip(_presetList, lang.QuickPresetsTitle);
        _presetList.SelectionChanged += (_, _) =>
        {
            if (_presetUpdating) return;
            _pendingPresetDeleteId = null;
            if (SelectedPreset is { } preset)
            {
                if (_presetNameBox is { } box) box.Text = preset.Name;
                UpdatePresetButtons();
                _ = ApplyPresetAsync(preset);
            }
            else
            {
                UpdatePresetButtons();
            }
        };
        content.Children.Add(_presetList);

        _presetNameBox = new TextBox
        {
            PlaceholderText = lang.QuickPresetNamePlaceholder,
            MaxLength = QualityPreset.MaxNameLength,
        };
        AutomationProperties.SetName(_presetNameBox, lang.QuickPresetNamePlaceholder);
        AutomationProperties.SetAutomationId(_presetNameBox, "PlaybackPresetName");
        ToolTipService.SetToolTip(_presetNameBox, lang.QuickPresetNamePlaceholder);
        content.Children.Add(_presetNameBox);

        var save = PresetActionButton(lang.QuickPresetSave, "PlaybackPresetSave", () => _ = SavePresetAsync());
        _presetCopyButton = PresetActionButton(lang.QuickPresetCopy, "PlaybackPresetCopy", CopySelectedPreset);
        _presetRenameButton = PresetActionButton(lang.QuickPresetRename, "PlaybackPresetRename", RenameSelectedPreset);
        _presetDeleteButton = PresetActionButton(lang.QuickPresetDelete, "PlaybackPresetDelete", DeleteSelectedPreset);
        _presetExportButton = PresetActionButton(lang.QuickPresetExport, "PlaybackPresetExport", () => _ = ExportSelectedPresetAsync());
        content.Children.Add(PanelButtonRow(save, _presetCopyButton));
        content.Children.Add(PanelButtonRow(_presetRenameButton, _presetDeleteButton, _presetExportButton));
        root.Children.Add(PanelExpander(lang.QuickPresetsTitle, PanelOptionCard(content)));
        ReloadPresetList(null);
    }

    private Button PresetActionButton(string label, string automationId, Action click)
    {
        var button = new Button
        {
            Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap },
            MinWidth = 0,
            MinHeight = 36,
            Padding = new Thickness(6, 3, 6, 3),
            FontSize = PopupMetric("MpvPopupCaptionFontSize"),
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        DescribeField(button, label, false);
        AutomationProperties.SetAutomationId(button, automationId);
        button.Click += (_, _) => click();
        return button;
    }

    private void ReloadPresetList(string? selectId)
    {
        if (_presetList is null) return;
        _presetUpdating = true;
        try
        {
            _presetList.Items.Clear();
            foreach (var preset in _presets)
            {
                _presetList.Items.Add(new ComboBoxItem { Content = preset.Name, Tag = preset.Id });
            }

            var index = selectId is null ? -1 : _presets.FindIndex(preset => preset.Id == selectId);
            _presetList.SelectedIndex = index;
        }
        finally
        {
            _presetUpdating = false;
        }

        UpdatePresetButtons();
    }

    private void UpdatePresetButtons()
    {
        var selected = SelectedPreset is not null;
        if (_presetCopyButton is { } copy) copy.IsEnabled = selected;
        if (_presetRenameButton is { } rename) rename.IsEnabled = selected;
        if (_presetDeleteButton is { } delete) delete.IsEnabled = selected;
        if (_presetExportButton is { } export) export.IsEnabled = selected;
    }

    private void PresetMessage(string message)
    {
        if (IsLoaded) FooterRow.Text = message;
    }

    private static bool PresetNameEquals(string left, string right) =>
        string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

    private void SavePresetList(List<QualityPreset> next, string? selectId, string success)
    {
        try
        {
            QualityPresetStore.Save(next);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not save quality presets");
            PresetMessage(AppContext.AppLang.QuickPresetErrorStorage);
            return;
        }

        _presets = next;
        _pendingPresetDeleteId = null;
        ReloadPresetList(selectId);
        if (selectId is not null && _presetNameBox is { } box)
        {
            var selected = _presets.FirstOrDefault(preset => preset.Id == selectId);
            if (selected is not null) box.Text = selected.Name;
        }

        PresetMessage(success);
    }

    private async Task SavePresetAsync()
    {
        var lang = AppContext.AppLang;
        var name = (_presetNameBox?.Text ?? string.Empty).Trim();
        if (!QualityPresetCodec.IsValidName(name) || _presets.Any(preset => PresetNameEquals(preset.Name, name)))
        {
            PresetMessage(lang.QuickPresetErrorName);
            return;
        }

        if (_presets.Count >= QualityPreset.MaxPresets)
        {
            PresetMessage(lang.QuickPresetErrorLimit);
            return;
        }

        var generation = _presetGeneration;
        var id = Guid.NewGuid().ToString("N");
        var preset = await CaptureLivePresetAsync(name, id, generation);
        if (preset is null || generation != _presetGeneration || !IsLoaded) return;
        SavePresetList([.. _presets, preset], id, lang.QuickPresetSaved);
    }

    private async Task<QualityPreset?> CaptureLivePresetAsync(string name, string id, int generation)
    {
        var lang = AppContext.AppLang;
        if (MediaPlayer is not { } player
            || ReadFilterRaw("vf") is not { } vf
            || ReadFilterRaw("deband") is not { } rawDeband
            || ReadFilterRaw("deinterlace") is not { } rawDeinterlace)
        {
            PresetMessage(lang.QuickPresetErrorRead);
            return null;
        }

        var deband = ParseFilterToggle(rawDeband, deinterlace: false);
        var deinterlace = ParseFilterToggle(rawDeinterlace, deinterlace: true);
        if (!deband.IsKnown || !deinterlace.IsKnown)
        {
            PresetMessage(lang.QuickPresetErrorRead);
            return null;
        }

        var shaders = new List<QualityPresetShader>();
        var rawShaders = ReadFilterRaw("glsl-shaders");
        if (!string.IsNullOrWhiteSpace(rawShaders))
        {
            IReadOnlyList<FilterCatalogEntry> library;
            try
            {
                library = await FilterLibrary.CollectAsync();
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "Could not read shader library for preset");
                library = [];
            }

            if (generation != _presetGeneration || !IsLoaded) return null;
            foreach (var entry in ShaderChainSnapshot.Parse(rawShaders).Entries)
            {
                var match = FilterLibrary.Match(library, entry.Path);
                if (match is { } found
                    && QualityPresetCodec.IsValidToken(found.Preset.ComponentId)
                    && QualityPresetCodec.IsValidToken(found.Preset.PresetId)
                    && shaders.Count < QualityPreset.MaxShaders)
                {
                    shaders.Add(new QualityPresetShader(
                        found.Preset.ComponentId!, found.Preset.PresetId!, found.Index, entry.Enabled));
                }
            }
        }

        var preset = new QualityPreset(id, name, VideoFilterSnapshot.Parse(vf).Mode,
            deband.Value, deinterlace.Value, shaders);
        if (!preset.IsValid())
        {
            PresetMessage(lang.QuickPresetErrorRead);
            return null;
        }

        return preset;
    }

    private async Task ApplyPresetAsync(QualityPreset preset)
    {
        var lang = AppContext.AppLang;
        if (_presetUpdating || !IsLoaded || MediaPlayer is not { } player) return;
        var generation = _presetGeneration;
        var failed = false;
        if (!SetFilterMode(preset.Filter)) failed = true;

        if (!(ReadFilterToggle("deband", deinterlace: false) is { IsKnown: true } deband
              && deband.Value == preset.Deband)
            && !WriteFilterToggle("deband", deinterlace: false, preset.Deband))
        {
            failed = true;
        }

        if (!(ReadFilterToggle("deinterlace", deinterlace: true) is { IsKnown: true } deinterlace
              && deinterlace.Value == preset.Deinterlace)
            && !WriteFilterToggle("deinterlace", deinterlace: true, preset.Deinterlace))
        {
            failed = true;
        }

        var missing = new List<string>();
        if (ReadFilterRaw("glsl-shaders") is not { } rawShaders)
        {
            failed = true;
        }
        else
        {
            IReadOnlyList<FilterCatalogEntry> library;
            try
            {
                library = await FilterLibrary.CollectAsync();
            }
            catch (Exception ex)
            {
                AppContext.AppLogger.Warn(ex, "Could not read shader library for preset");
                library = [];
            }

            if (generation != _presetGeneration || !IsLoaded) return;
            var current = ShaderChainSnapshot.Parse(rawShaders);
            var resolved = new List<ShaderChainEntry>();
            foreach (var reference in preset.Shaders)
            {
                var match = library.FirstOrDefault(entry =>
                    string.Equals(entry.ComponentId, reference.ComponentId, StringComparison.Ordinal)
                    && string.Equals(entry.PresetId, reference.PresetId, StringComparison.Ordinal));
                if (match is null)
                {
                    missing.Add(reference.ComponentId);
                    continue;
                }

                if (!match.Available || reference.FileIndex < 0 || reference.FileIndex >= match.Files.Count
                    || !File.Exists(match.Files[reference.FileIndex]))
                {
                    missing.Add($"{match.Category} · {match.Name}");
                    continue;
                }

                resolved.Add(new ShaderChainEntry(match.Files[reference.FileIndex], reference.Enabled));
            }

            if (missing.Count == 0)
            {
                var external = current.Entries.Where(entry => FilterLibrary.Match(library, entry.Path) is null);
                var next = ShaderChainSnapshot.FromEntries(external.Concat(resolved));
                if (!next.SameEntries(current))
                {
                    var written = next.Compose();
                    var ok = player.TrySetFileOption("glsl-shaders", written);
                    if (ok)
                    {
                        ok = player.TryGetPropertyString("glsl-shaders", out var after)
                            && ShaderChainSnapshot.Parse(after).SameEntries(next);
                    }

                    if (!ok)
                    {
                        player.TrySetFileOption("glsl-shaders", rawShaders);
                        failed = true;
                    }
                }
            }
        }

        if (!IsLoaded || generation != _presetGeneration) return;
        if (missing.Count > 0)
        {
            PresetMessage(string.Format(lang.QuickPresetAppliedWithMissing,
                string.Join(", ", missing.Distinct(StringComparer.Ordinal))));
        }
        else if (failed)
        {
            PresetMessage(lang.QuickPresetErrorApply);
        }
        else
        {
            PresetMessage(lang.QuickPresetApplied);
        }
    }

    private void CopySelectedPreset()
    {
        if (SelectedPreset is not { } preset)
        {
            PresetMessage(AppContext.AppLang.QuickPresetErrorSelect);
            return;
        }

        var name = UniqueCopyName(preset.Name);
        var copy = preset with { Id = Guid.NewGuid().ToString("N"), Name = name };
        SavePresetList([.. _presets, copy], copy.Id, AppContext.AppLang.QuickPresetSaved);
    }

    private string UniqueCopyName(string baseName)
    {
        for (var number = 1; number < 100; number++)
        {
            var suffix = number == 1 ? " (copy)" : $" (copy {number})";
            var stem = baseName.Trim();
            if (stem.Length + suffix.Length > QualityPreset.MaxNameLength)
                stem = stem[..(QualityPreset.MaxNameLength - suffix.Length)].TrimEnd();
            var candidate = stem + suffix;
            if (!_presets.Any(preset => PresetNameEquals(preset.Name, candidate))) return candidate;
        }

        return "Copy " + Guid.NewGuid().ToString("N")[..8];
    }

    private void RenameSelectedPreset()
    {
        var lang = AppContext.AppLang;
        if (SelectedPreset is not { } preset)
        {
            PresetMessage(lang.QuickPresetErrorSelect);
            return;
        }

        var name = (_presetNameBox?.Text ?? string.Empty).Trim();
        if (!QualityPresetCodec.IsValidName(name)
            || _presets.Any(other => other.Id != preset.Id && PresetNameEquals(other.Name, name)))
        {
            PresetMessage(lang.QuickPresetErrorName);
            return;
        }

        var next = _presets.Select(other => other.Id == preset.Id ? other with { Name = name } : other).ToList();
        SavePresetList(next, preset.Id, lang.QuickPresetSaved);
    }

    private void DeleteSelectedPreset()
    {
        var lang = AppContext.AppLang;
        if (SelectedPreset is not { } preset)
        {
            PresetMessage(lang.QuickPresetErrorSelect);
            return;
        }

        if (!string.Equals(_pendingPresetDeleteId, preset.Id, StringComparison.Ordinal))
        {
            _pendingPresetDeleteId = preset.Id;
            PresetMessage(string.Format(lang.QuickPresetConfirmDeleteFormat, preset.Name));
            return;
        }

        var next = _presets.Where(other => other.Id != preset.Id).ToList();
        SavePresetList(next, next.FirstOrDefault()?.Id, next.Count == 0 ? lang.QuickPresetSaved : lang.QuickPresetDeleted);
    }

    private async Task ExportSelectedPresetAsync()
    {
        var lang = AppContext.AppLang;
        if (SelectedPreset is not { } preset)
        {
            PresetMessage(lang.QuickPresetErrorSelect);
            return;
        }

        var generation = _presetGeneration;
        try
        {
            if (App.Window is not { } window)
            {
                PresetMessage(lang.QuickPresetExportFailed);
                return;
            }

            var picker = new FileSavePicker(window.AppWindow.Id)
            {
                SuggestedFileName = "quality-preset-" + QualityPresetCodec.SanitizeFileName(preset.Name) + ".json",
            };
            picker.FileTypeChoices["JSON"] = [".json"];
            var file = await picker.PickSaveFileAsync();
            if (file is null) return;
            QualityPresetStore.Export(preset, file.Path);
            if (generation == _presetGeneration) PresetMessage(lang.QuickPresetExported);
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Warn(ex, "Could not export quality preset");
            if (generation == _presetGeneration) PresetMessage(lang.QuickPresetExportFailed);
        }
    }

    internal void ResetPresetPageState()
    {
        _presetGeneration++;
        _presetList = null;
        _presetNameBox = null;
        _presetCopyButton = null;
        _presetRenameButton = null;
        _presetDeleteButton = null;
        _presetExportButton = null;
        _pendingPresetDeleteId = null;
    }
}
