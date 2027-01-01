using System.Collections.Generic;
using System.IO;
using System.Linq;
using Promuse.Contracts.Content;
using Settings;
using UI;
using UnityEditor;
using UnityEngine;

namespace Arknights.EditorTools {
    /// <summary>
    /// 不换APK也能修界面 / Sends a changed screen to APKs already out, in the next content release.
    ///
    /// 平时一个都不带 / A release carries no screen unless it is marked here. A bundle takes its own copy of every
    /// font and sprite its screens use, so all of them would add megabytes to each release and a second font
    /// atlas to memory, to say what the APK says already. A marked screen is loaded from the release, the
    /// rest from the APK.
    ///
    /// 只能改预制体 / The prefab only. A change to C# changes the code hash, and no release reaches an APK with
    /// another one.
    ///
    /// 旧APK没人用了才清 / Keep the marks while an APK without the fix is in use. A new APK with the same C# has the
    /// same code hash and takes the same release, so clearing them for its sake puts the old screen back on
    /// every phone that has not updated. New C# means a release of its own: clear them then.
    /// </summary>
    public static class UiFixes {
        /// <summary>The name UIManager looks screens up by, so nothing but the mark decides where one comes from.</summary>
        public static readonly string Bundle = ContentNames.Normalize(GameSettings.UI_PREFAB_PATH);

        private const string Folder = "Assets/Arknights/Resources/" + GameSettings.UI_PREFAB_PATH;

        [MenuItem("Arknights/AssetBundles/UI Fix/Send Selected Screens", false, 40)]
        public static void Add() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            var added = new List<string>();
            var refused = new List<string>();

            foreach (string path in Selection.GetFiltered<GameObject>(SelectionMode.Assets).Select(AssetDatabase.GetAssetPath).Distinct()) {
                if (!CanBeSent(path)) {
                    refused.Add(path);
                    continue;
                }

                AssetImporter importer = AssetImporter.GetAtPath(path);
                if (importer.assetBundleName == Bundle) continue;

                importer.assetBundleName = Bundle;
                importer.SaveAndReimport();
                added.Add(Path.GetFileNameWithoutExtension(path));
            }

            if (refused.Count > 0) {
                Debug.LogWarning($"[UiFixes] Not screens UIManager opens from {Folder}, so a release cannot replace them: " +
                                 string.Join(", ", refused));
            }
            Debug.Log($"[UiFixes] Marked {(added.Count > 0 ? string.Join(", ", added) : "nothing new")}. The next release sends: {Marked()}.");
        }

        [MenuItem("Arknights/AssetBundles/UI Fix/Clear (No APK Without Them Is In Use)", false, 41)]
        public static void Clear() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            string[] paths = AssetDatabase.GetAssetPathsFromAssetBundle(Bundle);
            foreach (string path in paths) {
                AssetImporter importer = AssetImporter.GetAtPath(path);
                importer.assetBundleName = "";
                importer.SaveAndReimport();
            }
            Debug.Log($"[UiFixes] Cleared {paths.Length} screen(s). Every screen comes from the APK again.");
        }

        /// <summary>
        /// A screen UIManager opens by name. Not the loading screen: it is up while the content is being
        /// replaced, so it is read from the APK and nowhere else.
        /// </summary>
        public static bool CanBeSent(string path) =>
            path != null && path.EndsWith(".prefab") && Path.GetDirectoryName(path).Replace('\\', '/') == Folder &&
            Path.GetFileNameWithoutExtension(path) != LoadingScreen.PrefabName;

        /// <summary>The marked screens' names, for a message.</summary>
        public static string Marked() {
            string[] paths = AssetDatabase.GetAssetPathsFromAssetBundle(Bundle);
            return paths.Length == 0 ? "no screen" : string.Join(", ", paths.Select(Path.GetFileNameWithoutExtension));
        }
    }
}
