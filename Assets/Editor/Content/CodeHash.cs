using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Promuse.Contracts.Content;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Compilation;
using UnityEngine;

namespace Promuse.Content.Editor
{
    /// <summary>
    /// 游戏代码的指纹 / One hash of the C# the game is built from: an APK records it when it is built,
    /// and a content release records it when its bundles are. A device takes a release only when the
    /// two are equal.
    ///
    /// 为什么要完全相同 / A bundle holds serialized objects - a prefab's components, a CharMeta's fields -
    /// that only the code they were built with reads back correctly. Built from newer code, a bundle
    /// can name a component an older APK does not have (a missing script on the phone), lose a field it
    /// renamed, or hand Lua a C# method that is not there. A version number does not catch this: it moves
    /// when a build is released, not when the code changes. So the code itself is hashed, and anything
    /// that changes what the player compiles changes the hash.
    ///
    /// 包含什么 / What counts, read from Unity rather than guessed from folder names:
    ///   - every source file, asmdef and project-owned precompiled DLL of the assemblies Unity compiles
    ///     into the player (<see cref="AssembliesType.PlayerWithoutTestAssemblies"/>) - so Editor and
    ///     test code are out, whichever folder they sit in;
    ///   - the package manifest and lock file, which fix every package's code by version;
    ///   - Android's scripting define symbols, which switch code on and off.
    /// Text is hashed after <see cref="ContentHash.NormalizeText"/>, so a Windows checkout (CRLF) and a
    /// Linux one (LF) agree. The Unity version is not in here: a release carries it as a field of its own.
    ///
    /// The same function runs when an APK is built and when a release is, in the same editor, so whatever
    /// it reads it reads the same way both times. Run it with Android as the active target - the build
    /// tools check that - because which assemblies go into a player is decided per platform.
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

        private static readonly string[] TextExtensions = { ".cs", ".asmdef", ".asmref", ".rsp", ".json" };

        /// <summary>The files every hash includes when they exist, besides what the assemblies name.</summary>
        private static readonly string[] ProjectFiles = { "Packages/manifest.json", "Packages/packages-lock.json", "Assets/csc.rsp" };

        // ------------------------------------------------------------------ the hash

        /// <summary>
        /// The hash of <paramref name="sources"/> and <paramref name="defines"/>, whatever order either
        /// comes in. Each file counts once by its path; the same path with two different contents is a
        /// caller's mistake and throws rather than hashing one of them at random.
        /// </summary>
        public static string Compute(IEnumerable<Source> sources, IEnumerable<string> defines)
        {
            if (sources == null) throw new ArgumentNullException(nameof(sources));
            if (defines == null) throw new ArgumentNullException(nameof(defines));

            var files = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach (Source source in sources)
            {
                if (source.Path == null || source.Bytes == null)
                    throw new ArgumentException("A source needs both a path and its bytes.", nameof(sources));

                string path = NormalizePath(source.Path);
                string hash = IsText(path) ? ContentHash.OfText(source.Bytes) : ContentHash.Of(source.Bytes);

                if (files.TryGetValue(path, out string existing) && existing != hash)
                    throw new ArgumentException($"Two different files were given for '{path}'.", nameof(sources));

                files[path] = hash;
            }

            var symbols = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string define in defines)
            {
                if (!string.IsNullOrWhiteSpace(define)) symbols.Add(define.Trim());
            }

            var text = new StringBuilder(128 + 96 * files.Count);
            text.Append(Format).Append('\n');
            foreach (KeyValuePair<string, string> file in files)
            {
                text.Append("file ").Append(file.Key).Append(' ').Append(file.Value).Append('\n');
            }

            foreach (string symbol in symbols)
            {
                text.Append("define ").Append(symbol).Append('\n');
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
        public static string ForProject() => Compute(CollectPlayerSources(), AndroidDefines());

        /// <summary>
        /// Every file whose change changes what the player compiles, relative to the project root and
        /// in path order. Files outside the project - the editor's own assemblies, the package cache -
        /// are left to <c>packages-lock.json</c> and the Unity version, which pin them.
        /// </summary>
        public static List<Source> CollectPlayerSources()
        {
            string root = ProjectRoot();
            var paths = new SortedSet<string>(StringComparer.Ordinal);
            var projectPackages = new Dictionary<string, bool>(StringComparer.Ordinal);

            foreach (UnityEditor.Compilation.Assembly assembly in
                     CompilationPipeline.GetAssemblies(AssembliesType.PlayerWithoutTestAssemblies))
            {
                foreach (string file in assembly.sourceFiles) Consider(file);

                string asmdef = CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(assembly.name);
                if (!string.IsNullOrEmpty(asmdef)) Consider(asmdef);

                foreach (string reference in assembly.compiledAssemblyReferences) Consider(reference);
            }

            foreach (string file in ProjectFiles)
            {
                if (File.Exists(Path.Combine(root, file))) paths.Add(file);
            }

            var sources = new List<Source>(paths.Count);
            foreach (string path in paths)
            {
                sources.Add(new Source(path, File.ReadAllBytes(Path.Combine(root, path))));
            }

            return sources;

            void Consider(string path)
            {
                string relative = Relative(root, path);
                if (relative == null) return;

                if (relative.StartsWith("Assets/", StringComparison.Ordinal))
                {
                    paths.Add(relative);
                }
                else if (relative.StartsWith("Packages/", StringComparison.Ordinal) && IsProjectPackage(relative, projectPackages))
                {
                    paths.Add(relative);
                }
            }
        }

        /// <summary>Android's scripting define symbols, as Player Settings hold them.</summary>
        public static IEnumerable<string> AndroidDefines() =>
            PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Android).Split(';');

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

        /// <summary>
        /// A package that lives in this project (embedded under Packages/ or linked from a local folder),
        /// whose code is therefore not pinned by the lock file. Registry and git packages are.
        /// </summary>
        private static bool IsProjectPackage(string relative, Dictionary<string, bool> known)
        {
            string[] segments = relative.Split('/');
            if (segments.Length < 3) return false;

            string name = segments[1];
            if (known.TryGetValue(name, out bool owned)) return owned;

            UnityEditor.PackageManager.PackageInfo info = UnityEditor.PackageManager.PackageInfo.FindForAssetPath(relative);
            owned = info != null
                    && (info.source == UnityEditor.PackageManager.PackageSource.Embedded
                        || info.source == UnityEditor.PackageManager.PackageSource.Local);

            known[name] = owned;
            return owned;
        }

        // ---------------------------------------------------------------- the menu

        [MenuItem("Arknights/Content/Log Code Hash", false, 100)]
        public static void LogForProject()
        {
            if (Application.isPlaying)
            {
                Debug.LogError("Exit Play Mode first.");
                return;
            }

            List<Source> sources = CollectPlayerSources();
            List<string> defines = new List<string>(AndroidDefines());
            string hash = Compute(sources, defines);

            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                Debug.LogWarning($"[CodeHash] The active build target is {EditorUserBuildSettings.activeBuildTarget}, not Android: " +
                                 "which assemblies go into a player is read for that target. Switch to Android for the " +
                                 "value an APK build records.");
            }

            Debug.Log($"[CodeHash] {hash} over {sources.Count} file(s) and {defines.FindAll(d => !string.IsNullOrWhiteSpace(d)).Count} " +
                      "Android define(s). An APK and a content release work together only when theirs match.");
        }
    }
}
