using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Promuse.Api.Content;
using Promuse.Api.Runs;
using Promuse.Contracts;
using Promuse.Contracts.Auth;
using Promuse.Contracts.Config;
using Promuse.Contracts.Content;
using Promuse.Persistence;

namespace Promuse.Api.Tests;

/// <summary>
/// A content release end to end: registered, filled, sealed, made live, and fetched by a device.
///
/// 每个测试自己的代码哈希 / Each test publishes for a code hash of its own, so the releases one leaves live
/// are no other's. The activation version is shared, so it is read just before it is used.
/// </summary>
[Collection(ApiCollection.Name)]
public class ContentEndpointTests(PromuseApiFactory factory)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private readonly HttpClient _client = factory.CreateClient();
    private readonly string _codeHash = ContentHash.Of(Guid.NewGuid().ToByteArray());

    private GameData Game => factory.Services.GetRequiredService<GameData>();

    // ---------------------------------------------------------------- helpers

    private async Task<string> TokenAsync(bool admin)
    {
        string username = "content_" + Guid.NewGuid().ToString("N")[..10];
        var register = new HttpRequestMessage(HttpMethod.Post, "/v1/auth/register")
        {
            Content = JsonContent.Create(new RegisterRequest(username, "correct horse battery")),
        };
        register.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString());
        HttpResponseMessage response = await _client.SendAsync(register);
        response.EnsureSuccessStatusCode();

        if (admin)
        {
            using IServiceScope scope = factory.Services.CreateScope();
            await scope.ServiceProvider.GetRequiredService<PromuseDbContext>().Database
                .ExecuteSqlAsync($"UPDATE accounts SET is_admin = TRUE WHERE username = {username}");
        }

        // Admin is read from the account on every request, so the first token serves.
        return (await response.Content.ReadFromJsonAsync<AuthSession>())!.Tokens.AccessToken;
    }

    private static byte[] Bundle(string text) => Encoding.UTF8.GetBytes(text);

    private static ContentFile File(string name, byte[] bytes) => new(name, ContentHash.Of(bytes), bytes.Length, []);

    /// <summary>A release this server accepts: its own charts and operators, and one made-up bundle.</summary>
    private ContentManifest Release(params ContentFile[] files) => new(
        ContentRules.CurrentFormat, ContentRules.Android, "6000.5.1f1", _codeHash, Game.OperatorsHash,
        new DateTimeOffset(2026, 12, 31, 0, 0, 0, TimeSpan.Zero), "test", files,
        [.. Game.ChartHashes.Select(c => new ContentChart(c.Key, c.Value))]);

    private async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string url, string? token, HttpContent? content = null, int? ifMatch = null)
    {
        var request = new HttpRequestMessage(method, url) { Content = content };
        if (token is not null) request.Headers.Authorization = new("Bearer", token);
        if (ifMatch is { } version) request.Headers.TryAddWithoutValidation("If-Match", $"W/\"{version}\"");
        return await _client.SendAsync(request);
    }

    private Task<HttpResponseMessage> RegisterAsync(string token, ContentManifest manifest) =>
        SendAsync(HttpMethod.Post, "/v1/admin/content/releases", token,
                  new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(manifest, Web)));

    private async Task<ContentRegistration> RegisteredAsync(string token, ContentManifest manifest)
    {
        HttpResponseMessage response = await RegisterAsync(token, manifest);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContentRegistration>())!;
    }

    private Task<HttpResponseMessage> UploadAsync(string token, string sha256, byte[] bytes) =>
        SendAsync(HttpMethod.Put, $"/v1/admin/content/files/android/{sha256}", token, new ByteArrayContent(bytes));

    private Task<HttpResponseMessage> SealAsync(string token, Guid release) =>
        SendAsync(HttpMethod.Post, $"/v1/admin/content/releases/{release}/seal", token);

    private async Task<ContentAdminView> ViewAsync(string token) =>
        (await (await SendAsync(HttpMethod.Get, "/v1/admin/content", token)).Content.ReadFromJsonAsync<ContentAdminView>())!;

    private async Task<HttpResponseMessage> ActivateAsync(string token, Guid release, int? version = null) =>
        await SendAsync(HttpMethod.Post, "/v1/admin/content/activate", token,
                        JsonContent.Create(new ContentActivateRequest(release)), version ?? (await ViewAsync(token)).Version);

    /// <summary>Registered, uploaded and sealed.</summary>
    private async Task<ContentRelease> SealedAsync(string token, string bundle)
    {
        byte[] bytes = Bundle(bundle);
        ContentRegistration registered = await RegisteredAsync(token, Release(File("songs/library", bytes)));
        Assert.Equal(HttpStatusCode.NoContent, (await UploadAsync(token, ContentHash.Of(bytes), bytes)).StatusCode);

        HttpResponseMessage response = await SealAsync(token, registered.Release.ReleaseId);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ContentRelease>())!;
    }

    private Task<HttpResponseMessage> CurrentAsync(string codeHash, string? etag = null, string? clientVersion = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, $"/v1/content/current?platform=android&codeHash={codeHash}");
        if (etag is not null) request.Headers.IfNoneMatch.Add(new EntityTagHeaderValue(etag));
        if (clientVersion is not null) request.Headers.Add("X-Client-Version", clientVersion);
        return _client.SendAsync(request);
    }

    private static async Task<ApiProblem> ProblemAsync(HttpResponseMessage response, HttpStatusCode status)
    {
        Assert.Equal(status, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<ApiProblem>())!;
    }

    // ------------------------------------------------------------- the whole way

    [Fact]
    public async Task ARelease_GoesFromTheEditor_ToADevice()
    {
        string admin = await TokenAsync(admin: true);
        byte[] song = Bundle("a song " + _codeHash);
        ContentManifest manifest = Release(File("songs/library", song));

        ContentRegistration registered = await RegisteredAsync(admin, manifest);
        Assert.Null(registered.Release.SealedAt);
        Assert.Equal(["songs/library"], registered.Missing.Select(f => f.Name));

        Assert.Equal(HttpStatusCode.NoContent, (await CurrentAsync(_codeHash)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await UploadAsync(admin, ContentHash.Of(song), song)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SealAsync(admin, registered.Release.ReleaseId)).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await ActivateAsync(admin, registered.Release.ReleaseId)).StatusCode);

        // 手机的一路 / What a device does: the pointer, the manifest checked against it, then the file.
        HttpResponseMessage current = await CurrentAsync(_codeHash);
        Assert.Equal(HttpStatusCode.OK, current.StatusCode);
        ContentPointer pointer = (await current.Content.ReadFromJsonAsync<ContentPointer>())!;
        Assert.Equal((_codeHash, "6000.5.1f1", (long)song.Length), (pointer.CodeHash, pointer.UnityVersion, pointer.TotalBytes));
        Assert.Equal("/content/", Assert.Single(pointer.BaseUrls));

        byte[] manifestBytes = await _client.GetByteArrayAsync(pointer.BaseUrls[0] + pointer.ManifestPath);
        Assert.Equal(pointer.ManifestSha256, ContentHash.Of(manifestBytes));
        ContentManifest read = JsonSerializer.Deserialize<ContentManifest>(manifestBytes, Web)!;

        HttpResponseMessage file = await _client.GetAsync("/content/" + ContentPaths.File("android", read.Files[0].Sha256));
        Assert.Equal(song, await file.Content.ReadAsByteArrayAsync());
        Assert.Equal("public, max-age=31536000, immutable", file.Headers.CacheControl?.ToString());

        Assert.Equal($"\"{pointer.ManifestSha256}\"", current.Headers.ETag?.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await CurrentAsync(_codeHash, current.Headers.ETag!.Tag)).StatusCode);
    }

    [Fact]
    public async Task ADownloadCutShort_GoesOnFromWhereItWas()
    {
        string admin = await TokenAsync(admin: true);
        byte[] song = Bundle("0123456789 " + _codeHash);
        await UploadAsync(admin, ContentHash.Of(song), song);

        var request = new HttpRequestMessage(HttpMethod.Get, "/content/" + ContentPaths.File("android", ContentHash.Of(song)));
        request.Headers.Range = new RangeHeaderValue(4, null);
        HttpResponseMessage response = await _client.SendAsync(request);

        Assert.Equal(HttpStatusCode.PartialContent, response.StatusCode);
        Assert.Equal((4L, (long)song.Length), (response.Content.Headers.ContentRange!.From, response.Content.Headers.ContentRange.Length));
        Assert.Equal(song[4..], await response.Content.ReadAsByteArrayAsync());
    }

    // -------------------------------------------------------------- registering

    [Fact]
    public async Task TheSameManifestAgain_IsTheSameRelease_AndAsksOnlyForWhatIsMissing()
    {
        string admin = await TokenAsync(admin: true);
        byte[] one = Bundle("one " + _codeHash), two = Bundle("two " + _codeHash);
        ContentManifest manifest = Release(File("songs/a/audio", one), File("songs/b/audio", two));

        ContentRegistration first = await RegisteredAsync(admin, manifest);
        await UploadAsync(admin, ContentHash.Of(one), one);

        HttpResponseMessage again = await RegisterAsync(admin, manifest);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        ContentRegistration second = (await again.Content.ReadFromJsonAsync<ContentRegistration>())!;

        Assert.Equal(first.Release.ReleaseId, second.Release.ReleaseId);
        Assert.Equal(["songs/b/audio"], second.Missing.Select(f => f.Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("null")]
    public async Task WhatIsNotAManifest_IsRefused(string body)
    {
        string admin = await TokenAsync(admin: true);

        HttpResponseMessage response = await SendAsync(HttpMethod.Post, "/v1/admin/content/releases", admin, new StringContent(body));

        Assert.Contains("manifest", (await ProblemAsync(response, HttpStatusCode.UnprocessableEntity)).Errors!.Keys);
    }

    [Fact]
    public async Task AFileThatIsNotWhatItsNameSays_IsNotKept()
    {
        string admin = await TokenAsync(admin: true);
        string name = ContentHash.Of(Bundle("the real one " + _codeHash));

        await ProblemAsync(await UploadAsync(admin, name, Bundle("something else")), HttpStatusCode.UnprocessableEntity);

        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/content/" + ContentPaths.File("android", name))).StatusCode);
    }

    [Theory]
    [InlineData("/content/android/files/..%2f..%2fappsettings.json")]
    [InlineData("/content/..%2f../files/x")]
    [InlineData("/content/windows/files/aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("/content/android/manifests/nope.json")]
    public async Task NothingOutsideTheStoreIsServed(string path) =>
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync(path)).StatusCode);

    // ------------------------------------------------------------------ sealing

    [Fact]
    public async Task ADraft_CannotGoLive()
    {
        string admin = await TokenAsync(admin: true);
        ContentRegistration draft = await RegisteredAsync(admin, Release(File("songs/library", Bundle(_codeHash))));

        Assert.Equal(ErrorCodes.ContentNotSealed,
            (await ProblemAsync(await ActivateAsync(admin, draft.Release.ReleaseId), HttpStatusCode.Conflict)).Code);
    }

    [Fact]
    public async Task Sealing_NamesEverythingThatIsWrong()
    {
        string admin = await TokenAsync(admin: true);
        ContentManifest good = Release(File("songs/library", Bundle("never uploaded " + _codeHash)));
        ContentManifest bad = good with
        {
            OperatorsHash = "0000000000000000",
            Charts = [new ContentChart(good.Charts[0].StageId, new string('0', 64)), new ContentChart("no_such_stage", new string('1', 64))],
        };
        ContentRegistration draft = await RegisteredAsync(admin, bad);

        ApiProblem problem = await ProblemAsync(await SealAsync(admin, draft.Release.ReleaseId), HttpStatusCode.UnprocessableEntity);

        Assert.Contains("files", problem.Errors!.Keys);
        Assert.Contains("charts", problem.Errors.Keys);
        Assert.Contains("operators", problem.Errors.Keys);
        Assert.Equal(2, problem.Errors["charts"].Length);
    }

    /// <summary>The seeded campaign plays this server's charts, so a release without one sends players to a song they do not have.</summary>
    [Fact]
    public async Task ARelease_WithoutAChartTheCampaignPlays_IsNotSealed()
    {
        string admin = await TokenAsync(admin: true);
        byte[] bytes = Bundle(_codeHash);
        ContentRegistration draft = await RegisteredAsync(admin, Release(File("songs/library", bytes)) with { Charts = [] });
        await UploadAsync(admin, ContentHash.Of(bytes), bytes);

        ApiProblem problem = await ProblemAsync(await SealAsync(admin, draft.Release.ReleaseId), HttpStatusCode.UnprocessableEntity);

        Assert.Equal(["stages"], problem.Errors!.Keys);
    }

    // ---------------------------------------------------------------- going live

    [Fact]
    public async Task GoingBack_IsActivatingTheOldReleaseAgain()
    {
        string admin = await TokenAsync(admin: true);
        ContentRelease old = await SealedAsync(admin, "old " + _codeHash);
        ContentRelease next = await SealedAsync(admin, "next " + _codeHash);

        foreach (ContentRelease release in new[] { old, next, old })
        {
            Assert.Equal(HttpStatusCode.Created, (await ActivateAsync(admin, release.ReleaseId)).StatusCode);
            ContentPointer pointer = (await (await CurrentAsync(_codeHash)).Content.ReadFromJsonAsync<ContentPointer>())!;
            Assert.Equal(release.ManifestSha256, pointer.ManifestSha256);
        }

        ContentAdminView view = await ViewAsync(admin);
        Assert.NotNull(view.Releases.Single(r => r.ReleaseId == old.ReleaseId).LiveVersion);
        Assert.Null(view.Releases.Single(r => r.ReleaseId == next.ReleaseId).LiveVersion);
        Assert.Equal(3, view.Activations.Count(a => a.CodeHash == _codeHash));
    }

    [Fact]
    public async Task OfTwoAdministrators_TheSecondIsTold()
    {
        string admin = await TokenAsync(admin: true);
        ContentRelease release = await SealedAsync(admin, "x " + _codeHash);
        int version = (await ViewAsync(admin)).Version;

        Assert.Equal(HttpStatusCode.Created, (await ActivateAsync(admin, release.ReleaseId, version)).StatusCode);
        Assert.Equal(ErrorCodes.StateConflict,
            (await ProblemAsync(await ActivateAsync(admin, release.ReleaseId, version), HttpStatusCode.PreconditionFailed)).Code);

        HttpResponseMessage without = await SendAsync(HttpMethod.Post, "/v1/admin/content/activate", admin,
            JsonContent.Create(new ContentActivateRequest(release.ReleaseId)));
        Assert.Equal((HttpStatusCode)428, without.StatusCode);
    }

    [Fact]
    public async Task AnotherApk_IsToldNothing()
    {
        string admin = await TokenAsync(admin: true);
        ContentRelease release = await SealedAsync(admin, "mine " + _codeHash);
        await ActivateAsync(admin, release.ReleaseId);

        Assert.Equal(HttpStatusCode.NoContent, (await CurrentAsync(ContentHash.Of(Guid.NewGuid().ToByteArray()))).StatusCode);
    }

    /// <summary>What a deploy with other charts leaves behind: it is live, and it says so.</summary>
    [Fact]
    public async Task ALiveReleaseTheServerHasMovedOnFrom_IsAWarning()
    {
        string admin = await TokenAsync(admin: true);
        ContentRelease release = await SealedAsync(admin, "w " + _codeHash);
        await ActivateAsync(admin, release.ReleaseId);
        Assert.DoesNotContain((await ViewAsync(admin)).Warnings, w => w.ReleaseId == release.ReleaseId);

        using (IServiceScope scope = factory.Services.CreateScope())
        {
            string changed = JsonSerializer.Serialize(Release(File("songs/library", Bundle("w " + _codeHash))) with { OperatorsHash = "0000000000000000" }, Web);
            await scope.ServiceProvider.GetRequiredService<PromuseDbContext>().ContentReleases
                .Where(r => r.Id == release.ReleaseId).ExecuteUpdateAsync(r => r.SetProperty(x => x.Manifest, changed));
        }

        Assert.Single((await ViewAsync(admin)).Warnings, w => w.ReleaseId == release.ReleaseId);
        await ProblemAsync(await ActivateAsync(admin, release.ReleaseId), HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task ARetiredBuild_IsToldNothing_UntilAReleaseIsActivatedForIt()
    {
        string admin = await TokenAsync(admin: true);
        ContentRelease release = await SealedAsync(admin, "r " + _codeHash);
        await ActivateAsync(admin, release.ReleaseId);

        async Task<HttpResponseMessage> RetireAsync() => await SendAsync(HttpMethod.Post, "/v1/admin/content/retire", admin,
            JsonContent.Create(new ContentRetireRequest("android", _codeHash, "nobody has it")), (await ViewAsync(admin)).Version);

        Assert.Equal(HttpStatusCode.Created, (await RetireAsync()).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await CurrentAsync(_codeHash)).StatusCode);

        ContentAdminView view = await ViewAsync(admin);
        Assert.Null(view.Releases.Single(r => r.ReleaseId == release.ReleaseId).LiveVersion);
        Assert.Null(view.Activations[0].ReleaseId);

        await ProblemAsync(await RetireAsync(), HttpStatusCode.UnprocessableEntity);

        await ActivateAsync(admin, release.ReleaseId);
        Assert.Equal(HttpStatusCode.OK, (await CurrentAsync(_codeHash)).StatusCode);
    }

    /// <summary>Damaged on the disk after it was registered: a device would refuse what it downloads.</summary>
    [Fact]
    public async Task AManifestDamagedOnTheDisk_IsNotSealed()
    {
        string admin = await TokenAsync(admin: true);
        byte[] bytes = Bundle("d " + _codeHash);
        ContentRegistration draft = await RegisteredAsync(admin, Release(File("songs/library", bytes)));
        await UploadAsync(admin, ContentHash.Of(bytes), bytes);

        string path = factory.Services.GetRequiredService<ContentStore>().ManifestPath("android", draft.Release.ManifestSha256)!;
        await System.IO.File.WriteAllTextAsync(path, "{");

        Assert.Equal(["files"], (await ProblemAsync(await SealAsync(admin, draft.Release.ReleaseId), HttpStatusCode.UnprocessableEntity)).Errors!.Keys);
    }

    /// <summary>An event's mission can ask for a song that is on none of its own stages.</summary>
    [Fact]
    public async Task ARelease_WithoutAChartAMissionAsksFor_IsNotSealed()
    {
        string admin = await TokenAsync(admin: true);
        byte[] bytes = Bundle("m " + _codeHash);
        string eventId = "content_" + _codeHash[..8];
        var asks = new Promuse.Contracts.Events.EventDefinition("Asks", null, null, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1),
            true, null, null, [], [new Promuse.Contracts.Events.EventMission("m1", "Clear it", Promuse.Contracts.Events.EventGoal.ClearStage, 1, 1, "only_a_mission", null)], [], [], []);

        using IServiceScope scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PromuseDbContext>();
        db.GameEvents.Add(new Promuse.Persistence.Entities.GameEvent
        {
            EventId = eventId, Version = 1, StartsAt = asks.StartsAt, EndsAt = asks.EndsAt, IsActive = true,
            Definition = Promuse.Api.Events.EventRules.Serialize(asks),
        });
        await db.SaveChangesAsync();

        try
        {
            ContentRegistration draft = await RegisteredAsync(admin, Release(File("songs/library", bytes)));
            await UploadAsync(admin, ContentHash.Of(bytes), bytes);
            ApiProblem problem = await ProblemAsync(await SealAsync(admin, draft.Release.ReleaseId), HttpStatusCode.UnprocessableEntity);
            Assert.Contains("only_a_mission", Assert.Single(problem.Errors!["stages"]));
        }
        finally
        {
            await db.GameEvents.Where(e => e.EventId == eventId).ExecuteDeleteAsync();
        }
    }

    [Fact]
    public async Task ANulCharacter_IsAValidationError_NotACrashOrAConflict()
    {
        string admin = await TokenAsync(admin: true);
        await ProblemAsync(await RegisterAsync(admin, Release(File("songs/library", Bundle("n"))) with { Note = "a\0b" }), HttpStatusCode.UnprocessableEntity);

        ContentRelease release = await SealedAsync(admin, "n " + _codeHash);
        HttpResponseMessage response = await SendAsync(HttpMethod.Post, "/v1/admin/content/activate", admin,
            JsonContent.Create(new ContentActivateRequest(release.ReleaseId, "a\0b")), (await ViewAsync(admin)).Version);
        await ProblemAsync(response, HttpStatusCode.UnprocessableEntity);
    }

    // --------------------------------------------------------------- who may ask

    [Fact]
    public async Task OnlyAnAdministrator_Publishes()
    {
        string player = await TokenAsync(admin: false);

        foreach ((HttpMethod method, string url) in new[]
                 {
                     (HttpMethod.Get, "/v1/admin/content"), (HttpMethod.Post, "/v1/admin/content/releases"),
                     (HttpMethod.Put, "/v1/admin/content/files/android/" + _codeHash),
                     (HttpMethod.Post, $"/v1/admin/content/releases/{Guid.NewGuid()}/seal"),
                 })
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(method, url, token: null)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(method, url, player)).StatusCode);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("?platform=android&codeHash=abc")]
    [InlineData("?platform=ios&codeHash=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task AskingWithoutSayingWhichApk_IsRefused(string query) =>
        await ProblemAsync(await _client.GetAsync("/v1/content/current" + query), HttpStatusCode.UnprocessableEntity);

    /// <summary>Maintenance leaves content open; an outdated build is told to update, as everywhere.</summary>
    [Fact]
    public async Task Maintenance_DoesNotStopContent_ButAnOldBuildIsStopped()
    {
        string admin = await TokenAsync(admin: true);
        var closed = new ConfigDocument(new MaintenanceWindow(true, "Closed", null), "1.4.0", new FeatureFlags(true, true, true, true), null);
        var open = closed with { Maintenance = new MaintenanceWindow(false, null, null), MinClientVersion = "0.0.0" };

        await SetConfigAsync(admin, closed);
        try
        {
            Assert.Equal(HttpStatusCode.NoContent, (await CurrentAsync(_codeHash, clientVersion: "1.4.0")).StatusCode);
            Assert.Equal(ErrorCodes.ClientOutdated,
                (await ProblemAsync(await CurrentAsync(_codeHash, clientVersion: "1.3.2"), HttpStatusCode.UpgradeRequired)).Code);
            Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/content/" + ContentPaths.File("android", _codeHash))).StatusCode);
        }
        finally
        {
            await SetConfigAsync(admin, open);
        }
    }

    private async Task SetConfigAsync(string admin, ConfigDocument document)
    {
        int version = (await (await _client.GetAsync("/v1/config")).Content.ReadFromJsonAsync<RemoteConfig>())!.Version;
        HttpResponseMessage response = await SendAsync(HttpMethod.Put, "/v1/admin/config", admin,
            JsonContent.Create(new ConfigUpdateRequest(document, "content test")), version);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }
}
