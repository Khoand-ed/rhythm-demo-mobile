using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEngine;

namespace Manager {
    /// <summary>What the updater shows and asks. The screen in the game; a script in the tests.</summary>
    public interface IContentUpdateView {
        void Checking();

        /// <param name="done">Bytes there, out of <paramref name="total"/>. Can go down: a damaged file starts over.</param>
        void Progress(long done, long total, int files, int filesTotal);

        /// <summary>Asks before a large download over mobile data. Not coming back is staying on the question.</summary>
        Task ConfirmAsync(long bytes);

        /// <summary>Says what is wrong and comes back when the player wants another try.</summary>
        Task RetryAsync(string message);

        /// <summary>Says something no retry can change. Never comes back.</summary>
        Task StopAsync(string message);
    }

    /// <summary>
    /// 进游戏之前先更新 / Brings this device to the release live for its build, before anything in the game reads
    /// a bundle. All of it, or the game does not open: a song half there would be found out in the middle of
    /// a run.
    ///
    /// 断网不挡人 / Except when there is nothing to be told: with the server out of reach, a device that already
    /// holds a whole release for this build plays from it, as it did yesterday.
    ///
    /// 中断了就接着来 / Stopped anywhere, the release before stays the one in use, and what was downloaded is
    /// gone on from. Knows nothing of the scene, so the tests run it as it is.
    /// </summary>
    public sealed class ContentUpdater {
        /// <summary>A download over mobile data larger than this is asked about first.</summary>
        public const long AskAbove = 50L * 1024 * 1024;

        /// <summary>Kept free beside the download, so the game can still save.</summary>
        private const long Spare = 20L * 1024 * 1024;

        private const int AtOnce = 4;

        private readonly ContentClient client;
        private readonly IContentUpdateView view;
        private readonly BuildInfo build;
        private readonly string folder;

        /// <summary>The network costs the player money. Replaced in the tests.</summary>
        public Func<bool> IsMetered = () => Application.internetReachability == NetworkReachability.ReachableViaCarrierDataNetwork;

        /// <summary>Bytes free where the content goes, or -1 when that cannot be known. Replaced in the tests.</summary>
        public Func<string, long> FreeSpace = DeviceStorage.Free;

        public ContentUpdater(ContentClient client, IContentUpdateView view, BuildInfo build, string folder) {
            this.client = client;
            this.view = view;
            this.build = build;
            this.folder = folder;
        }

        /// <summary>Comes back once the device can open the game. Reload <see cref="ContentIndex"/> after it.</summary>
        public async Task RunAsync() {
            while (true) {
                string problem;
                try {
                    problem = await TryAsync();
                } catch (Exception e) {
                    // 不能停在这里 / Whatever it was, a black screen before the title is worse than a button.
                    Debug.LogException(e);
                    problem = "Something went wrong while updating.";
                }

                if (problem == null) return;
                await view.RetryAsync(problem);
            }
        }

        /// <returns>Null when the game can open; otherwise what to tell the player before trying again.</returns>
        private async Task<string> TryAsync() {
            view.Checking();

            ContentIndex held = Usable();
            ContentCheck check = await client.CheckAsync(ContentRules.Android, build.codeHash, held?.ManifestSha256);

            switch (check.Answer) {
                case ContentAnswer.UpToDate when held != null:
                    TidyUp(held);
                    return null;

                case ContentAnswer.Outdated:
                    await view.StopAsync(check.Message ?? "A new version of the game is required. Please update to continue.");
                    return null;

                case ContentAnswer.NoRelease:
                    if (held == null) return "Game data for this version is not available yet. Please try again later.";
                    TidyUp(held);
                    return null;

                case ContentAnswer.Release:
                    return await TakeAsync(check.Pointer, held);

                default:
                    if (held != null) {
                        Debug.LogWarning($"[ContentUpdater] The server could not be asked ({check.Message}); playing from the content on this device.");
                        return null;
                    }
                    return "Cannot connect to the server. Check your connection and try again.";
            }
        }

        /// <summary>The release on this device when it is whole and made for this build.</summary>
        private ContentIndex Usable() {
            ContentIndex index = ContentIndex.Read(folder);
            return index != null && Fits(index.Manifest.CodeHash, index.Manifest.UnityVersion) && index.IsComplete() ? index : null;
        }

        private bool Fits(string codeHash, string unityVersion) => codeHash == build.codeHash && unityVersion == build.unityVersion;

        private async Task<string> TakeAsync(ContentPointer pointer, ContentIndex held) {
            if (held != null && held.ManifestSha256 == pointer.ManifestSha256) {
                TidyUp(held);
                return null;
            }

            if (!Fits(pointer.CodeHash, pointer.UnityVersion)) return Mismatch(held, "the server named a release for another build");

            byte[] bytes = await client.GetManifestAsync(pointer);
            if (bytes == null) return "The download could not be started. Check your connection and try again.";

            ContentManifest release = ContentJson.Read(bytes);
            IReadOnlyList<string> errors = ContentRules.Validate(release);
            if (errors.Count > 0) return Mismatch(held, string.Join(" ", errors));
            if (!Fits(release.CodeHash, release.UnityVersion)) return Mismatch(held, "the release's manifest is for another build");

            ContentInstall.RemoveParts(folder, release);

            ContentPlan plan = ContentDiff.Plan(release, file => ContentIndex.IsHeld(folder, file));
            long already = plan.Download.Sum(file => Math.Min(file.Size, SizeOf(ContentInstall.PartPath(folder, file))));
            long needed = plan.Bytes - already;

            long free = FreeSpace(folder);
            if (free >= 0 && free < needed + Spare) {
                return $"Not enough storage: {Megabytes(needed + Spare)} are needed and {Megabytes(free)} are free.";
            }

            if (needed > AskAbove && IsMetered()) await view.ConfirmAsync(needed);

            string problem = await DownloadAsync(pointer, plan, already);
            if (problem != null) return problem;

            // 清单最后换 / From here the new release is the one in use; until here, the old one was.
            if (!ContentInstall.Commit(folder, release, bytes)) return "The download could not be saved. Check the free storage and try again.";

            ContentInstall.RemoveParts(folder, null);
            Debug.Log($"[ContentUpdater] Updated to {pointer.ManifestSha256.Substring(0, 12)}: {plan.Download.Count} file(s), {Megabytes(plan.Bytes)}.");
            return null;
        }

        // 确定不用了才删 / Only once the server has said this release is the one to have: until then, what it does
        // not name may be the part of the next one that has arrived.
        private void TidyUp(ContentIndex held) {
            ContentInstall.RemoveUnneeded(folder, held.Manifest);
            ContentInstall.RemoveParts(folder, null);
        }

        private async Task<string> DownloadAsync(ContentPointer pointer, ContentPlan plan, long already) {
            var waiting = new Queue<ContentFile>(plan.Download);
            long done = already;
            int files = 0;
            string problem = null;

            Directory.CreateDirectory(Path.Combine(folder, "tmp"));
            view.Progress(done, plan.Bytes, files, plan.Download.Count);

            // 一个坏了就不开新的 / One failure stops the queue; what the others have in hand is finished and kept.
            async Task Work() {
                while (problem == null && waiting.Count > 0) {
                    ContentFile file = waiting.Dequeue();
                    string wrong = await client.DownloadAsync(pointer, ContentRules.Android, file, ContentInstall.PartPath(folder, file), change => {
                        done += change;
                        view.Progress(done, plan.Bytes, files, plan.Download.Count);
                    });

                    if (wrong == null && !ContentInstall.Adopt(folder, file)) wrong = "it could not be saved";
                    if (wrong != null) {
                        Debug.LogError($"[ContentUpdater] '{file.Name}' was not downloaded: {wrong}");
                        problem = $"The download was interrupted: {wrong.TrimEnd('.')}.";
                        return;
                    }

                    files++;
                    view.Progress(done, plan.Bytes, files, plan.Download.Count);
                }
            }

            await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => Work()));
            return problem;
        }

        // 服务器给错了 / The server is at fault, not the player: with a release that works, play on and leave the
        // error in the log. Without one there is nothing to open the game with.
        private static string Mismatch(ContentIndex held, string why) {
            Debug.LogError($"[ContentUpdater] The live release was not taken: {why}.");
            return held != null ? null : "Game data for this version is not available yet (CONTENT_MISMATCH). Please try again later.";
        }

        public static string Megabytes(long bytes) => (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB";

        private static long SizeOf(string path) {
            var info = new FileInfo(path);
            return info.Exists ? info.Length : 0;
        }
    }

    /// <summary>How much room the device has.</summary>
    public static class DeviceStorage {
        /// <summary>Bytes the game may still write at <paramref name="path"/>, or -1 when that cannot be known.</summary>
        public static long Free(string path) {
            try {
                Directory.CreateDirectory(path);
#if !UNITY_EDITOR && UNITY_ANDROID
                using (var stat = new AndroidJavaObject("android.os.StatFs", path)) return stat.Call<long>("getAvailableBytes");
#else
                return -1;
#endif
            } catch (Exception e) {
                // Not knowing is no reason not to try: a disk that is full says so when it is written to.
                Debug.LogWarning($"[DeviceStorage] The free space could not be read: {e.Message}");
                return -1;
            }
        }
    }
}
