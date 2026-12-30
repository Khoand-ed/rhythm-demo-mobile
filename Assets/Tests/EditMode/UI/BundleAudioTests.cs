using System.Collections;
using Manager;
using NUnit.Framework;

// 一定有个结果 / The song waits for this before it starts, so what matters is that it always ends: a load
// that neither succeeds nor fails is a READY that never comes. CI has no audio files, so nothing here
// asks for a clip that loads.
public class BundleAudioTests
{
    // Run by hand: a coroutine does not advance in Edit Mode.
    private static void RunToEnd(IEnumerator load)
    {
        for (int step = 0; step < 1000; step++)
        {
            if (!load.MoveNext()) return;
        }

        Assert.Fail("the load never ended");
    }

    [TestCase(null, null)]
    [TestCase("songs/song_001/audio", "")]
    [TestCase("", "main")]
    public void AChartThatNamesNoAudioFails(string bundle, string asset)
    {
        var audio = new BundleAudio(bundle, asset);
        RunToEnd(audio.Load());

        Assert.That(audio.State, Is.EqualTo(BundleAudio.LoadState.Failed));
        Assert.That(audio.Settled, Is.True);
        Assert.That(audio.Clip, Is.Null);
        Assert.That(audio.Error, Is.Not.Empty);
    }

    [Test]
    public void NothingIsSettledBeforeItRan()
    {
        var audio = new BundleAudio("songs/song_001/audio", "main");

        Assert.That(audio.Settled, Is.False);
    }

    [Test]
    public void ReleasedBeforeItRanItLoadsNothing()
    {
        var audio = new BundleAudio("songs/song_001/audio", "main");
        audio.Release();
        audio.Release();
        RunToEnd(audio.Load());

        Assert.That(audio.State, Is.EqualTo(BundleAudio.LoadState.Released));
        Assert.That(audio.Clip, Is.Null);
    }
}
