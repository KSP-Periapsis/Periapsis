// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1781: the native mod DLL layer is on by default and runs the DLLs of the enabled mods. The folder list is the enabled set, the
/// <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> variable replaces it, and <c>PERIAPSIS_MODHOST_NATIVE=0</c> turns the layer off. These tests change
/// the process environment, so they run in the collection that serialises the native tests.
/// </summary>
[Collection("NativeWorld")]
public sealed class NativeModDefaultTests : IDisposable
{
    private readonly string? _savedLayer = Environment.GetEnvironmentVariable(NativeModules.EnvironmentVariable);
    private readonly string? _savedFolders = Environment.GetEnvironmentVariable(NativeModuleProvider.FoldersVariable);

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, _savedLayer);
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, _savedFolders);
    }

    [Fact]
    public void The_layer_is_on_when_the_variable_is_unset_and_off_for_0_or_false()
    {
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, null);
        Assert.True(NativeModules.Enabled);
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, "1");
        Assert.True(NativeModules.Enabled);
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, "0");
        Assert.False(NativeModules.Enabled);
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, "false");
        Assert.False(NativeModules.Enabled);
    }

    [Fact]
    public void The_folder_list_is_the_enabled_set_in_order_without_repeats_or_blanks()
    {
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, null);
        var folders = NativeModuleProvider.ResolveFolders(new[] { "ProceduralParts", " ROUtils ", "", "000_Harmony", "ProceduralParts" });
        Assert.Equal(new[] { "ProceduralParts", "ROUtils", "000_Harmony" }, folders);
    }

    [Fact]
    public void No_enabled_mods_and_no_override_gives_no_folders()
    {
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, null);
        Assert.Empty(NativeModuleProvider.ResolveFolders(Array.Empty<string>()));
        Assert.Empty(NativeModuleProvider.ResolveFolders(null));
    }

    [Fact]
    public void The_folders_variable_replaces_the_enabled_set_and_an_empty_one_is_ignored()
    {
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, "KAS,SCANsat");
        Assert.Equal(new[] { "KAS", "SCANsat" }, NativeModuleProvider.ResolveFolders(new[] { "ProceduralParts" }, NativeModuleProvider.FoldersOverride));
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, "");
        Assert.Null(NativeModuleProvider.FoldersOverride);
        Assert.Equal(new[] { "ProceduralParts" }, NativeModuleProvider.ResolveFolders(new[] { "ProceduralParts" }, NativeModuleProvider.FoldersOverride));
    }

    [Fact]
    public void A_mod_whose_dll_is_not_an_assembly_is_reported_and_the_load_goes_on()
    {
        var root = Path.Combine(CorpusCopy.RunRoot, "periapsis-1781-" + Guid.NewGuid().ToString("N"));
        var gameData = Path.Combine(root, "GameData");
        Directory.CreateDirectory(Path.Combine(gameData, "BrokenMod"));
        File.WriteAllBytes(Path.Combine(gameData, "BrokenMod", "Broken.dll"), new byte[] { 1, 2, 3, 4 });
        Directory.CreateDirectory(Path.Combine(gameData, "NoDlls"));
        var loader = NativeModLoader.Load(gameData, "BrokenMod", "NoDlls", "MissingFolder");
        Assert.Empty(loader.Modules);
        Assert.Contains(loader.Failures, f => f.Assembly == "Broken.dll");
    }

    [Fact]
    public void Installing_with_no_enabled_mods_installs_nothing_and_leaves_the_stock_flight()
    {
        Environment.SetEnvironmentVariable(NativeModules.EnvironmentVariable, null);
        Environment.SetEnvironmentVariable(NativeModuleProvider.FoldersVariable, null);
        var before = Periapsis.Sim.World.ExternalModules.Provider;
        try
        {
            Assert.Null(NativeModuleProvider.InstallIfEnabled(Path.Combine(CorpusCopy.RunRoot, "periapsis-1781-none"), Array.Empty<string>()));
            Assert.Same(before, Periapsis.Sim.World.ExternalModules.Provider);
        }
        finally
        {
            Periapsis.Sim.World.ExternalModules.Provider = before;
        }
    }
}
