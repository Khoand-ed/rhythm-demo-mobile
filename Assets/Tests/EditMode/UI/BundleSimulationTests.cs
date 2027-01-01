using NUnit.Framework;
using Tools;
using UnityEngine;

// 编辑器按包名找资源 / The Editor finds an asset by its bundle name with nothing built. When the songs leave
// Resources this is the only way Play Mode reaches them.
public class BundleSimulationTests
{
    private bool enabled, downloads;

    [SetUp]
    public void Remember()
    {
        enabled = BundleSimulation.Enabled;
        BundleSimulation.Enabled = true;
        downloads = Manager.ContentIndex.EditorDownloads;
        Manager.ContentIndex.EditorDownloads = false;
    }

    [TearDown]
    public void PutBack()
    {
        BundleSimulation.Enabled = enabled;
        Manager.ContentIndex.EditorDownloads = downloads;
    }

    [TestCase("songs/library")]
    [TestCase("Songs/Library")]
    [TestCase("songs\\library/")]
    public void FindsAnAssetHoweverItsBundleIsSpelled(string bundle) =>
        Assert.That(BundleSimulation.Load<ScriptableObject>(bundle, "BeatmapLibrary"), Is.Not.Null);

    [Test]
    public void AssetLoadGoesThroughIt() =>
        Assert.That(Asset.Load<ScriptableObject>("songs/library", "BeatmapLibrary"), Is.Not.Null);

    // 没有就安静 / Silent, because Asset.Load still has the built bundles and Resources to ask.
    [TestCase("songs/library", "NoSuchAsset")]
    [TestCase("songs/no_such_song/audio", "main")]
    [TestCase("", "BeatmapLibrary")]
    public void SaysNothingAboutWhatIsNotThere(string bundle, string name) =>
        Assert.That(BundleSimulation.Load<ScriptableObject>(bundle, name), Is.Null);

    [Test]
    public void AnAssetOfAnotherTypeIsNotHandedOver() =>
        Assert.That(BundleSimulation.Load<AudioClip>("songs/library", "BeatmapLibrary"), Is.Null);

    // 花体力之前就问这个 / What the operator screen asks before a run is paid for.
    [TestCase("songs/library", "BeatmapLibrary", ExpectedResult = true)]
    [TestCase("songs/library", "NoSuchAsset", ExpectedResult = false)]
    [TestCase("songs/no_such_song/audio", "main", ExpectedResult = false)]
    [TestCase("", "main", ExpectedResult = false)]
    [TestCase(null, null, ExpectedResult = false)]
    public bool InBundleAnswersWithoutLoading(string bundle, string name) => BundleSimulation.Contains(bundle, name);

    [Test]
    public void SwitchedOffItFindsNothing()
    {
        BundleSimulation.Enabled = false;

        Assert.That(BundleSimulation.Load<ScriptableObject>("songs/library", "BeatmapLibrary"), Is.Null);
    }
}
