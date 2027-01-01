using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using Promuse.Contracts.Content;
using Promuse.Net;
using UnityEngine;

namespace Manager {
    /// <summary>
    /// 检查游戏数据 / Reads every file of the release on this device again and compares it with its hash: for a
    /// player whose song will not load. At launch only presence and size are checked, which is what makes
    /// a launch quick, and storage that has gone bad passes that.
    /// </summary>
    public static class ContentVerifier {
        /// <summary>The files that are missing or are not what they should be.</summary>
        /// <param name="progress">From 0 to 1, as the files are read.</param>
        public static async Task<IReadOnlyList<ContentFile>> FindDamagedAsync(string folder, ContentManifest release, Action<float> progress) {
            var damaged = new List<ContentFile>();
            long total = Math.Max(1, ContentDiff.TotalBytes(release)), read = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (ContentFile file in release.Files) {
                if (!seen.Add(file.Sha256)) continue;

                if (!ContentIndex.IsHeld(folder, file) || !await Matches(ContentIndex.PathIn(folder, file), file.Sha256)) damaged.Add(file);

                read += file.Size;
                progress((float)((double)read / total));
            }

            return damaged;
        }

        private static async Task<bool> Matches(string path, string sha256) {
            try {
                return await ContentClient.HashAsync(path) == sha256;
            } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                return false;
            }
        }

        /// <summary>Deletes the damaged files, so the next launch finds them missing and downloads them.</summary>
        public static void Discard(string folder, IReadOnlyList<ContentFile> damaged) {
            foreach (ContentFile file in damaged) {
                try {
                    File.Delete(ContentIndex.PathIn(folder, file));
                } catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) {
                    Debug.LogWarning($"[ContentVerifier] '{file.Name}' could not be deleted: {e.Message}");
                }
            }
        }
    }
}
