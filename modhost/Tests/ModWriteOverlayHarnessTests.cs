// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Periapsis.ModHost.Native.Game;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1920: a harness run names its install as the protected corpus when none is set, so Kopernicus's Logs folder (and every other mod
/// write) lands in the run's overlay. Only the environment variable is touched: no overlay folder is created here.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModWriteOverlayHarnessTests : IDisposable
{
    private readonly string? _savedCorpus = Environment.GetEnvironmentVariable(ModWriteOverlay.CorpusVariable);

    public void Dispose() => Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, _savedCorpus);

    [Fact]
    public void A_harness_install_becomes_the_protected_corpus_when_none_is_named()
    {
        Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, null);
        var install = Path.Combine("harness-install", "KSP");

        var named = ModWriteOverlay.ProtectHarnessInstall(install);

        Assert.NotNull(named);
        Assert.Equal(named, Environment.GetEnvironmentVariable(ModWriteOverlay.CorpusVariable));
        Assert.True(ModWriteOverlay.IsProtected(install));
    }

    [Fact]
    public void A_corpus_already_named_is_kept_and_a_blank_install_names_nothing()
    {
        var other = Path.Combine("other-corpus", "KSP");
        Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, other);

        Assert.Equal(other, ModWriteOverlay.ProtectHarnessInstall(Path.Combine("harness-install", "KSP")));
        Assert.Equal(other, Environment.GetEnvironmentVariable(ModWriteOverlay.CorpusVariable));

        Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, null);
        Assert.Null(ModWriteOverlay.ProtectHarnessInstall(null));
        Assert.Null(ModWriteOverlay.ProtectHarnessInstall("  "));
        Assert.Null(Environment.GetEnvironmentVariable(ModWriteOverlay.CorpusVariable));
    }

    [Fact]
    public void Plan_1925_a_harness_install_stays_protected_when_another_corpus_is_named()
    {
        // The reference install named by the shell must not leave the harness's own install writable (the head protects it before its first provider).
        var other = Path.Combine("other-corpus-1925", "KSP");
        var harness = Path.Combine("harness-install-1925", "KSP");
        Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, other);

        ModWriteOverlay.ProtectHarnessInstall(harness);

        Assert.True(ModWriteOverlay.IsProtected(harness));
        Assert.True(ModWriteOverlay.IsProtected(other));
        Assert.False(ModWriteOverlay.IsProtected(Path.Combine("player-install-1925", "KSP")));
    }

    [Fact]
    public void Plan_1930_a_fresh_overlay_resolves_the_game_assembly_to_an_existing_file()
    {
        // ModuleManager reads Assembly-CSharp's version from its Assembly.Location. A fresh overlay does not hold that file, so the location must
        // be a file the overlay now has (copied from the install), and never a file under the install.
        var install = Path.Combine(CorpusCopy.RunRoot, "p1930-" + Guid.NewGuid().ToString("N")[..8], "KSP");
        var managed = Path.Combine(install, "KSP_x64_Data", "Managed");
        Directory.CreateDirectory(managed);
        var bytes = new byte[] { 0x4d, 0x5a, 1, 2, 3 };
        File.WriteAllBytes(Path.Combine(managed, "Assembly-CSharp.dll"), bytes);
        using var _ = ModWriteOverlay.Restoring();
        var savedInstall = GameHooks.InstallRoot;
        try
        {
            GameHooks.InstallRoot = install + Path.DirectorySeparatorChar;
            ModWriteOverlay.ProtectHarnessInstall(install);

            var location = StandInAssemblyLocation.Location(typeof(KSPUtil).Assembly);

            Assert.True(File.Exists(location), location);
            Assert.False(location.StartsWith(Path.GetFullPath(install), StringComparison.OrdinalIgnoreCase), location);
            Assert.Equal(bytes, File.ReadAllBytes(location));
        }
        finally
        {
            GameHooks.InstallRoot = savedInstall;
            Environment.SetEnvironmentVariable(ModWriteOverlay.CorpusVariable, _savedCorpus);
        }
    }

    [Fact]
    public void Plan_1930_the_map_camera_is_never_null_so_the_node_buttons_can_project_through_it()
    {
        // KerbalAlarmClock's node buttons project a point through PlanetariumCamera.Camera in OnGUI; a null camera threw each frame.
        var camera = PlanetariumCamera.Camera;

        Assert.NotNull(camera);
        Assert.Same(camera, PlanetariumCamera.Camera);
        var screen = camera.WorldToScreenPoint(UnityEngine.Vector3.zero);
        Assert.True(float.IsFinite(screen.x) && float.IsFinite(screen.y));
    }
}
