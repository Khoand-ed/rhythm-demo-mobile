using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Manager;
using NUnit.Framework;
using Promuse.Contracts.Content;
using Promuse.Net;
using UI;
using UnityEngine;
using UnityEngine.TestTools;

// 更新器的每条路 / The updater against a server that misbehaves. What matters each time: the game opens with a
// whole release or does not open, the release before stays until the new one is all there, and nothing
// already downloaded is downloaded again.
public class ContentUpdaterTests
{
    private const string Unity = "6000.5.1f1";
    private static readonly string Code = new string('c', 64);

    private FakeContentServer server;
    private Script view;
    private string folder;

    [SetUp]
    public void SetUp()
    {
        server = new FakeContentServer();
        view = new Script();
        folder = Path.Combine(Path.GetTempPath(), "promuse-update-" + Guid.NewGuid().ToString("N"), "content");
        Directory.CreateDirectory(folder);
    }

    [TearDown]
    public void TearDown()
    {
        server.Dispose();
        Directory.Delete(Path.GetDirectoryName(folder), true);
    }

    // ---------------------------------------------------------------- helpers

    /// <summary>Answers for the player: each retry asked for runs the next step, and the last one gives up.</summary>
    private sealed class Script : IContentUpdateView
    {
        public readonly List<string> Asked = new List<string>();
        public readonly Queue<Action> BeforeRetry = new Queue<Action>();
        public string Stopped;
        public long Confirmed = -1;
        public long LastDone, LastTotal;
        public readonly TaskCompletionSource<bool> GaveUp = new TaskCompletionSource<bool>();

        public void Checking() { }
        public void Progress(long done, long total, int files, int filesTotal) { LastDone = done; LastTotal = total; }
        public Task ConfirmAsync(long bytes) { Confirmed = bytes; return Task.CompletedTask; }

        public Task RetryAsync(string message)
        {
            Asked.Add(message);
            if (BeforeRetry.Count == 0) return Forever();
            BeforeRetry.Dequeue()();
            return Task.CompletedTask;
        }

        public Task StopAsync(string message) { Stopped = message; return Forever(); }

        private Task Forever() { GaveUp.TrySetResult(true); return new TaskCompletionSource<bool>().Task; }
    }

    private ContentUpdater Updater() => new ContentUpdater(
        new ContentClient(new PromuseConfig { baseUrl = server.Url, timeoutSeconds = 5, retryBaseDelaySeconds = 0.01f }) { StallSeconds = 3 },
        view, new BuildInfo { codeHash = Code, unityVersion = Unity }, folder)
    {
        IsMetered = () => false,
        FreeSpace = _ => -1,
    };

    /// <summary>Runs until the game would open, or the player is left with a question no one answers.</summary>
    private IEnumerator Run(bool opens, ContentUpdater updater = null)
    {
        Task run = (updater ?? Updater()).RunAsync();
        Task end = Task.WhenAny(run, view.GaveUp.Task);
        float deadline = Time.realtimeSinceStartup + 20f;
        while (!end.IsCompleted && Time.realtimeSinceStartup < deadline) yield return null;

        Assert.IsTrue(end.IsCompleted, "the updater did not finish");
        Assert.AreEqual(opens, run.IsCompleted, "game opened. Asked: " + string.Join(" | ", view.Asked) + view.Stopped);
        if (run.IsFaulted) throw run.Exception;
    }

    private static byte[] Bytes(string text) => Encoding.UTF8.GetBytes(text);

    private static string PathOf(string content) => "/content/" + ContentPaths.File("android", ContentHash.Of(Bytes(content)));

    private static ContentManifest Release(string code, params (string Name, string Content)[] bundles) => new ContentManifest(
        ContentRules.CurrentFormat, ContentRules.Android, Unity, code, "0123456789abcdef", DateTimeOffset.UnixEpoch, null,
        bundles.Select(b => new ContentFile(b.Name, ContentHash.Of(Bytes(b.Content)), Bytes(b.Content).Length, Array.Empty<string>())).ToArray(),
        Array.Empty<ContentChart>());

    /// <summary>Puts a release on the server and makes it live.</summary>
    private ContentManifest GoLive(params (string Name, string Content)[] bundles)
    {
        ContentManifest release = Release(Code, bundles);
        byte[] manifest = ContentJson.Write(release);
        string sha = ContentHash.Of(manifest);

        server.Files["/content/" + ContentPaths.Manifest("android", sha)] = manifest;
        foreach ((string _, string content) in bundles) server.Files[PathOf(content)] = Bytes(content);
        Point(sha, Code, "\"/content/\"");
        return release;
    }

    private void Point(string manifestSha, string code, string baseUrls)
    {
        server.CurrentStatus = 200;
        server.CurrentBody = "{\"version\":1,\"releaseId\":\"r\",\"manifestPath\":\"" + ContentPaths.Manifest("android", manifestSha) +
                             "\",\"manifestSha256\":\"" + manifestSha + "\",\"totalBytes\":1,\"codeHash\":\"" + code +
                             "\",\"unityVersion\":\"" + Unity + "\",\"baseUrls\":[" + baseUrls + "]}";
    }

    /// <summary>Has the device hold a release already.</summary>
    private ContentManifest Hold(string code, params (string Name, string Content)[] bundles)
    {
        ContentManifest release = Release(code, bundles);
        foreach ((string _, string content) in bundles)
        {
            ContentInstall.Save(Path.Combine(folder, "files", ContentHash.Of(Bytes(content))), Bytes(content));
        }
        Assert.IsTrue(ContentInstall.Commit(folder, release, ContentJson.Write(release)));
        return release;
    }

    private string Installed(string name)
    {
        ContentIndex index = ContentIndex.Read(folder);
        return index?.PathOf(name) is string path && File.Exists(path) ? File.ReadAllText(path) : null;
    }

    private int Fetched(string content) => server.Requests.Count(r => r.StartsWith("GET " + PathOf(content)));

    private static readonly string Long = string.Concat(Enumerable.Repeat("0123456789", 5000));

    // ------------------------------------------------------------- the usual ways

    [UnityTest]
    public IEnumerator AFreshInstall_DownloadsEverything_ThenOpens()
    {
        GoLive(("songs/a/audio", Long), ("songs/library", "lib"));

        yield return Run(opens: true);

        Assert.AreEqual(Long, Installed("songs/a/audio"));
        Assert.AreEqual("lib", Installed("songs/library"));
        Assert.AreEqual((view.LastTotal, (long)Long.Length + 3), (view.LastDone, view.LastTotal));
        Assert.IsEmpty(Directory.GetFiles(Path.Combine(folder, "tmp")));
    }

    [UnityTest]
    public IEnumerator AnUpdate_FetchesOnlyWhatChanged()
    {
        Hold(Code, ("songs/a/audio", Long), ("songs/library", "lib"));
        GoLive(("songs/a/audio", Long), ("songs/library", "lib2"));

        yield return Run(opens: true);

        Assert.AreEqual("lib2", Installed("songs/library"));
        Assert.AreEqual((0, 1), (Fetched(Long), Fetched("lib2")));
        Assert.AreEqual(2, Directory.GetFiles(Path.Combine(folder, "files")).Length, "the old library is gone");
    }

    [UnityTest]
    public IEnumerator UpToDate_FetchesNothing()
    {
        Hold(Code, ("songs/library", "lib"));
        server.CurrentStatus = 304;

        yield return Run(opens: true);

        Assert.AreEqual(1, server.Requests.Length);
    }

    // --------------------------------------------------------- what goes wrong on the way

    [UnityTest]
    public IEnumerator ADownloadCutShort_GoesOnFromTheBytesItHas()
    {
        GoLive(("songs/a/audio", Long));
        server.CutOnce[PathOf(Long)] = 20000;

        yield return Run(opens: true);

        Assert.AreEqual(Long, Installed("songs/a/audio"));
        Assert.IsTrue(server.Requests.Any(r => Regex.IsMatch(r, "bytes=[1-9][0-9]*-$")), string.Join("\n", server.Requests));
        Assert.AreEqual((long)Long.Length, view.LastDone, "bytes are not counted twice");
    }

    [UnityTest]
    public IEnumerator BytesLeftByAnEarlierLaunch_AreGoneOnFrom()
    {
        ContentManifest release = GoLive(("songs/a/audio", Long));
        string part = ContentInstall.PartPath(folder, release.Files[0]);
        Directory.CreateDirectory(Path.GetDirectoryName(part));
        File.WriteAllText(part, Long.Substring(0, 30000));

        yield return Run(opens: true);

        Assert.AreEqual(Long, Installed("songs/a/audio"));
        Assert.Contains("GET " + PathOf(Long) + " bytes=30000-", server.Requests);
    }

    /// <summary>The app closed with some files done: they are not of the release in use, and must be there next time.</summary>
    [UnityTest]
    public IEnumerator FilesFinishedByAnEarlierLaunch_AreNotFetchedAgain_NorClearedWhileOffline()
    {
        Hold(Code, ("songs/library", "lib"));
        ContentManifest next = GoLive(("songs/a/audio", Long), ("songs/library", "lib2"));
        ContentInstall.Save(ContentIndex.PathIn(folder, next.Files[0]), Bytes(Long));

        server.CurrentStatus = 503;
        LogAssert.Expect(LogType.Warning, new Regex("could not be asked"));
        yield return Run(opens: true);

        view = new Script();
        server.CurrentStatus = 200;
        yield return Run(opens: true);

        Assert.AreEqual((Long, "lib2"), (Installed("songs/a/audio"), Installed("songs/library")));
        Assert.AreEqual((0, 1), (Fetched(Long), Fetched("lib2")));
    }

    [UnityTest]
    public IEnumerator OnceUpToDate_WhatNoReleaseNeedsIsCleared()
    {
        Hold(Code, ("songs/library", "lib"));
        ContentInstall.Save(Path.Combine(folder, "files", new string('e', 64)), Bytes("left over"));
        server.CurrentStatus = 304;

        yield return Run(opens: true);

        Assert.AreEqual(1, Directory.GetFiles(Path.Combine(folder, "files")).Length);
    }

    /// <summary>A CDN without ranges answers 200 with the whole file: appended, it would be garbage of the right length or more.</summary>
    [UnityTest]
    public IEnumerator AServerWithoutRanges_IsReadFromTheStart()
    {
        GoLive(("songs/a/audio", Long));
        server.IgnoresRanges = true;
        server.CutOnce[PathOf(Long)] = 20000;

        yield return Run(opens: true);

        Assert.AreEqual(Long, Installed("songs/a/audio"));
        Assert.AreEqual((long)Long.Length, view.LastDone);
        Assert.AreEqual(2, Fetched(Long));
    }

    [UnityTest]
    public IEnumerator ADamagedFile_IsFetchedAgain()
    {
        GoLive(("songs/a/audio", Long));
        server.Damage[PathOf(Long)] = 1;

        yield return Run(opens: true);

        Assert.AreEqual(Long, Installed("songs/a/audio"));
        Assert.AreEqual(2, Fetched(Long));
    }

    [UnityTest]
    public IEnumerator AFileThatIsAlwaysDamaged_IsNeverInstalled_AndTheOldReleaseStays()
    {
        Hold(Code, ("songs/a/audio", "old"));
        GoLive(("songs/a/audio", Long));
        server.Damage[PathOf(Long)] = 100;
        LogAssert.Expect(LogType.Error, new Regex("was not downloaded"));

        yield return Run(opens: false);

        Assert.AreEqual("old", Installed("songs/a/audio"));
        StringAssert.Contains("interrupted", view.Asked.Single());
        Assert.AreEqual(ContentClient.Attempts, Fetched(Long));
    }

    [UnityTest]
    public IEnumerator AfterAFailure_RetryKeepsWhatArrived()
    {
        GoLive(("songs/a/audio", Long), ("songs/library", "lib"));
        byte[] missing = server.Files[PathOf(Long)];
        server.Files.Remove(PathOf(Long));
        view.BeforeRetry.Enqueue(() => server.Files[PathOf(Long)] = missing);
        LogAssert.Expect(LogType.Error, new Regex("was not downloaded"));

        yield return Run(opens: true);

        Assert.AreEqual(1, view.Asked.Count);
        Assert.AreEqual((Long, "lib"), (Installed("songs/a/audio"), Installed("songs/library")));
        Assert.AreEqual(1, Fetched("lib"));
    }

    /// <summary>An error page is not a file, whatever its length.</summary>
    [UnityTest]
    public IEnumerator TheFirstAddressFailing_TheSecondServes()
    {
        ContentManifest release = GoLive(("songs/library", "lib"));
        Point(ContentHash.Of(ContentJson.Write(release)), Code, "\"" + server.Url + "/dead-cdn/\",\"/content/\"");

        yield return Run(opens: true);

        Assert.AreEqual("lib", Installed("songs/library"));
    }

    // ------------------------------------------------------------ when not to download

    [UnityTest]
    public IEnumerator Offline_WithAWholeRelease_TheGameOpens()
    {
        Hold(Code, ("songs/library", "lib"));
        server.Dispose();
        LogAssert.Expect(LogType.Warning, new Regex("could not be asked"));

        yield return Run(opens: true);
    }

    [UnityTest]
    public IEnumerator Offline_WithNothing_ThePlayerIsAsked_AndCanTryAgain()
    {
        GoLive(("songs/library", "lib"));
        server.CurrentStatus = 503;
        view.BeforeRetry.Enqueue(() => server.CurrentStatus = 200);

        yield return Run(opens: true);

        StringAssert.Contains("Cannot connect", view.Asked.Single());
        Assert.AreEqual("lib", Installed("songs/library"));
    }

    /// <summary>A release for other code is as good as none: its bundles may name what this build does not have.</summary>
    [UnityTest]
    public IEnumerator Offline_WithAReleaseForAnotherBuild_TheGameDoesNotOpen()
    {
        Hold(new string('d', 64), ("songs/library", "lib"));
        server.CurrentStatus = 503;

        yield return Run(opens: false);
    }

    [UnityTest]
    public IEnumerator NoReleaseForThisBuild_OpensOnlyWithOneHeld()
    {
        server.CurrentStatus = 204;
        yield return Run(opens: false);
        StringAssert.Contains("not available yet", view.Asked.Single());

        view = new Script();
        Hold(Code, ("songs/library", "lib"));
        yield return Run(opens: true);
    }

    [UnityTest]
    public IEnumerator ABuildTooOld_IsStopped_EvenWithContent()
    {
        Hold(Code, ("songs/library", "lib"));
        server.CurrentStatus = 426;
        server.CurrentBody = "{\"type\":\"t\",\"title\":\"t\",\"status\":426,\"code\":\"CLIENT_OUTDATED\",\"detail\":\"Please update to 1.4.\"}";

        yield return Run(opens: false);

        Assert.AreEqual("Please update to 1.4.", view.Stopped);
    }

    [UnityTest]
    public IEnumerator APointerToAnotherBuildsRelease_IsNotTaken()
    {
        Hold(Code, ("songs/library", "lib"));
        ContentManifest release = GoLive(("songs/library", "other"));
        Point(ContentHash.Of(ContentJson.Write(release)), new string('d', 64), "\"/content/\"");
        LogAssert.Expect(LogType.Error, new Regex("was not taken"));

        yield return Run(opens: true);

        Assert.AreEqual("lib", Installed("songs/library"));
    }

    // -------------------------------------------------------------- before downloading

    [UnityTest]
    public IEnumerator WithoutRoom_ItSaysHowMuchIsNeeded_AndDownloadsNothing()
    {
        GoLive(("songs/a/audio", Long));
        ContentUpdater updater = Updater();
        updater.FreeSpace = _ => 1024 * 1024;

        yield return Run(opens: false, updater);

        StringAssert.Contains("Not enough storage", view.Asked.Single());
        Assert.AreEqual(0, Fetched(Long));
    }

    [UnityTest]
    public IEnumerator ASmallUpdateOnMobileData_IsNotAskedAbout()
    {
        GoLive(("songs/library", "lib"));
        ContentUpdater updater = Updater();
        updater.IsMetered = () => true;

        yield return Run(opens: true, updater);

        Assert.AreEqual(-1, view.Confirmed);
    }

    // ------------------------------------------------------ the release the APK brought

    [Test]
    public void TheApksRelease_IsInstalledOnce_NotOverALaterDownload()
    {
        ContentManifest shipped = Release(Code, ("songs/library", "shipped"));
        string sha = ContentHash.Of(ContentJson.Write(shipped));

        Hold(Code, ("songs/library", "shipped"));
        ContentInstall.NoteInstalled(folder, sha);
        Assert.IsFalse(ContentInstall.ShouldInstall(folder, ContentIndex.Read(folder), shipped, sha), "it is the one in use");

        Hold(Code, ("songs/library", "downloaded"));
        Assert.IsFalse(ContentInstall.ShouldInstall(folder, ContentIndex.Read(folder), shipped, sha), "it was had, and replaced");

        ContentManifest next = Release(new string('d', 64), ("songs/library", "shipped"));
        Assert.IsTrue(ContentInstall.ShouldInstall(folder, ContentIndex.Read(folder), next, ContentHash.Of(ContentJson.Write(next))),
                      "a new APK's code cannot play the old release");
    }

    // ------------------------------------------------------- while the game is open

    private static ContentPointer Pointer(string manifest, string code, string unity = Unity) =>
        new ContentPointer(2, "r", "path", manifest, 1, code, unity, new[] { "/content/" });

    [Test]
    public void OnlyAReleaseThisBuildCanTake_AndDoesNotHave_IsNews()
    {
        var build = new BuildInfo { codeHash = Code, unityVersion = Unity };
        string held = new string('1', 64), next = new string('2', 64);

        Assert.IsTrue(ContentReleaseChecker.IsNewer(new ContentCheck(ContentAnswer.Release, Pointer(next, Code)), held, build));
        Assert.IsFalse(ContentReleaseChecker.IsNewer(new ContentCheck(ContentAnswer.Release, Pointer(held, Code)), held, build));
        Assert.IsFalse(ContentReleaseChecker.IsNewer(new ContentCheck(ContentAnswer.Release, Pointer(next, new string('d', 64))), held, build));
        Assert.IsFalse(ContentReleaseChecker.IsNewer(new ContentCheck(ContentAnswer.Release, Pointer(next, Code, "7000.0.0f1")), held, build));
        foreach (ContentAnswer answer in new[] { ContentAnswer.UpToDate, ContentAnswer.NoRelease, ContentAnswer.Unreachable, ContentAnswer.Outdated })
        {
            Assert.IsFalse(ContentReleaseChecker.IsNewer(new ContentCheck(answer), held, build), answer.ToString());
        }
    }

    /// <summary>Same size, other bytes: what a launch does not see, and the player's VERIFY is for.</summary>
    [UnityTest]
    public IEnumerator Verifying_FindsWhatALaunchCannot_AndTheNextLaunchFetchesIt()
    {
        ContentManifest release = GoLive(("songs/a/audio", Long), ("songs/library", "lib"));
        yield return Run(opens: true);

        File.WriteAllText(ContentIndex.PathIn(folder, release.Files[1]), "LIB");
        Assert.IsTrue(ContentIndex.Read(folder).IsComplete());

        float share = 0;
        Task<IReadOnlyList<ContentFile>> check = ContentVerifier.FindDamagedAsync(folder, release, s => share = s);
        while (!check.IsCompleted) yield return null;

        Assert.AreEqual("songs/library", check.Result.Single().Name);
        Assert.AreEqual(1f, share);

        ContentVerifier.Discard(folder, check.Result);
        view = new Script();
        yield return Run(opens: true);

        Assert.AreEqual("lib", Installed("songs/library"));
        Assert.AreEqual((1, 2), (Fetched(Long), Fetched("lib")));
    }

    /// <summary>
    /// One damaged file of a later download: the APK's release is playable meanwhile, and the rest of the
    /// later one is still there to go on from.
    /// </summary>
    [UnityTest]
    public IEnumerator PuttingTheApksReleaseBack_KeepsTheLaterOnesFiles()
    {
        ContentManifest later = GoLive(("songs/a/audio", Long), ("songs/library", "lib2"));
        yield return Run(opens: true);
        ContentVerifier.Discard(folder, new[] { later.Files[1] });

        // What BundleInstaller does when the release in use is not whole.
        ContentManifest shipped = Release(Code, ("songs/library", "shipped"));
        ContentInstall.Save(ContentIndex.PathIn(folder, shipped.Files[0]), Bytes("shipped"));
        Assert.IsTrue(ContentInstall.Commit(folder, shipped, ContentJson.Write(shipped), tidy: false));
        Assert.IsTrue(ContentIndex.Read(folder).IsComplete());

        view = new Script();
        yield return Run(opens: true);

        Assert.AreEqual((Long, "lib2"), (Installed("songs/a/audio"), Installed("songs/library")));
        Assert.AreEqual((1, 2), (Fetched(Long), Fetched("lib2")));
        Assert.AreEqual(2, Directory.GetFiles(Path.Combine(folder, "files")).Length, "what neither needs is gone");
    }

    // ------------------------------------------------------------------- the screen

    [Test]
    public void TheScreen_IsBuiltAndWired()
    {
        GameObject prefab = Resources.Load<GameObject>(ContentUpdateScreen.ResourcePath);
        Assert.IsNotNull(prefab, "run Arknights/Content/Build Update Screen");

        ContentUpdateScreen screen = prefab.GetComponent<ContentUpdateScreen>();
        foreach (System.Reflection.FieldInfo field in typeof(ContentUpdateScreen).GetFields(
                     System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
        {
            Assert.IsTrue(field.GetValue(screen) as UnityEngine.Object, field.Name + " is not wired");
        }

        Assert.IsFalse(screen.dialogText.richText, "the server's words are shown as they are");
    }

    [TestCase("{\"codeHash\":\"nope\",\"unityVersion\":\"6000.5.1f1\"}")]
    [TestCase("not json")]
    [TestCase("{}")]
    public void ABuildInfoWithoutACodeHash_IsNone(string json) => Assert.IsNull(BuildInfo.Parse(json));

    [Test]
    public void TheProgressLine_NamesSizesFilesAndSpeed()
    {
        Assert.AreEqual("1.5 MB / 20.0 MB   1/7 files", ContentUpdateScreen.Detail(1572864, 20971520, 1, 7, 0));
        Assert.AreEqual("1.5 MB / 20.0 MB   1/7 files   2.0 MB/s", ContentUpdateScreen.Detail(1572864, 20971520, 1, 7, 2097152));
    }
}
