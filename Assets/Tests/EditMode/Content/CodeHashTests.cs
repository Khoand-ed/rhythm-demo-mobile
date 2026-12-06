using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Promuse.Content.Editor;

// 代码指纹 / The code hash an APK and a content release must share. The hash itself is tested on
// sources made up here, so each property is checked on its own; the collector is tested on this
// project, for what it must hold and what it must never hold. No value is pinned: the hash changes
// with every commit to the game's code, which is its whole point.
public class CodeHashTests
{
    private static CodeHash.Source Text(string path, string text) => new CodeHash.Source(path, Encoding.UTF8.GetBytes(text));

    private static readonly CodeHash.Source[] Sources =
    {
        Text("Assets/Arknights/Manager/ABManager.cs", "class ABManager {\n}\n"),
        Text("Assets/Arknights/Arknights.asmdef", "{ \"name\": \"Arknights\" }\n"),
        new CodeHash.Source("Assets/Plugins/DOTween/DOTween.dll", new byte[] { 0x4D, 0x5A, 0x0D, 0x0A, 0x00 }),
    };

    private static readonly string[] Defines = { "PROMUSE_A", "PROMUSE_B" };

    private static string Hash(IEnumerable<CodeHash.Source> sources, IEnumerable<string> defines = null) =>
        CodeHash.Compute(sources, defines ?? Defines);

    [Test]
    public void Compute_IgnoresTheOrderFilesAndDefinesComeIn()
    {
        string expected = Hash(Sources);

        Assert.AreEqual(expected, Hash(Sources.Reverse()));
        Assert.AreEqual(expected, Hash(Sources, Defines.Reverse()));
        Assert.AreEqual(expected, Hash(Sources, new[] { "PROMUSE_B", "", " PROMUSE_A ", "PROMUSE_B" }),
                        "blank and repeated defines are not defines");
    }

    [Test]
    public void Compute_IgnoresTheLineEndingsAndBomOfSourceText()
    {
        CodeHash.Source[] crlf =
        {
            Text("Assets/Arknights/Manager/ABManager.cs", "﻿class ABManager {\r\n}\r\n"),
            Sources[1],
            Sources[2],
        };

        Assert.AreEqual(Hash(Sources), Hash(crlf), "a Windows checkout and a Linux one are the same code");
    }

    [Test]
    public void Compute_SeesEveryByteOfAPrecompiledDll()
    {
        CodeHash.Source[] lf =
        {
            Sources[0],
            Sources[1],
            new CodeHash.Source("Assets/Plugins/DOTween/DOTween.dll", new byte[] { 0x4D, 0x5A, 0x0A, 0x00 }),
        };

        Assert.AreNotEqual(Hash(Sources), Hash(lf), "a DLL is binary: its CR LF is not a line ending");
    }

    [Test]
    public void Compute_ChangesWithAnEditARenameADefineOrAFile()
    {
        string shipped = Hash(Sources);

        var edited = new[] { Text("Assets/Arknights/Manager/ABManager.cs", "class ABManager { int x; }\n"), Sources[1], Sources[2] };
        var renamed = new[] { Text("Assets/Arknights/Manager/ABLoader.cs", "class ABManager {\n}\n"), Sources[1], Sources[2] };
        var added = Sources.Concat(new[] { Text("Assets/Arknights/New.cs", "class New {}\n") });

        Assert.AreNotEqual(shipped, Hash(edited), "an edit");
        Assert.AreNotEqual(shipped, Hash(renamed), "a rename");
        Assert.AreNotEqual(shipped, Hash(added), "a new file");
        Assert.AreNotEqual(shipped, Hash(Sources.Skip(1)), "a deleted file");
        Assert.AreNotEqual(shipped, Hash(Sources, new[] { "PROMUSE_A" }), "a define switched off");
    }

    [Test]
    public void Compute_ReadsBackslashesAsTheSlashesUnityWrites()
    {
        var windows = new[] { Text("Assets\\Arknights\\Manager\\ABManager.cs", "class ABManager {\n}\n"), Sources[1], Sources[2] };

        Assert.AreEqual(Hash(Sources), Hash(windows));
    }

    [Test]
    public void Compute_CountsAFileListedTwiceOnce_ButRefusesTwoDifferentFilesAtOnePath()
    {
        Assert.AreEqual(Hash(Sources), Hash(Sources.Concat(new[] { Sources[0] })));

        var clash = Sources.Concat(new[] { Text("Assets/Arknights/Manager/ABManager.cs", "something else\n") });
        Assert.Throws<ArgumentException>(() => Hash(clash));
    }

    [Test]
    public void CollectPlayerSources_HoldsTheGamesOwnCode()
    {
        HashSet<string> paths = new HashSet<string>(CodeHash.CollectPlayerSources().Select(s => s.Path));

        foreach (string expected in new[]
                 {
                     "Assets/Arknights/Manager/ABManager.cs",            // Arknights
                     "Assets/Arknights/Arknights.asmdef",
                     "Assets/Promuse.Net/Contracts/ContentContracts.cs", // Promuse.Net
                     "Assets/Source/Script/Core/Ruleset.cs",             // Rhythm.Core
                     "Assets/Source/Script/GameManager.cs",              // the default player assembly
                     "Packages/packages-lock.json",
                 })
        {
            CollectionAssert.Contains(paths, expected);
        }
    }

    [Test]
    public void CollectPlayerSources_LeavesOutEditorAndTestCode()
    {
        List<string> paths = CodeHash.CollectPlayerSources().Select(s => s.Path).ToList();

        CollectionAssert.IsNotEmpty(paths);
        CollectionAssert.IsEmpty(paths.Where(p => p.StartsWith("Assets/Editor/", StringComparison.Ordinal)), "editor tools");
        CollectionAssert.IsEmpty(paths.Where(p => p.StartsWith("Assets/Tests/", StringComparison.Ordinal)), "tests");
        CollectionAssert.IsEmpty(paths.Where(p => p.StartsWith("Library/", StringComparison.Ordinal)), "the package cache");
        CollectionAssert.IsEmpty(paths.Where(p => p.Contains("\\")), "every path in Unity's form");
        CollectionAssert.AreEqual(paths.OrderBy(p => p, StringComparer.Ordinal), paths, "in path order");
    }

    [Test]
    public void ForProject_IsTheSameEveryTime()
    {
        string first = CodeHash.ForProject();

        Assert.IsTrue(Promuse.Contracts.Content.ContentHash.IsHash(first));
        Assert.AreEqual(first, CodeHash.ForProject());
    }
}
