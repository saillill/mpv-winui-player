using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using mpv_winui.Domains.Settings.Controls;
using mpv_winui.Platform.FileSystem;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Settings.Shell;

/// <summary>
/// The added shaders: the real <c>glsl-shaders</c> chain, editable.
///
/// <para>Every gesture writes the stored string through the option's own setter,
/// so the list and the classic shader editor cannot disagree: they are two
/// editors of one value. Nothing is held in a side file and nothing is applied
/// "on OK" -- the chain is what mpv reads next.</para>
///
/// <para><b>Unknown entries are preserved.</b> An entry the library does not
/// claim keeps its exact path and is shown by file name. A redesign that only
/// listed library presets would delete a hand-written shader the first time the
/// page was opened, which is data loss disguised as a layout change.</para>
///
/// <para><b>Order is load-bearing.</b> The chain is a pipeline: a clamping pass
/// has to run before the upscalers, and a preset declares its own order, so the
/// row menu can restore one preset's canonical order without touching the rest
/// of the chain.</para>
///
/// <para><b>One instance, owned by the page.</b> The control is created once and
/// re-bound on every visit, because a control per page build leaked its language
/// handler (an unloaded control never unsubscribes) and let a library load that
/// started on the previous visit render into a control no longer in the tree.</para>
/// </summary>
public sealed partial class FiltersShellListControl : UserControl
{
    private readonly ObservableCollection<FilterRowView> _rows = [];
    private List<FilterChainEntry> _entries = [];
    private List<FilterCatalogEntry> _library = [];
    private Option? _setting;
    private bool _loading;
    private bool _detached;
    private int _loadGeneration;

    public FiltersShellListControl()
    {
        InitializeComponent();
        EntryList.ItemsSource = _rows;
        ApplyStrings();
        // The handler is tied to being on screen. Subscribing in the constructor
        // meant a control that was built and replaced before it ever loaded kept
        // a strong reference to itself in AppContext.LanguageChanged.
        Loaded += OnLoaded;
        Unloaded += OnUnloaded;
    }

    /// <summary>Raised when the user asks to add a shader; the page owns the dialog.</summary>
    internal event EventHandler? AddFilterRequested;

    /// <summary>The library this list resolved, for the page's add dialog.</summary>
    internal IReadOnlyList<FilterCatalogEntry> Library => _library;

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        AppContext.LanguageChanged -= ApplyStrings;
        AppContext.LanguageChanged += ApplyStrings;
        ApplyStrings();
    }

    private void OnUnloaded(object sender, RoutedEventArgs e) => AppContext.LanguageChanged -= ApplyStrings;

    /// <summary>Drops the handler for good. Called when the settings page itself goes away.</summary>
    internal void Detach()
    {
        _detached = true;
        AppContext.LanguageChanged -= ApplyStrings;
    }

    internal void Bind(Option setting)
    {
        _setting = setting;
        Reload();
        _ = LoadLibraryAsync();
    }

    private void ApplyStrings()
    {
        var lang = AppContext.AppLang;
        ListTitle.Text = lang.ShellShaderChainTitle;
        AddShaderButtonText.Text = lang.ShellShaderAdd;
        EmptyHint.Text = lang.ShellShaderEmpty;
        AddFileButton.Content = lang.ShellShaderAddFile;
        AutomationProperties.SetName(AddFileButton, lang.ShellShaderAddFile);
        ToolTipService.SetToolTip(MoreButton, lang.ShellShaderMore);
        ClearItem.Text = lang.ShellShaderClear;
        AutomationProperties.SetName(AddShaderButton, lang.ShellShaderAdd);
        AutomationProperties.SetName(MoreButton, lang.ShellShaderMore);
        AutomationProperties.SetName(EntryList, lang.ShellShaderChainTitle);
        AutomationProperties.SetName(ListTitle, lang.ShellShaderChainTitle);
    }

    private async Task LoadLibraryAsync()
    {
        var generation = ++_loadGeneration;
        IReadOnlyList<FilterCatalogEntry> library;
        try
        {
            library = await FilterLibrary.CollectAsync();
        }
        catch (Exception ex)
        {
            // The library is a convenience: a failed read leaves the chain
            // editable and the dialog empty, and the reason belongs in the log.
            AppContext.AppLogger.Warn(ex, "shader library read failed");
            return;
        }

        if (_detached || generation != _loadGeneration)
        {
            return;
        }

        _library = library.ToList();
        if (!_loading)
        {
            Render();
        }
    }

    /// <summary>Reads the chain from the option and draws it.</summary>
    internal void Reload()
    {
        _loading = true;
        try
        {
            _entries = FilterChain.Parse(_setting?.Getter?.Invoke() as string);
            Render();
        }
        finally
        {
            _loading = false;
        }
    }

    private void Render()
    {
        var lang = AppContext.AppLang;
        foreach (var entry in _entries)
        {
            var match = FilterLibrary.Match(_library, entry.Path);
            entry.PresetId = match?.Preset.PresetId;
            entry.ComponentId = match?.Preset.ComponentId;
            entry.PresetIndex = match?.Index ?? -1;
        }

        _rows.Clear();
        foreach (var entry in _entries)
        {
            var match = FilterLibrary.Match(_library, entry.Path);
            var name = match is { } found
                ? $"{found.Preset.Category} · {found.Preset.Name}"
                : SafeFileName(entry.Path);
            var source = match is { } found2
                ? found2.Preset.Description
                : lang.ShellShaderEntryLocal;
            _rows.Add(new FilterRowView(entry, name, source, _rows.Count, _entries.Count));
        }

        MoreButton.IsEnabled = _rows.Count > 0;
        EmptyHint.Visibility = _rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static string SafeFileName(string path)
    {
        try
        {
            return Path.GetFileName(path.Replace('/', '\\'));
        }
        catch (ArgumentException)
        {
            return path;
        }
    }

    private void Commit(bool rebuild = true)
    {
        if (_loading || _setting is null || _detached) return;

        var value = FilterChain.Serialize(_entries);
        try
        {
            _setting.Setter?.Invoke(value);
            var stored = _setting.Getter?.Invoke() as string;
            if (string.Equals(stored, value, StringComparison.Ordinal))
            {
                ChainError.IsOpen = false;
                if (rebuild) Render();
                return;
            }
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "Could not save the shader chain");
        }

        ChainError.Message = AppContext.AppLang.ShellShaderSaveFailed;
        ChainError.IsOpen = true;
        // A ToggleSwitch must survive the entire Toggled callback, including
        // its automation peer's notification. Defer rollback to the next turn.
        var generation = _loadGeneration;
        DispatcherQueue.TryEnqueue(() =>
        {
            if (!_detached && generation == _loadGeneration) Reload();
        });
    }

    private FilterChainEntry? EntryFor(object? sender) =>
        (sender as FrameworkElement)?.DataContext is FilterRowView row
            && _entries.Contains(row.Entry) ? row.Entry
            : null;

    private void EntryToggled(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not ToggleSwitch toggle || toggle.DataContext is not FilterRowView row)
        {
            return;
        }

        var entry = row.Entry;
        if (!_entries.Contains(entry) || entry.Enabled == toggle.IsOn)
        {
            return;
        }

        entry.Enabled = toggle.IsOn;
        Commit(rebuild: false);
    }

    private void EntryList_DragOver(object sender, DragEventArgs e)
    {
        // Without this the ListView's own reorder commit is vetoed before it can
        // run: a declined drop cancels the move.
        e.AcceptedOperation = Windows.ApplicationModel.DataTransfer.DataPackageOperation.Move;
    }

    private void EntryList_DragItemsCompleted(ListViewBase sender, DragItemsCompletedEventArgs args)
    {
        if (_loading)
        {
            return;
        }

        // A path can occur more than once with different enabled states.
        var order = _rows.Select(row => row.Entry).ToList();
        if (order.Count != _entries.Count || !_entries.ToHashSet().SetEquals(order)
            || _entries.SequenceEqual(order)) return;
        _entries = order;
        Commit();
    }

    private void EntryMoveUp_Click(object sender, RoutedEventArgs e) => Move(sender, -1);

    private void EntryMoveDown_Click(object sender, RoutedEventArgs e) => Move(sender, 1);

    private void Move(object sender, int delta)
    {
        var entry = EntryFor(sender);
        if (entry is null)
        {
            return;
        }

        var index = _entries.IndexOf(entry);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= _entries.Count)
        {
            return;
        }

        (_entries[index], _entries[target]) = (_entries[target], _entries[index]);
        Commit();
    }

    private void EntryResetOrder_Click(object sender, RoutedEventArgs e)
    {
        var entry = EntryFor(sender);
        if (entry is null)
        {
            return;
        }

        if (FilterLibrary.RestorePresetOrder(_library, _entries, entry.PresetId))
        {
            Commit();
            return;
        }

        // A hand-written entry has no preset order to restore; its previous
        // state is "enabled", which is what reset means for a single row.
        entry.Enabled = true;
        Commit();
    }

    private void EntryRemove_Click(object sender, RoutedEventArgs e)
    {
        var entry = EntryFor(sender);
        if (entry is null)
        {
            return;
        }

        _entries.Remove(entry);
        Commit();
    }

    private async void EntryParameters_Click(object sender, RoutedEventArgs e)
    {
        if (EntryFor(sender) is not { } entry)
        {
            return;
        }

        var lang = AppContext.AppLang;
        var match = FilterLibrary.Match(_library, entry.Path);
        var box = new TextBox
        {
            Header = lang.ShellShaderPath,
            Text = entry.Path,
            AcceptsReturn = false,
            TextWrapping = TextWrapping.Wrap,
        };
        var detail = new TextBlock
        {
            Text = match is { } found ? $"{found.Preset.Category} · {found.Preset.Name}" : lang.ShellShaderEntryLocal,
            Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 8, 0, 0),
        };
        var content = new StackPanel();
        content.Children.Add(box);
        content.Children.Add(detail);

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = entry.Path,
            Content = content,
            PrimaryButtonText = lang.Save,
            CloseButtonText = lang.Cancel,
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        var next = box.Text.Trim();
        if (string.IsNullOrEmpty(next) || next.IndexOfAny([';', '\r', '\n']) >= 0)
        {
            ChainError.Message = lang.ShellShaderPathInvalid;
            ChainError.IsOpen = true;
            return;
        }

        entry.Path = next;
        Commit();
    }

    private void AddFilter_Click(object sender, RoutedEventArgs e) => AddFilterRequested?.Invoke(this, EventArgs.Empty);

    private async void AddFile_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var owner = SettingsWindow.Instance?.AppWindow.Id ?? App.Window!.AppWindow.Id;
            var picker = new Microsoft.Windows.Storage.Pickers.FileOpenPicker(owner);
            picker.FileTypeFilter.Add(".glsl");
            picker.FileTypeFilter.Add(".vs");
            picker.FileTypeFilter.Add(".fs");
            var files = await picker.PickMultipleFilesAsync();
            if (_detached || !IsLoaded || files is null || files.Count == 0) return;
            if (files.Any(file => string.IsNullOrWhiteSpace(file.Path) || file.Path.Contains(FilterChain.Separator)))
            {
                ChainError.Message = AppContext.AppLang.ShellShaderAddFileFailed;
                ChainError.IsOpen = true;
                return;
            }

            foreach (var file in files)
            {
                _entries.Add(new FilterChainEntry(file.Path, true));
            }
            Commit();
        }
        catch (Exception ex)
        {
            AppContext.AppLogger.Error(ex, "shader picker failed");
            ChainError.Message = AppContext.AppLang.ShellShaderAddFileFailed;
            ChainError.IsOpen = true;
        }
    }

    /// <summary>
    /// Empties the chain, after asking. Removing every entry is the one
    /// destructive act this page offers, and the chain is a stored value with no
    /// undo, so it gets a confirmation with a verb on the primary button.
    /// </summary>
    private async void Clear_Click(object sender, RoutedEventArgs e)
    {
        var lang = AppContext.AppLang;
        if (_entries.Count == 0)
        {
            return;
        }

        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            Title = lang.ShellShaderClear,
            Content = lang.ShellShaderClearConfirm,
            PrimaryButtonText = lang.ShellShaderClear,
            CloseButtonText = lang.Cancel,
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            return;
        }

        _entries.Clear();
        Commit();
    }

    /// <summary>Adds one preset's files, skipping the ones already in the chain.</summary>
    internal bool AddPreset(FilterCatalogEntry preset)
    {
        var added = false;
        foreach (var file in preset.Files)
        {
            if (_entries.Any(entry => string.Equals(entry.Path, file, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            _entries.Add(new FilterChainEntry(file, true));
            added = true;
        }

        if (added)
        {
            Commit();
        }

        return added;
    }

    internal IReadOnlyList<string> CurrentPaths() => _entries.Select(entry => entry.Path).ToList();
}
