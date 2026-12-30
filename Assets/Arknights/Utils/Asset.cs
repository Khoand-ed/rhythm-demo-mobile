using Manager;
using UnityEngine;

namespace Tools {
    public class Asset {
        public static T Load<T>(string path, string name) where T : Object {
#if UNITY_EDITOR
            T simulated = BundleSimulation.Load<T>(path, name);
            if (simulated != null) return simulated;
#endif
            T asset = ABManager.Inst().LoadAsset<T>(name, path) ?? Resources.Load<T>(ResourcePath(path, name));
            if (asset == null) ReportMissing(path, name);
            return asset;
        }

        public static Object Load(string path, string name) {
#if UNITY_EDITOR
            Object simulated = BundleSimulation.Load<Object>(path, name);
            if (simulated != null) return simulated;
#endif
            Object asset = ABManager.Inst().LoadAsset<Object>(name, path) ?? Resources.Load(ResourcePath(path, name));
            if (asset == null) ReportMissing(path, name);
            return asset;
        }

        public static T[] LoadAll<T>(string path, string name) where T : Object {
            return Resources.LoadAll<T>(ResourcePath(path, name));
        }

        public static Object[] LoadAll(string path, string name) {
            return Resources.LoadAll(ResourcePath(path, name));
        }

        /// <summary>
        /// 先问有没有 / Whether a bundle on this device holds that asset, without loading it or logging a
        /// miss. For asking before something is paid for; Resources is not looked in.
        /// </summary>
        public static bool InBundle(string path, string name) {
#if UNITY_EDITOR
            if (BundleSimulation.Contains(path, name)) return true;
#endif
            return ABManager.Inst().Contains(path, name);
        }

        /// <summary>
        /// Resources 的路径只认正斜杠 / Resources paths must use forward slashes.
        /// Path.Combine would emit a backslash on Windows ("Prefab/UI\Camera"), which
        /// Resources.Load never resolves - that silently disabled the whole fallback.
        /// </summary>
        private static string ResourcePath(string path, string name) {
            if (string.IsNullOrEmpty(path)) return name;
            return path.Replace('\\', '/').TrimEnd('/') + "/" + name;
        }

        /// <summary>
        /// 资源在AB包和Resources中都找不到时的报错
        /// Neither the AssetBundle nor Resources supplied the asset. The game ships without its
        /// art/data, so say exactly what is missing instead of letting the caller throw on null.
        /// </summary>
        private static void ReportMissing(string bundleName, string assetName) {
            Debug.LogError(
                $"[Asset] 资源缺失 / Missing asset '{assetName}' from bundle '{bundleName}'.\n" +
                $"  Looked in AssetBundle: '{bundleName}' of {(ContentIndex.Current != null ? "the release in " : "no release; none in ")}{ContentIndex.Folder}\n" +
                $"  Then in Resources:     {ResourcePath(bundleName, assetName)}\n" +
                $"  Game assets are not part of this repository - see SETUP.md for how to build the " +
                $"AssetBundles and place them in the path above.");
        }
    }
}
