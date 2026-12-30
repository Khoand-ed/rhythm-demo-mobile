using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Promuse.Contracts.Content;
using UnityEditor;

// 谱面说的包里真有那首歌 / A chart names its audio instead of referencing it, so nothing but these tests
// notices a name that points nowhere: in the game it is a song that cannot start.
//
// 只看名字 / Names and .meta files only. CI does not fetch the audio out of LFS, so no clip loads there.
public class ChartContentTests
{
    private const string Root = "Assets/Beatmaps";

    private static string[] ChartPaths() =>
        AssetDatabase.FindAssets("t:SongChart", new[] { Root }).Select(AssetDatabase.GUIDToAssetPath)
                     .OrderBy(path => path, System.StringComparer.Ordinal).ToArray();

    private static string BundleOf(string assetPath) =>
        Regex.Match(File.ReadAllText(assetPath + ".meta"), @"^  assetBundleName: ?(.*?)\r?$", RegexOptions.Multiline)
             .Groups[1].Value;

    [Test]
    public void ThereAreCharts() => Assert.That(ChartPaths(), Is.Not.Empty);

    [TestCaseSource(nameof(ChartPaths))]
    public void ItsAudioIsInTheBundleItNames(string path)
    {
        SongChart chart = AssetDatabase.LoadAssetAtPath<SongChart>(path);

        Assert.That(ContentNames.IsValid(chart.audioBundle), Is.True, $"bundle name '{chart.audioBundle}'");

        string[] holders = Directory.GetFiles("Assets", chart.audioAsset + ".*", SearchOption.AllDirectories)
            .Where(file => !file.EndsWith(".meta") && Path.GetFileNameWithoutExtension(file) == chart.audioAsset)
            .Where(file => BundleOf(file) == chart.audioBundle).ToArray();

        Assert.That(holders, Has.Length.EqualTo(1),
                    $"files called '{chart.audioAsset}' in bundle '{chart.audioBundle}'");
    }

    // 改了JSON没重新导入 / A beatmap edited without Beatmap/Import All Beatmaps plays the old notes, while
    // the server judges the new ones.
    [TestCaseSource(nameof(ChartPaths))]
    public void ItWasImportedFromTheJsonBesideIt(string path)
    {
        SongChart chart = AssetDatabase.LoadAssetAtPath<SongChart>(path);
        string json = Path.ChangeExtension(path, ".json");

        Assert.That(chart.sourceHash, Is.EqualTo(ContentHash.OfText(File.ReadAllBytes(json))));
    }

    [TestCaseSource(nameof(ChartPaths))]
    public void ItIsInTheLibraryBundle(string path) => Assert.That(BundleOf(path), Is.EqualTo("songs/library"));

    [Test]
    public void TheLibraryIsInItsBundle() =>
        Assert.That(BundleOf(Root + "/BeatmapLibrary.asset"), Is.EqualTo("songs/library"));
}
