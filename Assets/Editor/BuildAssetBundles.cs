using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Data.Char;
using Manager;
using Promuse.Content.Editor;
using Promuse.Contracts.Content;
using UnityEditor;
using UnityEngine;
using XLua;

namespace Arknights.EditorTools {
    /// <summary>
    /// 打一份内容发布 / Builds the content release: every asset with a bundle name, as AssetBundles, with the
    /// manifest that names them.
    ///
    /// 三个地方 / Three folders:
    ///   - ContentBuild/android/raw: Unity's own output, kept so the next build redoes only what changed;
    ///   - ContentBuild/android/&lt;time&gt;: the release - manifest.json and files/&lt;sha256&gt; - and the last few before it;
    ///   - Assets/StreamingAssets/content: a copy of it, which the APK carries and the Editor reads.
    /// None is tracked. The bundles hold music that is not ours to publish.
    ///
    /// 内容和代码要对得上 / The manifest records the code hash, so build it from the same commit as the APK
    /// it is for.
    /// </summary>
    public static class BuildAssetBundles {
        private const string StreamingFolder = "Assets/StreamingAssets";
        private const string EmbeddedFolder = StreamingFolder + "/" + ContentIndex.FolderName;
        private const string BuildFolder = "ContentBuild/" + ContentRules.Android;
        private const string RawFolder = BuildFolder + "/raw";
        private const string LibraryBundle = "songs/library";
        private const string OperatorFolder = "Assets/Arknights/Resources/Meta/Char";
        private const string ScriptFolder = "Assets/Arknights/Resources/LuaScripts";
        private const string MusicBundles = "audio/music/";
        private const int ReleasesKept = 3;

        private static readonly Regex ReleaseName = new Regex(@"^\d{8}-\d{6}$");

        [MenuItem("Arknights/AssetBundles/Build For Active Target", false, 0)]
        private static void BuildFromMenu() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            Build();
        }

        /// <summary>
        /// 只含自己的东西 / A release with nothing borrowed in it: no menu music and no reference art of another
        /// game's. The operators show this project's placeholders and the menus are silent. To publish in
        /// place of the one that is live, should either ever have to come down.
        /// </summary>
        [MenuItem("Arknights/AssetBundles/Build Without Borrowed Art And Music", false, 3)]
        private static void BuildCleanFromMenu() {
            if (Application.isPlaying) { Debug.LogError("Exit Play Mode first."); return; }

            Build(borrowed: false);
        }

        /// <summary>False when no release was built; the console says why, and the one before it is still in place.</summary>
        /// <param name="borrowed">False leaves out the menu music and the reference art, which are not this project's.</param>
        public static bool Build(bool borrowed = true) {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android) {
                Debug.LogError("[BuildAssetBundles] Switch the build target to Android first: a release is built for " +
                               "Android only, and the code hash in it is read for the active target.");
                return false;
            }

            LocalCharArt.AssignBundles();

            string[] names = ContentBundles().Where(name => borrowed || !IsBorrowed(name)).ToArray();
            string[] invalid = names.Where(name => !ContentNames.IsValid(name)).ToArray();
            if (invalid.Length > 0) {
                Debug.LogError("[BuildAssetBundles] These cannot be bundle names; use only a-z, 0-9, '_', '-', '.' and '/': " +
                               string.Join(", ", invalid));
                return false;
            }

            // 文件和文件夹不能同名 / Each bundle is written as a file by its name: "story" and "story/art" cannot both be.
            string[] nested = names.Where(name => names.Any(other => name.StartsWith(other + "/"))).ToArray();
            if (nested.Length > 0) {
                Debug.LogError("[BuildAssetBundles] These are inside the name of another bundle, which is a file there; " +
                               "rename one of each pair: " + string.Join(", ", nested));
                return false;
            }

            if (!names.Contains(LibraryBundle)) {
                Debug.LogError($"[BuildAssetBundles] No asset is in '{LibraryBundle}', so the game would have no songs. " +
                               "Run Beatmap/Import All Beatmaps.");
                return false;
            }

            // 菜单音乐不在仓库 / The menu music is not in the repository, so a fresh clone has none to build.
            if (borrowed && !names.Any(name => name.StartsWith(MusicBundles))) {
                Debug.LogWarning("[BuildAssetBundles] No menu music on this machine (Assets/Arknights/Audio): this " +
                                 "release has none, and neither will a phone that takes it.");
            }

            if (!borrowed && LocalCharArt.IsInResources) {
                // APK里的盖不掉 / With no such bundle the game looks in Resources, and finds it there.
                Debug.LogError("[BuildAssetBundles] The operators' art is under Resources, so an APK built here has it inside and " +
                               "shows it whatever release is live. Run Arknights/Art/Install Placeholder Operator Art to move it, " +
                               "then build; an APK built before that has to be replaced, not only its release.");
                return false;
            }

            if (LocalCharArt.IsInResources) {
                Debug.LogWarning("[BuildAssetBundles] The operators' art is still under Resources, where the APK takes it from " +
                                 "and a release cannot change it. Arknights/Art/Install Placeholder Operator Art moves it.");
            } else if (borrowed && !LocalCharArt.IsInstalled) {
                Debug.LogWarning("[BuildAssetBundles] No operator art on this machine: a phone that takes this release shows " +
                                 "the placeholders, even where the one before it had the art.");
            }

            // 语法错一个字, 所有手机进不了主界面 / One script that does not compile, and Home opens on no phone that takes it.
            string[] broken = BrokenScripts();
            if (broken.Length > 0) {
                Debug.LogError("[BuildAssetBundles] These Lua scripts do not compile, so there is no release:\n  " + string.Join("\n  ", broken));
                return false;
            }

            string[] fixes = AssetDatabase.GetAssetPathsFromAssetBundle(UiFixes.Bundle);
            if (fixes.Length > 0) {
                Debug.Log($"[BuildAssetBundles] Screens in this release, over the APK's own: {string.Join(", ", fixes.Select(Path.GetFileNameWithoutExtension))}.");
            }

            try {
                ContentManifest header = Header();
                if (header == null) return false;

                Directory.CreateDirectory(RawFolder);
                AssetBundleManifest built = BuildPipeline.BuildAssetBundles(
                    RawFolder,
                    // 只打列出来的 / Named one by one: "every assigned name" also takes in a package's own.
                    names.Select(name => new AssetBundleBuild {
                        assetBundleName = name,
                        assetNames = AssetDatabase.GetAssetPathsFromAssetBundle(name),
                    }).ToArray(),
                    // LZ4 分块 / Compressed in chunks (LZ4), so opening a bundle reads its header and loading an
                    // asset reads that asset. The default, LZMA, unpacks the whole bundle into memory first - and
                    // a song's bundle is opened once to see that it is there and again to play it. StrictMode
                    // fails the build on an error it would otherwise only log.
                    BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
                    BuildTarget.Android);
                if (built == null) {
                    Debug.LogError("[BuildAssetBundles] BuildPipeline.BuildAssetBundles failed - see the console above.");
                    return false;
                }

                string release = $"{BuildFolder}/{DateTime.UtcNow:yyyyMMdd-HHmmss}";
                ContentManifest manifest = ContentReleaseWriter.Write(release, header, names.Select(
                    name => new ContentReleaseWriter.Bundle(name, $"{RawFolder}/{name}", built.GetAllDependencies(name))));

                Embed(release, manifest);
                ContentIndex.Reload();
                AssetDatabase.Refresh();
                RemoveOldReleases();

                Debug.Log($"[BuildAssetBundles] Built {manifest.Files.Count} bundle(s), {manifest.Charts.Count} chart(s), " +
                          $"{ContentDiff.TotalBytes(manifest) / 1024f / 1024f:0.0} MB for code {manifest.CodeHash.Substring(0, 12)}.\n" +
                          $"  Release:  {Path.GetFullPath(release)}\n  Embedded: {EmbeddedFolder}\n" +
                          string.Join("\n", manifest.Files.Select(file => $"  {file.Sha256.Substring(0, 12)}  {file.Size,10}  {file.Name}")));
                return true;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is InvalidOperationException) {
                Debug.LogError($"[BuildAssetBundles] No release: {e.Message}");
                return false;
            }
        }

        /// <summary>
        /// The bundle names on the project's own assets. A package may assign names too - URP does, to
        /// shaders nothing on Android loads - and those are not content.
        /// </summary>
        private static string[] ContentBundles() =>
            AssetDatabase.GetAllAssetBundleNames()
                .Where(name => AssetDatabase.GetAssetPathsFromAssetBundle(name).Any(path => path.StartsWith("Assets/")))
                .OrderBy(name => name, StringComparer.Ordinal).ToArray();

        /// <summary>Every Lua script that does not compile as a phone reads it, with Lua's own message. Compiled, never run.</summary>
        private static string[] BrokenScripts() {
            var broken = new List<string>();
            using (var lua = new LuaEnv()) {
                foreach (string guid in AssetDatabase.FindAssets("t:TextAsset", new[] { ScriptFolder })) {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    try {
                        lua.LoadString<LuaFunction>(LuaEnvManager.WithoutBom(AssetDatabase.LoadAssetAtPath<TextAsset>(path).bytes), path).Dispose();
                    } catch (LuaException e) {
                        broken.Add(e.Message);
                    }
                }
            }
            return broken.ToArray();
        }

        private static bool IsBorrowed(string name) =>
            name.StartsWith(MusicBundles) || name == LocalCharArt.RegistryBundle || name.StartsWith(LocalCharArt.OperatorBundles);

        /// <summary>The manifest but for its files; null, having said why, when the project is not fit to release.</summary>
        private static ContentManifest Header() {
            var charts = new List<ContentChart>();
            var stale = new List<string>();

            foreach (string path in AssetDatabase.GetAssetPathsFromAssetBundle(LibraryBundle)) {
                SongChart chart = AssetDatabase.LoadAssetAtPath<SongChart>(path);
                if (chart == null) continue;

                // 谱面要是最新的 / A chart imported before its JSON was last edited plays the old notes, and
                // the server, which reads the JSON, refuses every run on it.
                string json = Path.ChangeExtension(path, ".json");
                if (!File.Exists(json) || ContentHash.OfText(File.ReadAllBytes(json)) != chart.sourceHash) stale.Add(path);

                charts.Add(new ContentChart(chart.stageId, chart.sourceHash));
            }

            if (stale.Count > 0) {
                Debug.LogError("[BuildAssetBundles] Not imported from the JSON beside them as it is now; run " +
                               "Beatmap/Import All Beatmaps: " + string.Join(", ", stale));
                return null;
            }

            List<OperatorRules> operators = AssetDatabase.FindAssets("t:CharMeta", new[] { OperatorFolder })
                .Select(guid => AssetDatabase.LoadAssetAtPath<CharMeta>(AssetDatabase.GUIDToAssetPath(guid)))
                .Select(meta => meta.RulesAt(1)).ToList();

            return new ContentManifest(ContentRules.CurrentFormat, ContentRules.Android, Application.unityVersion,
                                       CodeHash.ForProject(), RulesetFingerprint.ComputeOperators(operators),
                                       DateTimeOffset.UtcNow, null, Array.Empty<ContentFile>(), charts);
        }

        /// <summary>
        /// Puts the release where the APK and the Editor take it from, the way a phone installs one: the new
        /// files beside the old, the manifest last. A copy that fails leaves the release before it in place.
        /// </summary>
        private static void Embed(string release, ContentManifest manifest) {
            // 开着的包删不掉 / A bundle still open from Play Mode keeps its file locked on Windows.
            AssetBundle.UnloadAllAssetBundles(false);
            RemoveOldLayout();

            foreach (ContentFile file in ContentDiff.Plan(manifest, f => ContentIndex.IsHeld(EmbeddedFolder, f)).Download) {
                if (!ContentInstall.Save(ContentIndex.PathIn(EmbeddedFolder, file), File.ReadAllBytes(ContentIndex.PathIn(release, file)))) {
                    throw new IOException($"'{file.Name}' could not be copied to {EmbeddedFolder}.");
                }
            }

            if (!ContentInstall.Commit(EmbeddedFolder, manifest, File.ReadAllBytes($"{release}/{ContentIndex.ManifestFile}"))) {
                throw new IOException($"the release could not be put in {EmbeddedFolder}.");
            }
        }

        /// <summary>
        /// 旧布局不能再进包 / What this tool built up to 1.3 lies loose in StreamingAssets, and the APK would
        /// carry it - some 16 MB - beside the release. Only the files its own list names, with what Unity
        /// wrote next to each.
        /// </summary>
        private static void RemoveOldLayout() {
            string list = $"{StreamingFolder}/bundles.txt";
            if (!File.Exists(list)) return;

            var folders = new HashSet<string>();
            foreach (string raw in File.ReadAllLines(list).Append("bundles.txt")) {
                string relative = raw.Trim();
                if (relative.Length == 0 || relative.StartsWith("#") || relative.Contains("..") || Path.IsPathRooted(relative)) continue;

                foreach (string suffix in new[] { "", ".meta", ".manifest", ".manifest.meta" }) {
                    string path = $"{StreamingFolder}/{relative}{suffix}";
                    if (File.Exists(path)) File.Delete(path);
                }
                for (string at = Path.GetDirectoryName(relative); !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at)) folders.Add(at);
            }

            foreach (string folder in folders.OrderByDescending(f => f.Length)) {
                string path = $"{StreamingFolder}/{folder}";
                if (!Directory.Exists(path) || Directory.GetFileSystemEntries(path).Length > 0) continue;

                Directory.Delete(path);
                File.Delete(path + ".meta");
            }
        }

        /// <summary>
        /// Keeps the last few releases, and every one that was ever made live. Only folders named the way this tool names them, and one that will not
        /// go is no reason to call the new release a failure.
        /// </summary>
        private static void RemoveOldReleases() {
            foreach (string folder in Directory.GetDirectories(BuildFolder)
                         .Where(path => ReleaseName.IsMatch(Path.GetFileName(path)) &&
                                        !File.Exists(Path.Combine(path, ContentReleaseWriter.PublishedFile)))
                         .OrderByDescending(Path.GetFileName, StringComparer.Ordinal).Skip(ReleasesKept)) {
                try {
                    Directory.Delete(folder, true);
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                    Debug.LogWarning($"[BuildAssetBundles] Could not delete the old release {folder}: {e.Message}");
                }
            }
        }

        [MenuItem("Arknights/AssetBundles/Reveal Bundle Folder", false, 2)]
        public static void RevealBundleFolder() {
            string path = Path.GetFullPath(Directory.Exists(BuildFolder) ? BuildFolder : ".");
            EditorUtility.RevealInFinder(path);
            Debug.Log("[BuildAssetBundles] Releases are in " + path);
        }

        /// <summary>
        /// 列出已分配的AB包名 / Which bundles the next release would hold, and what is in each.
        /// </summary>
        [MenuItem("Arknights/AssetBundles/List Assigned Bundle Names", false, 1)]
        public static void ListBundles() {
            string[] names = ContentBundles();
            Debug.Log($"[BuildAssetBundles] {names.Length} bundle(s) in the next release:\n" +
                      string.Join("\n", names.Select(name => $"  {name}: {string.Join(", ", AssetDatabase.GetAssetPathsFromAssetBundle(name))}")));
        }
    }
}
