using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Promuse.Contracts.Content;
using Promuse.Net;

namespace Promuse.Content.Editor
{
    /// <summary>
    /// 把打好的包写成一个发布 / Lays built bundles out as a content release: files/, each bundle once under the
    /// SHA-256 of its bytes, and manifest.json, which names them. The same folder is what the APK carries,
    /// what a device holds and what a CDN serves.
    /// </summary>
    public static class ContentReleaseWriter
    {
        /// <summary>In a release's folder once it has been live somewhere. Such a folder is kept.</summary>
        public const string PublishedFile = "published.txt";

        /// <summary>A bundle as the build left it.</summary>
        public readonly struct Bundle
        {
            public readonly string Name;
            public readonly string Path;
            public readonly IReadOnlyList<string> Dependencies;

            /// <param name="dependencies">Every bundle it needs, however far down.</param>
            public Bundle(string name, string path, IReadOnlyList<string> dependencies)
            {
                Name = name;
                Path = path;
                Dependencies = dependencies;
            }
        }

        /// <summary>
        /// Writes the release into <paramref name="folder"/>, which must not exist yet, and returns its
        /// manifest. <paramref name="header"/> gives everything but the files. Throws, leaving no folder
        /// behind, when the result would not be a release a server or a device accepts.
        /// </summary>
        public static ContentManifest Write(string folder, ContentManifest header, IEnumerable<Bundle> bundles)
        {
            if (Directory.Exists(folder)) throw new InvalidOperationException($"{folder} exists already: a release is never written over.");

            try
            {
                return WriteInto(folder, header, bundles);
            }
            catch
            {
                // 半个发布不留 / Half a release is worth nothing and takes the place of a whole one.
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                throw;
            }
        }

        private static ContentManifest WriteInto(string folder, ContentManifest header, IEnumerable<Bundle> bundles)
        {
            string filesFolder = Path.Combine(folder, "files");
            Directory.CreateDirectory(filesFolder);

            var files = new List<ContentFile>();

            // 按名字排 / By name, so the same bundles make the same manifest whatever order they came in.
            foreach (Bundle bundle in bundles.OrderBy(b => b.Name, StringComparer.Ordinal))
            {
                byte[] bytes = File.ReadAllBytes(bundle.Path);
                string sha256 = ContentHash.Of(bytes);

                string target = Path.Combine(filesFolder, sha256);
                if (!File.Exists(target)) File.WriteAllBytes(target, bytes);

                files.Add(new ContentFile(bundle.Name, sha256, bytes.LongLength,
                                          bundle.Dependencies.OrderBy(d => d, StringComparer.Ordinal).ToArray()));
            }

            ContentManifest manifest = header with
            {
                Files = files,
                Charts = header.Charts.OrderBy(c => c.StageId, StringComparer.Ordinal).ToArray(),
            };

            IReadOnlyList<string> errors = ContentRules.Validate(manifest);
            if (errors.Count > 0) throw new InvalidOperationException("The release is not well formed: " + string.Join(" ", errors));

            // 最后写 / Last: a folder with a manifest is a whole release.
            File.WriteAllBytes(Path.Combine(folder, "manifest.json"), ContentJson.Write(manifest));
            return manifest;
        }
    }
}
