using System.Collections;
using System.Collections.Generic;
using System.IO;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEngine;
using UnityEngine.Networking;

namespace Manager {
    /// <summary>
    /// 把包里的内容装到可读的地方 / Puts the content release shipped inside the build where ContentIndex reads
    /// it.
    ///
    /// 手机上要先拷 / A build carries its release in StreamingAssets, inside the APK, where System.IO cannot
    /// see and AssetBundle.LoadFromFile would hold the APK open. So the first launch, and the first after an
    /// update that changed something, copies across the files the device does not have yet.
    ///
    /// 中断了就接着来 / Interrupted, the next launch goes on from the files that landed. Until the last one
    /// has, the release before it stays the one in use (<see cref="ContentInstall.Commit"/>).
    ///
    /// 只给一次 / A build's release is installed once. After that the server may have given the device another,
    /// newer or gone back to, and putting this one over it at every launch would undo each download.
    ///
    /// The Editor reads StreamingAssets directly, so there this does nothing.
    /// </summary>
    public static class BundleInstaller {
        private static bool installed;

        public static bool NeedsChecking {
            get {
#if !UNITY_EDITOR && (UNITY_ANDROID || UNITY_IOS)
                return !installed;
#else
                return false;
#endif
            }
        }

        public static IEnumerator EnsureInstalled() {
            if (!NeedsChecking) yield break;

            // 这次只试一回 / Once per launch, whatever comes of it; the next launch tries again.
            installed = true;

            byte[] shipped;
            using (UnityWebRequest request = UnityWebRequest.Get(StreamingUrl(ContentIndex.ManifestFile))) {
                yield return request.SendWebRequest();

                if (request.result != UnityWebRequest.Result.Success) {
                    Debug.LogError($"[BundleInstaller] This build carries no content ({request.error}): it has no " +
                                   "songs and no music of its own.");
                    yield break;
                }

                shipped = request.downloadHandler.data;
            }

            ContentManifest release = ContentJson.Read(shipped);
            IReadOnlyList<string> errors = ContentRules.Validate(release);
            if (errors.Count > 0) {
                Debug.LogError($"[BundleInstaller] The build's content manifest cannot be used: {string.Join(" ", errors)}");
                yield break;
            }

            // 不是这份代码的不装 / Made for other code than this APK's - a build that did not go through
            // AndroidBuild - it could not be played, and must not take the place of one that can.
            BuildInfo build = BuildInfo.Load();
            if (build != null && (release.CodeHash != build.codeHash || release.UnityVersion != build.unityVersion)) {
                Debug.LogError("[BundleInstaller] The content in this build was made for other code, so it is not installed.");
                yield break;
            }

            // 先腾地方 / First, and on every launch: a phone too full for both would never fit the new files
            // beside the old ones, and a launch cut short here is finished by the next.
            ContentInstall.RemoveOldLayout(Application.persistentDataPath);

            string folder = ContentIndex.Folder;
            ContentIndex held = ContentIndex.Current;
            string sha256 = ContentHash.Of(shipped);
            if (held != null && held.ManifestSha256 == sha256) ContentInstall.NoteInstalled(folder, sha256);
            // 多出来的别删 / Nothing is cleared up here: files the release in use does not name may be the finished
            // part of a download the last launch was cut off from. The updater knows, and clears up itself.
            if (held != null && held.IsComplete() && !ContentInstall.ShouldInstall(folder, held, release, sha256)) yield break;

            ContentPlan plan = ContentDiff.Plan(release, file => ContentIndex.IsHeld(folder, file));
            int failed = 0;

            foreach (ContentFile file in plan.Download) {
                using (UnityWebRequest request = UnityWebRequest.Get(StreamingUrl(ContentIndex.FilesFolder + "/" + file.Sha256))) {
                    yield return request.SendWebRequest();

                    // 大小对就行 / Its size is enough here: the APK it came out of was checked when it was
                    // installed. A downloaded file is another matter and is hashed.
                    byte[] bytes = request.result == UnityWebRequest.Result.Success ? request.downloadHandler.data : null;
                    if (bytes == null || bytes.LongLength != file.Size) {
                        Debug.LogError($"[BundleInstaller] Could not read '{file.Name}' from the build: " +
                                       (bytes == null ? request.error : $"{bytes.LongLength} bytes instead of {file.Size}"));
                        failed++;
                    } else if (!ContentInstall.Save(ContentIndex.PathIn(folder, file), bytes)) {
                        failed++;
                    }
                }
            }

            if (failed > 0 || !ContentInstall.Commit(folder, release, shipped, tidy: false)) {
                Debug.LogError($"[BundleInstaller] The build's content is not all installed ({failed} file(s) missing); " +
                               "the next launch goes on from here.");
                yield break;
            }

            ContentInstall.NoteInstalled(folder, sha256);
            ContentIndex.Reload();
            Debug.Log($"[BundleInstaller] Installed {plan.Download.Count} of {release.Files.Count} file(s) into {folder}.");
        }

        /// <summary>On Android streamingAssetsPath is already a jar: URL; elsewhere it is a path.</summary>
        private static string StreamingUrl(string relative) {
            string root = Application.streamingAssetsPath;
            string inside = ContentIndex.FolderName + "/" + relative;
            return root.Contains("://") ? root + "/" + inside : "file://" + Path.Combine(root, inside);
        }
    }
}
