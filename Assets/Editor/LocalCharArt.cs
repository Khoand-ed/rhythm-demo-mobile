using System;
using System.Collections.Generic;
using System.IO;
using Data.Char;
using Spine.Unity;
using UnityEditor;
using UnityEngine;

namespace Arknights.EditorTools {
    /// <summary>
    /// 装本地干员美术 / Installs reference art for the operators on THIS machine only.
    ///
    /// 为什么不进仓库 / The art is another game's sprites, used while this one is built, and the
    /// repository is public - so it must never be committed. Everything lands under
    /// Assets/Arknights/LocalArt/, which is gitignored, and is reached through one untracked
    /// registry (CharArtOverrides) that CharMeta consults first. It is not under Resources, so no APK is
    /// built with it: each operator is a bundle of its own in the content release, and changing one
    /// operator's art sends a phone that operator alone. An install from before that is moved. A clone without the folder falls back
    /// to the tracked placeholders, with no missing references anywhere. Same shape as the music tools
    /// (ImportMusic): the files stay out of git and a menu item puts them back.
    ///
    /// 装什么 / For each operator in Stands below, from one source root:
    ///   BattleFront set -> the rig on the rhythm stage, with its motion table (CharacterPresenter)
    ///   Building set    -> the base chibi walking the Manufacture room       (ManufactureChibi)
    ///   one picture     -> the splash, whole and uncut, with where the      (Roster, operator detail,
    ///                      figure and the face are on it                     CharSelect, Gacha, dialogue)
    ///                      avatar, a face cut from it                       (CharSelect grid, Gacha tabs)
    ///
    /// 立绘不裁 / The splash is never cut: a cut to a tall frame lost the art round the operator and was
    /// then stretched into frames of other shapes. SplashFrame scales and places the whole picture by the
    /// figure and face rectangles instead (CharArtOverrides.Entry.figure / face).
    ///
    /// 可以重复运行 / Safe to run again: anything already installed is kept, so a file or a motion table
    /// adjusted by hand is not overwritten. Remove Local Character Art is the explicit reset. An operator
    /// whose source files are missing is skipped and named; the others install anyway.
    ///
    /// The Spine importer builds the atlas, material and SkeletonData assets itself, and does it only
    /// if SpineSettings.asset names a default shader that exists.
    /// </summary>
    public static class LocalCharArt {
        private const string Root = "Assets/Arknights/LocalArt";
        private const string OldRoot = "Assets/Arknights/Resources/LocalArt";

        // 不能叫 localart/<id> / One bundle per operator, and the registry in its own. Not "localart/<id>": a
        // build writes each bundle as a file by its name, and "localart" cannot be a file and a folder.
        public const string RegistryBundle = "localart";
        public const string OperatorBundles = "chars/";
        private const string RegistryPath = Root + "/CharArtOverrides.asset";
        private const string SpineSettingsPath = "Assets/Editor/SpineSettings.asset";

        private const string SourcePref = "Arknights.LocalCharArt.SourceRoot";
        private const string DefaultSource = @"D:\rhythm-demo-main\_moved-out-of-StreamingAssets";

        private const int AvatarSize = 256;

        /// <summary>
        /// 一个干员的美术从哪来 / Where one operator's stand-in art comes from, and how its rig acts.
        ///
        /// 矩形都是目测的 / Every rectangle is x, y, width, height from the TOP LEFT of the picture,
        /// measured by eye. Written down rather than detected - one picture, one rectangle, and a heuristic
        /// would only hide it.
        /// </summary>
        private sealed class Stand {
            public string id;          // the CharMeta it stands in for
            public string folder;      // relative to the source root
            public string battle;      // BattleFront set name, as exported
            public string home;        // Building set name, as exported
            public string picture;     // the illustration, in the folder itself
            public RectInt figure;     // the operator, head to feet, on it; empty = whatever is drawn
            public RectInt face;       // the face: the avatar is cut from it, the Roster card frames on it
            public Action<OperatorMotion, Spine.SkeletonData> motion; // what differs from the defaults
        }

        // 谁替谁 / Who stands in for whom, matched by rarity in their own game: Conviction is the 4-star
        // there, as NOVA is here; Flametail and Lappland are both 6-stars there. Only the art changes -
        // names, stats and passives stay this game's, and the server checks those.
        private static readonly Stand[] Stands = {
            new Stand {
                id = "AMIYA", folder = "AMIYA/char_002_amiya",
                battle = "char_002_amiya", home = "build_char_002_amiya", picture = "char_002_amiya_1.png",
                // A clean standing figure on an empty canvas: the figure is whatever is drawn.
                face = new RectInt(385, 10, 330, 330),
                motion = (m, rig) => {
                    m.twin = Range("Skill_2", 0f, 0.4f, 1.3f);
                    m.holdLoop = Range("Skill_2", 0.15f, 0.4f, 1f);
                    m.holdEnd = Range("Attack_End", 0f, 0f, 1.6f);
                }
            },
            new Stand {
                id = "NOVA", folder = "ART/159/char_159_peacok",
                battle = "char_159_peacok_game#1", home = "build_char_159_peacok_game#1", picture = "char_159_peacok_game#1.png",
                // Skin splash art with its whole scene round the figure.
                figure = new RectInt(838, 496, 608, 1248),
                face = new RectInt(889, 512, 320, 320),
                motion = (m, rig) => { m.holdLoop = Around(rig, "Attack", 1f); }
            },
            new Stand {
                id = "ECHO", folder = "ART/420/char_420_flamtl",
                battle = "char_420_flamtl_game#2", home = "build_char_420_flamtl_game#2", picture = "char_420_flamtl_game#2.png",
                figure = new RectInt(976, 506, 464, 1052),
                face = new RectInt(961, 484, 320, 320),
                motion = (m, rig) => {
                    m.holdLoop = Range("Skill_2_Loop", 0f, 0f, 1f);
                    m.holdEnd = Range("Skill_2_End", 0f, 0f, 1f);
                }
            },
            new Stand {
                id = "PULSE", folder = "ART/140/char_140_whitew",
                battle = "char_140_whitew_boc#1", home = "build_char_140_whitew_boc#1", picture = "char_140_whitew_boc#1.png",
                figure = new RectInt(624, 368, 800, 1392),
                face = new RectInt(863, 361, 320, 320),
                motion = (m, rig) => { m.holdLoop = Range("Combat", 0f, 0f, 1f); }
            },
        };

        // ------------------------------------------------------------------- menu

        [MenuItem("Arknights/Art/Install Placeholder Operator Art", false, 0)]
        public static void Install() {
            if (Application.isPlaying) {
                Debug.LogError("[LocalCharArt] Exit Play Mode first.");
                return;
            }

            if (!SpineShaderExists(out string shaderName)) {
                Debug.LogError($"[LocalCharArt] {SpineSettingsPath} names the default shader '{shaderName}', which " +
                               "does not exist. The Spine importer would fail on every atlas. Set defaultShader to " +
                               "'Spine/Skeleton'.");
                return;
            }

            var report = new List<string>();
            if (!KeepOutOfGit() || !MoveOutOfResources(report)) return;

            string source = EditorPrefs.GetString(SourcePref, DefaultSource);
            var ready = new List<Stand>();

            foreach (Stand stand in Stands) {
                string missing = MissingFiles(source, stand);
                if (missing.Length > 0) {
                    report.Add($"  {stand.id}: SKIPPED, missing{missing}");
                    continue;
                }

                ready.Add(stand);
            }

            // 先图后图集 / Images first, imported before any atlas text arrives. The Spine importer looks an
            // atlas page's texture up at the moment it meets the atlas; a PNG that has not been imported
            // yet is "missing", and the material it builds then has no texture.
            var copied = new Dictionary<Stand, int>();
            foreach (Stand stand in ready) {
                int n = 0;
                n += CopyIfMissing(SourceSet(source, stand, true) + ".png", SetPath(stand, true) + ".png");
                n += CopyIfMissing(SourceSet(source, stand, false) + ".png", SetPath(stand, false) + ".png");
                string picture = Path.Combine(source, stand.folder, stand.picture);
                n += CopyIfMissing(picture, Dir(stand) + "/splash.png");
                copied[stand] = n + CutAvatar(picture, stand);
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 材质先建好 / The materials are made before the atlas text exists. Left to itself, the importer
            // builds a new material in the middle of its own post-process and assigns the page texture to
            // it there - which, under this Unity's asset pipeline, does not stick, and it then logs
            // "Material is missing texture" about its own work. Given a material that already exists, it
            // only has to assign the texture, and that does stick.
            foreach (Stand stand in ready) {
                ConfigureSprite(Dir(stand) + "/splash.png");
                ConfigureSprite(Dir(stand) + "/avatar.png");
                foreach (bool battle in new[] { true, false }) {
                    ConfigureSpinePage(SetPath(stand, battle) + ".png");
                    PrepareMaterial(SetDir(stand, battle), LocalName(stand, battle), shaderName);
                }
            }

            foreach (Stand stand in ready) {
                foreach (bool battle in new[] { true, false }) {
                    string from = SourceSet(source, stand, battle);
                    string to = SetPath(stand, battle);
                    copied[stand] += CopyIfMissing(from + ".skel", to + ".skel.bytes");
                    copied[stand] += CopyAtlasIfMissing(from + ".atlas", to + ".atlas.txt", Exported(stand, battle), LocalName(stand, battle));
                }
            }

            AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);

            // 登记表只开一次 / The registry is opened once for the whole run. Created and then looked up
            // again within one refresh, a new asset can come back null under this asset pipeline - each
            // operator would then make a fresh registry over the last, and only the final one would stay.
            CharArtOverrides registry = AssetDatabase.LoadAssetAtPath<CharArtOverrides>(RegistryPath);
            bool registryCreated = registry == null;
            if (registryCreated) registry = ScriptableObject.CreateInstance<CharArtOverrides>();

            foreach (Stand stand in ready) {
                SkeletonDataAsset battleRig = ImportSpine(SetDir(stand, true), LocalName(stand, true));
                SkeletonDataAsset baseRig = ImportSpine(SetDir(stand, false), LocalName(stand, false));

                // 补一次贴图 / The importer assigns a page texture only if it can load it at that instant, and
                // does not say so when it cannot - the material is then built bare. Assign it here, explicitly.
                EnsureTexture(battleRig, SetPath(stand, true) + ".png");
                EnsureTexture(baseRig, SetPath(stand, false) + ".png");

                // 材质必须带图 / A rig whose material has no texture draws nothing, and says nothing about it.
                if (!HasTexture(battleRig) || !HasTexture(baseRig)) {
                    report.Add($"  {stand.id}: FAILED, a Spine set did not import with its texture. Remove Local " +
                               "Character Art, then install again.");
                    continue;
                }

                OperatorMotion motion = MotionFor(stand, battleRig, out bool motionMade);
                Sprite splash = AssetDatabase.LoadAssetAtPath<Sprite>(Dir(stand) + "/splash.png");
                Sprite avatar = AssetDatabase.LoadAssetAtPath<Sprite>(Dir(stand) + "/avatar.png");
                Framing(Path.Combine(source, stand.folder, stand.picture), stand, out Rect figure, out Rect face);
                string framing = Register(registry, stand, splash, figure, face, avatar, battleRig, motion, baseRig);

                string size = splash != null ? $"{splash.rect.width}x{splash.rect.height}" : "MISSING";
                report.Add($"  {stand.id}: from {stand.folder} - {copied[stand]} file(s) written, motion table " +
                           $"{(motionMade ? "made" : "kept")}, splash {size} whole, {framing}");
            }

            if (registryCreated) AssetDatabase.CreateAsset(registry, RegistryPath);
            else EditorUtility.SetDirty(registry);

            AssetDatabase.SaveAssets();
            report.AddRange(RemoveOldCuts(registry, ready));
            AssignBundles();
            Debug.Log($"[LocalCharArt] Placeholder operator art under {Root}\n" +
                      $"  source root: {source}\n" + string.Join("\n", report) + "\n" +
                      $"  registry {(registryCreated ? "created" : "updated")}: {RegistryPath}\n" +
                      "  Nothing under LocalArt is tracked by git.");
        }

        [MenuItem("Arknights/Art/Choose Placeholder Art Source Folder...", false, 1)]
        public static void ChooseSource() {
            string current = EditorPrefs.GetString(SourcePref, DefaultSource);
            string start = Directory.Exists(current) ? current : "";
            string picked = EditorUtility.OpenFolderPanel("Folder that holds AMIYA/ and ART/", start, "");
            if (string.IsNullOrEmpty(picked)) return;

            EditorPrefs.SetString(SourcePref, picked);
            Debug.Log($"[LocalCharArt] Placeholder art source root is now {picked}");
        }

        // ---------------------------------------------------------------- bundles

        /// <summary>
        /// 包名跟着文件夹 / Gives the registry and each operator's folder its bundle name. The .meta files that
        /// hold the names are as untracked as the art, so every build asks for this again.
        /// </summary>
        public static void AssignBundles() {
            if (!AssetDatabase.IsValidFolder(Root)) return;

            Assign(RegistryPath, RegistryBundle);
            foreach (string folder in AssetDatabase.GetSubFolders(Root)) {
                Assign(folder, OperatorBundles + Path.GetFileName(folder).ToLowerInvariant());
            }
        }

        /// <summary>Whether the art is still where the APK is built from, left there by an older install.</summary>
        public static bool IsInResources => AssetDatabase.IsValidFolder(OldRoot);

        /// <summary>The registry is written last and is the only way the game finds the art: a folder alone is half an install.</summary>
        public static bool IsInstalled => File.Exists(RegistryPath);

        private static void Assign(string path, string bundle) {
            AssetImporter importer = AssetImporter.GetAtPath(path);
            if (importer == null || importer.assetBundleName == bundle) return;

            importer.assetBundleName = bundle;
            importer.SaveAndReimport();
        }

        /// <summary>
        /// 每个分支都不收 / Lists the folder in this repository's own exclude file. .gitignore speaks only for the
        /// branch it is on: check out one from before the move and git would offer the art to the next "add all",
        /// in a public repository. The exclude file holds for every branch and worktree. False, having said
        /// why, when it could not be written; the art then stays where it is.
        /// </summary>
        private static bool KeepOutOfGit() {
            string git = Path.GetFullPath(".git");
            try {
                // 工作树里 .git 是个文件 / In a worktree .git is a file naming <repository>/.git/worktrees/<name>.
                if (File.Exists(git)) git = Path.GetFullPath(Path.Combine(File.ReadAllText(git).Replace("gitdir:", "").Trim(), "..", ".."));
                if (!Directory.Exists(git)) return true; // not a clone: nothing to keep it out of

                string exclude = Path.Combine(git, "info", "exclude");
                string text = File.Exists(exclude) ? File.ReadAllText(exclude) : "";
                string[] lines = text.Split('\n');
                string added = "";
                foreach (string line in new[] { $"/{Root}/", $"/{Root}.meta" }) {
                    if (!Array.Exists(lines, l => l.Trim() == line)) added += line + "\n";
                }
                if (added.Length == 0) return true;

                Directory.CreateDirectory(Path.GetDirectoryName(exclude));
                File.AppendAllText(exclude, (text.Length > 0 && !text.EndsWith("\n") ? "\n" : "") + added);
                return true;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogError($"[LocalCharArt] Could not keep {Root} out of git on every branch ({e.Message}), so nothing was " +
                               $"installed or moved. Add /{Root}/ and /{Root}.meta to .git/info/exclude, then install again.");
                return false;
            }
        }

        // 搬家不重装 / Moved, not installed again: a motion table adjusted by hand goes along, and every GUID
        // stays. False, having said why, when both folders are there and one would overwrite the other.
        private static bool MoveOutOfResources(List<string> report) {
            if (!IsInResources) return true;

            if (AssetDatabase.IsValidFolder(Root)) {
                Debug.LogError($"[LocalCharArt] The art is in both {OldRoot} and {Root}. Delete the one you do not " +
                               "want, then install again. Nothing was changed.");
                return false;
            }

            string error = AssetDatabase.MoveAsset(OldRoot, Root);
            if (!string.IsNullOrEmpty(error)) {
                Debug.LogError($"[LocalCharArt] Could not move {OldRoot} to {Root}: {error}");
                return false;
            }

            report.Add($"  moved here from {OldRoot}");
            return true;
        }

        // ------------------------------------------------------------------ paths

        private static string Dir(Stand stand) => Root + "/" + stand.id;

        // "Home" 是旧名 / The Building set's folder keeps the name it had while Home stood it: renaming it
        // would leave every existing install's files behind and import the set again.
        private static string SetDir(Stand stand, bool battle) => Dir(stand) + (battle ? "/Battle" : "/Home");

        private static string Exported(Stand stand, bool battle) => battle ? stand.battle : stand.home;

        // '#' 不进资源名 / The exported names carry a '#', which the asset name does without.
        private static string LocalName(Stand stand, bool battle) => Exported(stand, battle).Replace('#', '_');

        private static string SetPath(Stand stand, bool battle) {
            string dir = SetDir(stand, battle);
            Directory.CreateDirectory(dir);
            return dir + "/" + LocalName(stand, battle);
        }

        private static string SourceSet(string source, Stand stand, bool battle) {
            string name = Exported(stand, battle);
            return Path.Combine(source, stand.folder, battle ? "BattleFront" : "Building", name, name);
        }

        private static string MissingFiles(string source, Stand stand) {
            string missing = "";
            foreach (bool battle in new[] { true, false }) {
                string set = SourceSet(source, stand, battle);
                foreach (string ext in new[] { ".skel", ".atlas", ".png" }) {
                    if (!File.Exists(set + ext)) missing += "\n    " + set + ext;
                }
            }

            string picture = Path.Combine(source, stand.folder, stand.picture);
            if (!File.Exists(picture)) missing += "\n    " + picture;
            return missing;
        }

        // ----------------------------------------------------------------- motion

        // 有就留着 / A table that exists is kept, hand edits and all; only a missing one is made.
        private static OperatorMotion MotionFor(Stand stand, SkeletonDataAsset rigAsset, out bool made) {
            string path = Dir(stand) + "/" + stand.id + "_Motion.asset";
            OperatorMotion motion = AssetDatabase.LoadAssetAtPath<OperatorMotion>(path);
            made = motion == null;
            if (!made) return motion;

            Spine.SkeletonData rig = rigAsset.GetSkeletonData(false);
            motion = ScriptableObject.CreateInstance<OperatorMotion>();
            Defaults(motion, rig);
            if (stand.motion != null) stand.motion(motion, rig);

            AssetDatabase.CreateAsset(motion, path);
            return motion;
        }

        // 方舟骨骼通用的表 / What fits any Arknights rig: the standard names, and the strike timed off the
        // rig's own OnAttack event, so it lands on the press whatever the animation's wind-up.
        private static void Defaults(OperatorMotion m, Spine.SkeletonData rig) {
            m.idle = Range("Idle", 0f, 0f, 1f);
            m.enter = Range("Start", 0f, 0f, 1f);
            m.tap = Around(rig, "Attack", 2.2f);

            string skill = rig.FindAnimation("Skill") != null ? "Skill" : "Skill_1";
            m.twin = Around(rig, skill, 1.6f);
            m.fever = Range(skill, 0f, 0f, 1.4f);

            // 没有 Stun 就留空 / No Stun, no miss clip: the stage shakes and reddens the rig instead.
            if (rig.FindAnimation("Stun") != null) m.miss = Range("Stun", 0f, 0.5f, 2f);

            m.fail = Range("Die", 0f, 0f, 1f);
            m.win = Range("Start", 0f, 0f, 1f);
        }

        private static OperatorMotion.Clip Range(string name, float from, float to, float speed) {
            return new OperatorMotion.Clip(from, to, speed, name);
        }

        // 击中前 0.18 秒起, 击中后 0.32 秒止 / From 0.18s before the animation's OnAttack to 0.32s after:
        // the arm is out about 80ms after the press at 2.2x, and the follow-through still reads. An
        // animation with no OnAttack plays whole.
        private static OperatorMotion.Clip Around(Spine.SkeletonData rig, string name, float speed) {
            Spine.Animation animation = rig.FindAnimation(name);
            if (animation == null) return Range(name, 0f, 0f, speed);

            foreach (Spine.Timeline timeline in animation.Timelines) {
                if (!(timeline is Spine.EventTimeline events)) continue;

                for (int i = 0; i < events.Frames.Length; i++) {
                    if (events.Events[i].Data.Name != "OnAttack") continue;

                    float hit = events.Frames[i];
                    return Range(name, Mathf.Max(0f, hit - 0.18f), Mathf.Min(animation.Duration, hit + 0.32f), speed);
                }
            }

            return Range(name, 0f, 0f, speed);
        }

        /// <summary>
        /// 回到占位美术 / Back to the tracked placeholders: deletes the whole LocalArt folder. The install
        /// above puts it back from the source folder.
        /// </summary>
        [MenuItem("Arknights/Art/Remove Local Character Art", false, 20)]
        public static void Remove() {
            if (Application.isPlaying) {
                Debug.LogError("[LocalCharArt] Exit Play Mode first.");
                return;
            }

            if (!AssetDatabase.IsValidFolder(Root) && !IsInResources) {
                Debug.Log("[LocalCharArt] There is no local art to remove.");
                return;
            }

            if (AssetDatabase.IsValidFolder(Root)) AssetDatabase.DeleteAsset(Root);
            if (IsInResources) AssetDatabase.DeleteAsset(OldRoot);
            AssetDatabase.Refresh();
            Debug.Log("[LocalCharArt] Removed the local art. Every operator is back on the tracked placeholder art.");
        }

        // ------------------------------------------------------------------ files

        private static int CopyIfMissing(string source, string assetPath) {
            if (File.Exists(assetPath)) return 0;

            File.Copy(source, assetPath);
            return 1;
        }

        // 图集里写着贴图页的文件名 / An atlas names its page file. When the asset name drops the export's
        // '#', the page line has to follow, or the importer looks for a texture that is not there.
        private static int CopyAtlasIfMissing(string source, string assetPath, string exportedName, string localName) {
            if (File.Exists(assetPath)) return 0;

            if (exportedName == localName) {
                File.Copy(source, assetPath);
            } else {
                string text = File.ReadAllText(source);
                File.WriteAllText(assetPath, text.Replace(exportedName + ".png", localName + ".png"));
            }

            return 1;
        }

        private static bool SpineShaderExists(out string shaderName) {
            shaderName = "";
            UnityEngine.Object settings = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(SpineSettingsPath);
            if (settings == null) return true; // no settings asset: the importer uses its own default

            SerializedProperty property = new SerializedObject(settings).FindProperty("defaultShader");
            if (property == null) return true;

            shaderName = property.stringValue;
            return Shader.Find(shaderName) != null;
        }

        // 让 Spine 导入器生成材质和数据 / The Spine importer makes <name>_Atlas, _Material and _SkeletonData
        // itself once the three files sit together. The images go in first so the atlas finds its page.
        private static SkeletonDataAsset ImportSpine(string directory, string name) {
            string skeletonData = directory + "/" + name + "_SkeletonData.asset";

            SkeletonDataAsset existing = AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(skeletonData);
            if (existing != null) return existing;

            AssetDatabase.ImportAsset(directory + "/" + name + ".png", ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(directory + "/" + name + ".atlas.txt", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);
            AssetDatabase.ImportAsset(directory + "/" + name + ".skel.bytes", ImportAssetOptions.ForceUpdate | ImportAssetOptions.ForceSynchronousImport);

            return AssetDatabase.LoadAssetAtPath<SkeletonDataAsset>(skeletonData);
        }

        // 图集页要按 Spine 的要求导入 / An atlas page is a premultiplied-alpha texture, not a sprite. This
        // project's default import for a new texture is Sprite with Alpha Is Transparency on, which bleeds
        // colour into the fully transparent pixels - harmless for a sprite, but on a premultiplied page
        // those pixels would ADD light round every edge. Spine's own importer sets the right values, but
        // only for a texture it sees arrive together with its atlas; here the page is imported first.
        private static void ConfigureSpinePage(string assetPath) {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool already = importer.textureType == TextureImporterType.Default &&
                           !importer.alphaIsTransparency && !importer.mipmapEnabled &&
                           importer.wrapMode == TextureWrapMode.Clamp;
            if (already) return;

            importer.textureType = TextureImporterType.Default;
            importer.alphaIsTransparency = false;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.SaveAndReimport();
        }

        // 一页的图集, 材质叫 <名字>_Material / One page, so the importer calls the material <name>_Material
        // (it only adds the page name when there are several). Premultiplied alpha is the shader's default,
        // so nothing else needs setting.
        private static void PrepareMaterial(string directory, string name, string shaderName) {
            string path = directory + "/" + name + "_Material.mat";
            if (AssetDatabase.LoadAssetAtPath<Material>(path) != null) return;

            Shader shader = Shader.Find(shaderName);
            Texture2D page = AssetDatabase.LoadAssetAtPath<Texture2D>(directory + "/" + name + ".png");
            if (shader == null || page == null) return;

            Material material = new Material(shader);
            material.mainTexture = page;
            AssetDatabase.CreateAsset(material, path);
        }

        private static void EnsureTexture(SkeletonDataAsset rig, string pagePath) {
            if (rig == null || HasTexture(rig)) return;
            if (rig.atlasAssets == null || rig.atlasAssets.Length == 0 || rig.atlasAssets[0] == null) return;

            Texture2D page = AssetDatabase.LoadAssetAtPath<Texture2D>(pagePath);
            Material material = rig.atlasAssets[0].PrimaryMaterial;
            if (page == null || material == null) return;

            material.mainTexture = page;
            EditorUtility.SetDirty(material);
            AssetDatabase.SaveAssets();
        }

        private static bool HasTexture(SkeletonDataAsset rig) {
            if (rig == null || rig.atlasAssets == null || rig.atlasAssets.Length == 0 || rig.atlasAssets[0] == null) return false;

            Material material = rig.atlasAssets[0].PrimaryMaterial;
            return material != null && material.mainTexture != null;
        }

        // ----------------------------------------------------------------- sprites

        // Writes avatar.png if the operator does not have one yet. Returns how many files it wrote.
        private static int CutAvatar(string source, Stand stand) {
            Directory.CreateDirectory(Dir(stand));
            string avatarPath = Dir(stand) + "/avatar.png";
            if (File.Exists(avatarPath)) return 0;

            Texture2D picture = Load(source);
            if (picture == null) return 0;

            try {
                int w = picture.width;
                int h = picture.height;
                RectInt face = FromTop(stand.face, w, h);
                Color32[] cut = Crop(picture.GetPixels32(), w, face);
                WritePng(avatarPath, Resize(cut, face.width, face.height, AvatarSize, AvatarSize), AvatarSize, AvatarSize);
                return 1;
            } finally {
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        /// <summary>
        /// 取景, 不裁 / Where the figure and the face are on the picture, as 0-1 of it with the origin
        /// bottom-left - the shape CharArtOverrides keeps them in, so they hold at whatever size the
        /// sprite is imported. A Stand with no figure rectangle gets whatever is drawn.
        /// </summary>
        private static void Framing(string source, Stand stand, out Rect figure, out Rect face) {
            figure = default;
            face = default;

            Texture2D picture = Load(source);
            if (picture == null) return;

            try {
                int w = picture.width;
                int h = picture.height;
                RectInt body = stand.figure.width > 0 && stand.figure.height > 0
                    ? FromTop(stand.figure, w, h)
                    : OpaqueBounds(picture.GetPixels32(), w, h);

                figure = Normalized(body, w, h);
                face = Normalized(FromTop(stand.face, w, h), w, h);
            } finally {
                UnityEngine.Object.DestroyImmediate(picture);
            }
        }

        private static Texture2D Load(string source) {
            Texture2D picture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (picture.LoadImage(File.ReadAllBytes(source), false)) return picture;

            Debug.LogError($"[LocalCharArt] {source} is not a readable image.");
            UnityEngine.Object.DestroyImmediate(picture);
            return null;
        }

        private static Rect Normalized(RectInt rect, int w, int h) {
            return new Rect(rect.x / (float)w, rect.y / (float)h, rect.width / (float)w, rect.height / (float)h);
        }

        // 图片坐标原点在左下 / Texture rows count from the bottom, the measured rectangles from the top.
        // Clamped, so a rectangle drawn a little past the edge still cuts.
        private static RectInt FromTop(RectInt rect, int w, int h) {
            int x = Mathf.Clamp(rect.x, 0, w - 1);
            int y = Mathf.Clamp(h - rect.y - rect.height, 0, h - 1);
            int width = Mathf.Min(rect.width, w - x);
            int height = Mathf.Min(rect.height, h - y);
            return new RectInt(x, y, width, height);
        }

        private static RectInt OpaqueBounds(Color32[] pixels, int w, int h) {
            int minX = w, minY = h, maxX = -1, maxY = -1;
            for (int y = 0; y < h; y++) {
                int row = y * w;
                for (int x = 0; x < w; x++) {
                    if (pixels[row + x].a == 0) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            return maxX < 0 ? new RectInt(0, 0, w, h) : new RectInt(minX, minY, maxX - minX + 1, maxY - minY + 1);
        }

        private static Color32[] Crop(Color32[] source, int sourceWidth, RectInt rect) {
            Color32[] result = new Color32[rect.width * rect.height];
            for (int y = 0; y < rect.height; y++) {
                Array.Copy(source, (rect.y + y) * sourceWidth + rect.x, result, y * rect.width, rect.width);
            }

            return result;
        }

        /// <summary>
        /// 先乘透明度再混合 / Bilinear resize on premultiplied colour. The picture's transparent pixels are
        /// black, so blending straight colour would pull a dark halo into every edge.
        /// </summary>
        private static Color32[] Resize(Color32[] source, int sw, int sh, int dw, int dh) {
            Color32[] result = new Color32[dw * dh];

            for (int y = 0; y < dh; y++) {
                float sy = (y + 0.5f) * sh / dh - 0.5f;
                int y0 = Mathf.Clamp(Mathf.FloorToInt(sy), 0, sh - 1);
                int y1 = Mathf.Min(y0 + 1, sh - 1);
                float fy = Mathf.Clamp01(sy - y0);

                for (int x = 0; x < dw; x++) {
                    float sx = (x + 0.5f) * sw / dw - 0.5f;
                    int x0 = Mathf.Clamp(Mathf.FloorToInt(sx), 0, sw - 1);
                    int x1 = Mathf.Min(x0 + 1, sw - 1);
                    float fx = Mathf.Clamp01(sx - x0);

                    float r = 0f, g = 0f, b = 0f, a = 0f;
                    Tap(source[y0 * sw + x0], (1f - fx) * (1f - fy), ref r, ref g, ref b, ref a);
                    Tap(source[y0 * sw + x1], fx * (1f - fy), ref r, ref g, ref b, ref a);
                    Tap(source[y1 * sw + x0], (1f - fx) * fy, ref r, ref g, ref b, ref a);
                    Tap(source[y1 * sw + x1], fx * fy, ref r, ref g, ref b, ref a);

                    if (a > 0f) {
                        r /= a;
                        g /= a;
                        b /= a;
                    }

                    result[y * dw + x] = new Color32(
                        (byte)Mathf.Clamp(Mathf.RoundToInt(r * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(g * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(b * 255f), 0, 255),
                        (byte)Mathf.Clamp(Mathf.RoundToInt(a * 255f), 0, 255));
                }
            }

            return result;
        }

        private static void Tap(Color32 c, float weight, ref float r, ref float g, ref float b, ref float a) {
            float alpha = c.a / 255f;
            r += c.r / 255f * alpha * weight;
            g += c.g / 255f * alpha * weight;
            b += c.b / 255f * alpha * weight;
            a += alpha * weight;
        }

        private static void WritePng(string assetPath, Color32[] pixels, int w, int h) {
            Texture2D texture = new Texture2D(w, h, TextureFormat.RGBA32, false);
            try {
                texture.SetPixels32(pixels);
                texture.Apply();
                File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            } finally {
                UnityEngine.Object.DestroyImmediate(texture);
            }
        }

        // 和占位头像同样的导入设置 / The same import settings the placeholder portraits use: a single
        // sprite, colour bled under the transparent edge so filtering cannot draw a dark line, no mipmaps.
        //
        // 必须检查 Single / Single is checked on its own: this project's default import for a new texture is
        // already a Sprite, but Multiple with automatic slicing, which trims the sprite to its opaque pixels.
        // For the avatar that turns a 256x256 square into a 212x250 cut, and the name gets a "_0".
        private static void ConfigureSprite(string assetPath) {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            bool already = importer.textureType == TextureImporterType.Sprite &&
                           importer.spriteImportMode == SpriteImportMode.Single &&
                           importer.alphaIsTransparency && !importer.mipmapEnabled;
            if (already) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.spritePixelsPerUnit = 100f;
            importer.maxTextureSize = 2048;
            importer.SaveAndReimport();
        }

        // ---------------------------------------------------------------- registry

        // 只补空的 / Fills what is empty and leaves anything set alone - except the cut portrait an
        // install from before splashes were kept whole put there, which the whole splash replaces.
        // Returns what it did with the framing, for the log.
        private static string Register(CharArtOverrides registry, Stand stand, Sprite splash, Rect figure, Rect face,
                                       Sprite avatar, SkeletonDataAsset battle, OperatorMotion motion, SkeletonDataAsset building) {
            CharArtOverrides.Entry entry = registry.entries.Find(e => e != null && e.charId == stand.id);
            if (entry == null) {
                entry = new CharArtOverrides.Entry { charId = stand.id };
                registry.entries.Add(entry);
            }

            string oldCut = OldCutPath(stand);
            if (entry.portrait == null || AssetDatabase.GetAssetPath(entry.portrait) == oldCut) entry.portrait = splash;
            if (entry.card == null || AssetDatabase.GetAssetPath(entry.card) == oldCut) entry.card = splash;
            if (entry.avatar == null) entry.avatar = avatar;
            if (entry.battleRig == null) entry.battleRig = battle;
            if (entry.battleMotion == null) entry.battleMotion = motion;
            if (entry.baseRig == null) entry.baseRig = building;

            // 取景只配这张立绘 / The rectangles describe this picture only: a portrait set by hand to
            // something else keeps empty ones, and SplashFrame shows it whole.
            if (splash == null) return "splash MISSING, framing left alone";
            if (entry.portrait != splash) return "portrait set by hand, framing left alone";
            if (entry.figure.width > 0f && entry.face.width > 0f) return "framing kept";

            if (entry.figure.width <= 0f) entry.figure = figure;
            if (entry.face.width <= 0f) entry.face = face;
            return $"figure {Describe(entry.figure)}, face {Describe(entry.face)}";
        }

        private static string Describe(Rect r) => $"({r.x:0.###}, {r.y:0.###}, {r.width:0.###}x{r.height:0.###})";

        private static string OldCutPath(Stand stand) => Dir(stand) + "/portrait.png";

        // 旧的竖框不要了 / The tall cut an older install made, once nothing in the registry points at it.
        private static List<string> RemoveOldCuts(CharArtOverrides registry, List<Stand> stands) {
            var removed = new List<string>();
            foreach (Stand stand in stands) {
                string path = OldCutPath(stand);
                if (AssetDatabase.LoadAssetAtPath<Sprite>(path) == null) continue;

                bool used = registry.entries.Exists(e => e != null &&
                    (AssetDatabase.GetAssetPath(e.portrait) == path || AssetDatabase.GetAssetPath(e.card) == path));
                if (used) continue;

                AssetDatabase.DeleteAsset(path);
                removed.Add($"  {stand.id}: removed the old cut portrait, {path}");
            }

            return removed;
        }
    }
}
