using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using Promuse.Contracts.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEditorInternal;
using UnityEngine;

namespace Promuse.Content.Editor
{
    /// <summary>
    /// 游戏代码的指纹 / One hash of what decides which C# types exist in the Android player, and how
    /// they are laid out: an APK records it when it is built, and a content release records it when its
    /// bundles are. The server hands a device only a release built for the hash its APK carries.
    ///
    /// 为什么要完全相同 / A bundle holds serialized objects - a prefab's components, a CharMeta's fields -
    /// that only the code they were built with reads back correctly. Built from other code, a bundle can
    /// name a component the APK lacks (a missing script on the phone), lose a renamed field, or hand Lua a
    /// method IL2CPP stripped. A version number does not catch this: it moves when a build is released,
    /// not when the code does.
    ///
    /// 包含什么 / Read from Unity, not guessed from folder names:
    ///   - files, by content: every source file and asmdef of the assemblies Unity compiles into the
    ///     player (<see cref="AssembliesType.PlayerWithoutTestAssemblies"/>) that the project owns, the
    ///     precompiled DLLs they reference from it, and every link.xml and csc.rsp - so Editor and test
    ///     code are out, wherever they sit;
    ///   - facts, one line each: which assembly each file compiles into (an .asmref moves a script without
    ///     touching a byte), each package a player assembly comes from or names in its versionDefines, at
    ///     the version the lock file pins (an editor-only package - an IDE plug-in - is no part of it), the
    ///     engine modules, Android's define symbols and compiler arguments, and the stripping settings,
    ///     which decide what survives on the phone.
    /// Text is hashed after <see cref="ContentHash.NormalizeText"/>, so a Windows checkout (CRLF) and a
    /// Linux one (LF) agree. The Unity version is not in here: a release carries it as a field of its own.
    ///
    /// The same function runs when an APK is built and when a release is, so whatever it reads it reads
    /// the same way both times. Run it with Android as the active build target - the build tools check
    /// that - because which assemblies go into a player is decided per platform.
    /// </summary>
    public static class CodeHash
    {
        /// <summary>Written at the top of what is hashed; a change to how the hash is made changes this.</summary>
        public const string Format = "promuse-code/1";

        /// <summary>A file that goes into the hash: its path from the project root, and its bytes.</summary>
        public readonly struct Source
        {
            public readonly string Path;
            public readonly byte[] Bytes;

            public Source(string path, byte[] bytes)
            {
                Path = path;
                Bytes = bytes;
            }
        }

        /// <summary>What <see cref="Compute"/> hashes: files by their content, and facts by their text.</summary>
        public sealed class Inputs
        {
            public readonly List<Source> Files = new List<Source>();
            public readonly SortedSet<string> Facts = new SortedSet<string>(StringComparer.Ordinal);
        }

        private static readonly string[] TextExtensions = { ".cs", ".asmdef", ".asmref", ".rsp", ".json", ".xml" };

        /// <summary>Lock-file sources whose code lives in this project rather than at a pinned version.</summary>
        private const string Embedded = "embedded";

        // ------------------------------------------------------------------ the hash

        /// <summary>
        /// The hash of <paramref name="files"/> and <paramref name="facts"/>, whatever order either comes
        /// in. A file counts once by its path; the same path with two different contents is a caller's
        /// mistake and throws rather than hashing one of them at random. A fact counts once; blank ones are
        /// not facts.
        /// </summary>
        public static string Compute(IEnumerable<Source> files, IEnumerable<string> facts)
        {
            if (files == null) throw new ArgumentNullException(nameof(files));
            if (facts == null) throw new ArgumentNullException(nameof(facts));

            var hashed = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (Source source in files)
            {
                if (source.Path == null || source.Bytes == null)
                    throw new ArgumentException("A source needs both a path and its bytes.", nameof(files));

                string path = NormalizePath(source.Path);
                string hash = IsText(path) ? ContentHash.OfText(source.Bytes) : ContentHash.Of(source.Bytes);

                if (hashed.TryGetValue(path, out string existing) && existing != hash)
                    throw new ArgumentException($"Two different files were given for '{path}'.", nameof(files));

                hashed[path] = hash;
            }

            var lines = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string fact in facts)
            {
                if (!string.IsNullOrWhiteSpace(fact)) lines.Add(fact.Trim());
            }

            var text = new StringBuilder(128 + 96 * hashed.Count + 64 * lines.Count);
            text.Append(Format).Append('\n');
            foreach (KeyValuePair<string, string> file in hashed)
            {
                text.Append("file ").Append(file.Key).Append(' ').Append(file.Value).Append('\n');
            }

            foreach (string line in lines)
            {
                text.Append("fact ").Append(line).Append('\n');
            }

            return ContentHash.Of(Encoding.UTF8.GetBytes(text.ToString()));
        }

        /// <summary>Source text, hashed after normalizing line endings; anything else is hashed byte for byte.</summary>
        public static bool IsText(string path)
        {
            foreach (string extension in TextExtensions)
            {
                if (path.EndsWith(extension, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        /// <summary>Forward slashes, the way Unity writes project paths on every platform.</summary>
        public static string NormalizePath(string path) => path.Replace('\\', '/');

        // ------------------------------------------------------------- the project

        /// <summary>This project's code hash, as an APK built now would record it.</summary>
        public static string ForProject()
        {
            Inputs inputs = Collect();
            return Compute(inputs.Files, inputs.Facts);
        }

        /// <summary>
        /// Everything that decides the Android player's types: the project's own files, and facts for the
        /// rest. Packages outside the project are pinned by their version in the lock file, the engine by
        /// the Unity version.
        /// </summary>
        public static Inputs Collect()
        {
            string root = ProjectRoot();
            Dictionary<string, JObject> locked = ReadLockFile(root);
            var inputs = new Inputs();
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            var packages = new SortedSet<string>(StringComparer.Ordinal);

            foreach (UnityEditor.Compilation.Assembly assembly in
                     CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies))
            {
                foreach (string file in assembly.sourceFiles) Member(file);

                string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                if (!string.IsNullOrEmpty(asmdef))
                {
                    Member(asmdef);
                    foreach (string name in VersionDefinePackages(asmdef)) packages.Add(name);
                }

                foreach (string reference in assembly.compiledAssemblyReferences)
                {
                    string owned = Owned(reference);
                    if (owned != null) paths.Add(owned);
                    else AddPackage(reference);
                }

                void Member(string path)
                {
                    string owned = Owned(path);
                    if (owned != null)
                    {
                        paths.Add(owned);
                        inputs.Facts.Add($"member {assembly.name} {owned}");
                    }
                    else
                    {
                        AddPackage(path);
                    }
                }
            }

            // Unity reads these wherever they sit; a link.xml decides what the linker keeps.
            foreach (string folder in OwnedFolders(root, locked))
            {
                foreach (string pattern in new[] { "link.xml", "csc.rsp" })
                {
                    foreach (string file in Directory.EnumerateFiles(Path.Combine(root, folder), pattern, SearchOption.AllDirectories))
                    {
                        paths.Add(Relative(root, file));
                    }
                }
            }

            foreach (string path in paths)
            {
                inputs.Files.Add(new Source(path, File.ReadAllBytes(Path.Combine(root, path))));
            }

            foreach (string name in packages)
            {
                inputs.Facts.Add(locked.TryGetValue(name, out JObject entry)
                    ? $"package {name} {entry.Value<string>("version")} {entry.Value<string>("source")} {entry.Value<string>("hash")}".TrimEnd()
                    : $"package {name} unlocked");
            }

            foreach (KeyValuePair<string, JObject> entry in locked)
            {
                if (entry.Key.StartsWith("com.unity.modules.", StringComparison.Ordinal))
                    inputs.Facts.Add($"module {entry.Key} {entry.Value.Value<string>("version")}");
            }

            foreach (string define in PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';'))
            {
                if (!string.IsNullOrWhiteSpace(define)) inputs.Facts.Add("define " + define.Trim());
            }

            foreach (string argument in PlayerSettings.GetAdditionalCompilerArguments(NamedBuildTarget.Android))
            {
                if (!string.IsNullOrWhiteSpace(argument)) inputs.Facts.Add("compiler-argument " + argument.Trim());
            }

            inputs.Facts.Add("setting strip-engine-code " + PlayerSettings.stripEngineCode);
            inputs.Facts.Add("setting managed-stripping " + PlayerSettings.GetManagedStrippingLevel(NamedBuildTarget.Android));
            inputs.Facts.Add("setting scripting-backend " + PlayerSettings.GetScriptingBackend(NamedBuildTarget.Android));
            inputs.Facts.Add("setting api-compatibility " + PlayerSettings.GetApiCompatibilityLevel(NamedBuildTarget.Android));

            return inputs;

            // The path as the project owns it - under Assets/, or inside an embedded package - else null.
            string Owned(string path)
            {
                string relative = Relative(root, path);
                if (relative == null) return null;
                if (relative.StartsWith("Assets/", StringComparison.Ordinal)) return relative;

                string package = PackageOf(relative);
                return package != null && LockSource(locked, package) == Embedded ? relative : null;
            }

            // Not the project's: note the package it comes from, which the lock file pins.
            void AddPackage(string path)
            {
                string package = PackageOf(Relative(root, path) ?? NormalizePath(path));
                if (package == null) return;

                string source = LockSource(locked, package);
                if (source == "local" || source == "local-tarball")
                {
                    throw new NotSupportedException(
                        $"[CodeHash] '{package}' is a {source} package: its code lives outside the project and no " +
                        "version pins it, so the code hash cannot cover it. Embed it under Packages/ instead.");
                }

                packages.Add(package);
            }
        }

        /// <summary>
        /// The package <paramref name="path"/> belongs to: "Packages/&lt;name&gt;/..." as Unity names
        /// package assets, or ".../Library/PackageCache/&lt;name&gt;@&lt;hash&gt;/..." for a package's DLL.
        /// Null for anything else - the editor's own assemblies, which the Unity version pins.
        /// </summary>
        public static string PackageOf(string path)
        {
            if (string.IsNullOrEmpty(path)) return null;
            string normalized = NormalizePath(path);

            if (normalized.StartsWith("Packages/", StringComparison.Ordinal))
            {
                string[] segments = normalized.Split('/');
                return segments.Length > 2 ? segments[1] : null;
            }

            const string cache = "Library/PackageCache/";
            int at = normalized.IndexOf(cache, StringComparison.Ordinal);
            if (at < 0) return null;

            string folder = normalized.Substring(at + cache.Length);
            int slash = folder.IndexOf('/');
            if (slash >= 0) folder = folder.Substring(0, slash);

            int version = folder.IndexOf('@');
            return version > 0 ? folder.Substring(0, version) : folder;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>The project root, with forward slashes: the folder that holds Assets/.</summary>
        private static string ProjectRoot() => NormalizePath(Path.GetDirectoryName(Application.dataPath));

        /// <summary>
        /// <paramref name="path"/> relative to <paramref name="root"/> with forward slashes; null when it
        /// lies outside the project. Unity hands out both forms - "Assets/X.cs" and a full path for a DLL.
        /// </summary>
        private static string Relative(string root, string path)
        {
            if (string.IsNullOrEmpty(path)) return null;

            string normalized = NormalizePath(path);
            if (!Path.IsPathRooted(normalized)) return normalized;

            string full = NormalizePath(Path.GetFullPath(normalized));
            string prefix = NormalizePath(Path.GetFullPath(root)).TrimEnd('/') + "/";

            return full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? full.Substring(prefix.Length) : null;
        }

        /// <summary>Assets/, and the folder of every embedded package: where the project's own files are.</summary>
        private static IEnumerable<string> OwnedFolders(string root, Dictionary<string, JObject> locked)
        {
            yield return "Assets";

            foreach (KeyValuePair<string, JObject> entry in locked)
            {
                string folder = "Packages/" + entry.Key;
                if (entry.Value.Value<string>("source") == Embedded && Directory.Exists(Path.Combine(root, folder)))
                    yield return folder;
            }
        }

        /// <summary>The packages a player asmdef names in its versionDefines: their versions switch its code.</summary>
        private static IEnumerable<string> VersionDefinePackages(string asmdefPath)
        {
            AssemblyDefinitionAsset asset = AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(asmdefPath);
            if (asset == null) yield break;

            if (!(JObject.Parse(asset.text)["versionDefines"] is JArray defines)) yield break;

            foreach (JToken define in defines)
            {
                string name = define.Value<string>("name");
                if (!string.IsNullOrEmpty(name)) yield return name;
            }
        }

        /// <summary>Packages/packages-lock.json's dependencies: each package's pinned version and source.</summary>
        private static Dictionary<string, JObject> ReadLockFile(string root)
        {
            var locked = new Dictionary<string, JObject>(StringComparer.Ordinal);
            string path = Path.Combine(root, "Packages", "packages-lock.json");
            if (!File.Exists(path)) return locked;

            if (JObject.Parse(File.ReadAllText(path))["dependencies"] is JObject dependencies)
            {
                foreach (KeyValuePair<string, JToken> entry in dependencies)
                {
                    if (entry.Value is JObject value) locked[entry.Key] = value;
                }
            }

            return locked;
        }

        private static string LockSource(Dictionary<string, JObject> locked, string package) =>
            locked.TryGetValue(package, out JObject entry) ? entry.Value<string>("source") : null;

        // ---------------------------------------------------------------- the menu

        [MenuItem("Arknights/Content/Log Code Hash", false, 100)]
        public static void LogForProject()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("Exit Play Mode first.");
                return;
            }

            Inputs inputs = Collect();
            string hash = Compute(inputs.Files, inputs.Facts);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.LogWarning($"[CodeHash] The active build target is {EditorUserBuildSettings.activeBuildTarget}, not Android: " +
                                 "which assemblies go into a player is read for that target. Switch to Android for the " +
                                 "value an APK build records.");
            }

            Debug.Log($"[CodeHash] {hash} over {inputs.Files.Count} file(s) and {inputs.Facts.Count} fact(s). " +
                      "A device takes only a content release built for the hash its APK carries.");
        }
    }
}
