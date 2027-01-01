using System;
using System.Threading.Tasks;
using Promuse.Contracts.Content;
using Promuse.Net;
using UI;
using UI.Sub;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 玩到一半出了新内容 / Notices, while the game is open, that another release has gone live for this build.
    ///
    /// 不热更 / It cannot be taken under a running game: bundles are open, Lua is loaded and screens are built
    /// from them. So the player is told and the game closes; opening it again downloads the release before
    /// the title. Asked on Home only, never in the middle of something.
    /// </summary>
    public static class ContentReleaseChecker {
        private const string Question = "A game update is ready. The game will close; open it again to download the update.";

        // Home draws every time a screen over it closes; the server is asked at most this often.
        private const float AskEverySeconds = 60f;

        private static float lastAsked = float.NegativeInfinity;
        private static bool outdated;

        /// <summary>
        /// Asks the server, and tells the player when there is something newer. True when they were told.
        /// </summary>
        /// <param name="now">
        /// Ask even if it was asked a moment ago, and tell them wherever they are: for a run just refused
        /// because of it. Otherwise only on Home - by the time the server answers, the player may be picking
        /// an operator, or have paid for a run - and it is said the next time they are back there.
        /// </param>
        public static async Task<bool> CheckAsync(bool now = false) {
            if (!ContentBoot.Downloads) return false;

            if (!outdated) {
                if (!now && Time.unscaledTime - lastAsked < AskEverySeconds) return false;
                lastAsked = Time.unscaledTime;

                BuildInfo build = BuildInfo.Load();
                if (build == null) return false;

                try {
                    string held = ContentIndex.Current?.ManifestSha256;
                    ContentCheck check = await new ContentClient(ServerTarget.Load().CreateConfig())
                        .CheckAsync(ContentRules.Android, build.codeHash, held);
                    outdated = IsNewer(check, held, build);
                } catch (Exception e) {
                    // Only a courtesy: the next launch asks again and means it.
                    Debug.LogWarning($"[ContentReleaseChecker] Could not ask for a newer release: {e.Message}");
                }
            }

            if (!outdated || (!now && !HomeDaily.HomeOnTop())) return false;

            AskToRestart(Question);
            return true;
        }

        /// <summary>The server named a release this build can take and does not have.</summary>
        public static bool IsNewer(ContentCheck check, string held, BuildInfo build) =>
            check.Answer == ContentAnswer.Release && check.Pointer.ManifestSha256 != held
            && check.Pointer.CodeHash == build.codeHash && check.Pointer.UnityVersion == build.unityVersion;

        /// <summary>One button, and it closes the game.</summary>
        public static void AskToRestart(string why) {
            CommonDialogUI dialog = CommonDialogUI.Message(CommonDialogUI.GroundType.BLACK, why);
            if (dialog != null) dialog.AddBackListener(BackKey.Leave);
        }
    }
}
