using System.Collections.Generic;
using Tools;
using UnityEngine;

namespace Data.Gacha {
    /// <summary>
    /// 卡池列表 / The banners the headhunting screen offers, in tab order.
    ///
    /// Adding a banner is adding it to the list. Loaded by name, never referenced from the screen: the folder
    /// carries a bundle name, so a content release brings a new banner's art to an APK that has never heard
    /// of it, and a reference would go on showing the APK's own list.
    /// </summary>
    [CreateAssetMenu(menuName = "Arknights/Gacha/Banner Library", fileName = "GachaBannerLibrary")]
    public class GachaBannerLibrary : ScriptableObject {
        public const string LoadPath = "Data/Gacha";
        public const string AssetName = "GachaBannerLibrary";

        public List<GachaBanner> banners = new List<GachaBanner>();

        /// <summary>The list, or null when it is missing (Asset.Load reports that).</summary>
        public static GachaBannerLibrary Load() => Asset.Load<GachaBannerLibrary>(LoadPath, AssetName);
    }
}
