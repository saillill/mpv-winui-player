using System.Net;
using System.Net.Http.Headers;
using mpv_winui.Domains.Library.Online;

namespace mpv_conf_test;

public sealed class MusicLookupTests
{
    private static readonly MusicQuery Query = new("Same Title", "Performer", "Release", 185);
    private const string Lyrics = """
        [
          {"id":1,"trackName":"Same Title","artistName":"Another Artist","albumName":"Release","duration":185,"syncedLyrics":"[00:01.00]other"},
          {"id":2,"trackName":"Same Title","artistName":"Performer","albumName":"Release","duration":235,"syncedLyrics":"[00:01.00]long"},
          {"id":3,"trackName":"Ｓａｍｅ Title","artistName":"Performer","albumName":"Release","duration":185.4,"plainLyrics":"correct"}
        ]
        """;

    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory("mpvw-music-test-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, recursive: true);

    [Test]
    public async Task MatchingRejectsNamesakesAndDifferentLengthBeforeConsideringTimedLyrics()
    {
        using var client = new HttpClient(new Stub((request, _) =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Get));
            Assert.That(request.RequestUri!.AbsoluteUri, Is.EqualTo("https://lrclib.net/api/search?track_name=Same%20Title&artist_name=Performer"));
            Assert.That(request.Headers.UserAgent.ToString(), Does.Contain("mpv-winui-player"));
            return Task.FromResult(Json(Lyrics));
        }));
        var result = await NewService(client).SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"]);
        Assert.That(result.Sources.Single().Status, Is.EqualTo(MusicSourceStatus.Found));
        Assert.That(result.Candidates.Select(match => match.Id), Is.EqualTo(new[] { "3", "2", "1" }));
        Assert.That(MusicMatcher.SelectAutomatic(Query, result.Candidates)?.LyricsText, Is.EqualTo("correct"));
        Assert.That(MusicMatcher.SelectAutomatic(Query with { DurationSeconds = 0 }, result.Candidates), Is.Null);
    }

    [Test]
    public void AmbiguousSameDurationAndDisambiguatedMixNeedAUserChoice()
    {
        var a = new MusicMatch("one", "lrclib", Query.Title, Query.Artist, Query.Album, 185, PlainLyrics: "first");
        var b = a with { Id = "two", PlainLyrics = "different" };
        var other = a with { Source = "alternate", Id = "fallback" };
        Assert.That(MusicMatcher.SelectAutomatic(Query, [a, b, other]), Is.Null);
        Assert.That(MusicMatcher.IsAutomaticMatch(Query, a with { VersionNote = "live version" }), Is.False);
        Assert.That(MusicMatcher.IsAutomaticMatch(Query, a with { Album = "Another Release" }), Is.False);
        Assert.That(MusicMatcher.SelectAutomatic(Query, [a, a with { Id = "duplicate" }]), Is.EqualTo(a));
    }

    [Test]
    public void IdenticalReleaseArtworkCanBeUsedWithoutSelectingAnAmbiguousMix()
    {
        var clean = new MusicMatch("one", "musicbrainz", Query.Title, Query.Artist, Query.Album, 185,
            CoverUrl: "https://coverartarchive.org/release-group/cover/front-500") { VersionNote = "clean" };
        var explicitMix = clean with { Id = "two", DurationSeconds = 184, VersionNote = "explicit" };
        Assert.That(MusicMatcher.SelectAutomatic(Query, [clean, explicitMix]), Is.Null);
        Assert.That(MusicMatcher.SelectAutomaticCover(Query, [clean, explicitMix]), Is.EqualTo(clean));
        Assert.That(MusicMatcher.SelectAutomaticCover(Query, [clean, explicitMix with { CoverUrl = clean.CoverUrl + "different" }]), Is.Null);
        Assert.That(MusicMatcher.SelectAutomaticCover(Query with { Album = "" }, [clean, explicitMix]), Is.Null);
    }

    [Test]
    public async Task MusicBrainzUsesReleaseTrackLengthAndEncodesQuotedTags()
    {
        const string recording = "e3a7ae70-17b8-4507-a03e-105de6115601";
        const string release = "96db2e81-5002-468f-bcc5-d6c28b0e9c05";
        const string group = "bde499e5-44f2-4849-a2f7-f9e789f2afce";
        const string expected = "recording:\"Rock \\\"&\\\" Roll\" AND artist:\"The Act\" AND release:\"Disc\"";
        var query = new MusicQuery("Rock \"&\" Roll", "The Act", "Disc", 213);
        using var client = new HttpClient(new Stub((request, _) =>
        {
            Assert.That(Uri.UnescapeDataString(request.RequestUri!.Query), Does.EndWith("&query=" + expected));
            return Task.FromResult(Json($$$"""
                {"recordings":[{"id":"{{{recording}}}","title":"Rock \"&\" Roll","length":225000,
                  "artist-credit":[{"artist":{"name":"The Act"}}],"releases":[{"id":"{{{release}}}","title":"Disc",
                    "release-group":{"id":"{{{group}}}"},"date":"2007-01-02","media":[{"track":[{"number":"04","length":213000}]}]}]}]}
                """));
        }));

        var result = await NewService(client).SearchAsync(query, MusicLookupKind.Metadata, ["musicbrainz"]);
        var match = MusicMatcher.SelectAutomatic(query, result.Candidates);
        Assert.That(match?.RecordingId, Is.EqualTo(recording));
        Assert.That(match?.TrackNumber, Is.EqualTo(4));
        Assert.That(match?.Year, Is.EqualTo(2007));
        Assert.That(match?.CoverUrl, Is.EqualTo($"https://coverartarchive.org/release-group/{group}/front-500"));
    }

    [Test]
    public async Task CachedSearchSurvivesRestartAndRefreshBypassesIt()
    {
        using var first = new HttpClient(new Stub((_, _) => Task.FromResult(Json(Lyrics))));
        var original = await NewService(first).SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"]);
        int requests = 0;
        using var second = new HttpClient(new Stub((_, _) =>
        {
            requests++;
            return Task.FromResult(Json("[]"));
        }));
        var restarted = NewService(second);
        var read = await restarted.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"]);
        Assert.That(read.Candidates, Is.EqualTo(original.Candidates));
        Assert.That(read.Sources.Single().FromCache, Is.True);
        Assert.That(requests, Is.Zero);
        var refreshed = await restarted.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"], forceRefresh: true);
        Assert.That(refreshed.Sources.Single().Status, Is.EqualTo(MusicSourceStatus.NoMatch));
        Assert.That(refreshed.Sources.Single().FromCache, Is.False);
        Assert.That(requests, Is.EqualTo(1));
    }

    [Test]
    public async Task PerFileSelectionSurvivesRestartAndClearingTransientCache()
    {
        using var client = new HttpClient(new Stub((_, _) => Task.FromResult(Json(Lyrics))));
        var firstFile = Query with { SelectionKey = "first-file-hash" };
        var secondFile = Query with { SelectionKey = "second-file-hash" };
        var service = NewService(client);
        var choice = (await service.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"])).Candidates.Last();
        await service.SaveSelectionAsync(firstFile, MusicLookupKind.Lyrics, choice);
        var restarted = NewService(client);
        Assert.That(await restarted.ReadSelectionAsync(secondFile, MusicLookupKind.Lyrics), Is.Null);
        Assert.That(restarted.CacheSizeBytes, Is.Positive);
        await restarted.ClearCacheAsync();
        Assert.That(restarted.CacheSizeBytes, Is.Zero);
        Assert.That(await restarted.ReadSelectionAsync(firstFile, MusicLookupKind.Lyrics), Is.EqualTo(choice));
        await restarted.SaveSelectionAsync(firstFile, MusicLookupKind.Lyrics, null);
        Assert.That(await restarted.ReadSelectionAsync(firstFile, MusicLookupKind.Lyrics), Is.Null);
    }

    [Test]
    public async Task CanceledAndOfflineRequestsLeaveNoNegativeCache()
    {
        using var cts = new CancellationTokenSource();
        using var client = new HttpClient(new Stub(async (_, token) =>
        {
            cts.Cancel();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Json("[]");
        }));
        Assert.That(async () => await NewService(client).SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"], cancellationToken: cts.Token),
            Throws.InstanceOf<OperationCanceledException>());

        int requests = 0;
        using var recovering = new HttpClient(new Stub((_, _) =>
        {
            requests++;
            return Task.FromResult(requests == 1 ? Json("{\"unexpected\":true}") : Json(Lyrics));
        }));
        var service = NewService(recovering);
        Assert.That((await service.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"])).Sources.Single().Status,
            Is.EqualTo(MusicSourceStatus.Offline));
        Assert.That((await service.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"])).Sources.Single().Status,
            Is.EqualTo(MusicSourceStatus.Found));
        Assert.That(requests, Is.EqualTo(2));
    }

    [Test]
    public async Task RetryAfterAndMissingKeyDoNotContactTheProvider()
    {
        int requests = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            requests++;
            var reply = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
            reply.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            return Task.FromResult(reply);
        }));
        var service = NewService(client);
        var first = await service.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"]);
        var second = await service.SearchAsync(Query, MusicLookupKind.Lyrics, ["lrclib"], forceRefresh: true);
        var noKey = await service.SearchAsync(Query, MusicLookupKind.Metadata, ["lastfm"]);
        Assert.That(new[] { first.Sources.Single().Status, second.Sources.Single().Status, noKey.Sources.Single().Status },
            Is.EqualTo(new[] { MusicSourceStatus.RateLimited, MusicSourceStatus.RateLimited, MusicSourceStatus.KeyRequired }));
        Assert.That(requests, Is.EqualTo(1));
    }

    [Test]
    public async Task LastFmUsesConfiguredCredentialOnlyForTheApiRequest()
    {
        const string testKey = "synthetic-test-key";
        using var client = new HttpClient(new Stub((request, _) =>
        {
            Assert.That(request.RequestUri!.Host, Is.EqualTo("ws.audioscrobbler.com"));
            Assert.That(request.RequestUri.Query, Does.Contain("api_key=" + testKey));
            return Task.FromResult(Json("""
                {"track":{"name":"Same Title","artist":{"name":"Performer"},"duration":"185000",
                  "album":{"title":"Release","image":[{"#text":"https://lastfm.freetls.fastly.net/i/u/300x300/art.jpg"}]},
                  "toptags":{"tag":[{"name":"Pop"}]},"url":"https://www.last.fm/music/Performer/_/Same+Title"}}
                """));
        }));
        var service = new MusicLookupService(client, _directory, () => testKey);
        var result = await service.SearchAsync(Query, MusicLookupKind.Metadata, ["lastfm"]);
        Assert.That(MusicMatcher.SelectAutomatic(Query, result.Candidates)?.Genre, Is.EqualTo("Pop"));
        Assert.That(MusicMatcher.SelectAutomaticCover(Query, result.Candidates)?.CoverUrl, Does.Contain("fastly.net"));
        Assert.That(File.ReadAllText(Directory.GetFiles(_directory).Single()), Does.Not.Contain(testKey));
    }

    [Test]
    public async Task TrustedArtworkRedirectIsCachedAndOtherHostsAreNeverRequested()
    {
        var url = "https://coverartarchive.org/release/cover/front-500";
        var match = new MusicMatch("one", "musicbrainz", Query.Title, Query.Artist, Query.Album, 185, CoverUrl: url);
        byte[] fakeJpeg = [0xff, 0xd8, 0xff, 0xe0, 0, 0, 0, 0];
        var requests = new List<string>();
        using var client = new HttpClient(new Stub((request, _) =>
        {
            var host = request.RequestUri!.Host;
            requests.Add(host);
            if (host == "coverartarchive.org")
            {
                var reply = new HttpResponseMessage(HttpStatusCode.TemporaryRedirect);
                reply.Headers.Location = new Uri("https://ia800000.us.archive.org/test.jpg");
                return Task.FromResult(reply);
            }
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(fakeJpeg) });
        }));
        var service = NewService(client);
        Assert.That(await service.GetCachedCoverAsync(match), Is.Null);
        Assert.That(await service.GetCoverAsync(match), Is.EqualTo(fakeJpeg));
        Assert.That(await NewService(client).GetCachedCoverAsync(match), Is.EqualTo(fakeJpeg));
        Assert.That(await service.GetCoverAsync(match with { CoverUrl = "https://localhost/secret" }), Is.Null);
        Assert.That(requests, Is.EqualTo(new[] { "coverartarchive.org", "ia800000.us.archive.org" }));
    }

    private MusicLookupService NewService(HttpClient client) => new(client, _directory);

    private static HttpResponseMessage Json(string content) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(content, Encoding.UTF8, "application/json"),
    };

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
