using System.IO;
using System.Linq;
using Data.Char;
using Data.Gacha;
using Data.Item;
using Data.Story;
using NUnit.Framework;
using Settings;
using Tools;
using UnityEditor;
using UnityEngine;

// 小数据两边都有 / The small data is in the APK and in every content release, under the same path, so a release
// can bring a new operator, item, story or banner. A folder that lost its bundle name would still work in
// the Editor and on a fresh APK, and quietly never be updated.
public class SmallDataTests
{
    private const string Resources = "Assets/Arknights/Resources/";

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

    [TestCase(Resources + GameSettings.CHAR_META_PATH, GameSettings.CHAR_META_PATH)]
    [TestCase(Resources + GameSettings.ITEM_META_PATH, GameSettings.ITEM_META_PATH)]
    [TestCase(Resources + StoryManager.ScriptFolder, StoryManager.ScriptFolder)]
    [TestCase(Resources + GachaBannerLibrary.LoadPath, GachaBannerLibrary.LoadPath)]
    [TestCase("Assets/Manufacture/Resources/Manufacture", "Manufacture")]
    [TestCase(Resources + "LuaScripts/Global", "LuaScripts/Global")]
    [TestCase(Resources + "LuaScripts/UI", "LuaScripts/UI")]
    [TestCase("Assets/Arknights/Backgrounds/Story", StoryManager.BackgroundFolder)]
    public void EverythingInTheFolderIsInTheBundleItIsLookedUpIn(string folder, string path)
    {
        string[] inBundle = AssetDatabase.GetAssetPathsFromAssetBundle(path.ToLowerInvariant());
        string[] files = Directory.GetFiles(folder).Where(f => !f.EndsWith(".meta")).Select(f => f.Replace('\\', '/')).ToArray();

        Assert.That(files, Is.Not.Empty);
        Assert.That(inBundle, Is.EquivalentTo(files));
    }

    [Test]
    public void EachKindIsFound()
    {
        Assert.That(Asset.Find<CharMeta>(GameSettings.CHAR_META_PATH, "AMIYA"), Is.Not.Null);
        Assert.That(Asset.Find<ItemMeta>(GameSettings.ITEM_META_PATH, "1"), Is.Not.Null);
        Assert.That(StoryManager.Exists("campaign_1_1_before"), Is.True);
        // 只问有没有 / Asked for by name and not loaded: CI does not fetch the pictures themselves from LFS.
        Assert.That(Asset.InBundle(StoryManager.BackgroundFolder, "rhodes_deck"), Is.True);
        Assert.That(GachaBannerLibrary.Load().banners, Is.Not.Empty.And.All.Not.Null);
    }

    // 新建的脚本文件夹 / A folder of scripts added later must get its bundle name, or only a new APK could change it.
    [Test]
    public void EveryLuaScriptIsInABundle()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:TextAsset", new[] { Resources + "LuaScripts" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            string folder = Path.GetDirectoryName(path).Replace('\\', '/').Substring(Resources.Length).ToLowerInvariant();
            Assert.That(AssetDatabase.GetImplicitAssetBundleName(path), Is.EqualTo(folder), path);
        }
    }

    // 没有发布也能玩 / With no release at all the APK's own copy answers.
    [Test]
    public void WithoutABundleTheApkStillHasIt()
    {
        BundleSimulation.Enabled = false;

        Assert.That(UnityEngine.Resources.Load<CharMeta>(GameSettings.CHAR_META_PATH + "/AMIYA"), Is.Not.Null);
        Assert.That(UnityEngine.Resources.Load<TextAsset>(StoryManager.ScriptFolder + "/campaign_1_1_before"), Is.Not.Null);
    }

    // 说话的不一定是干员 / A speaker who is no operator, asked for quietly: an error here fails the test.
    [Test]
    public void FindSaysNothingAboutWhatIsNotThere() =>
        Assert.That(Asset.Find<CharMeta>(GameSettings.CHAR_META_PATH, "Radio"), Is.Null);
}
