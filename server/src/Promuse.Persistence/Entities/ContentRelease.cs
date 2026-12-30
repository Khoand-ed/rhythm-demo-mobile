namespace Promuse.Persistence.Entities;

/// <summary>
/// 一份内容发布 / A content release the editor registered: its manifest, and whether the server has
/// checked it. The bundles and the manifest itself are files (ContentStore); this row is what the
/// server knows about them.
///
/// 不改 / Never edited after it is sealed: a changed release is another manifest, with another hash.
/// </summary>
public class ContentRelease
{
    public Guid Id { get; set; }

    public string Platform { get; set; } = string.Empty;

    /// <summary>The hash of the manifest's own bytes: what a device is told, and what makes two releases the same one.</summary>
    public string ManifestSha256 { get; set; } = string.Empty;

    /// <summary>
    /// The ContentManifest as JSON (jsonb), for reading. Not the bytes the hash is of - jsonb keeps
    /// neither spacing nor key order - which are the file in the store.
    /// </summary>
    public string Manifest { get; set; } = "{}";

    /// <summary>The game code it was built against; devices are matched to a release by it.</summary>
    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; set; }

    public Guid? CreatedBy { get; set; }

    /// <summary>When every file was there and the charts and operators were the server's own. Null: a draft.</summary>
    public DateTimeOffset? SealedAt { get; set; }
}

/// <summary>
/// One release made live, or a build of the game retired. The newest row for a code hash decides: its
/// release is live, or - with none - that build is no longer served.
///
/// 只增不改 / Append-only and numbered like the remote config, for the same two reasons: the table is
/// its own history, and the primary key refuses the second of two administrators acting at once.
/// Going back is a new row naming an old release.
/// </summary>
public class ContentActivation
{
    public int Version { get; set; }

    /// <summary>Null: the build with this code hash was retired.</summary>
    public Guid? ReleaseId { get; set; }

    /// <summary>The release's own platform and code hash, repeated here so a device's question is one index lookup.</summary>
    public string Platform { get; set; } = string.Empty;

    public string CodeHash { get; set; } = string.Empty;

    public DateTimeOffset ActivatedAt { get; set; }

    public Guid? ActivatedBy { get; set; }

    public string? Note { get; set; }
}
