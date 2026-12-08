using System.Net;
using System.Net.Http.Headers;
using mpv_winui.Domains.Library.Online;

namespace mpv_conf_test;

[TestFixture]
internal sealed class MusicRecognitionTests
{
    [Test]
    public void FingerprintRetainsFullLengthAndRejectsInvalidOutput()
    {
        var value = MusicRecognitionTool.Parse("""{"duration":191.553,"fingerprint":"AQADAB-D_E12345678"}"""u8.ToArray());
        Assert.That(value, Is.EqualTo(new MusicFingerprint(192, "AQADAB-D_E12345678")));
        Assert.That(MusicRecognitionTool.Parse("""{"duration":0,"fingerprint":"AQADAB123456"}"""u8.ToArray()), Is.Null);
        Assert.That(MusicRecognitionTool.Parse("""{"duration":192,"fingerprint":"not a fingerprint"}"""u8.ToArray()), Is.Null);
    }

    [Test]
    public void CandidateParseKeepsVersionsAndDoesNotGuessAlbum()
    {
        var result = MusicRecognitionService.ParseResponse("""
        {
          "status": "ok", "results": [
            {"score": 0.81, "recordings": [
              {"id": "34b2c23a-5d3d-4e24-a67f-10a289afb450", "title": "Song", "duration": 181,
               "artists": [{"name": "First"}, {"name": "Second"}],
               "releasegroups": [
                 {"id": "bc30ffd2-3094-40cb-8cf4-b31ac10170bd", "title": "Album"},
                 {"id": "273145ca-2af7-410c-ae19-7634dea62925", "title": "Single"}]},
              {"id": "2df6fa85-4003-43c2-bb58-b64a999f5580", "title": "Song (live)", "duration": 204,
               "releasegroups": [{"id": "a4273342-e9e3-45ad-a9cb-261ebaab2f55", "title": "Concert"}]}]},
            {"score": 0.96, "recordings": [
              {"id": "2df6fa85-4003-43c2-bb58-b64a999f5580", "title": "Song (live)", "duration": 204,
               "releasegroups": [{"id": "a4273342-e9e3-45ad-a9cb-261ebaab2f55", "title": "Concert"}]}]}
          ]
        }
        """u8.ToArray());

        Assert.That(result.Status, Is.EqualTo(MusicRecognitionStatus.Found));
        Assert.That(result.Candidates, Has.Count.EqualTo(2));
        var live = result.Candidates[0];
        Assert.That(live.Score, Is.EqualTo(0.96));
        Assert.That(live.Match.RecordingId, Is.EqualTo("2df6fa85-4003-43c2-bb58-b64a999f5580"));
        Assert.That(live.Match.Album, Is.EqualTo("Concert"));
        Assert.That(live.Match.CoverUrl, Is.EqualTo("https://coverartarchive.org/release-group/a4273342-e9e3-45ad-a9cb-261ebaab2f55/front-500"));
        Assert.That(result.Candidates[1].Match.Artist, Is.EqualTo("First, Second"));
        Assert.That(result.Candidates[1].Match.Album, Is.Empty);
        Assert.That(result.Candidates[1].Match.CoverUrl, Is.Null);
    }

    [Test]
    public async Task LookupSendsOnlyFingerprintAndDurationAlongsideMetadataRequestAndHeaders()
    {
        using var client = new HttpClient(new Stub(async (request, token) =>
        {
            Assert.That(request.Method, Is.EqualTo(HttpMethod.Post));
            Assert.That(request.RequestUri!.AbsoluteUri, Is.EqualTo("https://api.acoustid.org/v2/lookup"));
            Assert.That(request.Headers.GetValues("Acoustid-App-Key"), Is.EqualTo(new[] { "synthetic-app" }));
            Assert.That(request.Headers.GetValues("Acoustid-User-Key"), Is.EqualTo(new[] { "synthetic-user" }));
            var fields = (await request.Content!.ReadAsStringAsync(token)).Split('&')
                .Select(part => WebUtility.UrlDecode(part)).ToArray();
            Assert.That(fields, Is.EquivalentTo(new[]
            {
                "format=json", "meta=recordings releasegroups", "duration=179", "fingerprint=AQADAB-D_E12345678",
            }));
            return Reply(HttpStatusCode.OK, """{"status":"ok","results":[]}""");
        }));

        var result = await new MusicRecognitionService(client).LookupAsync(new(179, "AQADAB-D_E12345678"),
            "synthetic-app", "synthetic-user");
        Assert.That(result.Status, Is.EqualTo(MusicRecognitionStatus.NoMatch));
    }

    [TestCase(4, MusicRecognitionStatus.KeyRejected)]
    [TestCase(5, MusicRecognitionStatus.Offline)]
    [TestCase(6, MusicRecognitionStatus.KeyRejected)]
    [TestCase(13, MusicRecognitionStatus.Offline)]
    [TestCase(21, MusicRecognitionStatus.UserKeyRequired)]
    public async Task ReportsStructuredAcoustIdFailuresOnNonSuccessHttp(int code, MusicRecognitionStatus expected)
    {
        using var client = new HttpClient(new Stub((_, _) =>
            Task.FromResult(Reply(HttpStatusCode.BadRequest, $$"""{"status":"error","error":{"code":{{code}} } }"""))));
        var result = await new MusicRecognitionService(client).LookupAsync(new(179, "AQADAB-D_E12345678"), "test-app", null);
        Assert.That(result.Status, Is.EqualTo(expected));
    }

    [Test]
    public async Task RateLimitHonorsRetryAfterBeforeMakingAnotherRequest()
    {
        int calls = 0;
        using var client = new HttpClient(new Stub((_, _) =>
        {
            calls++;
            var response = Reply(HttpStatusCode.TooManyRequests, "");
            response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromMinutes(1));
            return Task.FromResult(response);
        }));
        var service = new MusicRecognitionService(client);
        for (var i = 0; i < 2; i++)
        {
            var result = await service.LookupAsync(new(179, "AQADAB-D_E12345678"), "test-app", null);
            Assert.That(result.Status, Is.EqualTo(MusicRecognitionStatus.RateLimited));
        }
        Assert.That(calls, Is.EqualTo(1));
    }

    [Test]
    public async Task NetworkFailureAndOversizedResponseHaveDifferentStates()
    {
        using var unavailable = new HttpClient(new Stub((_, _) => throw new HttpRequestException("unreachable")));
        using var oversized = new HttpClient(new Stub((_, _) => Task.FromResult(Reply(HttpStatusCode.OK, new string('x', 1024 * 1024 + 1)))));
        var fingerprint = new MusicFingerprint(179, "AQADAB-D_E12345678");
        var offline = await new MusicRecognitionService(unavailable).LookupAsync(fingerprint, "test-app", null);
        var invalid = await new MusicRecognitionService(oversized).LookupAsync(fingerprint, "test-app", null);
        Assert.That(offline.Status, Is.EqualTo(MusicRecognitionStatus.Offline));
        Assert.That(invalid.Status, Is.EqualTo(MusicRecognitionStatus.InvalidResponse));
    }

    [Test]
    public async Task MissingConfigurationDoesNotMakeAnHttpRequest()
    {
        using var client = new HttpClient(new Stub((_, _) => throw new AssertionException("Unexpected HTTP request")));
        var service = new MusicRecognitionService(client);
        Assert.That((await service.RecognizeAsync("fpcalc.exe", "track.mp3", "test-app", null)).Status,
            Is.EqualTo(MusicRecognitionStatus.ToolMissing));
        Assert.That((await service.LookupAsync(new(179, "AQADAB-D_E12345678"), null, null)).Status,
            Is.EqualTo(MusicRecognitionStatus.KeyRequired));
        Assert.That((await service.LookupAsync(new(179, "AQADAB-D_E12345678"), "bad\r\nkey", null)).Status,
            Is.EqualTo(MusicRecognitionStatus.KeyRejected));
    }

    [Test]
    public async Task CallerCancellationIsNotReportedAsNetworkFailure()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancel = new CancellationTokenSource();
        using var client = new HttpClient(new Stub(async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return Reply(HttpStatusCode.OK, "");
        }));
        var running = new MusicRecognitionService(client).LookupAsync(new(179, "AQADAB-D_E12345678"), "test-app", null, cancel.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(3));
        cancel.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () => await running);
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string text) => new(status) { Content = new StringContent(text) };

    private sealed class Stub(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }
}
