using System;
using System.Collections.Generic;
using System.IO;
using Promuse.Contracts.Content;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 换版本的文件操作 / The file work of putting a release on a device, apart from where its bytes come from:
    /// out of the APK today, out of the CDN later. Every method answers false instead of throwing when the
    /// disk is full or refuses, because it runs while the game starts, and a game that cannot install a
    /// song should still open.
    /// </summary>
    public static class ContentInstall {
        /// <summary>
        /// 先写旁边再改名 / Written beside its name, then renamed: what has its final name is whole, wherever
        /// the app was stopped.
        /// </summary>
        public static bool Save(string path, byte[] bytes) {
            string part = path + ".part";
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                File.WriteAllBytes(part, bytes);
                if (File.Exists(path)) File.Delete(path);
                File.Move(part, path);
                return true;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogError($"[ContentInstall] Could not write {path}: {e.Message}");
                TryDelete(part);
                return false;
            }
        }

        /// <summary>
        /// 清单最后 / Makes <paramref name="release"/> the one in use, once all its files are there: its
        /// manifest is written last, and only then do the files nothing needs any more go. False, with the
        /// release before it untouched, when a file is missing or the manifest cannot be written.
        /// </summary>
        public static bool Commit(string folder, ContentManifest release, byte[] manifestBytes) {
            foreach (ContentFile file in release.Files) {
                if (!ContentIndex.IsHeld(folder, file)) return false;
            }

            if (!Save(Path.Combine(folder, ContentIndex.ManifestFile), manifestBytes)) return false;

            RemoveUnneeded(folder, release);
            return true;
        }

        /// <summary>Deletes the files <paramref name="release"/> does not name. Only for the release in use.</summary>
        public static void RemoveUnneeded(string folder, ContentManifest release) {
            foreach (string name in ContentDiff.Unreferenced(FilesIn(folder), release)) {
                TryDelete(Path.Combine(folder, ContentIndex.FilesFolder, name));
            }
        }

        /// <summary>
        /// 旧版装的 / What versions up to 1.3 installed straight into persistentDataPath: the files their
        /// bundles.txt lists, then the list. Nothing reads them now, and they are some 16 MB.
        /// </summary>
        public static void RemoveOldLayout(string root) {
            string list = Path.Combine(root, "bundles.txt");

            try {
                if (!File.Exists(list)) return;

                foreach (string raw in File.ReadAllLines(list)) {
                    string relative = raw.Trim();
                    // 只删它列的, 不出这个目录 / Only names under this folder.
                    if (relative.Length == 0 || relative.StartsWith("#") || relative.Contains("..") || Path.IsPathRooted(relative)) continue;

                    string path = Path.Combine(root, relative);
                    TryDelete(path);
                    RemoveEmptyFolders(Path.GetDirectoryName(path), root);
                }
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogWarning($"[ContentInstall] Could not clear the old bundles: {e.Message}");
                return;
            }

            TryDelete(list);
        }

        private static void RemoveEmptyFolders(string folder, string root) {
            string top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);

            for (string at = Path.GetFullPath(folder); at.Length > top.Length; at = Path.GetDirectoryName(at)) {
                if (!Directory.Exists(at) || Directory.GetFileSystemEntries(at).Length > 0) return;
                Directory.Delete(at);
            }
        }

        private static List<string> FilesIn(string folder) {
            var names = new List<string>();
            try {
                foreach (string path in Directory.GetFiles(Path.Combine(folder, ContentIndex.FilesFolder))) names.Add(Path.GetFileName(path));
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogWarning($"[ContentInstall] Could not list the installed files: {e.Message}");
            }
            return names;
        }

        private static void TryDelete(string path) {
            try {
                if (File.Exists(path)) File.Delete(path);
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogWarning($"[ContentInstall] Could not delete {path}: {e.Message}");
            }
        }
    }
}
