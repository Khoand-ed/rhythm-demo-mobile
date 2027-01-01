using Tools;
using UnityEditor;
using UnityEngine;

namespace Arknights.EditorTools {
    /// <summary>
    /// 切换编辑器读哪边 / Whether the Editor loads bundled assets from the project (the default) or from
    /// the bundles as built. See <see cref="BundleSimulation"/>.
    /// </summary>
    public static class BundleSimulationMenu {
        private const string MenuPath = "Arknights/AssetBundles/Editor Uses Built Bundles";

        [MenuItem(MenuPath, false, 20)]
        public static void Toggle() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            BundleSimulation.Enabled = !BundleSimulation.Enabled;
            Debug.Log(BundleSimulation.Enabled
                ? "[BundleSimulationMenu] Bundled assets load from the project; no build is needed."
                : "[BundleSimulationMenu] Bundled assets load from the built bundles. Build them first " +
                  "(Arknights/AssetBundles/Build For Active Target).");
        }

        private const string DownloadPath = "Arknights/AssetBundles/Editor Downloads Content";

        [MenuItem(DownloadPath, false, 21)]
        public static void ToggleDownloads() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            Manager.ContentIndex.EditorDownloads = !Manager.ContentIndex.EditorDownloads;
            Debug.Log(Manager.ContentIndex.EditorDownloads
                ? "[BundleSimulationMenu] Play Mode opens as a phone does: it asks the server for this code's content and " +
                  "downloads it. Start from the StartMenu scene, with a release live on the server."
                : "[BundleSimulationMenu] Play Mode no longer downloads content.");
        }

        [MenuItem(DownloadPath, true)]
        public static bool ShowDownloadState() {
            Menu.SetChecked(DownloadPath, Manager.ContentIndex.EditorDownloads);
            return true;
        }

        [MenuItem(MenuPath, true)]
        public static bool ShowState() {
            Menu.SetChecked(MenuPath, !BundleSimulation.Enabled && !Manager.ContentIndex.EditorDownloads);
            return true;
        }
    }
}
