using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The optional <c>Protocol</c> field: what the file may contain, what the reader does
/// with each shape, and what a save writes back.
///
/// <para>The compatibility requirement is a real one - this file already exists on
/// machines that predate WebDAV - so every case here is about a file that existed
/// BEFORE this round.</para>
/// </summary>
[TestFixture]
public class RemoteSourceProtocolTests
{
    private string _root = string.Empty;
    private string _file = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "mpvw-dav-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _file = Path.Combine(_root, "remote-media-sources.json");
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private RemoteMediaSourceStore Store => RemoteMediaSourceStore.At(_file);

    private void Write(string json) => File.WriteAllText(_file, json);

    // ---- what a file written before this round looks like ----------------------

    [Test]
    public async Task AFileWithNoProtocolFieldReadsAsSmb()
    {
        Write("""
            [
              {
                "Id": "0f989096-b3d9-4e07-b6b1-69a65919cf82",
                "Name": "Evidence share",
                "Root": "\\\\localhost\\C$\\media",
                "Kinds": 3
              }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Has.Count.EqualTo(1));
        Assert.That(load.Sources[0].Protocol, Is.EqualTo(RemoteProtocols.Smb));
        Assert.That(load.Sources[0].IsWebDav, Is.False);
        Assert.That(load.Sources[0].Id, Is.EqualTo(Guid.Parse("0f989096-b3d9-4e07-b6b1-69a65919cf82")));
        Assert.That(load.Sources[0].Kinds, Is.EqualTo(RemoteMediaKinds.Music | RemoteMediaKinds.Video));
    }

    /// <summary>
    /// Saving a list that is all SMB must produce the bytes the previous round wrote:
    /// no <c>Protocol</c> member appears for the default.
    /// </summary>
    [Test]
    public async Task SavingAnSmbListWritesNoProtocolField()
    {
        Write("""
            [
              { "Id": "0f989096-b3d9-4e07-b6b1-69a65919cf82", "Name": "Share", "Root": "\\\\nas\\media", "Kinds": 1 }
            ]
            """);

        var load = await Store.LoadAsync();

        await Store.SaveAsync(load.Sources);

        var text = await File.ReadAllTextAsync(_file);

        Assert.That(text, Does.Not.Contain("Protocol"),
            "an install that never used WebDAV must not gain a line it did not ask for");

        // And the id, name, root and kinds survive the round trip unchanged.
        using var document = JsonDocument.Parse(text);
        var record = document.RootElement[0];

        Assert.That(record.GetProperty("Id").GetString(),
            Is.EqualTo("0f989096-b3d9-4e07-b6b1-69a65919cf82"));
        Assert.That(record.GetProperty("Root").GetString(), Is.EqualTo(@"\\nas\media"));
        Assert.That(record.GetProperty("Kinds").GetInt32(), Is.EqualTo(1));
    }

    [Test]
    public async Task AWebDavRecordKeepsItsIdNameRootAndKinds()
    {
        Write("""
            [
              {
                "Id": "8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11",
                "Name": "NAS collection",
                "Root": "http://127.0.0.1:8099/dav/",
                "Kinds": 2,
                "Protocol": "webdav"
              }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Has.Count.EqualTo(1));

        var source = load.Sources[0];

        Assert.That(source.IsWebDav, Is.True);
        Assert.That(source.Id, Is.EqualTo(Guid.Parse("8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11")));
        Assert.That(source.Name, Is.EqualTo("NAS collection"));
        Assert.That(source.Root, Is.EqualTo("http://127.0.0.1:8099/dav/"));
        Assert.That(source.Kinds, Is.EqualTo(RemoteMediaKinds.Video));

        // And the save keeps it.
        await Store.SaveAsync(load.Sources);

        var text = await File.ReadAllTextAsync(_file);

        Assert.That(text, Does.Contain("\"Protocol\": \"webdav\""));
    }

    [Test]
    public async Task AnUnknownProtocolIsRefusedRatherThanReadAsSmb()
    {
        Write("""
            [
              { "Id": "8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11", "Name": "X", "Root": "\\\\nas\\media", "Kinds": 1, "Protocol": "sftp" }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.True,
            "a record claiming a protocol this build does not speak must be reported, not guessed at");
        Assert.That(load.Sources, Is.Empty);
    }

    [Test]
    public async Task AProtocolThatIsNotAStringIsRefused()
    {
        Write("""
            [
              { "Id": "8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11", "Name": "X", "Root": "\\\\nas\\media", "Kinds": 1, "Protocol": 2 }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.True);
    }

    [Test]
    public async Task AWebDavRootIsValidatedAsAWebDavRoot()
    {
        Write("""
            [
              { "Id": "8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11", "Name": "X", "Root": "\\\\nas\\media", "Kinds": 1, "Protocol": "webdav" }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.True, "a UNC path is not a collection URI");
    }

    [Test]
    public async Task AnSmbRootIsValidatedAsAnSmbRoot()
    {
        Write("""
            [
              { "Id": "8d1a1d5e-9e26-4f0f-9a5e-6a1e0f3a2b11", "Name": "X", "Root": "http://host/dav/", "Kinds": 1 }
            ]
            """);

        var load = await Store.LoadAsync();

        Assert.That(load.IsDamaged, Is.True, "an HTTP URI with no Protocol field is not a share");
    }

    /// <summary>
    /// Two roots that differ only in the case of a path segment are two collections.
    /// Treating them as one would make one of them unreachable.
    /// </summary>
    [Test]
    public void TwoWebDavRootsDifferingOnlyInCaseAreBothAllowed()
    {
        var first = Source("Media", "http://host/dav/Media/", RemoteProtocols.WebDav);
        var second = Source("media", "http://host/dav/media/", RemoteProtocols.WebDav);

        var result = RemoteMediaSourceStore.Upsert([first], second);

        Assert.That(result, Has.Count.EqualTo(2));
    }

    [Test]
    public void TwoWebDavRootsThatAreTheSameCollectionAreRefused()
    {
        var first = Source("A", "http://host/dav/media/", RemoteProtocols.WebDav);
        var second = Source("B", "http://HOST:80/dav/media/", RemoteProtocols.WebDav);

        Assert.Throws<InvalidDataException>(
            () => RemoteMediaSourceStore.Upsert([first], second),
            "the default port and host case fold, so these are one collection");
    }

    [Test]
    public void AnSmbAndAWebDavRootCannotCollide()
    {
        var smb = Source("share", @"\\nas\media");
        var dav = Source("collection", "http://nas/media/", RemoteProtocols.WebDav);

        var result = RemoteMediaSourceStore.Upsert([smb], dav);

        Assert.That(result, Has.Count.EqualTo(2));
    }

    /// <summary>
    /// A WebDAV root must not be reachable through the SMB rules: the two disagree
    /// about case and about what a boundary is, and the wrong rule accepts a root the
    /// browser then refuses to leave.
    /// </summary>
    [Test]
    public void ContainsUsesTheProtocolsOwnRule()
    {
        var dav = Source("collection", "http://host/dav/Media/", RemoteProtocols.WebDav);

        Assert.That(dav.Contains("http://host/dav/Media/a.mp4"), Is.True);
        Assert.That(dav.Contains("http://host/dav/Media/sub/a.mp4"), Is.True);
        Assert.That(dav.Contains("http://host/dav/media/a.mp4"), Is.False, "case-sensitive");
        Assert.That(dav.Contains("http://host/dav/Media2/a.mp4"), Is.False, "segment boundary");
        Assert.That(dav.Contains("http://elsewhere/dav/Media/a.mp4"), Is.False, "origin");
        Assert.That(dav.Contains(@"\\host\dav\Media\a.mp4"), Is.False, "a share path is not a URL");

        var smb = Source("share", @"\\host\dav\Media");

        Assert.That(smb.Contains(@"\\HOST\dav\media\a.mp4"), Is.True, "shares are case-insensitive");
        Assert.That(smb.Contains("http://host/dav/Media/a.mp4"), Is.False);
    }

    [Test]
    public void EditingARecordKeepsItsIdAndItsProtocol()
    {
        var source = Source("collection", "http://host/dav/", RemoteProtocols.WebDav);
        var renamed = source.Renamed("New name");
        var bothKinds = renamed.WithKinds(RemoteMediaKinds.Music | RemoteMediaKinds.Video);

        Assert.That(renamed.Id, Is.EqualTo(source.Id));
        Assert.That(renamed.IsWebDav, Is.True);
        Assert.That(bothKinds.Id, Is.EqualTo(source.Id));
        Assert.That(bothKinds.IsWebDav, Is.True, "switching libraries must not switch protocol");
        Assert.That(bothKinds.Kinds, Is.EqualTo(RemoteMediaKinds.Music | RemoteMediaKinds.Video));
    }

    [Test]
    public void TryCreateRefusesAWebDavRootButSaysWhichField()
    {
        Assert.That(
            RemoteMediaSource.TryCreate("nas", "http://user:pass@host/dav/", RemoteMediaKinds.Music,
                RemoteProtocols.WebDav, out _, out var error),
            Is.False);
        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidWebDavRoot));

        Assert.That(
            RemoteMediaSource.TryCreate("nas", @"\\nas\media", RemoteMediaKinds.Music,
                RemoteProtocols.WebDav, out _, out error),
            Is.False);
        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidWebDavRoot));
    }

    [Test]
    public void TryCreateNormalisesAWebDavRootWithTheWebDavRules()
    {
        Assert.That(
            RemoteMediaSource.TryCreate("nas", "HTTP://Host:80/dav/Media", RemoteMediaKinds.Music,
                RemoteProtocols.WebDav, out var source, out var error),
            Is.True, error.ToString());

        Assert.That(source!.Root, Is.EqualTo("http://host/dav/Media/"));
        Assert.That(source.Protocol, Is.EqualTo(RemoteProtocols.WebDav));
    }

    [Test]
    public void AbsentProtocolMeansSmbInTheFactoryToo()
    {
        Assert.That(
            RemoteMediaSource.TryCreate("nas", @"\\nas\media", RemoteMediaKinds.Music, out var source, out _),
            Is.True);

        Assert.That(source!.Protocol, Is.EqualTo(RemoteProtocols.Smb));
        Assert.That(source.IsWebDav, Is.False);
    }

    private static RemoteMediaSource Source(
        string name,
        string root,
        string protocol = RemoteProtocols.Smb)
    {
        Assert.That(
            RemoteMediaSource.TryCreate(name, root, RemoteMediaKinds.Music | RemoteMediaKinds.Video,
                protocol, out var source, out var error),
            Is.True, $"{name} / {root} refused as {error}");

        return source!;
    }
}
