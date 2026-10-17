// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 328: a new game has no save point until the hub writes one; the rule the hub entry and the game list use.</summary>
public class NewGameSave328Tests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "periapsis-328-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, true);
    }

    [Fact]
    public void A_created_game_has_no_save_until_the_hub_entry_autosave_writes_one()
    {
        var folder = new GameFolder(_root);
        var slug = folder.CreateGame("test");
        Assert.False(folder.HasSave(slug));
        Assert.NotNull(folder.TryGetGame(slug));

        // The hub entry of a new game: an autosave of the session (skipWhenNoVessels false, so an empty world saves too).
        var session = TestCraftHelper.CreateSession(spawnOnPad: false);
        var result = FlightSaveService.Autosave(folder, slug, createSandboxIfNone: false, skipWhenNoVessels: false, session, null);

        Assert.True(result.Saved);
        Assert.True(folder.HasSave(slug));
        Assert.Equal(GameFolder.PersistentName, Assert.Single(folder.ListSavePoints(slug)).Name);
        Assert.NotNull(folder.ReadSavePointSfs(slug, GameFolder.PersistentName));
    }

    [Fact]
    public void HasSave_is_false_for_a_missing_game_and_a_sidecar_without_its_sfs()
    {
        var folder = new GameFolder(_root);
        Assert.False(folder.HasSave("nothing"));
        var slug = folder.CreateGame("half");
        File.WriteAllText(Path.Combine(folder.GameDirectoryPath(slug), "persistent.meta.json"), "{}");
        Assert.False(folder.HasSave(slug));
    }
}
