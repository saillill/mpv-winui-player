using System;
using System.Linq;
using mpv_winui.Domains.Library.Remote;
using NUnit.Framework;

namespace mpv_winui.Tests;

/// <summary>
/// The parser against the exact JSON the real 10.11.8 server returned.
///
/// <para><b>Why the bodies are copied rather than invented.</b> The measured defect this
/// fixture exists for: a library view card drew its ITEM ID as its title where the server's
/// own "TV" belonged. The cause was a field this parser reads by name, so the only useful test
/// is one that feeds it the field names the server actually emits - which is why the samples
/// below are copied out of the acceptance server's responses, member for member, including
/// the ones this client ignores.</para>
/// </summary>
[TestFixture]
public class JellyfinParseTests
{
    /// <summary>
    /// The real <c>/UserViews</c> body for a tvshows library, abbreviated only in the members
    /// no code here reads. Note what it does NOT have: no <c>MediaType</c> of "Video", no
    /// <c>Type</c> of anything but <c>CollectionFolder</c>, and its name is in <c>Name</c>.
    /// </summary>
    private const string TvView = """
        {
          "Name": "TV",
          "ServerId": "8ef2bf463c47458eac032f94142cfab8",
          "Id": "4514ec850e5ad0c47b58444e17b6346c",
          "SortName": "tv",
          "Path": "C:\\Media\\TV",
          "IsFolder": true,
          "Type": "CollectionFolder",
          "CollectionType": "tvshows",
          "ChildCount": 7,
          "LocationType": "FileSystem",
          "MediaType": "Unknown"
        }
        """;

    private static JellyfinEntry ParseOne(string item, bool viewLevel = false)
    {
        var listing = JellyfinClient.ParseItems($$"""{"Items":[{{item}}],"TotalRecordCount":1}""", viewLevel);

        Assert.That(listing.Status, Is.EqualTo(JellyfinStatus.Available));
        Assert.That(listing.Entries, Has.Count.EqualTo(1));

        return listing.Entries[0];
    }

    /// <summary>The measured bug, at the parser: a view's name is its <c>Name</c>.</summary>
    [Test]
    public void ReadsTheNameOfALibraryView()
    {
        var entry = ParseOne(TvView, viewLevel: true);

        Assert.That(entry.Name, Is.EqualTo("TV"));
        Assert.That(entry.ItemId, Is.EqualTo("4514ec850e5ad0c47b58444e17b6346c"));
        Assert.That(entry.CollectionType, Is.EqualTo("tvshows"));
        Assert.That(entry.IsFolder, Is.True);
    }

    /// <summary>
    /// A view is a <c>CollectionFolder</c>, which this client does not classify into either
    /// library - and that is correct: a view is offered to whichever library its
    /// CollectionType names, and the mapping lives in the page, not the parser.
    /// </summary>
    [Test]
    public void ACollectionFolderIsNotClassifiedByType()
    {
        Assert.That(JellyfinClient.Classify("CollectionFolder"), Is.EqualTo(JellyfinMediaKind.Unknown));
        Assert.That(ParseOne(TvView, viewLevel: true).Kind, Is.EqualTo(JellyfinMediaKind.Unknown));
    }

    /// <summary>The real movie shape, with the runtime the card prints.</summary>
    [Test]
    public void ReadsAMovie()
    {
        var entry = ParseOne("""
            {"Name":"jf-video","Id":"77ee1ccb4a2aa06e99521827a55d38c3","Type":"Movie",
             "IsFolder":false,"MediaType":"Video","RunTimeTicks":120000000}
            """);

        Assert.That(entry.Name, Is.EqualTo("jf-video"));
        Assert.That(entry.Kind, Is.EqualTo(JellyfinMediaKind.Video));
        Assert.That(entry.Duration, Is.EqualTo(TimeSpan.FromTicks(120000000)));
        Assert.That(entry.IsFolder, Is.False);
    }

    /// <summary>The real episode shape: series name and number, which the card's line uses.</summary>
    [Test]
    public void ReadsAnEpisode()
    {
        var entry = ParseOne("""
            {"Name":"jf-show S01E01","Id":"571e5910e9d25327e6217e042440ae17","Type":"Episode",
             "IsFolder":false,"SeriesName":"jf-show","IndexNumber":1,"RunTimeTicks":120000000}
            """);

        Assert.That(entry.SeriesName, Is.EqualTo("jf-show"));
        Assert.That(entry.IndexNumber, Is.EqualTo(1));
        Assert.That(entry.Kind, Is.EqualTo(JellyfinMediaKind.Video));
    }

    /// <summary>The real audio shape.</summary>
    [Test]
    public void ReadsATrack()
    {
        var entry = ParseOne("""
            {"Name":"jf-known","Id":"ee83f487ec135fd7f6a77c326016d5da","Type":"Audio",
             "IsFolder":false,"MediaType":"Audio","RunTimeTicks":25000000,"Container":"wav"}
            """);

        Assert.That(entry.Name, Is.EqualTo("jf-known"));
        Assert.That(entry.Kind, Is.EqualTo(JellyfinMediaKind.Audio));
    }

    /// <summary>
    /// A name that is absent is EMPTY, not the id: the parser's job is to report what the
    /// server said. Substituting the id is a presentation decision, and doing it here is how
    /// the mislabelling happened.
    /// </summary>
    [Test]
    public void AnAbsentNameIsEmptyAndNotTheId()
    {
        var entry = ParseOne("""
            {"Id":"4514ec850e5ad0c47b58444e17b6346c","Type":"CollectionFolder"}
            """);

        Assert.That(entry.Name, Is.Empty);
        Assert.That(entry.ItemId, Is.EqualTo("4514ec850e5ad0c47b58444e17b6346c"));
    }
}
