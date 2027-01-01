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
                MoveOver(part, path);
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
        /// <param name="tidy">
        /// False leaves the files the release does not name. They may be most of a newer one that only lost a
        /// file: the updater fetches that file, and clears up when it knows what is not needed.
        /// </param>
        public static bool Commit(string folder, ContentManifest release, byte[] manifestBytes, bool tidy = true) {
            foreach (ContentFile file in release.Files) {
                if (!ContentIndex.IsHeld(folder, file)) return false;
            }

            if (!Save(Path.Combine(folder, ContentIndex.ManifestFile), manifestBytes)) return false;

            if (tidy) RemoveUnneeded(folder, release);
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

        // The hash of the last release a build brought with it, once it was installed.
        private const string ShippedFile = "shipped.txt";

        /// <summary>
        /// Whether the release inside the APK goes over the whole one the device holds: when it was made for
        /// other code - the APK is another - or when this device has never had it.
        /// </summary>
        public static bool ShouldInstall(string folder, ContentIndex held, ContentManifest shipped, string shippedSha256) {
            if (held.ManifestSha256 == shippedSha256) return false;
            if (held.Manifest.CodeHash != shipped.CodeHash || held.Manifest.UnityVersion != shipped.UnityVersion) return true;

            return LastInstalled(folder) != shippedSha256;
        }

        /// <summary>Remembers that this device has had the release its APK brought.</summary>
        public static void NoteInstalled(string folder, string shippedSha256) {
            if (LastInstalled(folder) == shippedSha256) return;
            Save(Path.Combine(folder, ShippedFile), System.Text.Encoding.ASCII.GetBytes(shippedSha256));
        }

        private static string LastInstalled(string folder) {
            string note = Path.Combine(folder, ShippedFile);
            try {
                return File.Exists(note) ? File.ReadAllText(note).Trim() : null;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogWarning($"[ContentInstall] {note} could not be read: {e.Message}");
                return null;
            }
        }

        /// <summary>Where a file is while it is being downloaded, kept between launches so it can go on.</summary>
        public static string PartPath(string folder, ContentFile file) => Path.Combine(folder, "tmp", file.Sha256 + ".part");

        /// <summary>
        /// 下完的归位 / Gives a file that was downloaded and hashed its name. False when the disk refuses.
        /// </summary>
        public static bool Adopt(string folder, ContentFile file) {
            string path = ContentIndex.PathIn(folder, file);
            try {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                MoveOver(PartPath(folder, file), path);
                return true;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                Debug.LogError($"[ContentInstall] Could not keep {path}: {e.Message}");
                return false;
            }
        }

        /// <summary>Deletes what is half downloaded and not part of <paramref name="wanted"/> - all of it when null.</summary>
        public static void RemoveParts(string folder, ContentManifest wanted) {
            string parts = Path.Combine(folder, "tmp");
            if (!Directory.Exists(parts)) return;

            var keep = new HashSet<string>(StringComparer.Ordinal);
            if (wanted != null) {
                foreach (ContentFile file in wanted.Files) keep.Add(file.Sha256 + ".part");
            }

            foreach (string path in Directory.GetFiles(parts)) {
                if (!keep.Contains(Path.GetFileName(path))) TryDelete(path);
            }
        }

        private static void RemoveEmptyFolders(string folder, string root) {
            string top = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar);

            for (string at = Path.GetFullPath(folder); at.Length > top.Length; at = Path.GetDirectoryName(at)) {
                if (!Directory.Exists(at) || Directory.GetFileSystemEntries(at).Length > 0) return;
                Directory.Delete(at);
            }
        }

        /// <summary>
        /// 一步换掉 / Renames over what is there in one step. Deleting first leaves a moment with neither: stopped
        /// in it, the device has no manifest, and so no release.
        /// </summary>
        private static void MoveOver(string from, string to) {
            if (!File.Exists(to)) {
                File.Move(from, to);
                return;
            }

            try {
                File.Replace(from, to, null);
            } catch (Exception e) when (e is NotSupportedException || e is NotImplementedException) {
                File.Delete(to);
                File.Move(from, to);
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
