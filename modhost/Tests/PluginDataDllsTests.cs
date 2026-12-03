// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1806: the host's DLL scan. A DLL under a <c>PluginData</c> folder is not one of the game's plugins (the original's loader does not load it; the
/// mod loads it when it needs it), so the host does not list it, and a second DLL of an assembly name already listed is not loaded (reported once).
/// Fixtures are folders of their own under the test temp base; the scan reads file names and metadata only.
/// </summary>
[Collection("NativeWorld")]
public sealed class PluginDataDllsTests : IDisposable
{
    private readonly string _root = Path.Combine(
        OperatingSystem.IsWindows() ? @"C:\tmp\periapsis-tests" : Path.Combine(Path.GetTempPath(), "periapsis-tests"),
        "pdata-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // a file still open elsewhere: the next run's folder is its own
        }
        catch (UnauthorizedAccessException)
        {
            // Plan 1973: a library the test loaded stays loaded in its world's context (the process keeps it): the next run's folder is its own
        }
    }

    [Theory]
    [InlineData("TweakScale/Plugins/PluginData/Scale.PartDB.19x.dll", true)]
    [InlineData("TweakScale/Plugins/plugindata/Scale.dll", true)]
    [InlineData("TweakScaleCompanion/FS/Plugins/PluginData/sub/Buoyancy.dll", true)]
    [InlineData("TweakScale/Plugins/TweakScale.dll", false)]
    [InlineData("PluginDataExtra/Plugins/Tweak.dll", false)]
    public void A_DLL_under_a_PluginData_folder_is_recognised_at_any_depth(string relative, bool expected)
    {
        var root = Path.Combine(_root, "GameData");
        Assert.Equal(expected, NativeModLoader.IsInPluginData(root, Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Fact]
    public void The_scan_lists_the_plugins_of_a_mod_and_none_under_PluginData()
    {
        var gameData = Path.Combine(_root, "GameData");
        Touch(Path.Combine(gameData, "TweakScale", "Plugins", "TweakScale.dll"));
        Touch(Path.Combine(gameData, "TweakScale", "Plugins", "PluginData", "Scale.PartDB.19x.dll"));
        Touch(Path.Combine(gameData, "TweakScale", "Plugins", "PluginData", "Scale.PartDB.13x.dll"));
        Touch(Path.Combine(gameData, "TweakScaleCompanion", "FS", "Plugins", "PluginData", "TweakScalerFSBuoyancyIntegrator.dll"));
        Touch(Path.Combine(gameData, "TweakScaleCompanion", "FS", "Plugins", "TweakScalerFSBuoyancy.dll"));

        var listed = NativeModLoader.PluginDlls(gameData, "TweakScale").Concat(NativeModLoader.PluginDlls(gameData, "TweakScaleCompanion"))
            .Select(Path.GetFileName).ToList();

        Assert.Equal(new[] { "TweakScale.dll", "TweakScalerFSBuoyancy.dll" }, listed);
    }

    [Fact]
    public void The_PluginData_DLLs_of_a_mod_are_listed_apart_from_its_plugins()
    {
        var gameData = Path.Combine(_root, "GameData");
        Touch(Path.Combine(gameData, "TweakScale", "Plugins", "TweakScale.dll"));
        Touch(Path.Combine(gameData, "TweakScale", "Plugins", "PluginData", "Scale.PartDB.19x.dll"));

        var hidden = NativeModLoader.PluginDataDlls(gameData, "TweakScale").Select(Path.GetFileName).ToList();

        Assert.Equal(new[] { "Scale.PartDB.19x.dll" }, hidden);
    }

    [Fact]
    public void A_second_DLL_of_an_assembly_name_already_listed_is_a_duplicate_of_the_first()
    {
        // Two copies of one assembly under different file names: the same assembly name and version (KSPBurst and KSPBurst.zRetooled).
        var dir = Path.Combine(_root, "GameData", "Burst", "Plugins");
        Directory.CreateDirectory(dir);
        var first = Path.Combine(dir, "Dup.dll");
        var second = Path.Combine(dir, "Dup.zRetooled.dll");
        File.Copy(typeof(NativeModLoader).Assembly.Location, first);
        File.Copy(typeof(NativeModLoader).Assembly.Location, second);
        var junk = Path.Combine(dir, "Junk.dll");
        File.WriteAllText(junk, "not an assembly");

        var duplicates = NativeModLoader.SameNameDuplicates(new[] { first, junk, second });

        var only = Assert.Single(duplicates);
        Assert.Equal(second, only.Path);
        Assert.Equal(first, only.First);
    }

    [Fact]
    public void A_file_that_is_no_assembly_is_no_duplicate()
    {
        var dir = Path.Combine(_root, "GameData", "Junk", "Plugins");
        var junkA = Path.Combine(dir, "JunkA.dll");
        var junkB = Path.Combine(dir, "JunkB.dll");
        Touch(junkA);
        Touch(junkB);

        Assert.Empty(NativeModLoader.SameNameDuplicates(new[] { junkA, junkB }));
    }

    [Fact]
    public void A_PluginData_DLL_is_loaded_once_per_world_from_its_own_file()
    {
        // Plan 1816: the host loads the file once; a second load of the set returns that one copy, so the library is never loaded twice in a world (two
        // copies would split its static state). Plan 1973: the copy is the world's own, in its load context, not the default context's: a default-context
        // copy outlives the world and kept the first world's types for the next (the mod's named load answers from its caller's context first).
        var gameData = Path.Combine(_root, "GameData");
        var dll = Path.Combine(gameData, "TestMod", "Plugins", "PluginData", "Periapsis.ModHost.TestMod.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(dll)!);
        File.Copy(Path.Combine(AppContext.BaseDirectory, "Periapsis.ModHost.TestMod.dll"), dll);

        var first = NativeModLoader.Load(gameData, "TestMod");
        var second = NativeModLoader.Load(gameData, "TestMod");

        // Each load is a world with its own load context: one copy per world, and the second world's is not the first's (plan 1973).
        var hidden = Assert.Single(first.HiddenAssemblies);
        var again = Assert.Single(second.HiddenAssemblies);
        Assert.NotSame(hidden, again);
        Assert.Equal(Path.GetFullPath(dll), Path.GetFullPath(hidden.Location));
        Assert.Equal(Path.GetFullPath(dll), Path.GetFullPath(again.Location));
        Assert.Empty(first.Assemblies);
    }

    /// <summary>Plan 1832: of copies of one assembly name the highest assembly version is kept, whatever the order they are listed in.</summary>
    [Fact]
    public void Of_copies_of_one_assembly_name_the_highest_assembly_version_is_kept()
    {
        var older = new NativeModLoader.DllIdentity(@"A\Scale.dll", "Scale", new Version(2, 4, 8, 9), new Version(2, 4, 8, 9));
        var newer = new NativeModLoader.DllIdentity(@"B\Scale.dll", "Scale", new Version(2, 5, 0, 0), new Version(2, 5, 0, 0));

        var listedOlderFirst = Assert.Single(NativeModLoader.ChooseCopies(new[] { older, newer }));
        var listedNewerFirst = Assert.Single(NativeModLoader.ChooseCopies(new[] { newer, older }));

        Assert.Equal((older.Path, newer.Path), listedOlderFirst);
        Assert.Equal((older.Path, newer.Path), listedNewerFirst);
    }

    /// <summary>Plan 1832: with equal assembly versions the higher file version is kept; with both equal the first listed is kept.</summary>
    [Fact]
    public void Ties_on_assembly_version_go_to_the_file_version_then_to_the_first_listed()
    {
        var v = new Version(1, 0, 0, 0);
        var lowFile = new NativeModLoader.DllIdentity(@"A\Lib.dll", "Lib", v, new Version(1, 0, 0, 1));
        var highFile = new NativeModLoader.DllIdentity(@"B\Lib.dll", "Lib", v, new Version(1, 0, 0, 2));
        var sameA = new NativeModLoader.DllIdentity(@"C\Same.dll", "Same", v, v);
        var sameB = new NativeModLoader.DllIdentity(@"D\Same.dll", "Same", v, v);

        Assert.Equal((lowFile.Path, highFile.Path), Assert.Single(NativeModLoader.ChooseCopies(new[] { lowFile, highFile })));
        Assert.Equal((sameB.Path, sameA.Path), Assert.Single(NativeModLoader.ChooseCopies(new[] { sameA, sameB })));
        Assert.Equal((sameA.Path, sameB.Path), Assert.Single(NativeModLoader.ChooseCopies(new[] { sameB, sameA })));
    }

    /// <summary>Plan 1832: a DLL whose assembly name the host holds a stand-in for is not loaded (one copy of each name), and the skip is reported.</summary>
    [Fact]
    public void A_DLL_named_like_a_host_stand_in_is_not_loaded_and_is_reported()
    {
        // The stand-in's own file under another file name: its assembly name is one the host answers (0Harmony), so the file is not a second copy.
        var gameData = Path.Combine(_root, "GameData");
        var dll = Path.Combine(gameData, "Harmony", "Plugins", "Renamed.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(dll)!);
        File.Copy(NativeModLoadContext.StandIns["0Harmony"].Location, dll);

        var loader = NativeModLoader.Load(gameData, "Harmony");

        Assert.Empty(loader.Assemblies);
        Assert.Contains(loader.Failures, f => f.Assembly == "Renamed.dll" && f.Reason.Contains("stand-in answers assembly 0Harmony", StringComparison.Ordinal));
    }

    private static void Touch(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "");
    }
}
