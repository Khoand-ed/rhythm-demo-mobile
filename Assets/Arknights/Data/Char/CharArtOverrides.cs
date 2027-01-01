using System;
using System.Collections.Generic;
using Spine.Unity;
using Tools;
using UnityEngine;
using UnityEngine.Serialization;

namespace Data.Char {
    /// <summary>
    /// 本地美术覆盖 / Art that exists only on this machine, laid over what CharMeta carries.
    ///
    /// 为什么要有它 / Why it exists: this repository is public, and some art used while the game is
    /// built - reference sprites from another game - must never be committed. Those assets live
    /// under Assets/Arknights/LocalArt/, which is gitignored, and this one registry is how the game finds
    /// them. Outside Resources, so the APK does not hold it: a phone gets it with the content release. CharMeta asks it first and falls back to its own serialized fields, so a clone that does
    /// not have the folder simply shows the tracked placeholders.
    ///
    /// 不能反过来 / The direction matters. Nothing tracked ever points INTO the ignored folder:
    /// CharMeta.asset keeps its placeholder sprites, and only this untracked registry points at the
    /// local ones. A tracked reference to an ignored asset would be a missing reference on every
    /// fresh clone.
    ///
    /// 换成自己的美术 / When real art exists: put it in CharMeta's own fields (tracked) and delete
    /// the local folder - Arknights/Art/Remove Local Character Art. No code changes.
    ///
    /// Written by Arknights/Art/Install Placeholder Operator Art.
    /// </summary>
    public class CharArtOverrides : ScriptableObject {
        /// <summary>
        /// Its bundle. An install made before the art left Resources is found there by the same name, until
        /// Install Placeholder Operator Art moves it.
        /// </summary>
        public const string LoadPath = "LocalArt";
        public const string AssetName = "CharArtOverrides";

        [Serializable]
        public class Entry {
            [Tooltip("The CharMeta asset name, e.g. AMIYA.")]
            public string charId;

            [Tooltip("The splash art, whole and uncut: every screen that shows the operator standing. CharMeta.GetImage.")]
            public Sprite portrait;

            // 取景, 不是裁剪 / Framing, not cropping: where on the splash the operator stands and where
            // the face is, in 0-1 of the sprite with the origin bottom-left. SplashFrame scales and
            // places the whole splash by these; the file itself is never cut. Empty on an install
            // made before splashes were kept whole - running the installer again fills them.
            [Tooltip("The operator's whole figure on the splash, 0-1 of the sprite, origin bottom-left.")]
            public Rect figure;

            [Tooltip("The operator's face on the splash, 0-1 of the sprite, origin bottom-left.")]
            public Rect face;

            [Tooltip("Card art. CharMeta.GetCharImage.")]
            public Sprite card;

            [Tooltip("Square face: the CharSelect grid and the Gacha tabs. CharMeta.GetAvatar.")]
            public Sprite avatar;

            [Tooltip("The operator on the rhythm stage. CharMeta.GetBattleRig.")]
            public SkeletonDataAsset battleRig;

            [Tooltip("Which of battleRig's animations answer which event. CharMeta.GetBattleMotion.")]
            public OperatorMotion battleMotion;

            // 旧名 homeRig / Installed as homeRig while it stood on Home; the old name keeps every registry
            // made before the rename, so nothing has to be installed again.
            [Tooltip("The Building set, the base chibi that walks the Manufacture room. CharMeta.GetBaseRig.")]
            [FormerlySerializedAs("homeRig")]
            public SkeletonDataAsset baseRig;
        }

        public List<Entry> entries = new List<Entry>();

        private static CharArtOverrides loaded;
#if !UNITY_EDITOR
        private static bool looked;
#endif

        /// <summary>
        /// 找某个干员的本地美术, 没有就返回 null / The local art for one operator, or null when this
        /// machine has none. In the Editor it is looked up on every call while absent, so installing the
        /// art takes effect without a restart; a phone's content does not change under a running game.
        /// </summary>
        public static Entry For(string charId) {
            if (string.IsNullOrEmpty(charId)) return null;

            // 不用 ?? / Explicit check: a destroyed asset compares equal to null but is not null.
#if UNITY_EDITOR
            if (loaded == null) loaded = Asset.Find<CharArtOverrides>(LoadPath, AssetName);
#else
            if (!looked) {
                looked = true;
                loaded = Asset.Find<CharArtOverrides>(LoadPath, AssetName);
            }
#endif
            if (loaded == null) return null;

            foreach (Entry entry in loaded.entries) {
                if (entry != null && string.Equals(entry.charId, charId, StringComparison.OrdinalIgnoreCase)) {
                    return entry;
                }
            }

            return null;
        }
    }
}
