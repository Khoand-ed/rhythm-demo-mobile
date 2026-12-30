using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "SongChart", menuName = "Rhythm/Song Chart")]
public class SongChart : ScriptableObject
{
    [Header("Identity")]
    public string stageId;
    public string songId;

    // ScriptableObject already has `name`, so the song's own title needs a
    // different field name.
    public string songName;
    public string author;

    [Tooltip("SHA-256 of the beatmap JSON this chart was imported from (ContentHash.OfText). " +
             "Written by the importer; tells a chart apart from the one the server judges with.")]
    public string sourceHash;

    [Header("Presentation")]
    public Sprite cover;

    [Tooltip("Short preview clip for the song select screen.")]
    public AudioClip demoClip;

    [Header("Audio")]
    [Tooltip("The gameplay track. Applied to the Conductor's AudioSource at start.")]
    public AudioClip clip;

    // 名字, 不是引用 / Names, not references: a chart that referenced its clip would pull the audio of
    // every song into memory with the song list, and into the APK with any scene that names a chart.
    [Tooltip("The bundle the audio is in, e.g. songs/song_002/audio. Written by the importer.")]
    public string audioBundle;

    [Tooltip("The gameplay track's asset name inside audioBundle.")]
    public string audioAsset;

    [Tooltip("The preview's asset name inside audioBundle; empty when the song has none.")]
    public string demoAsset;

    [Tooltip("Per-song sync offset in seconds, added to the player's device latency.")]
    public float offset;

    [Header("Timing")]
    [Range(1, 10)]
    public int difficulty = 1;

    public float bpm = 120f;

    [Tooltip("Time of a bar line (beat 1) in seconds. With bpm, this is the beat grid " +
             "beat-synced visuals pulse on.")]
    public float beatPhase;

    // World units per second every note travels. Derived at import from bpm,
    // then raised if that would let same-lane notes overlap - see BeatmapImporter.
    public float noteSpeed = 2f;

    // Must stay sorted ascending by hitTime - NoteSpawner relies on that to
    // stop scanning as soon as it finds a note that is not due yet.
    public List<NoteData> notes = new List<NoteData>();

    // 1-5 is the easy band, 6-10 the hard band; the select screen shows the
    // number next to this label. English, as is every word the game shows.
    public string DifficultyLabel
    {
        get { return difficulty <= 5 ? "EASY" : "HARD"; }
    }

    public void SortNotes()
    {
        notes.Sort((a, b) => a.hitTime.CompareTo(b.hitTime));
    }

    void OnValidate()
    {
        for (int i = 1; i < notes.Count; i++)
        {
            if (notes[i].hitTime < notes[i - 1].hitTime)
            {
                Debug.LogWarning($"{name}: notes are not sorted by hitTime; call SortNotes().", this);
                return;
            }
        }
    }
}
