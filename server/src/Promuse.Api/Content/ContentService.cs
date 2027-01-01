using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using Promuse.Api.Campaign;
using Promuse.Api.Events;
using Promuse.Api.Infrastructure;
using Promuse.Api.Players;
using Promuse.Api.Runs;
using Promuse.Contracts.Content;
using Promuse.Persistence;
using ActivationRow = Promuse.Persistence.Entities.ContentActivation;
using ReleaseRow = Promuse.Persistence.Entities.ContentRelease;

namespace Promuse.Api.Content;

/// <summary>
/// Content releases: registering, filling, sealing, making live, and telling a device which one is its.
///
/// 每个代码哈希一份 / A live release belongs to a code hash, not to the server: a bundle only loads in the
/// game it was built against. A new APK and the one before it each keep their own while both are in use.
/// </summary>
public sealed class ContentService(
    PromuseDbContext db, ContentStore store, GameData game, IOptions<ContentOptions> options, TimeProvider clock)
{
    public const int MaxNote = 200;
    private const int Listed = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    // ------------------------------------------------------------------ devices

    /// <summary>The release live for that code hash, or null when there is none.</summary>
    public async Task<ContentPointer?> CurrentAsync(string platform, string codeHash, CancellationToken ct)
    {
        var live = await db.ContentActivations.AsNoTracking()
            .Where(a => a.Platform == platform && a.CodeHash == codeHash)
            .OrderByDescending(a => a.Version)
            .Select(a => new { a.Version, Release = db.ContentReleases.FirstOrDefault(r => r.Id == a.ReleaseId) })
            .FirstOrDefaultAsync(ct);
        if (live?.Release is null) return null;

        ContentManifest manifest = Parse(live.Release.Manifest);
        return new ContentPointer(live.Version, live.Release.Id.ToString(),
                                  ContentPaths.Manifest(platform, live.Release.ManifestSha256), live.Release.ManifestSha256,
                                  ContentDiff.TotalBytes(manifest), codeHash, manifest.UnityVersion,
                                  options.Value.BaseUrls is { Length: > 0 } urls ? urls : ContentOptions.ThisServer);
    }

    // --------------------------------------------------------------- publishing

    /// <summary>
    /// Takes a manifest in, as a draft. The bytes are kept as they came: their hash is what a device
    /// checks the manifest by, and JSON written again is other bytes.
    /// </summary>
    public async Task<Outcome<ContentRegistration>> RegisterAsync(Guid adminId, Stream body, CancellationToken ct)
    {
        byte[]? bytes = await ReadAsync(body, options.Value.MaxManifestBytes, ct);
        if (bytes is null) return Invalid<ContentRegistration>("manifest", $"At most {options.Value.MaxManifestBytes / 1024} KB.");

        ContentManifest? manifest;
        try
        {
            manifest = JsonSerializer.Deserialize<ContentManifest>(bytes, Json);
        }
        catch (JsonException e)
        {
            return Invalid<ContentRegistration>("manifest", $"Not a manifest: {e.Message}");
        }

        IReadOnlyList<string> malformed = ContentRules.Validate(manifest);
        if (malformed.Count > 0) return Invalid<ContentRegistration>("manifest", [.. malformed]);

        // Postgres takes no NUL in text or jsonb, and nothing in a manifest has a use for one.
        string document = JsonSerializer.Serialize(manifest, Json);
        if (document.Contains(@"\u0000")) return Invalid<ContentRegistration>("manifest", "It contains a NUL character.");

        string sha256 = ContentHash.Of(bytes);
        ReleaseRow? row = await FindAsync(manifest!.Platform, sha256, ct);
        bool created = row is null;

        await store.SaveManifestAsync(manifest.Platform, sha256, bytes, ct);

        if (row is null)
        {
            row = new ReleaseRow
            {
                Id = Guid.NewGuid(),
                Platform = manifest.Platform,
                ManifestSha256 = sha256,
                Manifest = document,
                CodeHash = manifest.CodeHash,
                CreatedAt = clock.GetUtcNow(),
                CreatedBy = adminId,
            };
            db.ContentReleases.Add(row);

            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException e) when (IsDuplicate(e))
            {
                // 同时登记了两次 / Registered twice at once: the unique index kept one, and it is this one too.
                db.ChangeTracker.Clear();
                created = false;
                row = (await FindAsync(manifest.Platform, sha256, ct))!;
            }
        }

        IReadOnlyList<ContentFile> missing = ContentDiff.Plan(manifest, f => store.Has(manifest.Platform, f)).Download;
        return Outcome<ContentRegistration>.Ok(new ContentRegistration(await DescribeAsync(row, ct), missing), created);
    }

    public async Task<Outcome<string>> SaveFileAsync(string platform, string sha256, Stream body, CancellationToken ct)
    {
        if (!ContentRules.IsPlatform(platform)) return Invalid<string>("platform", $"'{platform}' is not a platform this game has.");
        if (!ContentHash.IsHash(sha256)) return Invalid<string>("sha256", "Not a lower-case SHA-256.");

        return await store.SaveFileAsync(platform, sha256, body, ct) is { } wrong
            ? Invalid<string>("file", wrong)
            : Outcome<string>.Ok(sha256);
    }

    /// <summary>
    /// 封存 / Checks the release as the server will have to stand behind it - every file there, its charts
    /// and operators the server's own, nothing the campaign or an event plays left out - and marks it fit to
    /// go live. Sealing one that is sealed already changes nothing.
    /// </summary>
    public async Task<Outcome<ContentRelease>> SealAsync(Guid releaseId, CancellationToken ct)
    {
        ReleaseRow? row = await db.ContentReleases.FirstOrDefaultAsync(r => r.Id == releaseId, ct);
        if (row is null) return Outcome<ContentRelease>.Fail(ApiProblems.ContentReleaseNotFound());

        if (row.SealedAt is null)
        {
            Dictionary<string, string[]> problems = await ProblemsAsync(row, ct);
            if (problems.Count > 0) return Outcome<ContentRelease>.Fail(ApiProblems.ValidationFailed(problems));

            row.SealedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(ct);
        }

        return Outcome<ContentRelease>.Ok(await DescribeAsync(row, ct));
    }

    /// <summary>
    /// Makes a sealed release live. Checked again, because the server may have been deployed with other
    /// charts since it was sealed - most of all when it is an old release being gone back to.
    /// </summary>
    public async Task<Outcome<ContentActivation>> ActivateAsync(
        Guid adminId, string? ifMatch, ContentActivateRequest request, CancellationToken ct)
    {
        ReleaseRow? row = await db.ContentReleases.AsNoTracking().FirstOrDefaultAsync(r => r.Id == request.ReleaseId, ct);
        if (row is null) return Outcome<ContentActivation>.Fail(ApiProblems.ContentReleaseNotFound());
        if (row.SealedAt is null) return Outcome<ContentActivation>.Fail(ApiProblems.ContentNotSealed());

        Dictionary<string, string[]> problems = await ProblemsAsync(row, ct);
        if (problems.Count > 0) return Outcome<ContentActivation>.Fail(ApiProblems.ValidationFailed(problems));

        return await AppendAsync(adminId, ifMatch, row.Id, row.Platform, row.CodeHash, request.Note, ct);
    }

    /// <summary>Stops serving a build of the game nobody uses any more. Its devices keep what they have.</summary>
    public async Task<Outcome<ContentActivation>> RetireAsync(
        Guid adminId, string? ifMatch, ContentRetireRequest request, CancellationToken ct)
    {
        bool live = await LiveRows().AnyAsync(a => a.Platform == request.Platform && a.CodeHash == request.CodeHash, ct);
        if (!live) return Invalid<ContentActivation>("codeHash", "No release is live for that build.");

        return await AppendAsync(adminId, ifMatch, null, request.Platform, request.CodeHash, request.Note, ct);
    }

    private async Task<Outcome<ContentActivation>> AppendAsync(
        Guid adminId, string? ifMatch, Guid? releaseId, string platform, string codeHash, string? note, CancellationToken ct)
    {
        if (note is { Length: > MaxNote }) return Invalid<ContentActivation>("note", $"At most {MaxNote} characters.");
        if (note?.Contains('\0') == true) return Invalid<ContentActivation>("note", "It contains a NUL character.");
        if (!PlayerService.TryParseETag(ifMatch, out int expected)) return Outcome<ContentActivation>.Fail(ApiProblems.PreconditionRequired());

        int current = await VersionAsync(ct);
        if (expected != current) return Outcome<ContentActivation>.Fail(ApiProblems.ContentConflict(current));

        var activation = new ActivationRow
        {
            Version = current + 1,
            ReleaseId = releaseId,
            Platform = platform,
            CodeHash = codeHash,
            ActivatedAt = clock.GetUtcNow(),
            ActivatedBy = adminId,
            Note = string.IsNullOrWhiteSpace(note) ? null : note.Trim(),
        };
        db.ContentActivations.Add(activation);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException e) when (IsDuplicate(e))
        {
            // The primary key refused the second of two administrators who read the same version.
            db.ChangeTracker.Clear();
            return Outcome<ContentActivation>.Fail(ApiProblems.ContentConflict(await VersionAsync(ct)));
        }

        return Outcome<ContentActivation>.Ok(new ContentActivation(
            activation.Version, activation.ReleaseId, activation.Platform, activation.CodeHash, activation.ActivatedAt,
            await NameAsync(adminId, ct), activation.Note), created: true);
    }

    public async Task<ContentAdminView> AdminViewAsync(CancellationToken ct)
    {
        // 版本先读 / The version first: something activated between these reads then makes the page's next
        // change a conflict, rather than going through on a list that does not show it.
        int current = await VersionAsync(ct);
        Dictionary<Guid, int> live = await LiveAsync(ct);

        List<ContentActivation> activations = await db.ContentActivations.AsNoTracking()
            .OrderByDescending(a => a.Version).Take(Listed)
            .Select(a => new ContentActivation(a.Version, a.ReleaseId, a.Platform, a.CodeHash, a.ActivatedAt,
                db.Accounts.Where(x => x.Id == a.ActivatedBy).Select(x => x.Username).FirstOrDefault(), a.Note))
            .ToListAsync(ct);

        // 在线的和能退回的都要在 / What is live, and what can be gone back to, is listed however many drafts came since.
        List<Guid> named = [.. live.Keys.Concat(activations.Where(a => a.ReleaseId is not null).Select(a => a.ReleaseId!.Value)).Distinct()];
        List<Guid> newest = await db.ContentReleases.OrderByDescending(r => r.CreatedAt).Take(Listed).Select(r => r.Id).ToListAsync(ct);
        List<Guid> shown = [.. named.Union(newest)];

        var releases = await db.ContentReleases.AsNoTracking()
            .Where(r => shown.Contains(r.Id))
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new { Row = r, By = db.Accounts.Where(a => a.Id == r.CreatedBy).Select(a => a.Username).FirstOrDefault() })
            .ToListAsync(ct);

        return new ContentAdminView(
            current,
            [.. releases.Select(r => Describe(r.Row, r.By, live.TryGetValue(r.Row.Id, out int version) ? version : null))],
            activations,
            await WarningsAsync(ct));
    }

    /// <summary>
    /// 在线的还对得上吗 / Every live release that no longer agrees with this server: charts deployed since,
    /// operators retuned, a stage added to the campaign that the release does not carry.
    /// </summary>
    public async Task<IReadOnlyList<ContentWarning>> WarningsAsync(CancellationToken ct)
    {
        List<Guid> live = [.. (await LiveAsync(ct)).Keys];
        if (live.Count == 0) return [];

        List<ReleaseRow> rows = await db.ContentReleases.AsNoTracking().Where(r => live.Contains(r.Id)).ToListAsync(ct);
        IReadOnlyList<string> played = await PlayedStagesAsync(ct);
        HashSet<string> ranked = await RankedStagesAsync(ct);

        var warnings = new List<ContentWarning>();
        foreach (ReleaseRow row in rows)
        {
            string[] problems = [.. Problems(row, played, ranked).SelectMany(p => p.Value)];
            if (problems.Length > 0) warnings.Add(new ContentWarning(row.Id, row.CodeHash, problems));
        }
        return warnings;
    }

    // -------------------------------------------------------------------- steps

    private async Task<Dictionary<string, string[]>> ProblemsAsync(ReleaseRow row, CancellationToken ct) =>
        Problems(row, await PlayedStagesAsync(ct), await RankedStagesAsync(ct));

    private async Task<HashSet<string>> RankedStagesAsync(CancellationToken ct) =>
        [.. await db.Stages.AsNoTracking().Where(s => s.IsActive).Select(s => s.StageId).ToListAsync(ct)];

    private Dictionary<string, string[]> Problems(ReleaseRow row, IReadOnlyList<string> played, IReadOnlySet<string> ranked)
    {
        ContentManifest manifest = Parse(row.Manifest);
        Dictionary<string, string[]> problems =
            ContentCompatibility.Compare(manifest, game.ChartHashes, played, ranked, game.OperatorsHash);

        // 写进来时就验过哈希 / A file was hashed as it was written and never changes after, so being there at
        // its size is enough.
        var missing = ContentDiff.Plan(manifest, f => store.Has(manifest.Platform, f)).Download
            .Select(f => $"'{f.Name}' ({f.Sha256}) has not been uploaded.").ToList();
        if (!store.HasManifest(row.Platform, row.ManifestSha256)) missing.Add("The manifest's own file is gone or damaged; register it again.");
        if (missing.Count > 0) problems["files"] = [.. missing];

        return problems;
    }

    /// <summary>The charts players are sent to now or soon: the campaign's, and the stages and missions of events not yet over.</summary>
    private async Task<IReadOnlyList<string>> PlayedStagesAsync(CancellationToken ct)
    {
        DateTimeOffset now = clock.GetUtcNow();
        List<string> campaigns = await db.Campaigns.AsNoTracking().Select(c => c.Definition).ToListAsync(ct);
        List<string> events = await db.GameEvents.AsNoTracking()
            .Where(e => e.IsActive && e.EndsAt > now).Select(e => e.Definition).ToListAsync(ct);

        return [.. campaigns.SelectMany(c => CampaignRules.Parse(c).Chapters).SelectMany(c => c.Stages).Select(s => s.ChartId),
                .. events.Select(EventRules.Parse).SelectMany(e => e.Stages.Select(s => s.StageId)
                    .Concat(e.Missions.Select(m => m.StageId).OfType<string>().Where(s => s.Length > 0)))];
    }

    /// <summary>Each live release and the version it is live under.</summary>
    private async Task<Dictionary<Guid, int>> LiveAsync(CancellationToken ct)
    {
        var newest = await LiveRows().Select(a => new { a.ReleaseId, a.Version }).ToListAsync(ct);

        return newest.ToDictionary(a => a.ReleaseId!.Value, a => a.Version);
    }

    /// <summary>The newest activation of each code hash, but for those retired.</summary>
    private IQueryable<ActivationRow> LiveRows() =>
        db.ContentActivations.AsNoTracking().Where(a => a.ReleaseId != null
            && !db.ContentActivations.Any(b => b.Platform == a.Platform && b.CodeHash == a.CodeHash && b.Version > a.Version));

    private static bool IsDuplicate(DbUpdateException e) =>
        e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private async Task<int> VersionAsync(CancellationToken ct) =>
        await db.ContentActivations.MaxAsync(a => (int?)a.Version, ct) ?? 0;

    private Task<ReleaseRow?> FindAsync(string platform, string sha256, CancellationToken ct) =>
        db.ContentReleases.FirstOrDefaultAsync(r => r.Platform == platform && r.ManifestSha256 == sha256, ct);

    private Task<string?> NameAsync(Guid? accountId, CancellationToken ct) =>
        db.Accounts.Where(a => a.Id == accountId).Select(a => a.Username).FirstOrDefaultAsync(ct);

    private async Task<ContentRelease> DescribeAsync(ReleaseRow row, CancellationToken ct) =>
        Describe(row, await NameAsync(row.CreatedBy, ct),
                 (await LiveAsync(ct)).TryGetValue(row.Id, out int version) ? version : null);

    private static ContentRelease Describe(ReleaseRow row, string? createdBy, int? liveVersion)
    {
        ContentManifest manifest = Parse(row.Manifest);
        return new ContentRelease(row.Id, row.Platform, row.ManifestSha256, row.CodeHash, manifest.UnityVersion,
                                  manifest.Files.Count, manifest.Charts.Count, ContentDiff.TotalBytes(manifest),
                                  manifest.BuiltAt, row.CreatedAt, createdBy, row.SealedAt, liveVersion, manifest.Note);
    }

    private static ContentManifest Parse(string json) =>
        JsonSerializer.Deserialize<ContentManifest>(json, Json) ?? throw new InvalidDataException("A stored content manifest is empty.");

    private static async Task<byte[]?> ReadAsync(Stream body, int limit, CancellationToken ct)
    {
        using var memory = new MemoryStream();
        byte[] buffer = new byte[16384];
        int read;
        while ((read = await body.ReadAsync(buffer, ct)) > 0)
        {
            if (memory.Length + read > limit) return null;
            memory.Write(buffer, 0, read);
        }
        return memory.ToArray();
    }

    private static Outcome<T> Invalid<T>(string field, params string[] errors) =>
        Outcome<T>.Fail(ApiProblems.ValidationFailed(new Dictionary<string, string[]> { [field] = errors }));
}
