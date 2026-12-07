using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Promuse.Contracts.Content;

namespace Promuse.Api.Tests;

/// <summary>
/// The content release's shared definitions - hashes, names, the plan of what to download, what
/// makes a manifest well formed - as .NET runs them. Compiled into the game too. Unity's
/// ContentWireTests reads the same JSON and pins the same hash values - the FIPS 180-4 vectors, a
/// million 'a', and <see cref="SweepHash"/> over every length from 0 to 300 - on the runtime the phone
/// hashes with (Mono's managed SHA-256 in the editor; IL2CPP on the device, checked there by hand).
/// The rest of the logic is the same code on both sides and is covered here.
/// </summary>
public class ContentContractsTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private static readonly string CodeHash = new('c', 64);
    private static readonly string LoginSha = new('1', 64);
    private static readonly string SongSha = new('2', 64);
    private static readonly string ChartSha = new('3', 64);

    // 两边同一份 / The same text ContentWireTests parses on Unity's side.
    private static readonly string ManifestJson =
        "{\"format\":1,\"platform\":\"android\",\"unityVersion\":\"6000.5.1f1\"," +
        "\"codeHash\":\"" + CodeHash + "\",\"operatorsHash\":\"0123456789abcdef\"," +
        "\"builtAt\":\"2026-12-07T10:00:00+00:00\",\"note\":\"First release\"," +
        "\"files\":[" +
        "{\"name\":\"audio/music/login\",\"sha256\":\"" + LoginSha + "\",\"size\":4021673,\"dependencies\":[]}," +
        "{\"name\":\"songs/song_001/audio\",\"sha256\":\"" + SongSha + "\",\"size\":2048,\"dependencies\":[\"audio/music/login\"]}]," +
        "\"charts\":[{\"stageId\":\"stage_001\",\"sha256\":\"" + ChartSha + "\"}]}";

    private static readonly string PointerJson =
        "{\"version\":3,\"releaseId\":\"7d1c2f0e-5b4a-4c3d-9e8f-0a1b2c3d4e5f\"," +
        "\"manifestPath\":\"android/manifests/" + SongSha + ".json\",\"manifestSha256\":\"" + SongSha + "\"," +
        "\"totalBytes\":4023721,\"codeHash\":\"" + CodeHash + "\",\"unityVersion\":\"6000.5.1f1\"," +
        "\"baseUrls\":[\"/content/\",\"https://cdn.example.com/promuse/\"]}";

    private static ContentManifest Manifest() => JsonSerializer.Deserialize<ContentManifest>(ManifestJson, Json)!;

    // ------------------------------------------------------------------ hashes

    [Theory]
    [InlineData("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [InlineData("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [InlineData("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq",
        "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1")]
    public void The_hash_is_SHA_256_as_FIPS_180_4_pins_it(string message, string expected)
    {
        Assert.Equal(expected, ContentHash.Of(Encoding.ASCII.GetBytes(message)));
    }

    [Fact]
    public void A_million_a_hashes_to_the_published_value()
    {
        byte[] million = Enumerable.Repeat((byte)'a', 1_000_000).ToArray();

        Assert.Equal("cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0", ContentHash.Of(million));
    }

    [Fact]
    public void Every_length_across_the_block_boundaries_matches_the_platforms_SHA_256()
    {
        var random = new Random(20261207);

        for (int length = 0; length <= 300; length++)
        {
            byte[] bytes = new byte[length];
            random.NextBytes(bytes);

            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(bytes)), ContentHash.Of(bytes));
        }
    }

    /// <summary>
    /// 两边钉同一个数 / One value over every input length from 0 to 300 bytes - across the 55/56/64-byte
    /// padding boundaries of SHA-256's blocks - built from a fixed formula, not a random generator, so
    /// Unity's ContentWireTests can pin the same value on Mono's managed implementation.
    /// </summary>
    public const string SweepHash = "83c3e77b234bdbb9dd91044f5c3ba952523f1a7855fcac4c397ce0bd3ef46313";

    public static string Sweep()
    {
        var hashes = new StringBuilder();

        for (int length = 0; length <= 300; length++)
        {
            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++) bytes[i] = (byte)(i * 31 + length);

            hashes.Append(ContentHash.Of(bytes)).Append('\n');
        }

        return ContentHash.Of(Encoding.UTF8.GetBytes(hashes.ToString()));
    }

    [Fact]
    public void The_block_boundary_sweep_is_the_value_unity_pins()
    {
        Assert.Equal(SweepHash, Sweep());
    }

    [Fact]
    public void A_stream_hashes_as_its_bytes_do()
    {
        byte[] bytes = new byte[3 * 1024 * 1024 + 17];
        new Random(7).NextBytes(bytes);

        using var stream = new MemoryStream(bytes);

        Assert.Equal(ContentHash.Of(bytes), ContentHash.Of(stream));
    }

    [Fact]
    public void Text_hashes_the_same_whatever_line_endings_or_BOM_the_checkout_gave_it()
    {
        byte[] lf = Encoding.UTF8.GetBytes("{\n  \"stageId\": \"stage_001\"\n}\n");
        byte[] crlf = Encoding.UTF8.GetBytes("{\r\n  \"stageId\": \"stage_001\"\r\n}\r\n");
        byte[] bomCrlf = [0xEF, 0xBB, 0xBF, .. crlf];

        Assert.Equal(ContentHash.OfText(lf), ContentHash.OfText(crlf));
        Assert.Equal(ContentHash.OfText(lf), ContentHash.OfText(bomCrlf));

        // 二进制不做这一步 / Bytes are bytes: a bundle is never normalized.
        Assert.NotEqual(ContentHash.Of(lf), ContentHash.Of(crlf));
        Assert.Equal(ContentHash.Of(lf), ContentHash.OfText(lf));
    }

    [Theory]
    [InlineData("a\r\nb", "a\nb")]
    [InlineData("a\rb", "a\rb")]          // a lone CR is content: nothing converts one
    [InlineData("a\r", "a\r")]
    [InlineData("\r\n\r\n", "\n\n")]
    [InlineData("", "")]
    public void Normalizing_text_touches_only_CR_LF_pairs(string input, string expected)
    {
        Assert.Equal(Encoding.UTF8.GetBytes(expected), ContentHash.NormalizeText(Encoding.UTF8.GetBytes(input)));
    }

    [Fact]
    public void A_BOM_is_dropped_only_at_the_start()
    {
        byte[] bomInside = [(byte)'a', 0xEF, 0xBB, 0xBF];

        Assert.Equal(bomInside, ContentHash.NormalizeText(bomInside));
        Assert.Equal(new[] { (byte)'a' }, ContentHash.NormalizeText([0xEF, 0xBB, 0xBF, (byte)'a']));
    }

    [Theory]
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", true)]
    [InlineData("E3B0C44298FC1C149AFBF4C8996FB92427AE41E4649B934CA495991B7852B855", false)]  // upper case is not what we write
    [InlineData("e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b85", false)]   // 63
    [InlineData("g3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Only_lower_case_hex_of_the_right_length_is_a_hash(string? text, bool expected)
    {
        Assert.Equal(expected, ContentHash.IsHash(text));
    }

    // ------------------------------------------------------------------- names

    [Theory]
    [InlineData("Audio/Music/Login", "audio/music/login")]
    [InlineData(" Meta\\Char ", "meta/char")]
    [InlineData("songs/song_001/audio", "songs/song_001/audio")]
    public void A_bundle_name_is_normalized_the_way_Unity_stores_it(string asked, string stored)
    {
        Assert.Equal(stored, ContentNames.Normalize(asked));
    }

    [Theory]
    [InlineData("audio/music/login", true)]
    [InlineData("songs/song-001.v2/audio", true)]
    [InlineData("Audio/music", false)]     // not normalized
    [InlineData("audio//music", false)]
    [InlineData("/audio", false)]
    [InlineData("audio/", false)]
    [InlineData("audio/../secrets", false)]
    [InlineData("audio/./music", false)]
    [InlineData("audio music", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void A_valid_name_is_normalized_and_safe_as_a_path(string? name, bool expected)
    {
        Assert.Equal(expected, ContentNames.IsValid(name));
    }

    [Fact]
    public void A_name_too_long_to_be_a_path_is_refused()
    {
        Assert.True(ContentNames.IsValid(new string('a', ContentNames.MaxLength)));
        Assert.False(ContentNames.IsValid(new string('a', ContentNames.MaxLength + 1)));
    }

    [Fact]
    public void Files_and_manifests_sit_under_the_platform_by_their_hash()
    {
        Assert.Equal("android/files/" + SongSha, ContentPaths.File("android", SongSha));
        Assert.Equal("android/manifests/" + SongSha + ".json", ContentPaths.Manifest("android", SongSha));
    }

    // -------------------------------------------------------------------- diff

    [Fact]
    public void The_plan_names_each_missing_file_once()
    {
        ContentManifest release = Manifest() with
        {
            Files =
            [
                new ContentFile("a", LoginSha, 10, []),
                new ContentFile("b", SongSha, 20, []),
                new ContentFile("c", SongSha, 20, []),     // the same bytes under a second name
                new ContentFile("d", ChartSha, 40, []),
            ],
        };

        ContentPlan plan = ContentDiff.Plan(release, file => file.Sha256 == LoginSha);

        Assert.Equal(["b", "d"], plan.Download.Select(f => f.Name));
        Assert.Equal(60, plan.Bytes);
    }

    [Fact]
    public void A_device_holding_everything_has_nothing_to_download()
    {
        ContentPlan plan = ContentDiff.Plan(Manifest(), _ => true);

        Assert.Empty(plan.Download);
        Assert.Equal(0, plan.Bytes);
    }

    [Fact]
    public void What_the_release_no_longer_uses_is_named_once_in_order()
    {
        string old = new('9', 64);
        string older = new('8', 64);

        IReadOnlyList<string> unreferenced = ContentDiff.Unreferenced([old, LoginSha, older, old, SongSha], Manifest());

        Assert.Equal([old, older], unreferenced);
    }

    [Fact]
    public void The_total_counts_each_file_once()
    {
        ContentManifest release = Manifest() with
        {
            Files = [new ContentFile("a", LoginSha, 10, []), new ContentFile("b", LoginSha, 10, []), new ContentFile("c", SongSha, 5, [])],
        };

        Assert.Equal(15, ContentDiff.TotalBytes(release));
    }

    // ------------------------------------------------------------------- rules

    [Fact]
    public void The_shared_sample_is_well_formed()
    {
        Assert.Empty(ContentRules.Validate(Manifest()));
    }

    [Fact]
    public void No_manifest_at_all_is_reported_rather_than_thrown()
    {
        Assert.Equal(["The manifest is missing."], ContentRules.Validate(null));
    }

    public static TheoryData<string, Func<ContentManifest, ContentManifest>> Broken => new()
    {
        { "format 2", m => m with { Format = 2 } },
        { "platform 'ios'", m => m with { Platform = "ios" } },
        { "unityVersion", m => m with { UnityVersion = " " } },
        { "codeHash", m => m with { CodeHash = m.CodeHash.ToUpperInvariant() } },
        { "operatorsHash", m => m with { OperatorsHash = "0123" } },
        { "files is empty", m => m with { Files = [] } },
        { "appears twice", m => m with { Files = [m.Files[0], m.Files[0]] } },
        { "not a normalized bundle name", m => m with { Files = [m.Files[0] with { Name = "Audio/Music/Login" }] } },
        { "files[0].sha256", m => m with { Files = [m.Files[0] with { Sha256 = "abc" }] } },
        { "size is negative", m => m with { Files = [m.Files[0] with { Size = -1 }] } },
        { "dependencies is missing", m => m with { Files = [m.Files[0] with { Dependencies = null! }] } },
        { "depends on itself", m => m with { Files = [m.Files[0] with { Dependencies = ["audio/music/login"] }] } },
        { "does not carry", m => m with { Files = [m.Files[0] with { Dependencies = ["nowhere"] }] } },
        { "lists 'audio/music/login' twice", m => m with { Files = [m.Files[0], m.Files[1] with { Dependencies = ["audio/music/login", "audio/music/login"] }] } },
        { "charts is missing", m => m with { Charts = null! } },
        { "stageId 'stage_001' appears twice", m => m with { Charts = [m.Charts[0], m.Charts[0]] } },
        { "stageId is missing", m => m with { Charts = [m.Charts[0] with { StageId = "" }] } },
        { "charts[0].sha256", m => m with { Charts = [m.Charts[0] with { Sha256 = new string('3', 63) }] } },
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void Each_broken_field_is_named(string expected, Func<ContentManifest, ContentManifest> breakIt)
    {
        IReadOnlyList<string> errors = ContentRules.Validate(breakIt(Manifest()));

        Assert.Contains(errors, e => e.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public void Dependencies_must_be_the_whole_transitive_set()
    {
        ContentManifest release = Manifest() with
        {
            Files =
            [
                new ContentFile("shared/shaders", LoginSha, 1, []),
                new ContentFile("shared/fonts", SongSha, 1, ["shared/shaders"]),
                new ContentFile("prefab/ui", ChartSha, 1, ["shared/fonts"]),   // needs shared/shaders too
            ],
        };

        IReadOnlyList<string> errors = ContentRules.Validate(release);

        Assert.Equal(["files[2] depends on 'shared/fonts', which needs 'shared/shaders': dependencies must be the whole transitive set."], errors);
        Assert.Empty(ContentRules.Validate(release with
        {
            Files = [release.Files[0], release.Files[1], release.Files[2] with { Dependencies = ["shared/fonts", "shared/shaders"] }],
        }));
    }

    [Fact]
    public void Bundles_may_need_each_other()
    {
        // AssetBundles can depend on each other both ways; GetAllDependencies lists the other one only.
        ContentManifest release = Manifest() with
        {
            Files = [new ContentFile("a", LoginSha, 1, ["b"]), new ContentFile("b", SongSha, 1, ["a"])],
        };

        Assert.Empty(ContentRules.Validate(release));
    }

    [Theory]
    [InlineData("android", true)]
    [InlineData("Android", false)]
    [InlineData("ios", false)]
    [InlineData(null, false)]
    public void Android_is_the_one_platform(string? platform, bool expected)
    {
        Assert.Equal(expected, ContentRules.IsPlatform(platform));
    }

    // -------------------------------------------------------------------- wire

    [Fact]
    public void The_manifest_reads_from_the_shape_both_sides_write()
    {
        ContentManifest manifest = Manifest();

        Assert.Equal((1, "android", "6000.5.1f1"), (manifest.Format, manifest.Platform, manifest.UnityVersion));
        Assert.Equal((CodeHash, "0123456789abcdef"), (manifest.CodeHash, manifest.OperatorsHash));
        Assert.Equal(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero), manifest.BuiltAt);
        Assert.Equal("First release", manifest.Note);

        Assert.Equal(2, manifest.Files.Count);
        Assert.Equal(("audio/music/login", LoginSha, 4021673L), (manifest.Files[0].Name, manifest.Files[0].Sha256, manifest.Files[0].Size));
        Assert.Empty(manifest.Files[0].Dependencies);
        Assert.Equal(["audio/music/login"], manifest.Files[1].Dependencies);

        Assert.Equal(("stage_001", ChartSha), (manifest.Charts[0].StageId, manifest.Charts[0].Sha256));
    }

    [Fact]
    public void The_manifest_writes_camelCase_and_reads_back_the_same()
    {
        string written = JsonSerializer.Serialize(Manifest(), Json);

        Assert.Contains("\"codeHash\":", written);
        Assert.Contains("\"operatorsHash\":", written);
        Assert.Contains("\"sha256\":", written);

        ContentManifest again = JsonSerializer.Deserialize<ContentManifest>(written, Json)!;

        Assert.Equal(written, JsonSerializer.Serialize(again, Json));
    }

    [Fact]
    public void The_pointer_reads_from_the_shape_both_sides_write()
    {
        ContentPointer pointer = JsonSerializer.Deserialize<ContentPointer>(PointerJson, Json)!;

        Assert.Equal((3, "7d1c2f0e-5b4a-4c3d-9e8f-0a1b2c3d4e5f"), (pointer.Version, pointer.ReleaseId));
        Assert.Equal(ContentPaths.Manifest(ContentRules.Android, SongSha), pointer.ManifestPath);
        Assert.Equal((SongSha, 4023721L), (pointer.ManifestSha256, pointer.TotalBytes));
        Assert.Equal((CodeHash, "6000.5.1f1"), (pointer.CodeHash, pointer.UnityVersion));
        Assert.Equal(["/content/", "https://cdn.example.com/promuse/"], pointer.BaseUrls);
    }
}
