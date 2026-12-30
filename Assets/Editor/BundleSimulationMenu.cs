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

        [MenuItem(MenuPath, true)]
        public static bool ShowState() {
            Menu.SetChecked(MenuPath, !BundleSimulation.Enabled);
            return true;
        }
    }
}
