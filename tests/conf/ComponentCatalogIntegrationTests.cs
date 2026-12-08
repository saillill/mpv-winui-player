using System.Net;
using System.Security.Cryptography;
using mpv_winui.Domains.Components;
using NUnit.Framework;

namespace mpv_conf_test;

[TestFixture]
public sealed class ComponentCatalogIntegrationTests
{
    [Test]
    public async Task BundledCatalog_MatchesSupportedAdapters_AndNeedsNoNetworkToBrowse()
    {
        var root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "catalog-contract-" + Guid.NewGuid().ToString("N"));
        try
        {
            using var http = new HttpClient(new NoNetwork());
            var manager = new ComponentManager(root, http);
            var catalog = await manager.LoadCatalogAsync(Path.Combine(TestContext.CurrentContext.TestDirectory, "component-catalog.json"));
            Assert.That(catalog.Components.Select(item => item.Id), Is.EquivalentTo(new[]
            {
                "anime4k", "fsrcnnx", ComponentAdapters.LyricRuntimeId,
                ComponentAdapters.LyricBaseModelId, ComponentAdapters.LyricSmallModelId, ComponentAdapters.WebResolverId,
            }));
            foreach (var definition in catalog.Components)
            {
                Assert.That(ComponentAdapters.SupportsInstallation(definition), Is.True, definition.Id);
                var declaredFiles = definition.Payloads.SelectMany(payload => payload.RequiredFiles).ToHashSet(StringComparer.Ordinal);
                foreach (var preset in ComponentAdapters.GetPresets(definition.Adapter))
                    Assert.That(preset.Files.All(declaredFiles.Contains), Is.True, definition.Id + ": " + preset.Id);
                if (ComponentAdapters.RequiresAppApproval(definition))
                    Assert.That(declaredFiles, Is.EquivalentTo(ComponentAdapters.ApprovedInstalledFiles(definition).Keys));
                Assert.That((await manager.InspectAsync(definition.Id)).Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
                Assert.That(manager.GetPreference(definition.Id).Enabled, Is.False);
                var origin = definition.Kind == "model" ? "https://huggingface.co/ggerganov/whisper.cpp/resolve/" : "https://github.com/";
                Assert.That(definition.Payloads.All(payload => payload.Url.StartsWith(origin, StringComparison.Ordinal)),
                    Is.True, "Bundled assets must remain official release downloads.");
            }
            var resolver = catalog.Components.Single(ComponentAdapters.IsWebResolver);
            var executable = resolver.Payloads.Single();
            Assert.That(resolver.Version, Is.EqualTo("2026.11.23"));
            Assert.That(resolver.Platforms, Is.EqualTo(new[] { "win-x64" }));
            Assert.That(executable.FileName, Is.EqualTo(ComponentAdapters.WebResolverExecutable));
            Assert.That(executable.Archive, Is.EqualTo("file"));
            Assert.That(executable.Size, Is.EqualTo(23627865));
            Assert.That(executable.Sha256,
                Is.EqualTo("622ed48023cac1daa52a3bf3a6ac38f03514de214b5f0fa069389fd0f6d17e5c"));
        }
        finally
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
    }

    [Test]
    public async Task ExistingCacheAndRefreshCannotReplaceOrRemovePinnedComponents()
    {
        var root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "catalog-trust-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var bundle = Path.Combine(TestContext.CurrentContext.TestDirectory, "component-catalog.json");
            var remote = System.Text.Json.JsonSerializer.Deserialize(await File.ReadAllBytesAsync(bundle), ComponentJsonContext.Default.ComponentCatalog)!;
            var approvedRuntime = remote.Components.Single(item => item.Id == ComponentAdapters.LyricRuntimeId);
            var officialRuntime = approvedRuntime.Payloads[0].Url;
            approvedRuntime.Payloads[0].Url = "https://example.com/runtime.zip";
            remote.Components.RemoveAll(item => item.Kind == "model");
            var rogue = System.Text.Json.JsonSerializer.Deserialize(await File.ReadAllBytesAsync(bundle), ComponentJsonContext.Default.ComponentCatalog)!
                .Components.Single(item => item.Id == ComponentAdapters.LyricRuntimeId);
            rogue.Id = "unapproved-runtime";
            remote.Components.Add(rogue);
            var forgedResolver = remote.Components.Single(ComponentAdapters.IsWebResolver);
            var officialResolver = forgedResolver.Payloads.Single().Url;
            forgedResolver.Payloads[0].Url = "https://example.com/yt-dlp.exe";
            forgedResolver.Kind = "shader";
            forgedResolver.Adapter = "anime4k";
            var rogueResolver = System.Text.Json.JsonSerializer.Deserialize(await File.ReadAllBytesAsync(bundle), ComponentJsonContext.Default.ComponentCatalog)!
                .Components.Single(ComponentAdapters.IsWebResolver);
            rogueResolver.Id = "unapproved-resolver";
            rogueResolver.Adapter = "YT-DLP";
            remote.Components.Add(rogueResolver);
            remote.Revision = "remote";
            var remoteBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(remote, ComponentJsonContext.Default.ComponentCatalog);
            await File.WriteAllBytesAsync(Path.Combine(root, "catalog.json"), remoteBytes);
            using var http = new HttpClient(new CatalogOnly(remoteBytes));
            var manager = new ComponentManager(root, http);
            var cached = await manager.LoadCatalogAsync(bundle);
            var refreshed = await manager.RefreshCatalogAsync(new("https://example.com/catalog.json"));
            foreach (var catalog in new[] { cached, refreshed })
            {
                Assert.That(catalog.Revision, Is.EqualTo("remote"));
                Assert.That(catalog.Components.Any(item => item.Id == rogue.Id), Is.False);
                Assert.That(catalog.Components.Any(item => item.Id == rogueResolver.Id), Is.False);
                Assert.That(catalog.Components.Count(ComponentAdapters.IsLyricTranscription), Is.EqualTo(3));
                Assert.That(catalog.Components.Single(item => item.Id == ComponentAdapters.LyricRuntimeId).Payloads[0].Url,
                    Is.EqualTo(officialRuntime));
                Assert.That(catalog.Components.Single(ComponentAdapters.IsWebResolver).Payloads[0].Url,
                    Is.EqualTo(officialResolver));
            }
            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(approvedRuntime));
            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(rogue));
            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(forgedResolver));
            Assert.ThrowsAsync<InvalidDataException>(async () => await manager.InstallAsync(rogueResolver));
        }
        finally { Directory.Delete(root, true); }
    }

    [Test]
    public async Task ResolverRequiresVerifiedFilesAndFinishesUsingThemBeforeUninstall()
    {
        var root = Path.Combine(TestContext.CurrentContext.WorkDirectory, "resolver-lease-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var defaultBundle = Path.Combine(TestContext.CurrentContext.TestDirectory, "component-catalog.json");
            var bundled = System.Text.Json.JsonSerializer.Deserialize(await File.ReadAllBytesAsync(defaultBundle),
                ComponentJsonContext.Default.ComponentCatalog)!;
            var resolver = bundled.Components.Single(ComponentAdapters.IsWebResolver);
            var payload = resolver.Payloads.Single();
            var file = new byte[] { 20, 26, 11, 23 };
            payload.Size = file.Length;
            payload.Sha256 = Convert.ToHexString(SHA256.HashData(file)).ToLowerInvariant();
            var bundle = Path.Combine(root, "catalog.json");
            await File.WriteAllBytesAsync(bundle, System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(bundled,
                ComponentJsonContext.Default.ComponentCatalog));
            using var http = new HttpClient(new ResolverMirror(file));
            var store = Path.Combine(root, "store");
            var manager = new ComponentManager(store, http);
            var runtime = new ComponentRuntime(manager, bundle, new ComponentRuntimeHost
            {
                ReadShaderPaths = () => throw new AssertionException("Resolver operations must not read shader properties."),
                WriteShaderPaths = _ => throw new AssertionException("Resolver operations must not write shader properties."),
                UnavailableReason = _ => null,
            });
            Assert.That((await runtime.GetWebResolverComponentAsync())!.Inspection.Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
            await runtime.SaveSourceAsync(resolver.Id, ResolverMirror.Url);
            await runtime.InstallAsync(resolver.Id);
            var installed = (await runtime.GetWebResolverComponentAsync())!.Inspection;
            Assert.That(installed.Status, Is.EqualTo(ComponentInstallStatus.Installed));

            var unexpected = Path.Combine(installed.Installation!.VersionPath, "unknown.dll");
            await File.WriteAllBytesAsync(unexpected, file);
            Assert.That((await runtime.GetWebResolverComponentAsync())!.Inspection.Status, Is.EqualTo(ComponentInstallStatus.Damaged));
            Assert.ThrowsAsync<InvalidDataException>(async () => await runtime.UseWebResolverAsync<bool>(
                _ => throw new AssertionException("An unexpected adjacent file must prevent execution."),
                CancellationToken.None));
            File.Delete(unexpected);

            var started = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var active = runtime.UseWebResolverAsync(async path =>
            {
                started.SetResult(path);
                await release.Task;
                return File.Exists(path);
            }, CancellationToken.None);
            try
            {
                var executable = await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
                Assert.That(executable, Is.EqualTo(Path.Combine(installed.Installation.VersionPath, payload.FileName)));
                var removal = runtime.UninstallAsync(resolver.Id);
                Assert.That(removal.IsCompleted, Is.False);
                release.SetResult();
                Assert.That(await active, Is.True);
                await removal;
                Assert.That((await runtime.GetWebResolverComponentAsync())!.Inspection.Status, Is.EqualTo(ComponentInstallStatus.NotInstalled));
            }
            finally { release.TrySetResult(); }
        }
        finally { Directory.Delete(root, true); }
    }

    private sealed class ResolverMirror(byte[] file) : HttpMessageHandler
    {
        internal const string Url = "https://example.com/mirrors/yt-dlp.exe";

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri!.AbsoluteUri, Is.EqualTo(Url));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(file) });
        }
    }

    private sealed class CatalogOnly(byte[] response) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.RequestUri!.AbsolutePath, Is.EqualTo("/catalog.json"));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(response) });
        }
    }

    private sealed class NoNetwork : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new AssertionException("Browsing the bundled catalog must not download anything.");
    }
}
