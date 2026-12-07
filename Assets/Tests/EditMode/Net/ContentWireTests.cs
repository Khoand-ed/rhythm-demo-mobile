using System;
using System.IO;
using System.Text;
using NUnit.Framework;
using Promuse.Contracts.Content;
using Promuse.Net;

// 内容清单的线上格式和哈希 / A content release's manifest and pointer in the shape the server writes
// them, read through the client's own parser, and the hashes run on Unity's runtime as the server's
// ContentContractsTests runs them on .NET: the same published vectors and the same JSON, so a phone
// and the server can never disagree about a file.
public class ContentWireTests
{
    private static readonly string CodeHash = new string('c', 64);
    private static readonly string LoginSha = new string('1', 64);
    private static readonly string SongSha = new string('2', 64);
    private static readonly string ChartSha = new string('3', 64);

    // 两边同一份 / The same text server/tests ContentContractsTests reads with System.Text.Json.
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

    [Test]
    public void AManifest_ReadsThroughTheClientsParser_AndIsWellFormed()
    {
        ContentManifest manifest = PromuseApi.TryParse<ContentManifest>(ManifestJson);

        Assert.IsNotNull(manifest);
        Assert.AreEqual((1, "android", "6000.5.1f1"), (manifest.Format, manifest.Platform, manifest.UnityVersion));
        Assert.AreEqual((CodeHash, "0123456789abcdef"), (manifest.CodeHash, manifest.OperatorsHash));
        Assert.AreEqual(new DateTimeOffset(2026, 12, 7, 10, 0, 0, TimeSpan.Zero), manifest.BuiltAt);
        Assert.AreEqual("First release", manifest.Note);

        Assert.AreEqual(2, manifest.Files.Count);
        Assert.AreEqual(("audio/music/login", LoginSha, 4021673L),
                        (manifest.Files[0].Name, manifest.Files[0].Sha256, manifest.Files[0].Size));
        Assert.AreEqual(0, manifest.Files[0].Dependencies.Count);
        CollectionAssert.AreEqual(new[] { "audio/music/login" }, manifest.Files[1].Dependencies);
        Assert.AreEqual(("stage_001", ChartSha), (manifest.Charts[0].StageId, manifest.Charts[0].Sha256));

        CollectionAssert.IsEmpty(ContentRules.Validate(manifest));
    }

    [Test]
    public void APointer_ReadsThroughTheClientsParser()
    {
        ContentPointer pointer = PromuseApi.TryParse<ContentPointer>(PointerJson);

        Assert.IsNotNull(pointer);
        Assert.AreEqual((3, "7d1c2f0e-5b4a-4c3d-9e8f-0a1b2c3d4e5f"), (pointer.Version, pointer.ReleaseId));
        Assert.AreEqual(ContentPaths.Manifest(ContentRules.Android, SongSha), pointer.ManifestPath);
        Assert.AreEqual((SongSha, 4023721L), (pointer.ManifestSha256, pointer.TotalBytes));
        Assert.AreEqual((CodeHash, "6000.5.1f1"), (pointer.CodeHash, pointer.UnityVersion));
        CollectionAssert.AreEqual(new[] { "/content/", "https://cdn.example.com/promuse/" }, pointer.BaseUrls);
    }

    // 已公布的值 / FIPS 180-4's own examples, so this runtime's SHA-256 is checked against the
    // standard rather than against itself.
    [TestCase("", "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855")]
    [TestCase("abc", "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad")]
    [TestCase("abcdbcdecdefdefgefghfghighijhijkijkljklmklmnlmnomnopnopq",
              "248d6a61d20638b8e5c026930c3e6039a33ce45964ff2167f6ecedd419db06c1")]
    public void TheHash_IsSha256AsPublished(string message, string expected)
    {
        Assert.AreEqual(expected, ContentHash.Of(Encoding.ASCII.GetBytes(message)));
    }

    [Test]
    public void AMillionAs_HashToThePublishedValue()
    {
        byte[] million = new byte[1000000];
        for (int i = 0; i < million.Length; i++) million[i] = (byte)'a';

        Assert.AreEqual("cdc76e5c9914fb9281a1c7e284d73e67f1809a48a497200e046d39ccc7112cd0", ContentHash.Of(million));
    }

    // 两边钉同一个数 / Every length from 0 to 300 bytes - across SHA-256's 55/56/64-byte padding
    // boundaries - from a fixed formula, hashed on this runtime's managed implementation. The server's
    // ContentContractsTests.SweepHash pins the same value on .NET, and Python's hashlib agrees with both.
    [Test]
    public void TheBlockBoundarySweep_IsTheValueTheServerPins()
    {
        StringBuilder hashes = new StringBuilder();

        for (int length = 0; length <= 300; length++)
        {
            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++) bytes[i] = (byte)(i * 31 + length);

            hashes.Append(ContentHash.Of(bytes)).Append('\n');
        }

        Assert.AreEqual("83c3e77b234bdbb9dd91044f5c3ba952523f1a7855fcac4c397ce0bd3ef46313",
                        ContentHash.Of(Encoding.UTF8.GetBytes(hashes.ToString())),
                        "server/tests ContentContractsTests.SweepHash pins the same value");
    }

    [Test]
    public void AStream_HashesAsItsBytesDo()
    {
        byte[] bytes = new byte[2 * 1024 * 1024 + 5];
        new Random(7).NextBytes(bytes);

        using (MemoryStream stream = new MemoryStream(bytes))
        {
            Assert.AreEqual(ContentHash.Of(bytes), ContentHash.Of(stream));
        }
    }

    [Test]
    public void Text_HashesTheSame_WhateverLineEndingsOrBomTheCheckoutGaveIt()
    {
        byte[] lf = Encoding.UTF8.GetBytes("{\n  \"stageId\": \"stage_001\"\n}\n");
        byte[] crlf = Encoding.UTF8.GetBytes("{\r\n  \"stageId\": \"stage_001\"\r\n}\r\n");
        byte[] bomCrlf = new byte[crlf.Length + 3];
        bomCrlf[0] = 0xEF;
        bomCrlf[1] = 0xBB;
        bomCrlf[2] = 0xBF;
        Array.Copy(crlf, 0, bomCrlf, 3, crlf.Length);

        Assert.AreEqual(ContentHash.OfText(lf), ContentHash.OfText(crlf));
        Assert.AreEqual(ContentHash.OfText(lf), ContentHash.OfText(bomCrlf));
        Assert.AreNotEqual(ContentHash.Of(lf), ContentHash.Of(crlf), "a bundle's bytes are never normalized");
    }

    [Test]
    public void ABundleName_IsTheOneUnityStores_WhateverCaseTheGameAsksIn()
    {
        Assert.AreEqual("audio/music/login", ContentNames.Normalize("Audio/Music/Login"));
        Assert.IsTrue(ContentNames.IsValid(ContentNames.Normalize("Meta\\Char")));
        Assert.IsFalse(ContentNames.IsValid("Meta/Char"));
    }

    [Test]
    public void APlan_ListsWhatIsMissing_OnceEach()
    {
        ContentManifest manifest = PromuseApi.TryParse<ContentManifest>(ManifestJson);

        ContentPlan plan = ContentDiff.Plan(manifest, file => file.Sha256 == LoginSha);

        Assert.AreEqual(1, plan.Download.Count);
        Assert.AreEqual("songs/song_001/audio", plan.Download[0].Name);
        Assert.AreEqual(2048L, plan.Bytes);
    }
}
