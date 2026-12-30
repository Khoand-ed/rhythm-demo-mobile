using Tools;

/// <summary>
/// 曲库从包里来 / The songs there are, out of the songs/library bundle. Every screen that lists songs or
/// plays a chart by its stage id asks here, and none holds a reference: a screen's prefab sits under
/// Resources, so whatever it references is built into the APK, and the whole song list would be with it.
/// </summary>
public static class SongLibrary
{
    public const string Bundle = "songs/library";
    public const string AssetName = "BeatmapLibrary";

    private static BeatmapLibrary loaded;

    /// <summary>The library, or null when this device has none (Asset.Load reports that).</summary>
    public static BeatmapLibrary Get()
    {
        // 没有就下次再找 / A miss is not remembered: the bundle may be there the next time.
        if (loaded == null) loaded = Asset.Load<BeatmapLibrary>(Bundle, AssetName);
        return loaded;
    }

    /// <summary>The chart of that stage, or null.</summary>
    public static SongChart Chart(string stageId)
    {
        BeatmapLibrary library = Get();
        return library != null ? library.FindByStageId(stageId) : null;
    }
}
