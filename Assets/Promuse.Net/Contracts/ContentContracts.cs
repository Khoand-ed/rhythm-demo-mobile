// Compiled by both sides - see the note at the top of ApiProblem.cs. C# 9 syntax
// is deliberate: Unity 6 compiles at that level.
//
// 下载内容的描述 / What a device downloads instead of finding it inside the APK: one content
// release is a manifest of files, each named by its own SHA-256, and the server says which release
// is live. The files themselves never change once written, so a CDN may cache them for ever; what
// changes is only which manifest the server points at.
//
// 一份算法, 三处用 / The hashes are defined here, in the one file the editor that builds a release,
// the phone that downloads it and the server that checks it all compile. A hash computed two ways
// is two hashes: an editor on a Windows checkout (CRLF) and a server built on Linux (LF) would
// disagree about every chart, and every honest run would be refused.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;

namespace Promuse.Contracts.Content
{
    /// <summary>One AssetBundle in a release.</summary>
    /// <param name="Name">
    /// The bundle's name as <c>ABManager</c> asks for it, in <see cref="ContentNames"/>' form:
    /// lower case, forward slashes ("songs/song_001/audio").
    /// </param>
    /// <param name="Sha256">
    /// <see cref="ContentHash.Of(byte[])"/> of the file - also its file name on the CDN and on the
    /// device, so two releases that share a bundle share the file.
    /// </param>
    /// <param name="Size">Bytes, so a device can say how much it will download before it starts.</param>
    /// <param name="Dependencies">
    /// Every bundle this one needs loaded first - the whole transitive set, as
    /// <c>AssetBundleManifest.GetAllDependencies</c> returns it, so a loader that walks one level loads
    /// them all. Empty, never null. <see cref="ContentRules.Validate"/> refuses a set that is not closed.
    /// </param>
    public sealed record ContentFile(string Name, string Sha256, long Size, IReadOnlyList<string> Dependencies);

    /// <summary>A chart the release carries, so the server can refuse a release it would judge differently.</summary>
    /// <param name="Sha256">
    /// <see cref="ContentHash.OfText"/> of the chart's JSON - the file the server compiles in, read
    /// the way the importer read it.
    /// </param>
    public sealed record ContentChart(string StageId, string Sha256);

    /// <summary>
    /// One content release. Written by the editor next to its bundles, uploaded once, never edited:
    /// a changed release is a new manifest with a new hash.
    /// </summary>
    /// <param name="Format">The layout of this record; <see cref="ContentRules.CurrentFormat"/>.</param>
    /// <param name="Platform">One of <see cref="ContentRules.Platforms"/>.</param>
    /// <param name="UnityVersion">
    /// The editor that built the bundles. A bundle loads only in a player of the same Unity version.
    /// </param>
    /// <param name="CodeHash">
    /// The game's code the bundles were built against (the editor's <c>CodeHash</c>). A release is only
    /// ever handed to an APK that carries the same one: a bundle can name a component, a field or - for
    /// Lua - a method that other code does not have. The server keeps a live release per code hash, so
    /// a new APK and the one before it each get the release built for them while both are in use.
    /// </param>
    /// <param name="OperatorsHash">
    /// <c>RulesetFingerprint.ComputeOperators</c> over the operators the release's CharMetas describe.
    /// The server refuses a release whose operators it would score differently.
    /// </param>
    /// <param name="Note">What changed, for the admin page's history. Null for none.</param>
    public sealed record ContentManifest(
        int Format,
        string Platform,
        string UnityVersion,
        string CodeHash,
        string OperatorsHash,
        DateTimeOffset BuiltAt,
        string? Note,
        IReadOnlyList<ContentFile> Files,
        IReadOnlyList<ContentChart> Charts);

    /// <summary>
    /// Which release is live for one APK: what <c>GET /v1/content/current</c> answers when the device
    /// sends its platform and its code hash. The only thing about content that ever changes, and the
    /// only part that does not come from the CDN. A server with no release for that code hash answers
    /// 204 instead, and the device keeps what it has.
    /// </summary>
    /// <param name="Version">
    /// The activation's number, for the admin page and the logs. Not the ETag: a database rebuilt or
    /// restored numbers its activations again, and a device holding an old "3" would be told a different
    /// release 3 is the one it has. The ETag is <paramref name="ManifestSha256"/>, which names the content.
    /// </param>
    /// <param name="ManifestPath">Where the manifest is, under any of <paramref name="BaseUrls"/> (<see cref="ContentPaths.Manifest"/>).</param>
    /// <param name="ManifestSha256">
    /// The manifest file's <see cref="ContentHash.Of(byte[])"/>, and the answer's ETag. The link that lets
    /// a device trust a file from the CDN: it came from this server over TLS, and every bundle hash is
    /// inside what it covers.
    /// </param>
    /// <param name="CodeHash">The code hash the release was built for - the one the device sent. A device checks it all the same.</param>
    /// <param name="TotalBytes">Every file of the release, counted once - not what a given device still lacks.</param>
    /// <param name="BaseUrls">
    /// Where the files are, tried in order. A relative one ("/content/") is joined to the server the
    /// game already talks to, which is how a Local server serves its own files.
    /// </param>
    public sealed record ContentPointer(
        int Version,
        string ReleaseId,
        string ManifestPath,
        string ManifestSha256,
        long TotalBytes,
        string CodeHash,
        string UnityVersion,
        IReadOnlyList<string> BaseUrls);

    /// <summary>What one device - or one storage - still needs of a release.</summary>
    /// <param name="Download">Each file once, in manifest order.</param>
    /// <param name="Bytes">Their sizes added up.</param>
    public sealed record ContentPlan(IReadOnlyList<ContentFile> Download, long Bytes);

    /// <summary>
    /// 内容哈希 / SHA-256, lower-case hex: the one hash every side of a content release uses.
    /// </summary>
    public static class ContentHash
    {
        /// <summary>Characters in a hash.</summary>
        public const int Length = 64;

        private const string Digits = "0123456789abcdef";

        /// <summary>The bytes exactly as they are. For bundles, which are binary.</summary>
        public static string Of(byte[] bytes)
        {
            if (bytes == null) throw new ArgumentNullException(nameof(bytes));

            using (SHA256 sha = Create())
            {
                return Hex(sha.ComputeHash(bytes));
            }
        }

        /// <summary>A stream to its end, without holding it all in memory. For a downloaded file.</summary>
        public static string Of(Stream stream)
        {
            if (stream == null) throw new ArgumentNullException(nameof(stream));

            using (SHA256 sha = Create())
            {
                return Hex(sha.ComputeHash(stream));
            }
        }

        /// <summary>
        /// 文本先统一 / Text, after <see cref="NormalizeText"/>. For anything git may have
        /// converted on the way to a machine: charts, and the game's C# for its code hash.
        /// </summary>
        public static string OfText(byte[] utf8) => Of(NormalizeText(utf8));

        /// <summary>
        /// 去掉BOM, CRLF改LF / Without a leading UTF-8 byte order mark, and with every CR LF pair
        /// made a lone LF - the two ways one text file arrives as different bytes. git's autocrlf
        /// turns LF into CR LF on a Windows checkout and back on commit; an editor may save a BOM
        /// (Global.lua.txt had one, and Lua on a phone read it as code). A lone CR is left alone:
        /// nothing converts one, so it is content.
        /// </summary>
        public static byte[] NormalizeText(byte[] utf8)
        {
            if (utf8 == null) throw new ArgumentNullException(nameof(utf8));

            int start = utf8.Length >= 3 && utf8[0] == 0xEF && utf8[1] == 0xBB && utf8[2] == 0xBF ? 3 : 0;
            byte[] text = new byte[utf8.Length - start];
            int length = 0;

            for (int i = start; i < utf8.Length; i++)
            {
                if (utf8[i] == (byte)'\r' && i + 1 < utf8.Length && utf8[i + 1] == (byte)'\n') continue;
                text[length++] = utf8[i];
            }

            if (length != text.Length) Array.Resize(ref text, length);
            return text;
        }

        /// <summary>Exactly <see cref="Length"/> lower-case hex digits - what this class writes, and nothing else.</summary>
        public static bool IsHash(string? text) => IsHex(text, Length);

        /// <summary>Exactly <paramref name="length"/> lower-case hex digits.</summary>
        public static bool IsHex(string? text, int length)
        {
            if (text == null || text.Length != length) return false;

            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (!(c >= '0' && c <= '9') && !(c >= 'a' && c <= 'f')) return false;
            }

            return true;
        }

        /// <summary>
        /// 直接构造, 不按名字找 / Constructed by its type, never looked up by name. SHA256.Create()
        /// finds its implementation through CryptoConfig, by a string, on Unity's runtime - a path
        /// IL2CPP's linker cannot follow, so on a phone the type may have been stripped and Create()
        /// return nothing. Naming the type keeps it in the build. .NET marks SHA256Managed obsolete
        /// in favour of Create(), and implements it with the platform's SHA-256 all the same.
        /// </summary>
        private static SHA256 Create()
        {
#pragma warning disable SYSLIB0021
            return new SHA256Managed();
#pragma warning restore SYSLIB0021
        }

        private static string Hex(byte[] hash)
        {
            char[] text = new char[hash.Length * 2];

            for (int i = 0; i < hash.Length; i++)
            {
                text[i * 2] = Digits[hash[i] >> 4];
                text[i * 2 + 1] = Digits[hash[i] & 0xF];
            }

            return new string(text);
        }
    }

    /// <summary>
    /// 包名 / A bundle's name, written one way. Unity stores bundle names in lower case, while the
    /// game asks for them as GameSettings spells them ("Meta/Char", "Audio/Music/Login"); both sides
    /// meet here.
    /// </summary>
    public static class ContentNames
    {
        public const int MaxLength = 200;

        /// <summary>Trimmed, forward slashes, lower case (invariant).</summary>
        public static string Normalize(string name)
        {
            if (name == null) throw new ArgumentNullException(nameof(name));
            return name.Trim().Replace('\\', '/').ToLowerInvariant();
        }

        /// <summary>
        /// Already in <see cref="Normalize"/>'s form, and safe as a path: a-z, 0-9, '_', '-', '.',
        /// segments split by single slashes, no segment that is "." or "..".
        /// </summary>
        public static bool IsValid(string? name)
        {
            if (string.IsNullOrEmpty(name) || name!.Length > MaxLength) return false;

            foreach (string segment in name.Split('/'))
            {
                if (segment.Length == 0 || segment == "." || segment == "..") return false;

                foreach (char c in segment)
                {
                    bool allowed = (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '_' || c == '-' || c == '.';
                    if (!allowed) return false;
                }
            }

            return true;
        }
    }

    /// <summary>
    /// 存储路径 / Where a release's files sit under a base URL - the same on the CDN, in the
    /// server's own store and in what the editor uploads.
    /// </summary>
    public static class ContentPaths
    {
        public static string File(string platform, string sha256) => platform + "/files/" + sha256;

        public static string Manifest(string platform, string sha256) => platform + "/manifests/" + sha256 + ".json";
    }

    /// <summary>What is missing, and what is no longer needed.</summary>
    public static class ContentDiff
    {
        /// <summary>
        /// 缺什么 / The files of <paramref name="release"/> that <paramref name="isPresent"/> says are
        /// not there yet, each once. Files are named by their hash, so "there" is a question about
        /// one file, never about which release put it there: a device that was interrupted, rolled
        /// back or skipped releases needs no history, only this.
        /// </summary>
        public static ContentPlan Plan(ContentManifest release, Func<ContentFile, bool> isPresent)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));
            if (isPresent == null) throw new ArgumentNullException(nameof(isPresent));

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var download = new List<ContentFile>();
            long bytes = 0;

            foreach (ContentFile file in release.Files)
            {
                if (!seen.Add(file.Sha256)) continue;
                if (isPresent(file)) continue;

                download.Add(file);
                bytes += file.Size;
            }

            return new ContentPlan(download, bytes);
        }

        /// <summary>
        /// 不再需要的 / Of the files <paramref name="held"/>, the ones <paramref name="release"/> does
        /// not use - safe to delete once the release is the one in use. Each once, in the order given.
        /// </summary>
        public static IReadOnlyList<string> Unreferenced(IEnumerable<string> held, ContentManifest release)
        {
            if (held == null) throw new ArgumentNullException(nameof(held));
            if (release == null) throw new ArgumentNullException(nameof(release));

            var wanted = new HashSet<string>(StringComparer.Ordinal);
            foreach (ContentFile file in release.Files) wanted.Add(file.Sha256);

            var seen = new HashSet<string>(StringComparer.Ordinal);
            var unreferenced = new List<string>();

            foreach (string sha in held)
            {
                if (wanted.Contains(sha) || !seen.Add(sha)) continue;
                unreferenced.Add(sha);
            }

            return unreferenced;
        }

        /// <summary>Every file of the release counted once: <see cref="ContentPointer.TotalBytes"/>.</summary>
        public static long TotalBytes(ContentManifest release)
        {
            if (release == null) throw new ArgumentNullException(nameof(release));
            return Plan(release, _ => false).Bytes;
        }
    }

    /// <summary>
    /// 清单是否成形 / What makes a manifest well formed. The server checks it before it stores a
    /// release, and a device checks the one it downloaded before it trusts it: both read it here.
    /// </summary>
    public static class ContentRules
    {
        public const int CurrentFormat = 1;

        public const string Android = "android";

        /// <summary>The platforms a release can be built for. Promuse ships to Android only.</summary>
        public static readonly IReadOnlyList<string> Platforms = new[] { Android };

        /// <summary>Hex digits in an operators hash: a 64-bit FNV-1a, as RulesetFingerprint writes it.</summary>
        public const int OperatorsHashLength = 16;

        /// <summary>
        /// Each thing wrong with <paramref name="manifest"/>, as a sentence naming the field; empty
        /// when it is well formed. Well formed is not the same as acceptable: whether the server
        /// holds the same charts and operators is the server's check, not this one.
        /// </summary>
        public static IReadOnlyList<string> Validate(ContentManifest? manifest)
        {
            var errors = new List<string>();

            if (manifest == null)
            {
                errors.Add("The manifest is missing.");
                return errors;
            }

            if (manifest.Format != CurrentFormat)
                errors.Add($"format {manifest.Format} is not one this build reads ({CurrentFormat}).");

            if (!IsPlatform(manifest.Platform))
                errors.Add($"platform '{manifest.Platform}' is not one of: {string.Join(", ", Platforms)}.");

            if (string.IsNullOrWhiteSpace(manifest.UnityVersion))
                errors.Add("unityVersion is missing.");

            if (!ContentHash.IsHash(manifest.CodeHash))
                errors.Add("codeHash is not a lower-case SHA-256.");

            if (!ContentHash.IsHex(manifest.OperatorsHash, OperatorsHashLength))
                errors.Add($"operatorsHash is not {OperatorsHashLength} lower-case hex digits.");

            ValidateFiles(manifest.Files, errors);
            ValidateCharts(manifest.Charts, errors);

            return errors;
        }

        /// <summary>One of <see cref="Platforms"/>, spelled exactly.</summary>
        public static bool IsPlatform(string? platform)
        {
            for (int i = 0; i < Platforms.Count; i++)
            {
                if (string.Equals(Platforms[i], platform, StringComparison.Ordinal)) return true;
            }

            return false;
        }

        private static void ValidateFiles(IReadOnlyList<ContentFile>? files, List<string> errors)
        {
            if (files == null || files.Count == 0)
            {
                errors.Add("files is empty: a release needs at least one bundle.");
                return;
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < files.Count; i++)
            {
                if (files[i] != null && files[i].Name != null && !names.Add(files[i].Name))
                    errors.Add($"files[{i}].name '{files[i].Name}' appears twice.");
            }

            for (int i = 0; i < files.Count; i++)
            {
                ContentFile file = files[i];
                string at = $"files[{i}]";

                if (file == null)
                {
                    errors.Add(at + " is null.");
                    continue;
                }

                if (!ContentNames.IsValid(file.Name))
                    errors.Add($"{at}.name '{file.Name}' is not a normalized bundle name.");

                if (!ContentHash.IsHash(file.Sha256))
                    errors.Add($"{at}.sha256 is not a lower-case SHA-256.");

                if (file.Size < 0)
                    errors.Add($"{at}.size is negative.");

                if (file.Dependencies == null)
                {
                    errors.Add($"{at}.dependencies is missing; an empty list means none.");
                    continue;
                }

                var dependencies = new HashSet<string>(StringComparer.Ordinal);
                foreach (string dependency in file.Dependencies)
                {
                    if (dependency == file.Name)
                        errors.Add($"{at} depends on itself.");
                    else if (dependency == null || !names.Contains(dependency))
                        errors.Add($"{at} depends on '{dependency}', which the release does not carry.");
                    else if (!dependencies.Add(dependency))
                        errors.Add($"{at} lists '{dependency}' twice.");
                }
            }

            ValidateClosure(files, errors);
        }

        /// <summary>
        /// 依赖要完整 / Each file's dependencies must be the whole transitive set: everything a dependency
        /// needs is in the list too (or is the file itself - bundles may need each other). A loader walks
        /// one level, so a list that stops short loads a bundle whose own dependencies never arrive:
        /// missing materials and sprites, and no error to say why.
        /// </summary>
        private static void ValidateClosure(IReadOnlyList<ContentFile> files, List<string> errors)
        {
            var byName = new Dictionary<string, ContentFile>(StringComparer.Ordinal);
            foreach (ContentFile file in files)
            {
                if (file?.Name != null && file.Dependencies != null && !byName.ContainsKey(file.Name)) byName[file.Name] = file;
            }

            for (int i = 0; i < files.Count; i++)
            {
                ContentFile file = files[i];
                if (file?.Name == null || file.Dependencies == null) continue;

                var listed = new HashSet<string>(file.Dependencies, StringComparer.Ordinal);
                foreach (string dependency in file.Dependencies)
                {
                    if (dependency == null || !byName.TryGetValue(dependency, out ContentFile needed)) continue;

                    foreach (string further in needed.Dependencies)
                    {
                        if (further != file.Name && further != null && !listed.Contains(further))
                            errors.Add($"files[{i}] depends on '{dependency}', which needs '{further}': dependencies must be the whole transitive set.");
                    }
                }
            }
        }

        private static void ValidateCharts(IReadOnlyList<ContentChart>? charts, List<string> errors)
        {
            if (charts == null)
            {
                errors.Add("charts is missing; an empty list means none.");
                return;
            }

            var stages = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < charts.Count; i++)
            {
                ContentChart chart = charts[i];
                string at = $"charts[{i}]";

                if (chart == null)
                {
                    errors.Add(at + " is null.");
                    continue;
                }

                if (string.IsNullOrWhiteSpace(chart.StageId))
                    errors.Add($"{at}.stageId is missing.");
                else if (!stages.Add(chart.StageId))
                    errors.Add($"{at}.stageId '{chart.StageId}' appears twice.");

                if (!ContentHash.IsHash(chart.Sha256))
                    errors.Add($"{at}.sha256 is not a lower-case SHA-256.");
            }
        }
    }
}
