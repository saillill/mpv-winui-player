using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_conf_test;

/// <summary>
/// The network-source record: what a UNC root is allowed to be, and what survives
/// an edit.
///
/// <para>These are the rules the store enforces on every load and every save, so
/// they are tested against the type rather than through a dialog: a rule that only
/// holds while the dialog is open is a rule the file does not have.</para>
/// </summary>
[TestFixture]
public class RemoteMediaSourceTests
{
    [TestCase(@"\\nas\media", @"\\nas\media")]
    [TestCase(@"\\nas\media\", @"\\nas\media")]
    [TestCase(@"\\nas\media\\", @"\\nas\media")]
    [TestCase(@"\\nas\media\Music\2024", @"\\nas\media\Music\2024")]
    [TestCase(@"  \\nas\media  ", @"\\nas\media")]
    [TestCase(@"\\NAS\Media", @"\\NAS\Media")]
    [TestCase(@"\\192.168.1.10\share", @"\\192.168.1.10\share")]
    [TestCase(@"\\localhost\C$\Users\me\Media", @"\\localhost\C$\Users\me\Media")]
    public void AcceptsAndCanonicalisesUncRoots(string input, string expected)
    {
        Assert.That(RemoteMediaSource.TryNormalizeUnc(input, out var normalized), Is.True, input);
        Assert.That(normalized, Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void RefusesAnEmptyRoot(string? input) =>
        Assert.That(RemoteMediaSource.TryNormalizeUnc(input, out _), Is.False);

    [TestCase(@"smb://nas/media", TestName = "Refuses a URL with a scheme")]
    [TestCase(@"//nas/media", TestName = "Refuses a forward-slash URL")]
    [TestCase(@"\\?\UNC\nas\media", TestName = "Refuses a device path")]
    [TestCase(@"\\.\PhysicalDrive0", TestName = "Refuses a device path with a dot")]
    [TestCase(@"\\nas", TestName = "Refuses a server without a share")]
    [TestCase(@"nas\media", TestName = "Refuses a relative path")]
    [TestCase(@"C:\Media", TestName = "Refuses a local drive path")]
    [TestCase(@"\Media", TestName = "Refuses a root-relative path")]
    [TestCase(@"Z:\Media", TestName = "Refuses a mapped-drive path")]
    [TestCase(@"\\nas\share:password", TestName = "Refuses an embedded credential")]
    [TestCase(@"\\user@nas\share", TestName = "Refuses a user-in-host spelling")]
    [TestCase(@"\\nas\sha re\..\x", TestName = "Refuses a parent segment")]
    [TestCase(@"\\nas\share\.\x", TestName = "Refuses a current segment")]
    [TestCase(@"\\nas\sha|re", TestName = "Refuses an illegal character")]
    [TestCase(@"\\nas\share\x*", TestName = "Refuses a wildcard")]
    [TestCase(@"\\nas\share\dir<", TestName = "Refuses an angle bracket")]
    [TestCase(@"\\nas\share\dir.", TestName = "Refuses a segment ending in a dot")]
    [TestCase(@"\\nas\share\dir \x", TestName = "Refuses an INTERIOR segment ending in a space")]
    [TestCase(@"\\nas\share\dir \x\y", TestName = "Refuses an interior segment ending in a space, deeper")]
    [TestCase(@"\\nas\share\tab\there", TestName = "Refuses nothing here, sanity")]
    public void RefusesRootsOutsideTheSupportedShapes(string input)
    {
        if (input == @"\\nas\share\tab\there")
        {
            Assert.That(RemoteMediaSource.TryNormalizeUnc(input, out _), Is.True);

            return;
        }

        Assert.That(RemoteMediaSource.TryNormalizeUnc(input, out var normalized), Is.False, input);
        Assert.That(normalized, Is.Empty);
    }

    /// <summary>
    /// A trailing space at the END of the whole path is trimmed, not refused.
    ///
    /// <para>That is what Windows itself does: a pasted path routinely carries a
    /// trailing space, and the file system never creates a name that ends in one.
    /// Refusing it would be refusing a path the redirector reads happily, which is
    /// the more confusing of the two answers. An INTERIOR segment ending in a space
    /// is still refused - see the case above - because that is a name the file
    /// system cannot represent.</para>
    /// </summary>
    [Test]
    public void AWholePathTrailingSpaceIsTrimmedRatherThanRefused()
    {
        Assert.That(RemoteMediaSource.TryNormalizeUnc(@"\\nas\share\dir ", out var normalized), Is.True);
        Assert.That(normalized, Is.EqualTo(@"\\nas\share\dir"));

        Assert.That(RemoteMediaSource.TryNormalizeUnc(@"\\nas\share\dir  ", out var two), Is.True);
        Assert.That(two, Is.EqualTo(@"\\nas\share\dir"));
    }

    [Test]
    public void RefusesAControlCharacter()
    {
        var root = "\\\\nas\\sha" + (char)0x01 + "re";

        Assert.That(RemoteMediaSource.TryNormalizeUnc(root, out _), Is.False);
    }

    [TestCase("Living room", "Living room")]
    [TestCase("  Living room  ", "Living room")]
    [TestCase("Nas / 媒体", "Nas / 媒体")]
    public void AcceptsAndTrimsNames(string input, string expected)
    {
        Assert.That(RemoteMediaSource.TryNormalizeName(input, out var normalized), Is.True);
        Assert.That(normalized, Is.EqualTo(expected));
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("   ")]
    public void RefusesBlankNames(string? input) =>
        Assert.That(RemoteMediaSource.TryNormalizeName(input, out _), Is.False);

    [Test]
    public void RefusesANameWithALineBreak() =>
        Assert.That(RemoteMediaSource.TryNormalizeName("nas\nsecond line", out _), Is.False);

    [Test]
    public void RefusesANamePastTheLimit() =>
        Assert.That(
            RemoteMediaSource.TryNormalizeName(new string('a', RemoteMediaSource.MaxNameLength + 1), out _),
            Is.False);

    [Test]
    public void AcceptsANameExactlyAtTheLimit() =>
        Assert.That(
            RemoteMediaSource.TryNormalizeName(new string('a', RemoteMediaSource.MaxNameLength), out _),
            Is.True);

    [Test]
    public void CreateNeedsAtLeastOneLibrary()
    {
        Assert.That(
            RemoteMediaSource.TryCreate("nas", @"\\nas\media", RemoteMediaKinds.None, out _, out var error),
            Is.False);

        Assert.That(error, Is.EqualTo(RemoteSourceError.InvalidKinds));
    }

    [Test]
    public void CreateRefusesAFlagOutsideTheTwoLibraries()
    {
        var kinds = RemoteMediaKinds.Music | (RemoteMediaKinds)4;

        Assert.That(RemoteMediaSource.IsUsableKinds(kinds), Is.False);
    }

    [Test]
    public void CreateGivesAFreshNonEmptyId()
    {
        Assert.That(RemoteMediaSource.TryCreate("nas", @"\\nas\media", RemoteMediaKinds.Video, out var first, out _), Is.True);
        Assert.That(RemoteMediaSource.TryCreate("nas", @"\\nas\media", RemoteMediaKinds.Video, out var second, out _), Is.True);

        Assert.That(first!.Id, Is.Not.EqualTo(Guid.Empty));
        Assert.That(first.Id, Is.Not.EqualTo(second!.Id));
    }

    [Test]
    public void CreateReportsWhichFieldWasWrong()
    {
        Assert.That(
            RemoteMediaSource.TryCreate("  ", @"\\nas\media", RemoteMediaKinds.Music, out _, out var nameError),
            Is.False);

        Assert.That(nameError, Is.EqualTo(RemoteSourceError.InvalidName));

        Assert.That(
            RemoteMediaSource.TryCreate("nas", "smb://nas/media", RemoteMediaKinds.Music, out _, out var rootError),
            Is.False);

        Assert.That(rootError, Is.EqualTo(RemoteSourceError.InvalidRoot));
    }

    [Test]
    public void RenameKeepsTheId()
    {
        var source = Source("nas", @"\\nas\media");

        var renamed = source.Renamed("Living room");

        Assert.That(renamed.Id, Is.EqualTo(source.Id));
        Assert.That(renamed.Name, Is.EqualTo("Living room"));
        Assert.That(renamed.Root, Is.EqualTo(source.Root));
    }

    [Test]
    public void ChangingLibrariesKeepsTheId()
    {
        var source = Source("nas", @"\\nas\media", RemoteMediaKinds.Music);

        var moved = source.WithKinds(RemoteMediaKinds.Video);

        Assert.That(moved.Id, Is.EqualTo(source.Id));
        Assert.That(moved.Kinds, Is.EqualTo(RemoteMediaKinds.Video));
    }

    [Test]
    public void ChangingLibrariesRefusesAnEmptyChoice()
    {
        var source = Source("nas", @"\\nas\media");

        Assert.Throws<ArgumentException>(() => source.WithKinds(RemoteMediaKinds.None));
    }

    [Test]
    public void RenameRefusesAnUnusableName()
    {
        var source = Source("nas", @"\\nas\media");

        Assert.Throws<ArgumentException>(() => source.Renamed("   "));
    }

    [TestCase(@"\\nas\media", true)]
    [TestCase(@"\\NAS\MEDIA", true)]
    [TestCase(@"\\nas\media\Music\track.flac", true)]
    [TestCase(@"\\nas\media2\track.flac", false)]
    [TestCase(@"\\nas\other\track.flac", false)]
    [TestCase(@"C:\media\track.flac", false)]
    [TestCase("", false)]
    [TestCase(null, false)]
    public void ContainsComparesOnTheSeparatorBoundary(string? path, bool expected) =>
        Assert.That(Source("nas", @"\\nas\media").Contains(path), Is.EqualTo(expected));

    [Test]
    public void KindFlagsReadAsTwoBooleans()
    {
        var both = Source("nas", @"\\nas\media", RemoteMediaKinds.Music | RemoteMediaKinds.Video);

        Assert.That(both.IncludesMusic, Is.True);
        Assert.That(both.IncludesVideo, Is.True);
        Assert.That(Source("m", @"\\nas\m", RemoteMediaKinds.Music).IncludesVideo, Is.False);
    }

    internal static RemoteMediaSource Source(string name, string root, RemoteMediaKinds kinds = RemoteMediaKinds.Music)
    {
        Assert.That(RemoteMediaSource.TryCreate(name, root, kinds, out var source, out _), Is.True);

        return source!;
    }
}

/// <summary>
/// The source file: the array it reads, the batch it refuses, and what happens to
/// a file that cannot be parsed.
///
/// <para>Every test runs against a real temporary directory. A fake file system
/// would not show the three properties that matter - a save either replaces the
/// whole file or leaves it, a damaged file survives the repair, and no temporary
/// is left behind - because all three are properties of the file system.</para>
/// </summary>
[TestFixture]
public class RemoteMediaSourceStoreTests
{
    private string _directory = string.Empty;

    [SetUp]
    public void SetUp()
    {
        _directory = Path.Combine(Path.GetTempPath(), "mpvw-remote-store-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_directory);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
        }
    }

    private string FilePath => Path.Combine(_directory, "remote-media-sources.json");

    [Test]
    public async Task AMissingFileIsAnEmptyListAndNoProblem()
    {
        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.Sources, Is.Empty);
        Assert.That(load.Problem, Is.Null);
        Assert.That(load.FileExisted, Is.False);
        Assert.That(load.IsDamaged, Is.False);
    }

    [Test]
    public async Task SavesAndReadsBackEveryField()
    {
        var source = RemoteMediaSourceTests.Source(
            "Living room", @"\\nas\media\Music", RemoteMediaKinds.Music | RemoteMediaKinds.Video);

        await RemoteMediaSourceStore.At(FilePath).SaveAsync([source]);

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.Sources, Has.Count.EqualTo(1));
        Assert.That(load.Sources[0], Is.EqualTo(source));
    }

    [Test]
    public async Task AnEmptyBatchWritesAnEmptyArray()
    {
        await RemoteMediaSourceStore.At(FilePath).SaveAsync([]);

        Assert.That(await File.ReadAllTextAsync(FilePath), Is.EqualTo("[]"));
    }

    [Test]
    public async Task TheRootIsStoredInItsCanonicalForm()
    {
        var source = RemoteMediaSourceTests.Source("nas", @"\\nas\media");

        // Written by hand in a non-canonical spelling, the way a person's edit or an
        // older build could leave it.
        await File.WriteAllTextAsync(
            FilePath,
            $"[{{\"Id\":\"{source.Id}\",\"Name\":\"nas\",\"Root\":\"\\\\\\\\nas\\\\media\\\\\\\\\",\"Kinds\":1}}]");

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.Sources[0].Root, Is.EqualTo(@"\\nas\media"));
    }

    [Test]
    public async Task LoadsAFileWithAUtf8Bom()
    {
        var source = RemoteMediaSourceTests.Source("nas", @"\\nas\media");
        var body = $"[{{\"Id\":\"{source.Id}\",\"Name\":\"nas\",\"Root\":\"\\\\\\\\nas\\\\media\",\"Kinds\":1}}]";

        await File.WriteAllBytesAsync(FilePath, [0xEF, 0xBB, 0xBF, .. System.Text.Encoding.UTF8.GetBytes(body)]);

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ABlankFileIsAnEmptyListRatherThanAnError()
    {
        await File.WriteAllTextAsync(FilePath, "  \r\n\t ");

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.False);
        Assert.That(load.Sources, Is.Empty);
    }

    [Test]
    public async Task AFileThatIsNotJsonIsReportedAndKeepsNoSources()
    {
        await File.WriteAllTextAsync(FilePath, "{ not an array");

        var load = await RemoteMediaSourceStore.At(FilePath).LoadAsync();

        Assert.That(load.IsDamaged, Is.True);
        Assert.That(load.FileExisted, Is.True);
        Assert.That(load.Sources, Is.Empty);
    }

    [Test]
    public async Task AnObjectInsteadOfAnArrayIsReported()
    {
        await File.WriteAllTextAsync(FilePath, "{\"sources\":[]}");

        Assert.That((await RemoteMediaSourceStore.At(FilePath).LoadAsync()).IsDamaged, Is.True);
    }

    [Test]
    public async Task ARecordWithoutAnIdIsReported()
    {
        await File.WriteAllTextAsync(FilePath, "[{\"Name\":\"nas\",\"Root\":\"\\\\\\\\nas\\\\media\",\"Kinds\":1}]");

        Assert.That((await RemoteMediaSourceStore.At(FilePath).LoadAsync()).IsDamaged, Is.True);
    }

    [Test]
    public async Task ARecordWithAnInvalidRootIsReported()
    {
        var id = Guid.NewGuid();

        await File.WriteAllTextAsync(
            FilePath,
            $"[{{\"Id\":\"{id}\",\"Name\":\"nas\",\"Root\":\"C:\\\\Media\",\"Kinds\":1}}]");

        Assert.That((await RemoteMediaSourceStore.At(FilePath).LoadAsync()).IsDamaged, Is.True);
    }

    [Test]
    public async Task TwoRecordsWithOneRootAreReported()
    {
        var root = @"\\\\nas\\\\media";

        await File.WriteAllTextAsync(
            FilePath,
            $"[{{\"Id\":\"{Guid.NewGuid()}\",\"Name\":\"one\",\"Root\":\"{root}\",\"Kinds\":1}}," +
            $"{{\"Id\":\"{Guid.NewGuid()}\",\"Name\":\"two\",\"Root\":\"{root}\",\"Kinds\":2}}]");

        Assert.That((await RemoteMediaSourceStore.At(FilePath).LoadAsync()).IsDamaged, Is.True);
    }

    [Test]
    public async Task TwoRecordsWithOneIdAreReported()
    {
        var id = Guid.NewGuid();

        await File.WriteAllTextAsync(
            FilePath,
            $"[{{\"Id\":\"{id}\",\"Name\":\"one\",\"Root\":\"\\\\\\\\nas\\\\a\",\"Kinds\":1}}," +
            $"{{\"Id\":\"{id}\",\"Name\":\"two\",\"Root\":\"\\\\\\\\nas\\\\b\",\"Kinds\":1}}]");

        Assert.That((await RemoteMediaSourceStore.At(FilePath).LoadAsync()).IsDamaged, Is.True);
    }

    [Test]
    public async Task SaveRefusesAWholeBatchWithADuplicateRootAndLeavesTheFileAlone()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\media");
        var second = RemoteMediaSourceTests.Source("two", @"\\NAS\MEDIA");

        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([first]);

        var before = await File.ReadAllBytesAsync(FilePath);

        Assert.ThrowsAsync<InvalidDataException>(async () => await store.SaveAsync([first, second]));

        Assert.That(await File.ReadAllBytesAsync(FilePath), Is.EqualTo(before), "the previous file must survive");
    }

    [Test]
    public async Task SaveRefusesARecordWithAnUnusableRoot()
    {
        // Constructed directly rather than through TryCreate, the way a caller with a
        // hand-built record would.
        var broken = new RemoteMediaSource(Guid.NewGuid(), "nas", "smb://nas/media", RemoteMediaKinds.Music);

        var store = RemoteMediaSourceStore.At(FilePath);

        Assert.ThrowsAsync<InvalidDataException>(async () => await store.SaveAsync([broken]));
        Assert.That(File.Exists(FilePath), Is.False, "nothing may be written for a batch that was refused");
    }

    [Test]
    public async Task SaveLeavesNoTemporaryBehind()
    {
        await RemoteMediaSourceStore.At(FilePath).SaveAsync([RemoteMediaSourceTests.Source("nas", @"\\nas\media")]);

        var leftovers = Directory.GetFiles(_directory, "*.tmp");

        Assert.That(leftovers, Is.Empty);
    }

    [Test]
    public async Task RepairingADamagedFileKeepsACopyOfIt()
    {
        await File.WriteAllTextAsync(FilePath, "{ this file was hand-edited and broke");

        var store = RemoteMediaSourceStore.At(FilePath);

        Assert.That((await store.LoadAsync()).IsDamaged, Is.True);

        await store.SaveAsync([RemoteMediaSourceTests.Source("nas", @"\\nas\media")]);

        var backups = Directory.GetFiles(_directory, "remote-media-sources.invalid-*.json");

        Assert.That(backups, Has.Length.EqualTo(1));
        Assert.That(await File.ReadAllTextAsync(backups[0]), Does.Contain("hand-edited"));

        Assert.That((await store.LoadAsync()).IsDamaged, Is.False, "the repaired file must load");
    }

    [Test]
    public async Task TheHostileFileNameAFailureCouldBeCaughtBy_SavesOverAnExistingGoodFile()
    {
        // The ordinary case, spelled out: a second save of a DIFFERENT list replaces
        // the first one entirely rather than merging into it.
        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([RemoteMediaSourceTests.Source("one", @"\\nas\one")]);
        await store.SaveAsync([RemoteMediaSourceTests.Source("two", @"\\nas\two")]);

        var load = await store.LoadAsync();

        Assert.That(load.Sources, Has.Count.EqualTo(1));
        Assert.That(load.Sources[0].Name, Is.EqualTo("two"));
    }

    [Test]
    public async Task SaveDoesNotCopyAFileThatParses()
    {
        var store = RemoteMediaSourceStore.At(FilePath);

        await store.SaveAsync([RemoteMediaSourceTests.Source("nas", @"\\nas\media")]);
        await store.SaveAsync([RemoteMediaSourceTests.Source("nas2", @"\\nas\media2")]);

        Assert.That(Directory.GetFiles(_directory, "remote-media-sources.invalid-*.json"), Is.Empty);
    }

    [Test]
    public async Task TheFileHoldsOneObjectPerSourceInOrder()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\one");
        var second = RemoteMediaSourceTests.Source("two", @"\\nas\two");

        await RemoteMediaSourceStore.At(FilePath).SaveAsync([first, second]);

        using var document = System.Text.Json.JsonDocument.Parse(await File.ReadAllTextAsync(FilePath));

        Assert.That(document.RootElement.ValueKind, Is.EqualTo(System.Text.Json.JsonValueKind.Array));
        Assert.That(
            document.RootElement.EnumerateArray().Select(e => e.GetProperty("Name").GetString()),
            Is.EqualTo(new[] { "one", "two" }));
    }
}

/// <summary>
/// The batch edits the dialog performs: add, replace in place, remove.
/// </summary>
[TestFixture]
public class RemoteSourceBatchTests
{
    [Test]
    public void AddingAppendsAndKeepsTheOrder()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\one");
        var second = RemoteMediaSourceTests.Source("two", @"\\nas\two");

        var next = RemoteMediaSourceStore.Upsert([first], second);

        Assert.That(next.Select(source => source.Name), Is.EqualTo(new[] { "one", "two" }));
    }

    [Test]
    public void EditingReplacesInPlaceRatherThanAppending()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\one");
        var second = RemoteMediaSourceTests.Source("two", @"\\nas\two");
        var third = RemoteMediaSourceTests.Source("three", @"\\nas\three");

        var renamed = second.Renamed("second renamed");

        var next = RemoteMediaSourceStore.Upsert([first, second, third], renamed);

        Assert.That(next.Select(source => source.Name), Is.EqualTo(new[] { "one", "second renamed", "three" }));
        Assert.That(next[1].Id, Is.EqualTo(second.Id));
    }

    [Test]
    public void RenamingKeepsTheKindAndTheRoot()
    {
        var source = RemoteMediaSourceTests.Source("one", @"\\nas\one", RemoteMediaKinds.Video);

        var next = RemoteMediaSourceStore.Upsert([source], source.Renamed("living room"));

        Assert.That(next[0].Root, Is.EqualTo(@"\\nas\one"));
        Assert.That(next[0].Kinds, Is.EqualTo(RemoteMediaKinds.Video));
    }

    [Test]
    public void MovingASourceBetweenLibrariesKeepsItsIdAndItsCacheIdentity()
    {
        var source = RemoteMediaSourceTests.Source("one", @"\\nas\one", RemoteMediaKinds.Music);

        var moved = source.WithKinds(RemoteMediaKinds.Video);

        var next = RemoteMediaSourceStore.Upsert([source], moved);

        Assert.That(next[0].Id, Is.EqualTo(source.Id));
        Assert.That(next[0].IncludesMusic, Is.False);
    }

    [Test]
    public void AddingASecondSourceOnTheSameRootIsRefused()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\media");

        var clashing = RemoteMediaSourceTests.Source("two", @"\\NAS\Media\");

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([first], clashing));
    }

    [Test]
    public void EditingASourceOntoItsOwnRootIsAllowed()
    {
        var source = RemoteMediaSourceTests.Source("one", @"\\nas\media");

        Assert.DoesNotThrow(() => RemoteMediaSourceStore.Upsert([source], source.Renamed("renamed")));
    }

    [Test]
    public void RemovingTakesOnlyThatRecord()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\one");
        var second = RemoteMediaSourceTests.Source("two", @"\\nas\two");

        var next = RemoteMediaSourceStore.Without([first, second], first.Id);

        Assert.That(next.Select(source => source.Id), Is.EqualTo(new[] { second.Id }));
    }

    [Test]
    public void RemovingSomethingThatIsNotThereChangesNothing()
    {
        var first = RemoteMediaSourceTests.Source("one", @"\\nas\one");

        Assert.That(RemoteMediaSourceStore.Without([first], Guid.NewGuid()), Has.Count.EqualTo(1));
    }

    [Test]
    public void UpsertRefusesARecordWithAnEmptyId()
    {
        var record = new RemoteMediaSource(Guid.Empty, "nas", @"\\nas\media", RemoteMediaKinds.Music);

        Assert.Throws<InvalidDataException>(() => RemoteMediaSourceStore.Upsert([], record));
    }
}
