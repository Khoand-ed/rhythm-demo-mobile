using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Net.Http.Headers;
using Promuse.Api.Infrastructure;
using Promuse.Api.LiveOps;
using Promuse.Api.Players;
using Promuse.Contracts.Content;

namespace Promuse.Api.Content;

public static class ContentEndpoints
{
    public static void MapContentEndpoints(this IEndpointRouteBuilder app)
    {
        // 登录之前就要问 / Anonymous: the game asks before its title screen, and what it is told belongs to
        // no one. Refused to an outdated build like any other request, but not during maintenance, so a
        // device is ready when the game reopens (LiveOpsGate).
        app.MapGet("/v1/content/current", CurrentAsync)
           .WithTags("content")
           .AllowAnonymous()
           .RequireRateLimiting(RateLimitPolicies.Content);

        // 给没有CDN的时候 / The files themselves, for as long as this server is where devices fetch them.
        app.MapGet("/content/{platform}/files/{sha256}",
                (string platform, string sha256, HttpContext http, ContentStore store) =>
                    Serve(http, store.FilePath(platform, sha256), sha256, "application/octet-stream"))
           .WithTags("content").AllowAnonymous();
        app.MapGet("/content/{platform}/manifests/{sha256}.json",
                (string platform, string sha256, HttpContext http, ContentStore store) =>
                    Serve(http, store.ManifestPath(platform, sha256), sha256, "application/json"))
           .WithTags("content").AllowAnonymous();

        RouteGroupBuilder admin = app.MapGroup("/v1/admin/content")
            .WithTags("admin")
            .RequireAuthorization()
            .AddEndpointFilter<AdminOnly>();

        admin.MapGet("", ViewAsync);
        admin.MapPost("/releases", RegisterAsync);
        admin.MapPut("/files/{platform}/{sha256}", UploadAsync);
        admin.MapPost("/releases/{releaseId:guid}/seal", SealAsync);
        admin.MapPost("/activate", ActivateAsync);
        admin.MapPost("/retire", RetireAsync);
    }

    /// <summary>
    /// Which release that APK should have. The ETag is the manifest's hash - the content itself - so a device
    /// holding it gets 304 even from a server whose activations were numbered again.
    /// </summary>
    private static async Task<IResult> CurrentAsync(
        HttpContext http, ContentService content, PromuseMetrics metrics, CancellationToken ct,
        string? platform = null, string? codeHash = null)
    {
        var errors = new Dictionary<string, string[]>();
        if (!ContentRules.IsPlatform(platform)) errors["platform"] = [$"One of: {string.Join(", ", ContentRules.Platforms)}."];
        if (!ContentHash.IsHash(codeHash)) errors["codeHash"] = ["A lower-case SHA-256."];
        if (errors.Count > 0) return ApiProblems.ValidationFailed(errors).ToResult();

        // Asked every time: what a cache on the way kept would be yesterday's answer.
        http.Response.Headers.CacheControl = "no-cache";

        ContentPointer? pointer = await content.CurrentAsync(platform!, codeHash!, ct);
        if (pointer is null)
        {
            metrics.ContentChecked("no_release");
            return Results.NoContent();
        }

        http.Response.Headers.ETag = $"\"{pointer.ManifestSha256}\"";

        bool held = EntityTagHeaderValue.TryParseList(http.Request.Headers.IfNoneMatch, out IList<EntityTagHeaderValue>? tags)
            && tags.Any(t => t.Tag.Value?.Trim('"') == pointer.ManifestSha256);
        metrics.ContentChecked(held ? "up_to_date" : "update");

        return held ? Results.StatusCode(StatusCodes.Status304NotModified) : Results.Json(pointer);
    }

    private static IResult Serve(HttpContext http, string? path, string sha256, string contentType)
    {
        if (path is null) return Results.NotFound();

        // 名字就是内容 / Named by its content, so a copy anywhere on the way is right for ever. Ranges are what
        // lets a phone go on with a download that was cut short.
        http.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return Results.File(path, contentType, entityTag: new EntityTagHeaderValue($"\"{sha256}\""), enableRangeProcessing: true);
    }

    // -------------------------------------------------------------------- admin

    private static async Task<IResult> ViewAsync(HttpContext http, ContentService content, CancellationToken ct)
    {
        ContentAdminView view = await content.AdminViewAsync(ct);
        http.Response.Headers.ETag = PlayerService.ETagFor(view.Version);
        return Results.Json(view);
    }

    private static async Task<IResult> RegisterAsync(HttpContext http, ClaimsPrincipal user, ContentService content, CancellationToken ct)
    {
        if (!user.TryGetAccountId(out Guid adminId)) return ApiProblems.Unauthorized().ToResult();
        LeaveSizeToTheStore(http);

        var outcome = await content.RegisterAsync(adminId, http.Request.Body, ct);
        return outcome.IsSuccess
            ? Results.Json(outcome.Value, statusCode: outcome.Created ? StatusCodes.Status201Created : StatusCodes.Status200OK)
            : outcome.Problem!.ToResult();
    }

    private static async Task<IResult> UploadAsync(
        string platform, string sha256, HttpContext http, ContentService content, CancellationToken ct)
    {
        LeaveSizeToTheStore(http);

        var outcome = await content.SaveFileAsync(platform, sha256, http.Request.Body, ct);
        return outcome.IsSuccess ? Results.NoContent() : outcome.Problem!.ToResult();
    }

    /// <summary>
    /// Kestrel stops a body at 30 MB, by throwing - which leaves here as a 500. These two routes count for
    /// themselves and stop reading at their own limit, with an answer that names it. Administrators only.
    /// </summary>
    private static void LeaveSizeToTheStore(HttpContext http)
    {
        if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } size) size.MaxRequestBodySize = null;
    }

    private static async Task<IResult> SealAsync(Guid releaseId, ContentService content, CancellationToken ct)
    {
        var outcome = await content.SealAsync(releaseId, ct);
        return outcome.IsSuccess ? Results.Json(outcome.Value) : outcome.Problem!.ToResult();
    }

    private static Task<IResult> ActivateAsync(
        ContentActivateRequest request, HttpContext http, ClaimsPrincipal user, ContentService content, CancellationToken ct) =>
        ChangeAsync(http, user, (adminId, ifMatch) => content.ActivateAsync(adminId, ifMatch, request, ct));

    private static Task<IResult> RetireAsync(
        ContentRetireRequest request, HttpContext http, ClaimsPrincipal user, ContentService content, CancellationToken ct) =>
        ChangeAsync(http, user, (adminId, ifMatch) => content.RetireAsync(adminId, ifMatch, request, ct));

    private static async Task<IResult> ChangeAsync(
        HttpContext http, ClaimsPrincipal user, Func<Guid, string?, Task<Outcome<ContentActivation>>> change)
    {
        if (!user.TryGetAccountId(out Guid adminId)) return ApiProblems.Unauthorized().ToResult();

        var outcome = await change(adminId, http.Request.Headers[HeaderNames.IfMatch]);
        if (!outcome.IsSuccess) return outcome.Problem!.ToResult();

        http.Response.Headers.ETag = PlayerService.ETagFor(outcome.Value!.Version);
        return Results.Json(outcome.Value, statusCode: StatusCodes.Status201Created);
    }
}
