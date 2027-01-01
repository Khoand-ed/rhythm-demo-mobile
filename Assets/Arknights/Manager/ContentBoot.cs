using System.Collections;
using System.Threading.Tasks;
using Promuse.Net;
using UI;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 开机时更新一次 / Runs the updater, with its screen, before the game opens - once a launch. The scene that
    /// starts the game is loaded again after every song, and by then bundles are open: a new release is
    /// taken at the next launch, never under a running game.
    /// </summary>
    public static class ContentBoot {
        private static bool done;

        public static bool Needed {
            get {
#if UNITY_EDITOR
                return !done && ContentIndex.EditorDownloads;
#elif UNITY_ANDROID || UNITY_IOS
                return !done;
#else
                return false;
#endif
            }
        }

        public static IEnumerator Run() {
            if (!Needed) yield break;
            done = true;

            BuildInfo build = BuildInfo.Load();
            if (build == null) {
                // 不知道自己是谁 / Not knowing its own code, it cannot ask for content that fits. What is on the
                // device is the best there is.
                Debug.LogError("[ContentBoot] This build carries no BuildInfo, so it cannot look for updates.");
                yield break;
            }

            ContentUpdateScreen screen = ContentUpdateScreen.Open();
            if (screen == null) {
                Debug.LogError($"[ContentBoot] No {ContentUpdateScreen.ResourcePath} prefab, so nothing can be asked or shown. " +
                               "Run Arknights/Content/Build Update Screen.");
                yield break;
            }

            int sleep = Screen.sleepTimeout;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;

            var client = new ContentClient(ServerTarget.Load().CreateConfig());
            Task update = new ContentUpdater(client, screen, build, ContentIndex.Folder).RunAsync();
            while (!update.IsCompleted) yield return null;
            if (update.IsFaulted) Debug.LogException(update.Exception);

            Screen.sleepTimeout = sleep;
            ContentIndex.Reload();
            Object.Destroy(screen.gameObject);
        }
    }
}
