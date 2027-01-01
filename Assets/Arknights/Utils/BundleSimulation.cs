#if UNITY_EDITOR
using Promuse.Contracts.Content;
using UnityEditor;
using UnityEngine;

namespace Tools {
    /// <summary>
    /// 编辑器里不用先打包 / In the Editor, loads an asset by its bundle name straight from the project,
    /// with no bundle built. The names are the ones in the .meta files, which the build reads too, so
    /// what loads here is what the build would put in that bundle.
    ///
    /// 比AB包先问 / Asked before ABManager. The last release built stays in StreamingAssets after the project
    /// moves on, and would otherwise hide the asset as it is now.
    ///
    /// 关掉才测真包 / On by default. The menu Arknights/AssetBundles/Editor Uses Built Bundles turns it
    /// off, to play against the bundles as built.
    /// </summary>
    public static class BundleSimulation {
        private const string OffKey = "Promuse.Editor.UseBuiltBundles";

        public static bool Enabled {
            get => !EditorPrefs.GetBool(OffKey, false);
            set => EditorPrefs.SetBool(OffKey, !value);
        }

        // An Editor that downloads its content plays from the download, whatever this is set to.
        private static bool Active => Enabled && !Manager.ContentIndex.EditorDownloads;

        /// <summary>
        /// The asset called <paramref name="name"/> in <paramref name="bundle"/>, or null, without a
        /// word, when the simulation is off or no such asset carries that bundle name: the caller goes
        /// on to the built bundles and to Resources.
        /// </summary>
        public static T Load<T>(string bundle, string name) where T : Object {
            if (!Active || string.IsNullOrWhiteSpace(bundle) || string.IsNullOrEmpty(name)) return null;

            bundle = ContentNames.Normalize(bundle).TrimEnd('/');

            T found = null;
            string foundAt = null;

            foreach (string path in AssetDatabase.GetAssetPathsFromAssetBundleAndAssetName(bundle, name)) {
                T asset = AssetDatabase.LoadAssetAtPath<T>(path);
                if (asset == null) continue;

                if (found != null) {
                    // 真包里只会得到一个 / A built bundle hands back one of them, and not a chosen one.
                    Debug.LogWarning($"[BundleSimulation] '{name}' in bundle '{bundle}' is both {foundAt} and " +
                                     $"{path}. Using the first; rename one of them.");
                    break;
                }

                found = asset;
                foundAt = path;
            }

            return found;
        }

        /// <summary>Whether <see cref="Load{T}"/> would find an asset by that name, of whatever type.</summary>
        public static bool Contains(string bundle, string name) {
            if (!Active || string.IsNullOrWhiteSpace(bundle) || string.IsNullOrEmpty(name)) return false;

            bundle = ContentNames.Normalize(bundle).TrimEnd('/');
            return AssetDatabase.GetAssetPathsFromAssetBundleAndAssetName(bundle, name).Length > 0;
        }
    }
}
#endif
