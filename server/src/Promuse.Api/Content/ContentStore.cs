using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Promuse.Contracts.Content;

namespace Promuse.Api.Content;

public sealed class ContentOptions
{
    public const string SectionName = "Content";

    /// <summary>
    /// Where the releases' files are, relative to the API's folder unless rooted. Deployed, a volume is
    /// mounted there: the files are not in the database, and a container's own disk goes with it.
    /// </summary>
    public string Directory { get; set; } = Path.Combine("App_Data", "content");

    /// <summary>
    /// Where a device fetches them, tried in order. "/content/" is this server itself; a CDN's address
    /// goes in front of it once there is one. Empty means this server alone: a default written here could
    /// not be configured away, because .NET adds what is configured after the elements already there.
    /// </summary>
    public string[] BaseUrls { get; set; } = [];

    public static readonly string[] ThisServer = ["/content/"];

    /// <summary>
    /// 一个开关 / A CDN that fetches from this server's own /content/, tried before <see cref="BaseUrls"/>: the
    /// one setting a deployment turns. Empty or "off" is none - "off" because a deploy keeps a value that is
    /// no longer passed, so clearing the variable would leave the CDN on.
    /// </summary>
    public string? CdnUrl { get; set; }

    private bool HasCdn => !string.IsNullOrWhiteSpace(CdnUrl) && !string.Equals(CdnUrl.Trim(), "off", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// What a device is told, in order. This server stays behind the CDN: a phone the CDN fails goes on here,
    /// and every file is checked against its hash wherever it came from.
    /// </summary>
    public string[] Addresses()
    {
        string[] own = BaseUrls is { Length: > 0 } ? BaseUrls : ThisServer;
        return HasCdn && CdnUrlIsUsable() ? [CdnUrl!.Trim().TrimEnd('/') + "/", .. own] : own;
    }

    /// <summary>
    /// False for an address no phone could fetch from; it is then left out, and the log says so as the API starts.
    /// Never a reason not to start: a deploy that rolls back keeps the setting, so the version before would
    /// not start either.
    /// </summary>
    public bool CdnUrlIsUsable() =>
        !HasCdn || (Uri.TryCreate(CdnUrl!.Trim(), UriKind.Absolute, out Uri? uri) && uri.Scheme == Uri.UriSchemeHttps
                    && uri.Query.Length == 0 && uri.Fragment.Length == 0);

    /// <summary>The largest single file taken in. A bundle near this is one to split.</summary>
    public long MaxFileBytes { get; set; } = 256L * 1024 * 1024;

    public int MaxManifestBytes { get; set; } = 4 * 1024 * 1024;
}

/// <summary>
/// The releases' files on this server's disk, laid out as a CDN serves them (ContentPaths).
///
/// 名字就是内容 / A file is named by the SHA-256 of its bytes and only gets its name once it has been
/// written whole and hashed to it, so whatever is there under a name is right, and is never written
/// again with anything else.
/// </summary>
public sealed class ContentStore(IOptions<ContentOptions> options, IWebHostEnvironment env)
{
    private string Root => Path.IsPathRooted(options.Value.Directory)
        ? options.Value.Directory
        : Path.Combine(env.ContentRootPath, options.Value.Directory);

    /// <summary>The file's path when it is held; null for one that is not, or for a name that is not one.</summary>
    public string? FilePath(string platform, string sha256) => Held(platform, sha256, ContentPaths.File);

    public string? ManifestPath(string platform, string sha256) => Held(platform, sha256, ContentPaths.Manifest);

    /// <summary>There, at the size the manifest gives it. What it holds was hashed when it was written.</summary>
    public bool Has(string platform, ContentFile file) =>
        FilePath(platform, file.Sha256) is { } path && new FileInfo(path).Length == file.Size;

    /// <summary>
    /// Writes <paramref name="body"/> under <paramref name="sha256"/>, reading it once: hashed as it lands
    /// in a temporary file, which takes the name only when the hash is that name.
    /// </summary>
    /// <returns>Null when it is held now; otherwise what was wrong with it.</returns>
    public async Task<string?> SaveFileAsync(string platform, string sha256, Stream body, CancellationToken ct)
    {
        string temporary = Path.Combine(Root, "tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);

        try
        {
            string actual;
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            using (var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                byte[] buffer = new byte[81920];
                long total = 0;
                int read;

                while ((read = await body.ReadAsync(buffer, ct)) > 0)
                {
                    total += read;
                    if (total > options.Value.MaxFileBytes) return $"At most {options.Value.MaxFileBytes / 1024 / 1024} MB.";

                    hash.AppendData(buffer, 0, read);
                    await file.WriteAsync(buffer.AsMemory(0, read), ct);
                }

                // 断电也要在 / On the disk before it has its name: a name is taken as proof of what is in it.
                file.Flush(flushToDisk: true);
                actual = Convert.ToHexStringLower(hash.GetHashAndReset());
            }

            if (actual != sha256) return $"The bytes sent hash to {actual}, not to the name they were sent under.";

            string target = Path.Combine(Root, ContentPaths.File(platform, sha256));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Move(temporary, target, overwrite: true);
            return null;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public async Task SaveManifestAsync(string platform, string sha256, byte[] bytes, CancellationToken ct)
    {
        string target = Path.Combine(Root, ContentPaths.Manifest(platform, sha256));
        string temporary = Path.Combine(Root, "tmp", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Directory.CreateDirectory(Path.GetDirectoryName(temporary)!);

        try
        {
            await using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                await file.WriteAsync(bytes, ct);
                file.Flush(flushToDisk: true);
            }
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>The manifest's file is there and is the one its name says. Small enough to read each time it matters.</summary>
    public bool HasManifest(string platform, string sha256) =>
        ManifestPath(platform, sha256) is { } path && ContentHash.Of(File.ReadAllBytes(path)) == sha256;

    /// <summary>
    /// 上次没写完的 / Deletes what uploads cut off by a stop left behind. Only what is over a day old, so an
    /// upload going on now - in this process, or the one it is replacing - is left alone.
    /// </summary>
    public int RemoveAbandoned(DateTimeOffset now)
    {
        string folder = Path.Combine(Root, "tmp");
        if (!Directory.Exists(folder)) return 0;

        int removed = 0;
        foreach (string path in Directory.EnumerateFiles(folder))
        {
            if (now - File.GetLastWriteTimeUtc(path) < TimeSpan.FromDays(1)) continue;
            File.Delete(path);
            removed++;
        }
        return removed;
    }

    // 先看名字 / The name is checked before it becomes a path: a platform this game has and a plain hash,
    // so nothing a caller sends can point outside the folder.
    private string? Held(string platform, string sha256, Func<string, string, string> layout)
    {
        if (!ContentRules.IsPlatform(platform) || !ContentHash.IsHash(sha256)) return null;

        string path = Path.Combine(Root, layout(platform, sha256));
        return File.Exists(path) ? path : null;
    }
}
