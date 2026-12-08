using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace mpv_winui.Domains.Components;

public sealed record ComponentRow(ComponentDefinition Definition, ComponentInspection Inspection,
    ComponentPreference Preference, bool InCatalog);

public sealed class ComponentJob
{
    public CancellationTokenSource? Cancellation { get; internal set; }
    public ComponentProgress? Progress { get; internal set; }
    public string Message { get; internal set; } = "";
    public bool NeedsRetry { get; internal set; }
    public bool Running => Cancellation is not null;
}

/// <summary>Serializes package changes and verified shader transactions without owning mpv configuration.</summary>
public sealed partial class ComponentRuntime
{
    public const string CatalogUrl = "https://raw.githubusercontent.com/saillill/mpvw-components/main/catalog.json";
    private readonly SemaphoreSlim _loadGate = new(1, 1);
    private readonly SemaphoreSlim _applyGate = new(1, 1);
    private readonly object _stateLock = new();
    private readonly Dictionary<string, ComponentJob> _jobs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lazy<ComponentManager> _manager;
    private readonly string _bundledPath;
    private readonly ComponentRuntimeHost _host;
    private IReadOnlyList<string> _ownedPaths = [];
    private readonly HashSet<string> _active = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, ActiveSelection> _activeSelections = new(StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public ComponentRuntime(ComponentManager manager, string bundledPath, ComponentRuntimeHost host)
        : this(() => manager, bundledPath, host) { }

    public ComponentRuntime(Func<ComponentManager> managerFactory, string bundledPath, ComponentRuntimeHost host)
    {
        ArgumentNullException.ThrowIfNull(managerFactory);
        _manager = new(managerFactory);
        _bundledPath = bundledPath;
        _host = host ?? throw new ArgumentNullException(nameof(host));
    }

    public ComponentManager Manager => _manager.Value;
    public event Action? Changed;
    public event Action<ComponentProgress>? ProgressChanged;

    public ComponentJob Job(string id)
    {
        lock (_stateLock)
        {
            if (!_jobs.TryGetValue(id, out var job)) _jobs[id] = job = new();
            return job;
        }
    }
    public bool IsActive(string id)
    {
        ActiveSelection selection;
        lock (_stateLock)
            if (!_active.Contains(id) || !_activeSelections.TryGetValue(id, out selection!)) return false;
        try
        {
            var preference = Manager.GetPreference(id);
            if (!preference.Enabled || ComponentAdapters.Resolve(selection.Adapter, preference.Preset).Id != selection.Preset) return false;
            var installed = selection.RelativeFiles.Select(path => Manager.GetInstalledPath(id, path)).ToArray();
            if (!installed.SequenceEqual(selection.Paths, StringComparer.OrdinalIgnoreCase)) return false;
            var current = _host.ReadShaderPaths();
            return installed.All(path => current.Contains(path, StringComparer.OrdinalIgnoreCase));
        }
        catch { return false; }
    }
    public bool HasRunningJobs { get { lock (_stateLock) return _jobs.Values.Any(job => job.Running); } }

    public async Task EnsureLoadedAsync()
    {
        await _loadGate.WaitAsync();
        try
        {
            if (_loaded) return;
            await Manager.LoadCatalogAsync(_bundledPath);
            _loaded = true;
        }
        finally { _loadGate.Release(); }
    }

    public async Task<IReadOnlyList<ComponentRow>> GetRowsAsync()
    {
        await EnsureLoadedAsync();
        return await RowsCoreAsync();
    }

    public async Task<IReadOnlyList<ComponentRow>> GetLyricTranscriptionComponentsAsync()
    {
        await EnsureLoadedAsync();
        var rows = new List<ComponentRow>();
        foreach (var definition in Manager.Catalog.Components.Where(ComponentAdapters.IsLyricTranscription))
            rows.Add(new(definition, await Manager.InspectAsync(definition.Id), Manager.GetPreference(definition.Id), true));
        return rows;
    }

    public async Task<ComponentRow?> GetWebResolverComponentAsync()
    {
        await EnsureLoadedAsync();
        var definition = Manager.Catalog.Components.SingleOrDefault(ComponentAdapters.IsWebResolver);
        if (definition is null) return null;
        return new(definition, await Manager.InspectAsync(definition.Id), Manager.GetPreference(definition.Id), true);
    }

    public async Task<T> UseWebResolverAsync<T>(Func<string, Task<T>> run, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(run);
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync(token);
        try
        {
            var installation = await RequireApprovedComponentAsync(ComponentAdapters.WebResolverId, token);
            token.ThrowIfCancellationRequested();
            return await run(ComponentPaths.Under(installation.VersionPath, ComponentAdapters.WebResolverExecutable));
        }
        finally { _applyGate.Release(); }
    }

    public async Task<T> UseLyricTranscriptionAsync<T>(string modelId, Func<string, string, string, Task<T>> run,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (!ComponentAdapters.IsLyricModelId(modelId)) throw new ArgumentException("Unknown lyric model.", nameof(modelId));
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync(token);
        try
        {
            var runtime = await RequireApprovedComponentAsync(ComponentAdapters.LyricRuntimeId, token);
            var model = await RequireApprovedComponentAsync(modelId, token);
            return await run(ComponentPaths.Under(runtime.VersionPath, ComponentAdapters.FfmpegExecutable),
                ComponentPaths.Under(runtime.VersionPath, ComponentAdapters.WhisperExecutable),
                ComponentPaths.Under(model.VersionPath, model.Definition.Payloads.Single().FileName));
        }
        finally { _applyGate.Release(); }
    }

    private async Task<ComponentInstallation> RequireApprovedComponentAsync(string id, CancellationToken token)
    {
        var definition = Manager.Catalog.Components.SingleOrDefault(item => item.Id == id && ComponentAdapters.RequiresAppApproval(item));
        if (definition is null) throw new InvalidOperationException(Text(ComponentRuntimeMessage.MissingDependency));
        if (UnavailableReason(definition) is { } reason) throw new InvalidOperationException(reason);
        var inspection = await Manager.InspectAsync(id, token);
        return inspection.Status switch
        {
            ComponentInstallStatus.Installed => inspection.Installation!,
            ComponentInstallStatus.Damaged => throw new InvalidDataException(Text(ComponentRuntimeMessage.Damaged) + ": " + definition.Name),
            _ => throw new InvalidOperationException(Text(ComponentRuntimeMessage.MissingDependency) + ": " + definition.Name),
        };
    }

    private async Task<IReadOnlyList<ComponentRow>> RowsCoreAsync()
    {
        var definitions = Manager.Catalog.Components.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
        var catalogIds = definitions.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var inspections = new Dictionary<string, ComponentInspection>(StringComparer.OrdinalIgnoreCase);
        foreach (var id in definitions.Keys.Concat(Manager.EnumerateInstalledIds()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray())
        {
            var inspection = await Manager.InspectAsync(id);
            inspections[id] = inspection;
            if (!definitions.ContainsKey(id))
                definitions[id] = inspection.Installation?.Definition ?? new ComponentDefinition { Id = id, Name = id };
        }
        return definitions.Values.Select(definition => new ComponentRow(definition, inspections[definition.Id],
            Manager.GetPreference(definition.Id), catalogIds.Contains(definition.Id)))
            .OrderBy(row => row.Preference.Order).ThenBy(row => row.Definition.Id, StringComparer.Ordinal).ToArray();
    }

    public async Task RefreshCatalogAsync()
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try { await Manager.RefreshCatalogAsync(new Uri(CatalogUrl)); }
        finally { _applyGate.Release(); }
        Notify();
    }

    public string? UnavailableReason(ComponentDefinition definition) => _host.UnavailableReason(definition);

    public async Task InstallAsync(string id)
    {
        await EnsureLoadedAsync();
        var job = Job(id);
        CancellationTokenSource cancellation;
        lock (_stateLock)
        {
            if (job.Running) throw new InvalidOperationException(Text(ComponentRuntimeMessage.Busy));
            job.Cancellation = cancellation = new();
            job.Message = "";
            job.NeedsRetry = false;
            job.Progress = new(id, "Waiting", 0, 0);
        }
        Notify();
        var acquired = false;
        try
        {
            await _applyGate.WaitAsync(cancellation.Token); acquired = true;
            var definition = Manager.Catalog.Components.Single(item => string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
            if (!ComponentAdapters.SupportsInstallation(definition))
                throw new InvalidOperationException(Text(ComponentRuntimeMessage.UnknownAdapter));
            if (ComponentAdapters.RequiresAppApproval(definition) && UnavailableReason(definition) is { } reason)
                throw new InvalidOperationException(reason);
            var progress = new Progress<ComponentProgress>(value =>
            {
                lock (_stateLock) { if (job.Cancellation != cancellation) return; job.Progress = value; }
                ProgressChanged?.Invoke(value);
            });
            await Manager.InstallAsync(definition, progress, cancellation.Token, Manager.GetPreference(id).MirrorUrl);
            if (ComponentAdapters.IsShader(definition) && Manager.GetPreference(id).Enabled)
                await TransactAsync(transaction => ApplyCoreAsync(transaction));
            job.Message = Text(ComponentRuntimeMessage.Installed);
        }
        catch (OperationCanceledException) { job.NeedsRetry = true; job.Message = Text(ComponentRuntimeMessage.Cancelled); }
        catch (Exception ex)
        {
            job.NeedsRetry = true;
            job.Message = ex.Message;
            _host.Log?.Invoke(ex, "Component installation failed: " + id);
        }
        finally
        {
            if (acquired) _applyGate.Release();
            lock (_stateLock) { job.Cancellation = null; cancellation.Dispose(); }
            Notify();
        }
    }

    public void Cancel(string id)
    {
        lock (_stateLock) Job(id).Cancellation?.Cancel();
    }

    public async Task SaveSourceAsync(string id, string mirror)
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try
        {
            var preference = Manager.GetPreference(id);
            preference.MirrorUrl = mirror.Trim();
            await Manager.SavePreferenceAsync(preference);
        }
        finally { _applyGate.Release(); }
        Notify();
    }

    /// <summary>Replaces an explicitly supplied complete preference. For field edits use the mutator overload.</summary>
    public Task ChangePreferenceAsync(ComponentPreference preference)
    {
        var snapshot = CopyPreference(preference);
        return ChangePreferenceCoreAsync(snapshot.Id, _ => snapshot);
    }

    /// <summary>Reads the newest preferences under the transaction lock before changing the requested field.</summary>
    public Task ChangePreferenceAsync(string id, Action<ComponentPreference> update)
    {
        ArgumentNullException.ThrowIfNull(update);
        return ChangePreferenceCoreAsync(id, current => { update(current); return current; });
    }

    private async Task ChangePreferenceCoreAsync(string id, Func<ComponentPreference, ComponentPreference> update)
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try
        {
            var preference = update(Manager.GetPreference(id));
            if (!string.Equals(preference.Id, id, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("A preference edit cannot change the component ID.");
            await TransactAsync(async transaction =>
            {
                await ApplyCoreAsync(transaction, new Dictionary<string, ComponentPreference>(StringComparer.OrdinalIgnoreCase) { [id] = preference });
                await Manager.SavePreferenceAsync(preference);
            });
        }
        finally { _applyGate.Release(); }
        Notify();
    }

    public async Task UninstallAsync(string id)
    {
        await EnsureLoadedAsync();
        if (Job(id).Running) throw new InvalidOperationException(Text(ComponentRuntimeMessage.Busy));
        await _applyGate.WaitAsync();
        try
        {
            if (Job(id).Running) throw new InvalidOperationException(Text(ComponentRuntimeMessage.Busy));
            if (ComponentAdapters.IsApprovedPackageId(id))
            {
                await Manager.UninstallAsync(id);
            }
            else
            {
                var preference = Manager.GetPreference(id); preference.Enabled = false;
                await TransactAsync(async transaction =>
                {
                    await ApplyCoreAsync(transaction, new Dictionary<string, ComponentPreference>(StringComparer.OrdinalIgnoreCase) { [id] = preference });
                    try { await Manager.UninstallAsync(id); }
                    catch
                    {
                        // If physical removal started, deleted files cannot be restored by setting mpv paths.
                        // Keep that package disabled and its native references removed; report the removal error.
                        if ((await Manager.InspectAsync(id)).Status != ComponentInstallStatus.Installed)
                            transaction.KeepSafeDisabledState = true;
                        throw;
                    }
                });
            }
            Job(id).NeedsRetry = false;
            Job(id).Message = Text(ComponentRuntimeMessage.Removed);
        }
        finally { _applyGate.Release(); }
        Notify();
    }

    public async Task MoveAsync(string id, int delta)
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try
        {
            var rows = (await RowsCoreAsync()).Where(row => ComponentAdapters.IsShader(row.Definition)
                || row.Inspection.Installation is { } installation && ComponentAdapters.IsShader(installation.Definition)).ToList();
            var index = rows.FindIndex(row => string.Equals(row.Definition.Id, id, StringComparison.OrdinalIgnoreCase));
            var other = index + delta;
            if (index < 0 || other < 0 || other >= rows.Count) return;
            (rows[index], rows[other]) = (rows[other], rows[index]);
            var preferences = rows.Select((row, order) => { var value = CopyPreference(row.Preference); value.Order = order; return value; }).ToArray();
            var replacements = preferences.ToDictionary(value => value.Id, StringComparer.OrdinalIgnoreCase);
            await TransactAsync(async transaction =>
            {
                await ApplyCoreAsync(transaction, replacements);
                await Manager.SavePreferencesAsync(preferences);
            });
        }
        finally { _applyGate.Release(); }
        Notify();
    }

    public async Task ApplySavedAsync()
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try { await TransactAsync(transaction => ApplyCoreAsync(transaction)); }
        finally { _applyGate.Release(); }
        Notify();
    }

    public async Task ApplyLocalShadersAsync(string editorValue)
    {
        await EnsureLoadedAsync();
        await _applyGate.WaitAsync();
        try
        {
            if (_host.LocalShaderUnavailableReason() is { } reason) throw new InvalidOperationException(reason);
            var paths = editorValue.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                .Where(path => !path.StartsWith('!')).ToArray();
            await TransactAsync(async transaction =>
            {
                await WriteVerifiedAsync(transaction, paths, []);
                lock (_stateLock) { _ownedPaths = []; _active.Clear(); _activeSelections.Clear(); }
                await ApplyCoreAsync(transaction);
            });
        }
        finally { _applyGate.Release(); }
        Notify();
    }

    private async Task ApplyCoreAsync(ChainTransaction transaction, IReadOnlyDictionary<string, ComponentPreference>? replacements = null)
    {
        var ids = Manager.Catalog.Components.Select(item => item.Id).Concat(Manager.EnumerateInstalledIds()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var targets = new List<(ComponentPreference Preference, ComponentInstallation Installation)>();
        foreach (var id in ids)
        {
            var preference = replacements is not null && replacements.TryGetValue(id, out var replacement) ? replacement : Manager.GetPreference(id);
            if (!preference.Enabled) continue;
            var inspection = await Manager.InspectAsync(id);
            if (inspection.Status != ComponentInstallStatus.Installed || inspection.Installation is null)
            {
                if (replacements?.ContainsKey(id) == true) throw new InvalidOperationException(Text(ComponentRuntimeMessage.Damaged));
                continue;
            }
            var definition = inspection.Installation.Definition;
            if (ComponentAdapters.RequiresAppApproval(definition)) continue;
            if (UnavailableReason(definition) is { } reason) throw new InvalidOperationException(reason);
            foreach (var dependency in definition.Dependencies)
                if ((await Manager.InspectAsync(dependency)).Status != ComponentInstallStatus.Installed)
                    throw new InvalidOperationException(Text(ComponentRuntimeMessage.MissingDependency) + ": " + dependency);
            targets.Add((preference, inspection.Installation));
        }
        IReadOnlyList<string> previousOwned;
        lock (_stateLock) previousOwned = _ownedPaths;
        if (targets.Count == 0 && previousOwned.Count == 0)
        { lock (_stateLock) { _active.Clear(); _activeSelections.Clear(); } return; }
        if (_host.LocalShaderUnavailableReason() is { } localReason) throw new InvalidOperationException(localReason);
        var selections = targets.OrderBy(item => item.Preference.Order).ThenBy(item => item.Preference.Id, StringComparer.Ordinal)
            .Select(item =>
            {
                var preset = ComponentAdapters.Resolve(item.Installation.Definition.Adapter, item.Preference.Preset);
                return (item.Preference.Id, Selection: new ActiveSelection(item.Installation.Definition.Adapter, preset.Id,
                    preset.Files.ToArray(), preset.Files.Select(file => Manager.GetInstalledPath(item.Preference.Id, file)).ToArray()));
            }).ToArray();
        var desired = selections.SelectMany(item => item.Selection.Paths).ToArray();
        var current = _host.ReadShaderPaths().ToArray();
        var plan = ComponentShaderChain.Plan(current, previousOwned, desired);
        await WriteVerifiedAsync(transaction, plan.Paths, plan.OwnedPaths, current);
        lock (_stateLock)
        {
            _ownedPaths = plan.OwnedPaths;
            _active.Clear(); _activeSelections.Clear();
            foreach (var item in selections) { _active.Add(item.Id); _activeSelections[item.Id] = item.Selection; }
        }
    }

    private async Task WriteVerifiedAsync(ChainTransaction transaction, IReadOnlyList<string> paths,
        IReadOnlyList<string> owned, IReadOnlyList<string>? current = null)
    {
        transaction.OriginalChain ??= (current ?? _host.ReadShaderPaths()).ToArray();
        foreach (var path in owned) transaction.AttemptedOwned.Add(path);
        transaction.WriteAttempted = true;
        if (!await _host.WriteShaderPaths(paths) || !_host.ReadShaderPaths().SequenceEqual(paths, StringComparer.Ordinal))
            throw new InvalidOperationException(Text(ComponentRuntimeMessage.ApplyFailed));
    }

    private async Task TransactAsync(Func<ChainTransaction, Task> operation)
    {
        ChainTransaction transaction;
        lock (_stateLock) transaction = new(_ownedPaths.ToArray(), _active.ToArray(), new(_activeSelections, StringComparer.OrdinalIgnoreCase));
        try { await operation(transaction); }
        catch (Exception original)
        {
            if (transaction.KeepSafeDisabledState) throw;
            if (transaction.WriteAttempted && transaction.OriginalChain is not null)
            {
                try
                {
                    if (!await _host.WriteShaderPaths(transaction.OriginalChain)
                        || !_host.ReadShaderPaths().SequenceEqual(transaction.OriginalChain, StringComparer.Ordinal))
                        throw new InvalidOperationException("Rollback verification failed.");
                }
                catch (Exception rollback)
                {
                    lock (_stateLock)
                    {
                        _active.Clear();
                        _activeSelections.Clear();
                        _ownedPaths = transaction.OriginalOwned.Concat(transaction.AttemptedOwned).Distinct(StringComparer.Ordinal).ToArray();
                    }
                    throw new AggregateException(Text(ComponentRuntimeMessage.ApplyFailed) + " / rollback could not be verified", original, rollback);
                }
            }
            lock (_stateLock)
            {
                _ownedPaths = transaction.OriginalOwned;
                _active.Clear();
                foreach (var id in transaction.OriginalActive) _active.Add(id);
                _activeSelections.Clear();
                foreach (var item in transaction.OriginalSelections) _activeSelections[item.Key] = item.Value;
            }
            throw;
        }
    }

    private string Text(ComponentRuntimeMessage message) => _host.Message(message);
    private void Notify() => Changed?.Invoke();
    private static ComponentPreference CopyPreference(ComponentPreference value) => new()
    { Id = value.Id, Enabled = value.Enabled, Order = value.Order, Preset = value.Preset, MirrorUrl = value.MirrorUrl, Parameters = new(value.Parameters, StringComparer.Ordinal) };

    private sealed record ActiveSelection(string Adapter, string Preset, string[] RelativeFiles, string[] Paths);

    private sealed class ChainTransaction(string[] originalOwned, string[] originalActive, Dictionary<string, ActiveSelection> originalSelections)
    {
        internal string[] OriginalOwned { get; } = originalOwned;
        internal string[] OriginalActive { get; } = originalActive;
        internal Dictionary<string, ActiveSelection> OriginalSelections { get; } = originalSelections;
        internal string[]? OriginalChain { get; set; }
        internal bool WriteAttempted { get; set; }
        internal bool KeepSafeDisabledState { get; set; }
        internal HashSet<string> AttemptedOwned { get; } = new(StringComparer.Ordinal);
    }
}
