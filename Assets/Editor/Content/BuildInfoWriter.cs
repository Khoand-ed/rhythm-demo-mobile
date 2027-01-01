using System.IO;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Promuse.Content.Editor
{
    /// <summary>
    /// 打包时记下代码哈希 / Writes <see cref="BuildInfo"/> into Resources before every player build, however it is
    /// started, so the APK can ask the server for the content made for its own code. Not tracked: it is
    /// true of one build only.
    ///
    /// Also before Play Mode, when the Editor is set to download content like a phone.
    /// </summary>
    [InitializeOnLoad]
    public sealed class BuildInfoWriter : IPreprocessBuildWithReport
    {
        public const string AssetPath = "Assets/Promuse.Net/Resources/" + BuildInfo.ResourceName + ".json";
        private const string EditorDownloadsKey = "Promuse.Editor.DownloadContent"; // Manager.ContentIndex.EditorDownloads

        static BuildInfoWriter()
        {
            EditorApplication.playModeStateChanged += change =>
            {
                if (change == PlayModeStateChange.ExitingEditMode && EditorPrefs.GetBool(EditorDownloadsKey, false)) Write();
            };
        }

        public int callbackOrder => 0;

        public void OnPreprocessBuild(BuildReport report)
        {
            BuildInfo info = Write();

            // 带错了内容就别打 / StreamingAssets keeps the last release built. In an APK of other code it is dead
            // weight, and a phone without network would have nothing it can play.
            const string embedded = "Assets/StreamingAssets/content/manifest.json";
            if (!File.Exists(embedded)) return;

            ContentManifest content = ContentJson.Read(File.ReadAllBytes(embedded));
            if (content == null || content.CodeHash != info.codeHash || content.UnityVersion != info.unityVersion)
            {
                throw new BuildFailedException(
                    "[BuildInfoWriter] The content in Assets/StreamingAssets was built for other code than this. Build with " +
                    "Arknights/Build/Android Development APK, or run Arknights/AssetBundles/Build For Active Target first.");
            }
        }

        public static BuildInfo Write()
        {
            var info = new BuildInfo { codeHash = CodeHash.ForProject(), unityVersion = Application.unityVersion };

            Directory.CreateDirectory(Path.GetDirectoryName(AssetPath));
            File.WriteAllText(AssetPath, JsonUtility.ToJson(info));
            AssetDatabase.ImportAsset(AssetPath);

            Debug.Log($"[BuildInfoWriter] This build's code is {info.codeHash.Substring(0, 12)}, for Unity {info.unityVersion}.");
            return info;
        }
    }
}
