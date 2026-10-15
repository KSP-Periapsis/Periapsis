// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 260: which craft an orbital spawn uses, over the four combinations of "game dock.craft exists" and "selected craft exists".</summary>
public sealed class OrbitalSpawnCraft260Tests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "periapsis-orbital-" + Guid.NewGuid().ToString("N"));

    public OrbitalSpawnCraft260Tests() => Directory.CreateDirectory(_dir);

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Vab(bool withDock)
    {
        var vab = Path.Combine(_dir, "vab");
        Directory.CreateDirectory(vab);
        if (withDock)
            File.WriteAllText(Path.Combine(vab, "dock.craft"), "ship = Dock");
        return vab;
    }

    private string Selected(bool exists)
    {
        var path = Path.Combine(_dir, "selected.craft");
        if (exists)
            File.WriteAllText(path, "ship = Selected");
        return path;
    }

    [Fact]
    public void Game_dock_and_selected_craft_prefers_the_game_dock()
    {
        var vab = Vab(withDock: true);
        Assert.Equal(Path.Combine(vab, "dock.craft"), OrbitalSpawnCraft.Resolve(vab, Selected(exists: true)));
    }

    [Fact]
    public void Game_dock_only_uses_the_game_dock()
    {
        var vab = Vab(withDock: true);
        Assert.Equal(Path.Combine(vab, "dock.craft"), OrbitalSpawnCraft.Resolve(vab, Selected(exists: false)));
    }

    [Fact]
    public void Selected_only_uses_the_selected_craft()
    {
        var selected = Selected(exists: true);
        Assert.Equal(selected, OrbitalSpawnCraft.Resolve(Vab(withDock: false), selected));
    }

    [Fact]
    public void Neither_is_null()
    {
        Assert.Null(OrbitalSpawnCraft.Resolve(Vab(withDock: false), Selected(exists: false)));
    }

    [Fact]
    public void No_active_game_and_no_selection_is_null_and_no_game_uses_selected()
    {
        Assert.Null(OrbitalSpawnCraft.Resolve(null, null));
        var selected = Selected(exists: true);
        Assert.Equal(selected, OrbitalSpawnCraft.Resolve(null, selected));
    }
}
