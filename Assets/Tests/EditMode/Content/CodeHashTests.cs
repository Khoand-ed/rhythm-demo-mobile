using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Promuse.Content.Editor;
using Promuse.Contracts.Content;

// 代码指纹 / The code hash an APK and a content release must share. The hash itself is tested on
// inputs made up here, so each property is checked on its own; the collector is tested on this
// project, for what it must hold and what it must never hold. No value is pinned: the hash changes
// with every commit to the game's code, which is its whole point.
public class CodeHashTests
{
    private static CodeHash.Source Text(string path, string text) => new CodeHash.Source(path, Encoding.UTF8.GetBytes(text));

    private static readonly CodeHash.Source[] Files =
    {
        Text("Assets/Arknights/Manager/ABManager.cs", "class ABManager {\n}\n"),
        Text("Assets/Arknights/Arknights.asmdef", "{ \"name\": \"Arknights\" }\n"),
        new CodeHash.Source("Assets/Plugins/DOTween/DOTween.dll", new byte[] { 0x4D, 0x5A, 0x0D, 0x0A, 0x00 }),
    };

    private static readonly string[] Facts =
    {
        "member Arknights Assets/Arknights/Manager/ABManager.cs",
        "package com.unity.nuget.newtonsoft-json 3.2.2 registry",
        "define PROMUSE_A",
        "setting strip-engine-code True",
    };

    private static string Hash(IEnumerable<CodeHash.Source> files, IEnumerable<string> facts = null) =>
        CodeHash.Compute(files, facts ?? Facts);

    // ------------------------------------------------------------------ the hash

    [Test]
    public void Compute_IgnoresTheOrderFilesAndFactsComeIn()
    {
        string expected = Hash(Files);

        Assert.AreEqual(expected, Hash(Files.Reverse()));
        Assert.AreEqual(expected, Hash(Files, Facts.Reverse()));
        Assert.AreEqual(expected, Hash(Files, Facts.Concat(new[] { "", "  ", " define PROMUSE_A " })),
                        "blank and repeated facts are not facts");
    }

    [Test]
    public void Compute_IgnoresTheLineEndingsAndBomOfSourceText()
    {
        CodeHash.Source[] crlf =
        {
            Text("Assets/Arknights/Manager/ABManager.cs", "\uFEFFclass ABManager {\r\n}\r\n"),
            Files[1],
            Files[2],
        };

        Assert.AreEqual(Hash(Files), Hash(crlf), "a Windows checkout and a Linux one are the same code");
    }

    [Test]
    public void Compute_SeesEveryByteOfAPrecompiledDll()
    {
        CodeHash.Source[] lf =
        {
            Files[0],
            Files[1],
            new CodeHash.Source("Assets/Plugins/DOTween/DOTween.dll", new byte[] { 0x4D, 0x5A, 0x0A, 0x00 }),
        };

        Assert.AreNotEqual(Hash(Files), Hash(lf), "a DLL is binary: its CR LF is not a line ending");
    }

    [Test]
    public void Compute_ChangesWithAnEditARenameAFileOrAFact()
    {
        string shipped = Hash(Files);

        var edited = new[] { Text("Assets/Arknights/Manager/ABManager.cs", "class ABManager { int x; }\n"), Files[1], Files[2] };
        var renamed = new[] { Text("Assets/Arknights/Manager/ABLoader.cs", "class ABManager {\n}\n"), Files[1], Files[2] };
        var added = Files.Concat(new[] { Text("Assets/Arknights/New.cs", "class New {}\n") });

        Assert.AreNotEqual(shipped, Hash(edited), "an edit");
        Assert.AreNotEqual(shipped, Hash(renamed), "a rename");
        Assert.AreNotEqual(shipped, Hash(added), "a new file");
        Assert.AreNotEqual(shipped, Hash(Files.Skip(1)), "a deleted file");
        Assert.AreNotEqual(shipped, Hash(Files, Facts.Skip(1)), "a fact gone");
    }

    [Test]
    public void Compute_ChangesWhenAFileMovesToAnotherAssembly()
    {
        // 换程序集 / An .asmref, or a new asmdef above it, moves a script without touching a byte - and a
        // bundle's MonoScript names its class together with its assembly.
        string[] moved =
        {
            "member Arknights.Data Assets/Arknights/Manager/ABManager.cs",
            Facts[1],
            Facts[2],
            Facts[3],
        };

        Assert.AreNotEqual(Hash(Files), Hash(Files, moved));
    }

    [Test]
    public void Compute_ReadsBackslashesAsTheSlashesUnityWrites()
    {
        var windows = new[] { Text("Assets\\Arknights\\Manager\\ABManager.cs", "class ABManager {\n}\n"), Files[1], Files[2] };

        Assert.AreEqual(Hash(Files), Hash(windows));
    }

    [Test]
    public void Compute_CountsAFileListedTwiceOnce_ButRefusesTwoDifferentFilesAtOnePath()
    {
        Assert.AreEqual(Hash(Files), Hash(Files.Concat(new[] { Files[0] })));

        var clash = Files.Concat(new[] { Text("Assets/Arknights/Manager/ABManager.cs", "something else\n") });
        Assert.Throws<ArgumentException>(() => Hash(clash));
    }

    [TestCase("Packages/com.unity.ugui/Runtime/UI/Core/Button.cs", "com.unity.ugui")]
    [TestCase("D:/p/Library/PackageCache/com.unity.nuget.newtonsoft-json@4dfd81071c64/Runtime/Newtonsoft.Json.dll",
              "com.unity.nuget.newtonsoft-json")]
    [TestCase("Library/PackageCache/com.unity.timeline@1a2b3c4d5e6f/Runtime/Timeline.asmdef", "com.unity.timeline")]
    [TestCase("Packages/manifest.json", null)]
    [TestCase("Assets/Arknights/Manager/ABManager.cs", null)]
    [TestCase("C:/Program Files/Unity/Editor/Data/Managed/UnityEngine/UnityEngine.CoreModule.dll", null)]
    public void PackageOf_NamesThePackageAPathComesFrom(string path, string package)
    {
        Assert.AreEqual(package, CodeHash.PackageOf(path));
    }

    // ------------------------------------------------------------- the project

    [Test]
    public void Collect_HoldsTheGamesOwnCodeAndWhereEachFileCompiles()
    {
        CodeHash.Inputs inputs = CodeHash.Collect();
        HashSet<string> files = new HashSet<string>(inputs.Files.Select(s => s.Path));

        foreach (string expected in new[]
                 {
                     "Assets/Arknights/Manager/ABManager.cs",            // Arknights
                     "Assets/Arknights/Arknights.asmdef",
                     "Assets/Promuse.Net/Contracts/ContentContracts.cs", // Promuse.Net
                     "Assets/Source/Script/Core/Ruleset.cs",             // Rhythm.Core
                     "Assets/Source/Script/GameManager.cs",              // the default player assembly
                     "Assets/XLua/Gen/link.xml",                         // what the linker keeps
                 })
        {
            CollectionAssert.Contains(files, expected);
        }

        CollectionAssert.Contains(inputs.Facts, "member Arknights Assets/Arknights/Manager/ABManager.cs");
        CollectionAssert.Contains(inputs.Facts, "member Assembly-CSharp Assets/Source/Script/GameManager.cs");
        Assert.IsTrue(inputs.Facts.Any(f => f.StartsWith("package com.unity.nuget.newtonsoft-json ", StringComparison.Ordinal)),
                      "Promuse.Net's Newtonsoft comes from a package, pinned by its version");
        Assert.IsTrue(inputs.Facts.Any(f => f.StartsWith("module com.unity.modules.", StringComparison.Ordinal)), "the engine modules");
        Assert.IsTrue(inputs.Facts.Any(f => f.StartsWith("setting strip-engine-code ", StringComparison.Ordinal)), "the stripping settings");
    }

    [Test]
    public void Collect_LeavesOutEditorCodeTestsAndEditorOnlyPackages()
    {
        CodeHash.Inputs inputs = CodeHash.Collect();
        List<string> files = inputs.Files.Select(s => s.Path).ToList();

        CollectionAssert.IsNotEmpty(files);
        CollectionAssert.IsEmpty(files.Where(p => p.StartsWith("Assets/Editor/", StringComparison.Ordinal)
                                                  && !p.EndsWith("link.xml", StringComparison.Ordinal)), "editor tools");
        CollectionAssert.IsEmpty(files.Where(p => p.StartsWith("Assets/Tests/", StringComparison.Ordinal)
                                                  && !p.EndsWith("link.xml", StringComparison.Ordinal)), "tests");
        CollectionAssert.IsEmpty(files.Where(p => p.StartsWith("Library/", StringComparison.Ordinal)), "the package cache");
        CollectionAssert.IsEmpty(files.Where(p => p.Contains("\\")), "every path in Unity's form");

        // 编辑器专用的包不算 / An IDE plug-in or a coverage tool puts nothing into a player; updating one
        // must not make every shipped APK refuse the next release.
        CollectionAssert.IsEmpty(inputs.Facts.Where(f => f.StartsWith("package com.unity.ide.", StringComparison.Ordinal)));
        CollectionAssert.IsEmpty(inputs.Facts.Where(f => f.StartsWith("package com.unity.testtools.codecoverage", StringComparison.Ordinal)));
        CollectionAssert.IsEmpty(inputs.Facts.Where(f => f.StartsWith("member Promuse.Content.Editor ", StringComparison.Ordinal)));
    }

    [Test]
    public void ForProject_IsTheSameEveryTime()
    {
        string first = CodeHash.ForProject();

        Assert.IsTrue(ContentHash.IsHash(first));
        Assert.AreEqual(first, CodeHash.ForProject());
    }
}
