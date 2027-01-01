using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEditor;
using UnityEngine;

namespace Promuse.Content.Editor
{
    /// <summary>
    /// 发布窗口 / Sends a release from ContentBuild/ to one of the game's servers, and makes it live. Needs an
    /// administrator account on that server. The password is not kept: not in the project, the preferences
    /// or the log.
    /// </summary>
    public sealed class ContentPublishWindow : EditorWindow
    {
        private const string BuildFolder = "ContentBuild/" + ContentRules.Android;

        private ServerEnvironment server = ServerEnvironment.Local;
        private string username = "";
        private string note = "";
        private bool activate = true;
        private int chosen;
        private string outcome = "";
        private bool failed;

        // Neither is serialized, so neither outlives the window or is written anywhere.
        [NonSerialized] private string password = "";
        [NonSerialized] private bool busy;
        [NonSerialized] private List<(string Folder, string Label, ContentManifest Manifest)> releases;

        [MenuItem("Arknights/Content/Publish Release...", false, 0)]
        public static void Open() => GetWindow<ContentPublishWindow>(true, "Publish Content").minSize = new Vector2(520f, 380f);

        private void OnEnable() => Reload();

        private void Reload()
        {
            releases = new List<(string, string, ContentManifest)>();
            if (!Directory.Exists(BuildFolder)) return;

            foreach (string folder in Directory.GetDirectories(BuildFolder).OrderByDescending(Path.GetFileName, StringComparer.Ordinal))
            {
                string path = Path.Combine(folder, "manifest.json");
                ContentManifest manifest = File.Exists(path) ? ContentJson.Read(File.ReadAllBytes(path)) : null;
                if (manifest == null) continue;

                releases.Add((folder, $"{Path.GetFileName(folder)}   code {manifest.CodeHash.Substring(0, 12)}   " +
                                      $"{ContentDiff.TotalBytes(manifest) / 1048576f:0.0} MB, {manifest.Charts.Count} charts", manifest));
            }

            chosen = 0;
        }

        private static string UrlOf(ServerEnvironment environment)
        {
            ServerTarget target = Instantiate(ServerTarget.Load());
            try
            {
                target.environment = environment;
                return target.BaseUrl;
            }
            finally
            {
                DestroyImmediate(target);
            }
        }

        private void OnGUI()
        {
            using (new EditorGUI.DisabledScope(busy))
            {
                EditorGUILayout.Space();
                server = (ServerEnvironment)EditorGUILayout.EnumPopup("Server", server);
                string url = UrlOf(server);
                EditorGUILayout.LabelField(" ", url.Length > 0 ? url : "No address yet (Assets/Promuse.Net/Resources/ServerTarget.asset)");

                username = EditorGUILayout.TextField("Administrator", username);
                password = EditorGUILayout.PasswordField("Password", password);

                EditorGUILayout.Space();
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (releases.Count == 0) EditorGUILayout.LabelField("Release", "None built yet: Arknights/AssetBundles/Build For Active Target");
                    else chosen = EditorGUILayout.Popup("Release", Mathf.Min(chosen, releases.Count - 1), releases.Select(r => r.Label).ToArray());
                    if (GUILayout.Button("Refresh", GUILayout.Width(70f))) Reload();
                }

                EditorGUILayout.HelpBox("A release works only in an APK with the same code. Build both from the same commit.", MessageType.None);

                activate = EditorGUILayout.Toggle("Make it live", activate);
                using (new EditorGUI.DisabledScope(!activate)) note = EditorGUILayout.TextField("Note", note);

                EditorGUILayout.Space();
                bool ready = url.Length > 0 && username.Length > 0 && password.Length > 0 && releases.Count > 0;
                using (new EditorGUI.DisabledScope(!ready))
                {
                    if (GUILayout.Button(activate ? "Upload, check and make live" : "Upload and check", GUILayout.Height(30f))) Publish(url);
                }
            }

            if (outcome.Length > 0) EditorGUILayout.HelpBox(outcome, failed ? MessageType.Error : MessageType.Info);
        }

        private async void Publish(string url)
        {
            (string folder, string label, ContentManifest manifest) = releases[chosen];

            if (activate && server != ServerEnvironment.Local && !EditorUtility.DisplayDialog("Make it live?",
                    $"{label}\n\nEvery phone on that build gets this release from {server} the next time the game is opened.", "Make it live", "Cancel")) return;

            busy = true;
            outcome = "";
            failed = false;

            // 编译会丢掉后半段 / A script changed meanwhile would reload the Editor's code and drop the rest of
            // this, progress bar and all. It waits until the publish is over.
            EditorApplication.LockReloadAssemblies();

            try
            {
                using (var publisher = new ContentPublisher(url))
                {
                    Progress("Signing in", 0f);
                    await publisher.SignInAsync(username, password);
                    string id = await publisher.UploadAsync(folder, Progress);
                    if (activate)
                    {
                        await publisher.ActivateAsync(id, note);
                        KeepFolder(folder);
                    }
                }

                outcome = $"{Path.GetFileName(folder)} is on {server}, checked{(activate ? " and live" : "; activate it here or on the admin page")} " +
                          $"for code {manifest.CodeHash.Substring(0, 12)}.";
                Debug.Log("[ContentPublishWindow] " + outcome);
            }
            catch (Exception e) when (e is ContentPublishException || e is IOException || e is UnauthorizedAccessException)
            {
                failed = true;
                outcome = e.Message;
                Debug.LogError("[ContentPublishWindow] Not published. " + e.Message);
            }
            catch (Exception e)
            {
                failed = true;
                outcome = "Not published: " + e.Message;
                Debug.LogException(e);
            }
            finally
            {
                EditorApplication.UnlockReloadAssemblies();
                busy = false;
                password = "";
                EditorUtility.ClearProgressBar();
                Repaint();
            }
        }

        /// <summary>
        /// 上过线的别清掉 / Marks a release that went live, so the build tool does not clear it away with the old
        /// ones: if the server loses its files, this folder is what puts them back.
        /// </summary>
        private void KeepFolder(string folder) =>
            File.AppendAllText(Path.Combine(folder, ContentReleaseWriter.PublishedFile), $"{server} {DateTime.UtcNow:o}\n");

        private static void Progress(string what, float share) => EditorUtility.DisplayProgressBar("Publishing content", what, share);
    }
}
