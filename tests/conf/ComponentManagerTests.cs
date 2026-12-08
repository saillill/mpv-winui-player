using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using mpv_winui.Domains.Components;

namespace mpv_winui_test;

[TestFixture]
public sealed class ComponentManagerTests
{
    private string _root = null!;
    private Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _respond = null!;
    private HttpClient _http = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-component-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        _http = new HttpClient(new Handler((r, c) => _respond(r, c)));
    }

    [TearDown]
    public void TearDown()
    {
        _http.Dispose();
        if (Directory.Exists(_root)) Directory.Delete(_root, true);
    }

    [Test]
    public async Task DownloadFailureLeavesNoInstalledPackageAndRetryCanSucceed()
    {
        var manager = Manager();
        var definition = Definition("payload"u8.ToArray());
        Assert.ThrowsAsync<HttpRequestException>(async () => await manager.InstallAsync(definition));
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        Reply("payload"u8.ToArray());
        await manager.InstallAsync(definition);
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Installed));
    }

    [Test]
    public async Task HashMismatchAndCancellationNeverPublishPartialInstall()
    {
        var manager = Manager();
        Reply("wrong!!"u8.ToArray());
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(Definition("payload"u8.ToArray())));
        using var cancel = new CancellationTokenSource();
        _respond = async (_, token) => { cancel.Cancel(); await Task.Delay(10, token); return new HttpResponseMessage(); };
        Assert.That(async () => await manager.InstallAsync(Definition("payload"u8.ToArray()), cancellationToken: cancel.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        Assert.That(Directory.EnumerateDirectories(_root, ".staging-*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public async Task InspectDetectsMissingAndChangedInstalledFilesAndRepairWorks()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        var path = manager.GetInstalledPath("test-shader", "test.glsl");
        await File.WriteAllTextAsync(path, "changed");
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
        await manager.InstallAsync(Definition(bytes));
        File.Delete(path);
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
        await manager.InstallAsync(Definition(bytes));
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Installed));
    }

    [Test]
    public async Task FailedUpdateKeepsPriorVersionAndPreferences()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        await manager.SavePreferenceAsync(new() { Id = "test-shader", Enabled = true, Preset = "quality", Parameters = new() { ["strength"] = .25 } });
        var update = Definition("new!!!!"u8.ToArray()); update.Version = "2.0";
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(update));
        var inspected = await manager.InspectAsync("test-shader");
        Assert.That(inspected.Installation!.Definition.Version, Is.EqualTo("1.0"));
        Assert.That(manager.GetPreference("test-shader").Enabled, Is.True);
        Assert.That(manager.GetPreference("test-shader").Parameters["strength"], Is.EqualTo(.25));
    }

    [Test]
    public async Task CatalogRefreshDoesNotChangeInstalledVersionOrLocalPreferences()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        await manager.SavePreferenceAsync(new() { Id = "test-shader", Enabled = true, Order = 7, Preset = "quality", MirrorUrl = "https://mirror.example/test.glsl", Parameters = new() { ["strength"] = .5 } });
        var next = Definition(bytes); next.Version = "2.0";
        Reply(JsonSerializer.SerializeToUtf8Bytes(new ComponentCatalog { Revision = "new", Components = [next] }, ComponentJsonContext.Default.ComponentCatalog));
        await manager.RefreshCatalogAsync(new("https://catalog.example/catalog.json"));
        Assert.That(manager.Catalog.Components[0].Version, Is.EqualTo("2.0"));
        Assert.That((await manager.InspectAsync("test-shader")).Installation!.Definition.Version, Is.EqualTo("1.0"));
        var reloaded = Manager();
        var preference = reloaded.GetPreference("test-shader");
        Assert.That(preference.Enabled && preference.Order == 7 && preference.Preset == "quality", Is.True);
        Assert.That(preference.Parameters["strength"], Is.EqualTo(.5));
        Assert.That(preference.MirrorUrl, Is.EqualTo("https://mirror.example/test.glsl"));
        preference.Parameters["strength"] = 9;
        Assert.That(reloaded.GetPreference("test-shader").Parameters["strength"], Is.EqualTo(.5));
    }

    [TestCase("../escape.glsl")]
    [TestCase("C:/escape.glsl")]
    [TestCase("dir/../../escape.glsl")]
    [TestCase("dir\\..\\..\\escape.glsl")]
    public async Task ZipTraversalIsRejected(string entry)
    {
        var bytes = Zip(entry); var definition = Definition(bytes); definition.Payloads[0].Archive = "zip";
        Reply(bytes); var manager = Manager();
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(definition));
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        Assert.That(File.Exists(Path.Combine(_root, "escape.glsl")), Is.False);
    }

    [Test]
    public async Task ZipSymlinkAndMissingRequiredFileAreRejected()
    {
        foreach (var bytes in new[] { Zip("link", symlink: true), Zip("other.glsl") })
        {
            Reply(bytes); var definition = Definition(bytes); definition.Payloads[0].Archive = "zip";
            Assert.ThrowsAsync<InvalidDataException>(async () => await Manager().InstallAsync(definition));
        }
        Assert.That((await Manager().InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
    }

    [Test]
    public async Task UninstallDisablesButPreservesParametersAndConcurrentInstallIsSerialized()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await Task.WhenAll(manager.InstallAsync(Definition(bytes)), manager.InstallAsync(Definition(bytes)));
        await manager.SavePreferenceAsync(new() { Id = "test-shader", Enabled = true, Preset = "quality", Parameters = new() { ["strength"] = .7 } });
        await manager.UninstallAsync("test-shader");
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
        var pref = Manager().GetPreference("test-shader");
        Assert.That(pref.Enabled, Is.False);
        Assert.That(pref.Parameters["strength"], Is.EqualTo(.7));
        Assert.That(pref.Preset, Is.EqualTo("quality"));
    }

    [Test]
    public async Task InvalidCatalogCannotReplacePreviouslyValidatedCache()
    {
        var manager = Manager(); var catalog = new ComponentCatalog { Revision = "good", Components = [Definition("payload"u8.ToArray())] };
        Reply(JsonSerializer.SerializeToUtf8Bytes(catalog, ComponentJsonContext.Default.ComponentCatalog));
        await manager.RefreshCatalogAsync(new("https://catalog.example/catalog.json"));
        var cache = await File.ReadAllBytesAsync(Path.Combine(_root, "catalog.json"));
        Reply("{\"schemaVersion\":99}"u8.ToArray());
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.RefreshCatalogAsync(new("https://catalog.example/catalog.json")));
        Assert.That(await File.ReadAllBytesAsync(Path.Combine(_root, "catalog.json")), Is.EqualTo(cache));
        Assert.That(manager.Catalog.Revision, Is.EqualTo("good"));
    }

    [Test]
    public async Task ProgressAndMirrorUseTheSameHashAndUntrustedPathsAreRejected()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Uri? source = null;
        _respond = (request, _) => { source = request.RequestUri; return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }); };
        var progress = new List<ComponentProgress>();
        await manager.InstallAsync(Definition(bytes), new InlineProgress(progress.Add), mirrorUrl: "https://mirror.example/payload.glsl");
        Assert.That(source!.Host, Is.EqualTo("mirror.example"));
        Assert.That(progress.Any(x => x.ReceivedBytes == bytes.Length && x.TotalBytes == bytes.Length), Is.True);
        Assert.Throws<InvalidDataException>(() => manager.GetInstalledPath("test-shader", "../escape"));
        Assert.Throws<InvalidDataException>(() => manager.GetInstalledPath("../escape", "test.glsl"));
    }

    [Test]
    public async Task CancellationDuringTransferKeepsPriorVersionAndLeavesNoStagingFiles()
    {
        var manager = Manager(); var original = "payload"u8.ToArray(); Reply(original);
        await manager.InstallAsync(Definition(original));
        var bytes = new byte[200_000]; bytes.AsSpan().Fill(42); Reply(bytes);
        var update = Definition(bytes); update.Version = "2.0";
        using var cancel = new CancellationTokenSource();
        var progress = new InlineProgress(value => { if (value.ReceivedBytes > 0) cancel.Cancel(); });
        Assert.That(async () => await manager.InstallAsync(update, progress, cancel.Token), Throws.InstanceOf<OperationCanceledException>());
        Assert.That((await manager.InspectAsync("test-shader")).Installation!.Definition.Version, Is.EqualTo("1.0"));
        Assert.That(Directory.EnumerateDirectories(_root, ".staging-*", SearchOption.AllDirectories), Is.Empty);
    }

    [Test]
    public async Task ValidZipInstallsAndOversizedExpandedArchiveIsRejected()
    {
        var manager = Manager(); var bytes = Zip("test.glsl"); Reply(bytes);
        var definition = Definition(bytes); definition.Payloads[0].Archive = "zip";
        await manager.InstallAsync(definition);
        Assert.That(await File.ReadAllTextAsync(manager.GetInstalledPath("test-shader", "test.glsl")), Is.EqualTo("payload"));
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            using var content = zip.CreateEntry("test.glsl", CompressionLevel.Fastest).Open();
            var chunk = new byte[1024 * 1024];
            for (var i = 0; i < 65; i++) content.Write(chunk);
        }
        bytes = memory.ToArray(); Reply(bytes); definition = Definition(bytes); definition.Version = "2.0"; definition.Payloads[0].Archive = "zip";
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(definition));
        Assert.That((await manager.InspectAsync("test-shader")).Installation!.Definition.Version, Is.EqualTo("1.0"));
    }

    [Test]
    public async Task TruncatedOrNullReceiptIsDamagedRatherThanAHealthyInstall()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        var receipt = Path.Combine(_root, "packages", "test-shader", "install.json");
        var json = await File.ReadAllTextAsync(receipt);
        await File.WriteAllTextAsync(receipt, json[..(json.Length / 2)]);
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
        await manager.InstallAsync(Definition(bytes));
        var installed = JsonSerializer.Deserialize(await File.ReadAllBytesAsync(receipt), ComponentJsonContext.Default.ComponentInstallation)!;
        installed.Files = null!;
        await File.WriteAllBytesAsync(receipt, JsonSerializer.SerializeToUtf8Bytes(installed, ComponentJsonContext.Default.ComponentInstallation));
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
    }

    [Test]
    public async Task InvalidCachedCatalogFallsBackToBundleAndCannotUseHttpOrDuplicateIds()
    {
        var catalog = new ComponentCatalog { Revision = "bundled", Components = [Definition("payload"u8.ToArray())] };
        var bundle = Path.Combine(_root, "bundled.json");
        await File.WriteAllBytesAsync(bundle, JsonSerializer.SerializeToUtf8Bytes(catalog, ComponentJsonContext.Default.ComponentCatalog));
        await File.WriteAllTextAsync(Path.Combine(_root, "catalog.json"), "invalid");
        var manager = Manager();
        Assert.That((await manager.LoadCatalogAsync(bundle)).Revision, Is.EqualTo("bundled"));
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.RefreshCatalogAsync(new("http://catalog.example/catalog.json")));
        catalog.Components.Add(Definition("payload"u8.ToArray()));
        Reply(JsonSerializer.SerializeToUtf8Bytes(catalog, ComponentJsonContext.Default.ComponentCatalog));
        Assert.ThrowsAsync<InvalidDataException>(async () => await manager.RefreshCatalogAsync(new("https://catalog.example/catalog.json")));
        Assert.That(manager.Catalog.Revision, Is.EqualTo("bundled"));
    }

    [Test]
    public void StorageLinksAreRejectedWithoutTouchingTheirTarget()
    {
        var target = Path.Combine(_root, "target"); Directory.CreateDirectory(target);
        var link = Path.Combine(_root, "link");
        try { Directory.CreateSymbolicLink(link, target); }
        catch (Exception e) when (e is UnauthorizedAccessException or IOException or PlatformNotSupportedException)
        { Assert.Ignore($"Symbolic link creation is unavailable: {e.GetType().Name}: {e.Message}"); }
        Assert.Throws<InvalidDataException>(() => new ComponentManager(link, _http));
        Assert.That(Directory.Exists(target), Is.True);
        Directory.Delete(link);
    }

    [Test]
    public async Task EnumerationKeepsCatalogRemovedAndDamagedReceiptsAndSkipsInvalidIds()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        await File.WriteAllTextAsync(Path.Combine(_root, "packages", "test-shader", "install.json"), "broken");
        var invalid = Path.Combine(_root, "packages", "bad name"); Directory.CreateDirectory(invalid);
        await File.WriteAllTextAsync(Path.Combine(invalid, "install.json"), "broken");
        Assert.That(manager.EnumerateInstalledIds(), Is.EqualTo(new[] { "test-shader" }));
        Assert.That(manager.Catalog.Components, Is.Empty);
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
    }

    [Test]
    public void AnIncompleteOrAbsentInstallCannotBeMarkedEnabled()
    {
        var manager = Manager();
        Assert.ThrowsAsync<InvalidOperationException>(async () => await manager.SavePreferenceAsync(new() { Id = "test-shader", Enabled = true }));
        Assert.That(manager.GetPreference("test-shader").Enabled, Is.False);
        Assert.That(File.Exists(Path.Combine(_root, "state.json")), Is.False);
    }

    [Test]
    public async Task PreferenceIdentityUsesTheSameCaseInsensitiveRulesAsWindowsPackagePaths()
    {
        var manager = Manager();
        await manager.SavePreferenceAsync(new() { Id = "test-shader", Preset = "old" });
        await manager.SavePreferenceAsync(new() { Id = "TEST-SHADER", Preset = "quality" });
        Assert.That(Manager().GetPreference("test-shader").Preset, Is.EqualTo("quality"));
        var state = JsonSerializer.Deserialize(await File.ReadAllBytesAsync(Path.Combine(_root, "state.json")), ComponentJsonContext.Default.ListComponentPreference)!;
        Assert.That(state, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task BatchPreferenceFailureLeavesEveryPreviousOrderAndParameterUntouched()
    {
        var manager = Manager();
        await manager.SavePreferencesAsync([new() { Id = "first", Order = 0, Parameters = new() { ["strength"] = .3 } }, new() { Id = "second", Order = 1 }]);
        var before = await File.ReadAllBytesAsync(Path.Combine(_root, "state.json"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await manager.SavePreferencesAsync([new() { Id = "first", Order = 1 }, new() { Id = "second", Order = 0, Enabled = true }]));
        Assert.That(await File.ReadAllBytesAsync(Path.Combine(_root, "state.json")), Is.EqualTo(before));
        Assert.That(manager.GetPreference("first").Parameters["strength"], Is.EqualTo(.3));
        Assert.That(manager.GetPreference("first").Order, Is.Zero);
    }

    [Test]
    public async Task RepairSourceCanChangeWithoutReenablingAnAlreadyDamagedWantedComponent()
    {
        var manager = Manager(); var bytes = "payload"u8.ToArray(); Reply(bytes);
        await manager.InstallAsync(Definition(bytes));
        await manager.SavePreferenceAsync(new() { Id = "test-shader", Enabled = true });
        File.Delete(manager.GetInstalledPath("test-shader", "test.glsl"));
        var preference = manager.GetPreference("test-shader"); preference.MirrorUrl = "https://mirror.example/test.glsl";
        await manager.SavePreferenceAsync(preference);
        Assert.That((await manager.InspectAsync("test-shader")).Status, Is.EqualTo(ComponentInstallStatus.Damaged));
        Assert.That(manager.GetPreference("test-shader").MirrorUrl, Is.EqualTo("https://mirror.example/test.glsl"));
    }

    private ComponentManager Manager() => new(_root, _http);
    private void Reply(byte[] bytes) => _respond = (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) });
    private static ComponentDefinition Definition(byte[] bytes) => new()
    {
        Id = "test-shader", Name = "Test", Description = "Test shader", Kind = "shader", Adapter = "test", Version = "1.0", OfficialUrl = "https://official.example/test", License = "MIT", Compatibility = "mpv gpu-next", Platforms = ["win-x64"],
        Payloads = [new() { FileName = "test.glsl", Url = "https://official.example/test.glsl", Archive = "file", Size = bytes.Length, Sha256 = Convert.ToHexString(SHA256.HashData(bytes)), RequiredFiles = ["test.glsl"] }]
    };
    private static byte[] Zip(string entryName, bool symlink = false)
    {
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var entry = zip.CreateEntry(entryName);
            if (symlink) entry.ExternalAttributes = unchecked((int)0xA1FF0000);
            using var writer = new StreamWriter(entry.Open()); writer.Write("payload");
        }
        return memory.ToArray();
    }
    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    { protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => send(request, cancellationToken); }
    private sealed class InlineProgress(Action<ComponentProgress> report) : IProgress<ComponentProgress>
    { public void Report(ComponentProgress value) => report(value); }
}
