// Compiled by both sides - see the note at the top of ApiProblem.cs. C# 9 syntax
// is deliberate: Unity 6 compiles at that level.
//
// 发布内容 / Publishing a content release: the editor registers its manifest, uploads the files the
// server does not hold yet, and seals it - which is when the server checks it against its own charts
// and operators. An administrator then makes it live. What a device reads is in ContentContracts.cs.

#nullable enable

using System;
using System.Collections.Generic;

namespace Promuse.Contracts.Content
{
    /// <param name="SealedAt">When it passed the server's checks; null while it is a draft, which cannot go live.</param>
    /// <param name="LiveVersion">The activation it is live under, or null when another release - or none - is live for its code hash.</param>
    public sealed record ContentRelease(
        Guid ReleaseId,
        string Platform,
        string ManifestSha256,
        string CodeHash,
        string UnityVersion,
        int Files,
        int Charts,
        long TotalBytes,
        DateTimeOffset BuiltAt,
        DateTimeOffset CreatedAt,
        string? CreatedBy,
        DateTimeOffset? SealedAt,
        int? LiveVersion,
        string? Note);

    /// <summary>
    /// The answer to registering a manifest. The same manifest registered again is the same release, so
    /// an upload that was cut short starts over from here and sends only what is still missing.
    /// </summary>
    /// <param name="Missing">Each file the server does not hold yet, once.</param>
    public sealed record ContentRegistration(ContentRelease Release, IReadOnlyList<ContentFile> Missing);

    /// <summary>
    /// Makes a sealed release live for the code hash it was built for. Going back is the same request
    /// with an older release: nothing is ever edited, only activated again.
    /// </summary>
    public sealed record ContentActivateRequest(Guid ReleaseId, string? Note = null);

    /// <summary>
    /// Stops serving one build of the game: its devices are told of no release and keep what they have.
    /// For a build nobody uses any more, whose last release would otherwise be compared with the server,
    /// and warned about, for ever. Activating a release for it brings it back.
    /// </summary>
    public sealed record ContentRetireRequest(string Platform, string CodeHash, string? Note = null);

    /// <summary>One line of the history. The newest for a code hash is the one its devices get.</summary>
    /// <param name="ReleaseId">Null when this line retired the build.</param>
    public sealed record ContentActivation(
        int Version,
        Guid? ReleaseId,
        string Platform,
        string CodeHash,
        DateTimeOffset ActivatedAt,
        string? ActivatedBy,
        string? Note);

    /// <summary>A live release that no longer agrees with what the server holds, and how.</summary>
    public sealed record ContentWarning(Guid ReleaseId, string CodeHash, IReadOnlyList<string> Problems);

    /// <param name="Version">The newest activation, 0 before the first: the ETag the next one must match.</param>
    /// <param name="Releases">The newest first, and with them every one that is live or in the history below, however old.</param>
    /// <param name="Activations">The newest first.</param>
    public sealed record ContentAdminView(
        int Version,
        IReadOnlyList<ContentRelease> Releases,
        IReadOnlyList<ContentActivation> Activations,
        IReadOnlyList<ContentWarning> Warnings);
}
