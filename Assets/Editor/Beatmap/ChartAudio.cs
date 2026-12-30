using Promuse.Contracts.Content;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 谱面和音频之间 / Between a chart and its audio in the Editor. A chart holds names, not the clip, so the
/// tools that want the clip come through here, and so does everything that gives a chart its audio: the
/// clip's bundle name and the chart's record of it are written together or not at all.
/// </summary>
public static class ChartAudio
{
    /// <summary>The chart's gameplay track, or null when it names none or the file is gone.</summary>
    public static AudioClip ClipOf(SongChart chart)
    {
        if (chart == null || string.IsNullOrEmpty(chart.audioBundle) || string.IsNullOrEmpty(chart.audioAsset)) return null;

        foreach (string path in AssetDatabase.GetAssetPathsFromAssetBundleAndAssetName(chart.audioBundle, chart.audioAsset))
        {
            AudioClip clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            if (clip != null) return clip;
        }

        return null;
    }

    /// <summary>
    /// Gives the chart its audio: puts the clips in the song's bundle and writes their names into the
    /// chart. A null <paramref name="main"/> leaves the audio the chart already has. The caller saves.
    /// </summary>
    public static void Set(SongChart chart, AudioClip main, AudioClip demo)
    {
        if (main != null)
        {
            string bundle = AssignSongBundle(main, chart.songId, "audio");
            if (bundle == null) return;

            chart.audioBundle = bundle;
            chart.audioAsset = main.name;
        }

        chart.demoAsset = "";

        if (demo != null)
        {
            // 试听和歌同一个包 / One bundle for both, so the chart has only one to name.
            if (AssignSongBundle(demo, chart.songId, "audio") == chart.audioBundle) chart.demoAsset = demo.name;
            else Debug.LogWarning($"[ChartAudio] {chart.name}: the demo is not in the same bundle as the song, so it is left out.", chart);
        }

        EditorUtility.SetDirty(chart);
    }

    /// <summary>
    /// Puts an asset in songs/&lt;songId&gt;/&lt;part&gt; and returns the bundle it is in, or null when the song id
    /// cannot name one. A name the content manifest would refuse is refused here, while the song is being
    /// added, rather than when a release is built.
    ///
    /// 两首歌共用一个文件 / An asset another song already claimed keeps that bundle, and that is the name
    /// returned: it can be in one bundle only, and moving it would take it from the other song.
    /// </summary>
    public static string AssignSongBundle(Object asset, string songId, string part)
    {
        string path = AssetDatabase.GetAssetPath(asset);
        AssetImporter importer = AssetImporter.GetAtPath(path);
        if (importer == null) return null;

        string bundle = ContentNames.Normalize($"songs/{songId}/{part}");
        string current = importer.assetBundleName;

        if (current == bundle) return current;

        // 复制的文件夹 / A song folder duplicated in Unity copies the bundle name with it. Two clips called
        // "main" in one bundle cannot be told apart, so that one is not shared but moved to its own song.
        if (!string.IsNullOrEmpty(current) &&
            AssetDatabase.GetAssetPathsFromAssetBundleAndAssetName(current, asset.name).Length <= 1) return current;

        if (!ContentNames.IsValid(bundle))
        {
            Debug.LogError($"[ChartAudio] {path}: songId \"{songId}\" cannot name a bundle. Use only letters, " +
                           "digits, '_', '-' and '.'.", asset);
            return null;
        }

        Assign(asset, bundle);
        return bundle;
    }

    public static void Assign(Object asset, string bundle)
    {
        AssetImporter importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(asset));
        if (importer == null || importer.assetBundleName == bundle) return;

        // 先存盘 / Written out first: the reimport reads a chart or the library back from its file, and
        // whatever the import has just put in it would be gone.
        AssetDatabase.SaveAssetIfDirty(asset);

        importer.assetBundleName = bundle;
        importer.SaveAndReimport();
    }
}
