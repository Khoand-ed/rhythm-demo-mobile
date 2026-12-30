using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Manager;
using NUnit.Framework;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEngine;
using UnityEngine.TestTools;

// 换版本不能丢歌 / Putting a release on a device. Stopped anywhere, the release before it must still be the
// one in use, whole: the songs exist nowhere else.
public class ContentInstallTests
{
    private string root;
    private string Folder => Path.Combine(root, "content");

    [SetUp]
    public void MakeFolder()
    {
        root = Path.Combine(Path.GetTempPath(), "promuse-install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(root, true);

    private static byte[] Bytes(string content) => Encoding.UTF8.GetBytes(content);

    // A bundle per pair, named and filled by it.
    private static ContentManifest Release(params (string Name, string Content)[] bundles) =>
        new ContentManifest(ContentRules.CurrentFormat, ContentRules.Android, "6000.5.1f1", new string('c', 64),
                            "0123456789abcdef", new DateTimeOffset(2026, 12, 31, 1, 2, 3, TimeSpan.Zero), null,
                            bundles.Select(b => new ContentFile(b.Name, ContentHash.Of(Bytes(b.Content)), Bytes(b.Content).Length,
                                                                Array.Empty<string>())).ToArray(),
                            Array.Empty<ContentChart>());

    private void Put(string content) =>
        Assert.That(ContentInstall.Save(Path.Combine(Folder, "files", ContentHash.Of(Bytes(content))), Bytes(content)), Is.True);

    private bool Commit(ContentManifest release) => ContentInstall.Commit(Folder, release, ContentJson.Write(release));

    private string[] Held() => Directory.GetFiles(Path.Combine(Folder, "files")).Select(File.ReadAllText).OrderBy(t => t).ToArray();

    [Test]
    public void AnInstalledReleaseIsFoundByName()
    {
        ContentManifest release = Release(("songs/a/audio", "aa"), ("songs/library", "lib"));
        Put("aa");
        Put("lib");
        Assert.That(Commit(release), Is.True);

        ContentIndex index = ContentIndex.Read(Folder);

        Assert.That(File.ReadAllText(index.PathOf("songs/a/audio")), Is.EqualTo("aa"));
        Assert.That(index.IsComplete(), Is.True);
        Assert.That(index.ManifestSha256, Is.EqualTo(ContentHash.Of(ContentJson.Write(release))));
        Assert.That(index.PathOf("songs/b/audio"), Is.Null);
        Assert.That(index.DependenciesOf("songs/b/audio"), Is.Empty);
    }

    [Test]
    public void ANewReleaseReplacesTheOldOne_AndOnlyWhatItDroppedGoes()
    {
        Put("aa");
        Put("lib");
        Commit(Release(("songs/a/audio", "aa"), ("songs/library", "lib")));

        Put("lib2");
        Assert.That(Commit(Release(("songs/a/audio", "aa"), ("songs/library", "lib2"))), Is.True);

        Assert.That(Held(), Is.EqualTo(new[] { "aa", "lib2" }));
        Assert.That(File.ReadAllText(ContentIndex.Read(Folder).PathOf("songs/library")), Is.EqualTo("lib2"));
    }

    [Test]
    public void AReleaseWithAFileMissingChangesNothing()
    {
        Put("aa");
        Commit(Release(("songs/a/audio", "aa")));

        Assert.That(Commit(Release(("songs/a/audio", "bb"))), Is.False);

        ContentIndex index = ContentIndex.Read(Folder);
        Assert.That(File.ReadAllText(index.PathOf("songs/a/audio")), Is.EqualTo("aa"));
        Assert.That(index.IsComplete(), Is.True);
    }

    [Test]
    public void AFileOfTheWrongSizeIsNotThere()
    {
        ContentManifest release = Release(("songs/a/audio", "aa"));
        Put("aa");
        File.WriteAllText(ContentIndex.PathIn(Folder, release.Files[0]), "a");

        Assert.That(Commit(release), Is.False);
    }

    [Test]
    public void AFolderWithNoReleaseIsNoError() => Assert.That(ContentIndex.Read(Folder), Is.Null);

    [TestCase("not json")]
    [TestCase("{\"format\":1}")]
    public void AManifestThatCannotBeUsedIsReportedAndLeftOut(string text)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, "manifest.json"), text);
        LogAssert.Expect(LogType.Error, new Regex("cannot be used"));

        Assert.That(ContentIndex.Read(Folder), Is.Null);
    }

    // 1.3 装过的手机 / A phone that had 1.3: its bundles lie loose beside files that are not ours to touch.
    [Test]
    public void TheOldLayoutGoes_AndNothingElse()
    {
        string outside = root + "-outside";
        File.WriteAllText(outside, "x");
        Directory.CreateDirectory(Path.Combine(root, "audio", "music"));
        File.WriteAllText(Path.Combine(root, "Android"), "x");
        File.WriteAllText(Path.Combine(root, "audio", "music", "home"), "x");
        File.WriteAllText(Path.Combine(root, "pending-runs.json"), "x");
        File.WriteAllText(Path.Combine(root, "bundles.txt"),
                          "# built 2026-11-25\nAndroid\naudio/music/home\n../" + Path.GetFileName(outside) + "\n");

        try
        {
            ContentInstall.RemoveOldLayout(root);
            ContentInstall.RemoveOldLayout(root);

            Assert.That(Directory.GetFileSystemEntries(root).Select(Path.GetFileName), Is.EqualTo(new[] { "pending-runs.json" }));
            Assert.That(File.Exists(outside), Is.True);
        }
        finally
        {
            File.Delete(outside);
        }
    }
}
