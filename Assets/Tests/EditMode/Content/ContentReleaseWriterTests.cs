using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Promuse.Content.Editor;
using Promuse.Contracts.Content;
using Promuse.Net;

// 发布的样子 / A release is what the APK carries, a device holds and a CDN serves. These build one out of
// made-up files, so they need no bundles and run on CI.
public class ContentReleaseWriterTests
{
    private string root;

    [SetUp]
    public void MakeFolder()
    {
        root = Path.Combine(Path.GetTempPath(), "promuse-release-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
    }

    [TearDown]
    public void RemoveFolder() => Directory.Delete(root, true);

    private ContentReleaseWriter.Bundle Built(string name, string content, params string[] dependencies)
    {
        string path = Path.Combine(root, "raw-" + name.Replace('/', '-'));
        File.WriteAllText(path, content);
        return new ContentReleaseWriter.Bundle(name, path, dependencies);
    }

    private static ContentManifest Header(params ContentChart[] charts) =>
        new ContentManifest(ContentRules.CurrentFormat, ContentRules.Android, "6000.5.1f1", new string('c', 64),
                            "0123456789abcdef", new DateTimeOffset(2026, 12, 31, 1, 2, 3, TimeSpan.Zero), null,
                            Array.Empty<ContentFile>(), charts);

    private string Release => Path.Combine(root, "release");

    [Test]
    public void WhatIsWrittenReadsBackTheSame()
    {
        ContentManifest written = ContentReleaseWriter.Write(
            Release, Header(new ContentChart("stage_b", new string('2', 64)), new ContentChart("stage_a", new string('1', 64))),
            new[] { Built("songs/b/audio", "bbb", "songs/a/audio"), Built("songs/a/audio", "aa") });

        ContentManifest read = ContentJson.Read(File.ReadAllBytes(Path.Combine(Release, "manifest.json")));

        Assert.That(ContentRules.Validate(read), Is.Empty);
        Assert.That(read.Files.Select(f => f.Name), Is.EqualTo(new[] { "songs/a/audio", "songs/b/audio" }));
        Assert.That(read.Files[1].Dependencies, Is.EqualTo(new[] { "songs/a/audio" }));
        Assert.That(read.Files.Select(f => f.Size), Is.EqualTo(new[] { 2L, 3L }));
        Assert.That(read.Charts.Select(c => c.StageId), Is.EqualTo(new[] { "stage_a", "stage_b" }));
        Assert.That(read.BuiltAt, Is.EqualTo(written.BuiltAt));

        foreach (ContentFile file in read.Files)
        {
            Assert.That(ContentHash.Of(File.ReadAllBytes(Path.Combine(Release, "files", file.Sha256))), Is.EqualTo(file.Sha256));
        }
    }

    [Test]
    public void TheSameBundlesMakeTheSameManifest_WhateverTheirOrder()
    {
        var a = Built("songs/a/audio", "aa");
        var b = Built("songs/b/audio", "bbb");
        string other = Path.Combine(root, "other");

        ContentReleaseWriter.Write(Release, Header(), new[] { a, b });
        ContentReleaseWriter.Write(other, Header(), new[] { b, a });

        Assert.That(File.ReadAllBytes(Path.Combine(other, "manifest.json")), Is.EqualTo(File.ReadAllBytes(Path.Combine(Release, "manifest.json"))));
    }

    [Test]
    public void TwoBundlesWithTheSameBytesAreOneFile()
    {
        ContentReleaseWriter.Write(Release, Header(), new[] { Built("songs/a/audio", "same"), Built("songs/b/audio", "same") });

        Assert.That(Directory.GetFiles(Path.Combine(Release, "files")), Has.Length.EqualTo(1));
    }

    [Test]
    public void AReleaseThatWouldBeRefusedLeavesNothingBehind()
    {
        Assert.Throws<InvalidOperationException>(() => ContentReleaseWriter.Write(
            Release, Header(), new[] { Built("songs/a/audio", "aa", "not/in/it") }));

        Assert.That(Directory.Exists(Release), Is.False);
    }

    [Test]
    public void AReleaseIsNeverWrittenOver()
    {
        var bundles = new[] { Built("songs/a/audio", "aa") };
        ContentReleaseWriter.Write(Release, Header(), bundles);

        Assert.Throws<InvalidOperationException>(() => ContentReleaseWriter.Write(Release, Header(), bundles));
        Assert.That(File.Exists(Path.Combine(Release, "manifest.json")), Is.True);
    }

    [TestCase("")]
    [TestCase("not json")]
    [TestCase("[1,2]")]
    public void WhatIsNotAManifestReadsAsNone(string text) =>
        Assert.That(ContentJson.Read(System.Text.Encoding.UTF8.GetBytes(text)), Is.Null);
}
