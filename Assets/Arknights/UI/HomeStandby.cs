using System;
using Data.Char;
using Data.Player;
using Promuse.Contracts.Players;
using UnityEngine;
using UnityEngine.UI;

namespace UI {
    /// <summary>
    /// 主页的干员立绘 / The operator on the Home screen: the assistant's splash, large, the way a gacha
    /// game's home screen stands its character - taller than the screen, the head near the top and the
    /// legs running off the bottom edge.
    ///
    /// 不引用任何美术 / Holds no art. The prefab this sits on is tracked, and the splash can be a
    /// local-only asset (see CharArtOverrides), so a reference to it here would be a missing reference
    /// on every clone. It stores who to show and asks CharMeta for that operator's splash when it
    /// switches on - the tracked placeholder on a clone without the local art.
    ///
    /// 这个物体就是取景框 / The object itself is the frame: its rect is how tall the figure stands and
    /// where its feet are. It takes no taps - the splash is a picture, with nothing to play - so even a
    /// rect larger than the screen never stands between a finger and a tile.
    ///
    /// 站的是助理 / Who stands here is the player's assistant - the desktop character they chose, or
    /// AMIYA until they choose (PlayerAssistant) - read from the save, and checked again twice a
    /// second, so choosing someone else on the assistant screen changes Home underneath it.
    ///
    /// 以前是骨骼 / This used to stand the operator's Home rig, a Spine chibi. Home now shows the splash
    /// only; the rig is no longer read here.
    ///
    /// Placed by Arknights/Home/Place Standby Operator.
    /// </summary>
    public class HomeStandby : MonoBehaviour {
        [Tooltip("Who stands here with no save to ask - in the Editor before sign-in, or a tool's preview.")]
        public string operatorId = PlayerAssistant.Default;

        private GameObject splash;
        private string shown;
        private float nextCheck;

        private void Awake() {
            // 不挡点击 / An older prefab carried a transparent Image here as the tap area for the rig. A
            // transparent Image is still a raycast target, and this rect is now bigger than the screen.
            Image area = GetComponent<Image>();
            if (area != null) area.raycastTarget = false;
        }

        private void OnEnable() {
            Show();
        }

        private void Update() {
            if (Time.unscaledTime < nextCheck) return;
            nextCheck = Time.unscaledTime + 0.5f;
            Show();
        }

        /// <summary>
        /// 请干员站出来 / Stands the assistant up - or, if the assistant has changed since, stands the new
        /// one in place of the old. Called when this object switches on and twice a second after; public
        /// so a tool or a test can do it without entering Play Mode. Does nothing while the one standing
        /// is still the one wanted.
        /// </summary>
        public void Show() {
            string wanted = Wanted();
            if (wanted == shown) return;

            Clear();
            shown = wanted;

            CharMeta meta = SafeMeta(wanted);
            if (meta != null) ShowSplash(meta);
        }

        /// <summary>The player's assistant, or the serialized one when there is no save to ask.</summary>
        private string Wanted() {
            PlayerData player = Application.isPlaying ? PlayerManager.Inst().Get() : null;
            return player != null ? PlayerAssistant.Of(player.GetDesktopChar()) : operatorId;
        }

        private void Clear() {
            if (splash != null) {
                if (Application.isPlaying) Destroy(splash);
                else DestroyImmediate(splash);
            }

            splash = null;
        }

        /// <summary>
        /// 立绘 / The splash in this rect, the figure as tall as it and standing on its bottom edge. Built
        /// here rather than in the prefab, so the prefab never names the art.
        /// </summary>
        private void ShowSplash(CharMeta meta) {
            splash = new GameObject("Splash (" + meta.name + ")", typeof(RectTransform), typeof(CanvasRenderer),
                                    typeof(Image), typeof(SplashFrame));
            splash.layer = gameObject.layer;

            RectTransform rect = (RectTransform)splash.transform;
            rect.SetParent(transform, false);
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Image frameImage = splash.GetComponent<Image>();
            frameImage.raycastTarget = false;

            GameObject child = new GameObject("Splash", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            child.layer = gameObject.layer;
            child.transform.SetParent(rect, false);
            Image art = child.GetComponent<Image>();
            art.raycastTarget = false;

            SplashFrame frame = splash.GetComponent<SplashFrame>();
            frame.mode = SplashFrame.Mode.Figure;
            frame.splash = art;
            SplashFrame.Show(frameImage, meta);
        }

        // 取不到就当没有 / A missing operator costs the screen its figure, not the screen.
        private static CharMeta SafeMeta(string id) {
            if (string.IsNullOrEmpty(id)) return null;

            try {
                return CharManager.Inst().GetMeta(id);
            } catch (Exception e) {
                Debug.LogWarning($"[HomeStandby] No metadata for operator '{id}': {e.Message}");
                return null;
            }
        }
    }
}
