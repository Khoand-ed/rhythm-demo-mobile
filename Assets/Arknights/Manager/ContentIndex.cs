using System;
using System.Collections.Generic;
using System.IO;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 包名到文件 / Which file each bundle is, out of the manifest of the content release on this device.
    ///
    /// 文件以哈希为名 / A release is a folder: manifest.json, and files/ holding each bundle under the SHA-256
    /// of its bytes. A changed bundle is a new file beside the old one, so a release is swapped by writing
    /// one small manifest, and a file is either whole and right or not there.
    ///
    /// 放在哪 / On a phone under the server's own data folder, where BundleInstaller puts what the APK
    /// carries and ContentUpdater what it downloads. In the Editor StreamingAssets itself, straight from the
    /// last build - unless the Editor is set to download like a phone (<see cref="EditorDownloads"/>).
    /// </summary>
    public sealed class ContentIndex {
        public const string FolderName = "content";
        public const string ManifestFile = "manifest.json";
        public const string FilesFolder = "files";

        private static ContentIndex current;
        private static bool looked;

        private readonly string folder;
        private readonly Dictionary<string, ContentFile> byName = new Dictionary<string, ContentFile>(StringComparer.Ordinal);

        private ContentIndex(string folder, ContentManifest manifest, string manifestSha256) {
            this.folder = folder;
            Manifest = manifest;
            ManifestSha256 = manifestSha256;
            foreach (ContentFile file in manifest.Files) byName[file.Name] = file;
        }

        public ContentManifest Manifest { get; }

        /// <summary>The manifest file's own hash: which release this is, to the byte.</summary>
        public string ManifestSha256 { get; }

        /// <summary>
        /// The release this device plays from; null when it has none, which is a normal state in the Editor
        /// and on CI. Read once: a new release is taken up by <see cref="Reload"/>, never under a running game.
        /// </summary>
        public static ContentIndex Current {
            get {
                if (!looked) {
                    looked = true;
                    current = Read(Folder);
                }
                return current;
            }
        }

        /// <summary>Forgets what was read. Only while no bundle is open: an open one belongs to the old release.</summary>
        public static void Reload() {
            looked = false;
            current = null;
        }

        /// <summary>Where this device's release is.</summary>
        public static string Folder {
            get {
#if UNITY_EDITOR
                if (!EditorDownloads) return Path.Combine(Application.streamingAssetsPath, FolderName);
#endif
#if UNITY_EDITOR || UNITY_ANDROID || UNITY_IOS
                // 每个服务器各一份 / Each server's build keeps its own, like everything else saved for one.
                return Path.Combine(ServerTarget.Load().CreateConfig().DataDirectory(Application.persistentDataPath), FolderName);
#else
                return Path.Combine(Application.streamingAssetsPath, FolderName);
#endif
            }
        }

#if UNITY_EDITOR
        private const string DownloadsKey = "Promuse.Editor.DownloadContent";

        /// <summary>
        /// 编辑器里也走下载 / Play Mode opens as a phone does: it asks the server, downloads into
        /// persistentDataPath and plays from there. Off by default; the menu is
        /// Arknights/AssetBundles/Editor Downloads Content.
        /// </summary>
        public static bool EditorDownloads {
            get => UnityEditor.EditorPrefs.GetBool(DownloadsKey, false);
            set => UnityEditor.EditorPrefs.SetBool(DownloadsKey, value);
        }
#endif

        /// <summary>The release in <paramref name="folder"/>, or null when there is none that can be used.</summary>
        public static ContentIndex Read(string folder) {
            string path = Path.Combine(folder, ManifestFile);

            try {
                if (!File.Exists(path)) return null;

                byte[] bytes = File.ReadAllBytes(path);
                ContentManifest manifest = ContentJson.Read(bytes);
                IReadOnlyList<string> errors = ContentRules.Validate(manifest);
                if (errors.Count == 0) return new ContentIndex(folder, manifest, ContentHash.Of(bytes));

                Debug.LogError($"[ContentIndex] {path} cannot be used: {string.Join(" ", errors)}");
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogError($"[ContentIndex] {path} could not be read: {e.Message}");
            }

            return null;
        }

        /// <summary>The bundle's file, whether or not it is there; null when the release has no such bundle.</summary>
        /// <param name="name">In <see cref="ContentNames"/>' form.</param>
        public string PathOf(string name) =>
            byName.TryGetValue(name, out ContentFile file) ? PathIn(folder, file) : null;

        /// <summary>Every bundle that one needs open first, however far down. Empty for one it does not have.</summary>
        public IReadOnlyList<string> DependenciesOf(string name) =>
            byName.TryGetValue(name, out ContentFile file) ? file.Dependencies : Array.Empty<string>();

        /// <summary>
        /// 都在, 大小也对 / Every file is there at its size. Not hashed again: a file only gets its name once
        /// it has been written whole.
        /// </summary>
        public bool IsComplete() {
            foreach (ContentFile file in Manifest.Files) {
                if (!IsHeld(folder, file)) return false;
            }
            return true;
        }

        public static string PathIn(string folder, ContentFile file) => Path.Combine(folder, FilesFolder, file.Sha256);

        public static bool IsHeld(string folder, ContentFile file) {
            var info = new FileInfo(PathIn(folder, file));
            return info.Exists && info.Length == file.Size;
        }
    }
}
