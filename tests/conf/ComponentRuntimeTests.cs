using System.Net;
using System.Security.Cryptography;
using mpv_winui.Domains.Components;

namespace mpv_winui_test;

[TestFixture]
public sealed class ComponentRuntimeTests
{
    private string _root = null!;
    private HttpClient _http = null!;
    private ComponentManager _manager = null!;
    private ComponentRuntime _runtime = null!;
    private ComponentCatalog _catalog = null!;
    private string[] _native = null!;
    private Func<IReadOnlyList<string>, Task<bool>> _set = null!;
    private Func<IReadOnlyList<string>> _get = null!;
    private Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond = null!;
    private string? _localReason;
    private int _writes;

    [SetUp]
    public async Task SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-runtime-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _native = ["~~/user.glsl"];
        _get = () => _native.ToArray();
        _set = paths => { _native = paths.ToArray(); return Task.FromResult(true); };
        _respond = (request, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        { Content = new ByteArrayContent(Payload(request.RequestUri!.AbsolutePath.EndsWith("16.glsl", StringComparison.Ordinal))) });
        _http = new HttpClient(new Handler((request, token) => _respond(request, token)));
        _manager = new(Path.Combine(_root, "store"), _http);
        _catalog = new() { Revision = "tests", Components = [Definition("alpha"), Definition("beta")] };
        var bundle = Path.Combine(_root, "catalog.json");
        await File.WriteAllBytesAsync(bundle, JsonSerializer.SerializeToUtf8Bytes(_catalog, ComponentJsonContext.Default.ComponentCatalog));
        _runtime = new(_manager, bundle, new ComponentRuntimeHost
        {
            ReadShaderPaths = () => _get(),
            WriteShaderPaths = paths => { _writes++; return _set(paths); },
            UnavailableReason = _ => null,
            LocalShaderUnavailableReason = () => _localReason,
        });
        _localReason = null; _writes = 0;
        await _runtime.EnsureLoadedAsync();
    }

    [TearDown]
    public void TearDown()
    {
        _http.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task FailedReadbackRestoresInitialChainAndOwnershipBeforeRetry()
    {
        await Installed("alpha");
        var calls = 0;
        _set = paths => { _native = ++calls == 1 ? paths.Concat(["unexpected.glsl"]).ToArray() : paths.ToArray(); return Task.FromResult(true); };
        Assert.ThrowsAsync<InvalidOperationException>(async () => await Enable("alpha"));
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
        Assert.That(_manager.GetPreference("alpha").Enabled || _runtime.IsActive("alpha"), Is.False);
        await Enable("alpha");
        await _runtime.ChangePreferenceAsync("alpha", value => value.Enabled = false);
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
    }

    [Test]
    public async Task PreferenceWriteFailureRestoresNativeChainAndLeavesSavedPreferenceUnchanged()
    {
        await Installed("alpha");
        await _manager.SavePreferenceAsync(new() { Id = "alpha", Parameters = new() { ["strength"] = .25 } });
        using (var locked = LockState())
        {
            var error = Assert.CatchAsync(async () => await Enable("alpha"));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
        Assert.That(_manager.GetPreference("alpha").Enabled || _runtime.IsActive("alpha"), Is.False);
        Assert.That(_manager.GetPreference("alpha").Parameters["strength"], Is.EqualTo(.25));
    }

    [Test]
    public async Task UnverifiedRollbackReportsBothFailuresAndClearsConfirmedActiveStatus()
    {
        await Installed("alpha");
        _set = paths => { _native = paths.ToArray(); return Task.FromResult(false); };
        var exception = Assert.ThrowsAsync<AggregateException>(async () => await Enable("alpha"));
        Assert.That(exception!.InnerExceptions, Has.Count.EqualTo(2));
        Assert.That(exception.Message, Does.Contain("rollback"));
        Assert.That(_runtime.IsActive("alpha"), Is.False);
        Assert.That(_manager.GetPreference("alpha").Enabled, Is.False);
    }

    [Test]
    public async Task LocalShaderSecondStageFailureRestoresTheWholeInitialChain()
    {
        await Installed("alpha"); await Enable("alpha");
        var original = _native.ToArray(); var calls = 0;
        _set = paths => { _native = paths.ToArray(); return Task.FromResult(++calls != 2); };
        Assert.ThrowsAsync<InvalidOperationException>(async () => await _runtime.ApplyLocalShadersAsync("edited.glsl"));
        Assert.That(_native, Is.EqualTo(original));
        Assert.That(_runtime.IsActive("alpha") && _manager.GetPreference("alpha").Enabled, Is.True);
        await _runtime.ChangePreferenceAsync("alpha", value => value.Enabled = false);
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
    }

    [Test]
    public async Task GetterFailureDoesNotWriteOrSaveAndLocalOwnershipBlocksBothStages()
    {
        await Installed("alpha");
        _get = () => throw new IOException("read failed");
        Assert.ThrowsAsync<IOException>(async () => await Enable("alpha"));
        Assert.That(_writes, Is.Zero);
        Assert.That(_manager.GetPreference("alpha").Enabled, Is.False);
        _get = () => _native;
        _localReason = "glsl-shaders-append is user-owned";
        Assert.ThrowsAsync<InvalidOperationException>(async () => await _runtime.ApplyLocalShadersAsync("edited.glsl"));
        Assert.That(_writes, Is.Zero);
    }

    [Test]
    public async Task QueuedMirrorAndPresetEditsPreserveLatestEnabledStateAndParameters()
    {
        await Installed("alpha");
        await _manager.SavePreferenceAsync(new() { Id = "alpha", Parameters = new() { ["strength"] = .4 } });
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        _set = async paths => { if (++calls == 1) { entered.SetResult(); await release.Task; } _native = paths.ToArray(); return true; };
        var enable = Enable("alpha"); await entered.Task;
        var mirror = _runtime.SaveSourceAsync("alpha", "https://mirror.example/alpha/");
        var preset = _runtime.ChangePreferenceAsync("alpha", value => value.Preset = "16");
        Assert.That(mirror.IsCompleted || preset.IsCompleted, Is.False);
        release.SetResult(); await Task.WhenAll(enable, mirror, preset);
        var preference = _manager.GetPreference("alpha");
        Assert.That(preference.Enabled, Is.True);
        Assert.That(preference.Preset, Is.EqualTo("16"));
        Assert.That(preference.MirrorUrl, Is.EqualTo("https://mirror.example/alpha/"));
        Assert.That(preference.Parameters["strength"], Is.EqualTo(.4));
        Assert.That(_native[^1], Does.EndWith("FSRCNNX_x2_16-0-4-1.glsl"));
    }

    [Test]
    public async Task EnableCannotSlipBetweenNativeUnlinkAndPhysicalUninstall()
    {
        await Installed("alpha"); await Enable("alpha");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _set = async paths => { entered.TrySetResult(); await release.Task; _native = paths.ToArray(); return true; };
        var uninstall = _runtime.UninstallAsync("alpha"); await entered.Task;
        var enable = Enable("alpha"); Assert.That(enable.IsCompleted, Is.False);
        release.SetResult(); await uninstall;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await enable);
        Assert.That((await _manager.InspectAsync("alpha")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
        Assert.That(_manager.GetPreference("alpha").Enabled || _runtime.IsActive("alpha"), Is.False);
    }

    [Test]
    public async Task DownloadCancellationReleasesQueuedApplyWithoutLeavingAReferenceToPartialFiles()
    {
        await Installed("alpha");
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _respond = async (_, token) => { entered.TrySetResult(); await Task.Delay(Timeout.Infinite, token); return new HttpResponseMessage(); };
        var install = _runtime.InstallAsync("beta"); await entered.Task;
        var enable = Enable("alpha"); Assert.That(enable.IsCompleted, Is.False);
        _runtime.Cancel("beta"); await Task.WhenAll(install, enable);
        Assert.That(_runtime.Job("beta").Running, Is.False);
        Assert.That(_runtime.Job("beta").Message, Is.EqualTo("Cancelled"));
        Assert.That((await _manager.InspectAsync("beta")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        Assert.That(_native, Has.Length.EqualTo(2));
        Assert.That(_runtime.IsActive("alpha"), Is.True);
    }

    [Test]
    public async Task MoveFailureRestoresBothOrderPreferencesAndTheOriginalNativeChain()
    {
        await Installed("alpha"); await Installed("beta");
        await Enable("alpha");
        await _runtime.ChangePreferenceAsync("beta", value => { value.Enabled = true; value.Order = 1; value.Parameters["strength"] = .2; });
        var original = _native.ToArray();
        using (var locked = LockState())
        {
            var error = Assert.CatchAsync(async () => await _runtime.MoveAsync("beta", -1));
            Assert.That(error, Is.InstanceOf<IOException>().Or.InstanceOf<UnauthorizedAccessException>());
        }
        Assert.That(_native, Is.EqualTo(original));
        Assert.That(_manager.GetPreference("alpha").Order, Is.Zero);
        Assert.That(_manager.GetPreference("beta").Order, Is.EqualTo(1));
        Assert.That(_manager.GetPreference("beta").Parameters["strength"], Is.EqualTo(.2));
        await _runtime.MoveAsync("beta", -1);
        Assert.That(_native[1], Does.Contain("beta"));
        Assert.That(_manager.GetPreference("beta").Order, Is.Zero);
    }

    [Test]
    public async Task RemovedCatalogEntryRemainsDisableableAndUninstallable()
    {
        await Installed("alpha"); await Enable("alpha");
        var catalog = JsonSerializer.SerializeToUtf8Bytes(new ComponentCatalog { Revision = "removed" }, ComponentJsonContext.Default.ComponentCatalog);
        _respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(catalog) });
        await _runtime.RefreshCatalogAsync();
        var row = (await _runtime.GetRowsAsync()).Single();
        Assert.That(row.InCatalog, Is.False);
        Assert.That(row.Definition.Id, Is.EqualTo("alpha"));
        await _runtime.UninstallAsync("alpha");
        Assert.That(await _runtime.GetRowsAsync(), Is.Empty);
        Assert.That(_native, Is.EqualTo(new[] { "~~/user.glsl" }));
    }

    [Test]
    public async Task APreexistingUserReferenceToTheSamePackageFileIsNeverClaimedOrRemoved()
    {
        await Installed("alpha");
        var original = new[] { "~~/user.glsl", _manager.GetInstalledPath("alpha", "FSRCNNX_x2_8-0-4-1.glsl") };
        _native = original.ToArray();
        await Enable("alpha");
        await _runtime.ChangePreferenceAsync("alpha", value => value.Enabled = false);
        Assert.That(_native, Is.EqualTo(original));
    }

    [Test]
    public void OptionalManagerFailuresAreDeferredUntilTheComponentFeatureIsUsed()
    {
        var created = false;
        var runtime = new ComponentRuntime(() => { created = true; throw new InvalidDataException("bad optional state"); }, "unused", new ComponentRuntimeHost
        { ReadShaderPaths = () => [], WriteShaderPaths = _ => Task.FromResult(true), UnavailableReason = _ => null });
        Assert.That(created, Is.False);
        Assert.ThrowsAsync<InvalidDataException>(async () => await runtime.EnsureLoadedAsync());
        Assert.That(created, Is.True);
    }

    [Test]
    public async Task FailedNewVersionActivationDoesNotDescribeTheNewReceiptAsActive()
    {
        await Installed("alpha"); await Enable("alpha");
        var original = _native.ToArray();
        _manager.Catalog.Components.Single(value => value.Id == "alpha").Version = "2.0";
        var calls = 0;
        _set = paths => { _native = paths.ToArray(); return Task.FromResult(++calls != 1); };
        await _runtime.InstallAsync("alpha");
        Assert.That((await _manager.InspectAsync("alpha")).Installation!.Definition.Version, Is.EqualTo("2.0"));
        Assert.That(_native, Is.EqualTo(original));
        Assert.That(_runtime.Job("alpha").Message, Does.Contain("ApplyFailed"));
        Assert.That(_runtime.IsActive("alpha"), Is.False);
        await _runtime.ApplySavedAsync();
        Assert.That(_runtime.IsActive("alpha"), Is.True);
        Assert.That(_native[^1], Does.Contain("2.0"));
    }

    [Test]
    public async Task ActiveStatusRequiresCurrentNativeReferencesAndReadErrorsAreNotSuccess()
    {
        await Installed("alpha"); await Enable("alpha");
        Assert.That(_runtime.IsActive("alpha"), Is.True);
        _native = ["external.glsl"];
        Assert.That(_runtime.IsActive("alpha"), Is.False);
        _get = () => throw new IOException("no player");
        Assert.That(_runtime.IsActive("alpha"), Is.False);
    }

    private Task Enable(string id) => _runtime.ChangePreferenceAsync(id, value => value.Enabled = true);
    private Task Installed(string id) => _manager.InstallAsync(_catalog.Components.Single(value => value.Id == id));
    private FileStream LockState() => new(Path.Combine(_root, "store", "state.json"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    private static byte[] Payload(bool large) => Encoding.UTF8.GetBytes(large ? "sixteen" : "eight");
    private static ComponentDefinition Definition(string id) => new()
    {
        Id = id, Name = id, Kind = "shader", Adapter = "fsrcnnx", Version = "1.1", OfficialUrl = "https://official.example/" + id,
        License = "MIT", Compatibility = "gpu-next", Platforms = ["win-x64"],
        Payloads = new[] { 8, 16 }.Select(size => new ComponentPayload
        {
            FileName = $"FSRCNNX_x2_{size}-0-4-1.glsl", Url = $"https://official.example/{id}/{size}.glsl", Archive = "file",
            Size = Payload(size == 16).Length, Sha256 = Convert.ToHexString(SHA256.HashData(Payload(size == 16))),
            RequiredFiles = [$"FSRCNNX_x2_{size}-0-4-1.glsl"],
        }).ToList(),
    };
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken); }
}
