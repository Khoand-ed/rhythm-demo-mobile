using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Arknights.EditorTools {
    /// <summary>
    /// 构建AB包到StreamingAssets / Builds the game's AssetBundles into StreamingAssets.
    ///
    /// ABManager expects two things at runtime:
    ///   1. a "manifest bundle" named after the platform ("Win", "Android", "IOS"), and
    ///   2. one bundle file per bundle name, e.g. "Prefab/UI".
    /// BuildPipeline names the manifest bundle after the output folder, so this script renames
    /// it to the platform name ABManager.SingleABName asks for.
    /// </summary>
    public static class BuildAssetBundles {
        private const string OutputFolder = "Assets/StreamingAssets";

        [MenuItem("Arknights/AssetBundles/Build For Active Target", false, 0)]
        private static void BuildFromMenu() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            Build();
        }

        /// <summary>False when no bundles were built; the console says why.</summary>
        public static bool Build() {
            string[] bundles = AssetDatabase.GetAllAssetBundleNames();
            if (bundles.Length == 0) {
                Debug.LogError("[BuildAssetBundles] No AssetBundle names are assigned to any asset, so there is " +
                               "nothing to build. Assign bundle names first - see SETUP.md.");
                return false;
            }

            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string platformName = GetPlatformBundleName(target);
            if (platformName == null) {
                Debug.LogError($"[BuildAssetBundles] ABManager has no bundle path for build target '{target}'. " +
                               "Switch to Windows, Android or iOS before building.");
                return false;
            }

            Directory.CreateDirectory(OutputFolder);
            AssetBundleManifest manifest = BuildPipeline.BuildAssetBundles(
                OutputFolder,
                // LZ4 分块 / Compressed in chunks (LZ4), so opening a bundle reads its header and loading an
                // asset reads that asset. The default, LZMA, unpacks the whole bundle into memory first - and
                // a song's bundle is opened once to see that it is there and again to play it. StrictMode
                // fails the build on an error it would otherwise only log.
                BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, target);
            if (manifest == null) {
                Debug.LogError("[BuildAssetBundles] BuildPipeline.BuildAssetBundles failed - see the console above.");
                return false;
            }

            RenameManifestBundle(platformName);
            WriteBundleList();
            AssetDatabase.Refresh();
            Debug.Log($"[BuildAssetBundles] Built {bundles.Length} bundle(s) into {OutputFolder}/ " +
                      $"with manifest bundle '{platformName}'.");

            if (UsesPersistentDataPath(target)) DeployToPersistentDataPath(platformName);
            return true;
        }

        /// <summary>
        /// 打包清单 / Writes BundleInstaller's list beside the bundles: a stamp, then every bundle file
        /// a device must copy out of the build into persistentDataPath. The stamp changes on every
        /// build, so a phone updated to a new build copies again even when no file name changed.
        /// </summary>
        private static void WriteBundleList() {
            var lines = new List<string> { "# built " + System.DateTime.UtcNow.ToString("o") };

            foreach (string file in Directory.GetFiles(OutputFolder, "*", SearchOption.AllDirectories)) {
                if (file.EndsWith(".meta") || file.EndsWith(".manifest")) continue;

                string relative = file.Substring(OutputFolder.Length).TrimStart('/', '\\').Replace('\\', '/');
                if (relative == Manager.BundleInstaller.ListFile) continue;
                lines.Add(relative);
            }

            File.WriteAllText(Path.Combine(OutputFolder, Manager.BundleInstaller.ListFile), string.Join("\n", lines) + "\n");
            Debug.Log($"[BuildAssetBundles] Listed {lines.Count - 1} file(s) in {Manager.BundleInstaller.ListFile} " +
                      "for a device to install on its first launch.");
        }

        /// <summary>
        /// Android/iOS下 ABManager 读的是 persistentDataPath, 不是 StreamingAssets
        /// Under UNITY_ANDROID / UNITY_IOS, ABManager.ABPath resolves to
        /// Application.persistentDataPath, so bundles built into StreamingAssets are invisible to
        /// Play mode. Copy them across, otherwise nothing you build is ever loaded in the Editor.
        /// </summary>
        private static bool UsesPersistentDataPath(BuildTarget target) {
            return target == BuildTarget.Android || target == BuildTarget.iOS;
        }

        private static void DeployToPersistentDataPath(string platformName) {
            string destRoot = Application.persistentDataPath;
            Directory.CreateDirectory(destRoot);

            int copied = 0;
            foreach (string source in Directory.GetFiles(OutputFolder, "*", SearchOption.AllDirectories)) {
                if (source.EndsWith(".meta")) continue;
                string relative = source.Substring(OutputFolder.Length).TrimStart('/', '\\');
                string dest = Path.Combine(destRoot, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(dest));
                File.Copy(source, dest, true);
                copied++;
            }

            Debug.Log($"[BuildAssetBundles] Copied {copied} file(s) to {destRoot}\n" +
                      $"  ABManager will look for the manifest bundle at: {destRoot}/{platformName}");
        }

        /// <summary>
        /// 只复制, 不重新构建 / Copies the bundles across without rebuilding them.
        ///
        /// persistentDataPath is AppData/LocalLow/&lt;companyName&gt;/&lt;productName&gt;, so renaming either
        /// in Player Settings silently orphans an earlier deploy: the bundles are still on disk under
        /// the old name and ABManager now looks under the new one, and every bundled asset - all of
        /// the music included - goes missing with only a "未找到路径" warning to show for it. Run this
        /// after any rename, rather than a full rebuild the project may not be set up for.
        /// </summary>
        [MenuItem("Arknights/AssetBundles/Deploy To Persistent Data Path", false, 3)]
        public static void Deploy() {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            string platformName = GetPlatformBundleName(target);
            if (platformName == null) {
                Debug.LogError($"[BuildAssetBundles] ABManager has no bundle path for build target '{target}'. " +
                               "Switch to Windows, Android or iOS first.");
                return;
            }

            if (!UsesPersistentDataPath(target)) {
                Debug.Log($"[BuildAssetBundles] {target} reads bundles straight out of {OutputFolder}, " +
                          "so there is nothing to deploy.");
                return;
            }

            if (!Directory.Exists(OutputFolder)) {
                Debug.LogError($"[BuildAssetBundles] {OutputFolder} does not exist - build the bundles first.");
                return;
            }

            DeployToPersistentDataPath(platformName);
        }

        /// <summary>
        /// persistentDataPath 藏在 AppData/LocalLow 下面, 不好找 / That folder is hard to find by hand.
        /// </summary>
        [MenuItem("Arknights/AssetBundles/Reveal Bundle Folder", false, 2)]
        public static void RevealBundleFolder() {
            string path = UsesPersistentDataPath(EditorUserBuildSettings.activeBuildTarget)
                ? Application.persistentDataPath
                : Path.GetFullPath(OutputFolder);
            Directory.CreateDirectory(path);
            EditorUtility.RevealInFinder(path);
            Debug.Log("[BuildAssetBundles] Bundle folder for the active target: " + path);
        }

        /// <summary>
        /// 列出已分配的AB包名 / Reports which bundle names exist and which the game actually asks for.
        /// </summary>
        [MenuItem("Arknights/AssetBundles/List Assigned Bundle Names", false, 1)]
        public static void ListBundles() {
            string[] assigned = AssetDatabase.GetAllAssetBundleNames();
            var required = new List<string> {
                "Prefab/UI", "Prefab/Game",
                "Meta/Char", "Meta/Monster", "Meta/Dungeon", "Meta/Item",
                "Sprite/Char", "Sprite/Item",
                "Audio/Music/Login", "Audio/Music/Game", "Audio/Music/Shop",
                "Data/Shop", "Data/User"
            };

            var assignedSet = new HashSet<string>(assigned);
            var missing = required.FindAll(r => !assignedSet.Contains(r));

            Debug.Log($"[BuildAssetBundles] {assigned.Length} bundle name(s) assigned: " +
                      (assigned.Length == 0 ? "(none)" : string.Join(", ", assigned)));
            if (missing.Count > 0)
                Debug.LogWarning($"[BuildAssetBundles] Bundles the game loads but that are not assigned: " +
                                 string.Join(", ", missing));
        }

        /// <summary>
        /// 与ABManager.SingleABName保持一致 / Must match ABManager.SingleABName.
        /// </summary>
        private static string GetPlatformBundleName(BuildTarget target) {
            switch (target) {
                case BuildTarget.StandaloneWindows:
                case BuildTarget.StandaloneWindows64:
                    return "Win";
                case BuildTarget.Android:
                    return "Android";
                case BuildTarget.iOS:
                    return "IOS";
                default:
                    return null;
            }
        }

        /// <summary>
        /// BuildPipeline以输出目录命名总包, 这里改成ABManager期望的平台名
        /// BuildPipeline names the manifest bundle after the output directory; rename it.
        /// </summary>
        private static void RenameManifestBundle(string platformName) {
            string builtName = Path.GetFileName(OutputFolder); // "StreamingAssets"
            if (builtName == platformName) return;

            foreach (string suffix in new[] { "", ".manifest" }) {
                string from = Path.Combine(OutputFolder, builtName + suffix);
                string to = Path.Combine(OutputFolder, platformName + suffix);
                if (!File.Exists(from)) continue;
                if (File.Exists(to)) File.Delete(to);
                File.Move(from, to);
            }
        }
    }
}
