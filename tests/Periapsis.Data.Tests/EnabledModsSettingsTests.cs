// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Settings;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1746: the mods the player left enabled are saved in the settings file and read back at the next start.</summary>
public sealed class EnabledModsSettingsTests
{
    private static string TempSettings() =>
        Path.Combine(TestTemp.Root, "enabled-mods-" + Guid.NewGuid().ToString("N"), "settings.json");

    [Fact]
    public void A_file_with_no_saved_set_reads_as_no_set()
    {
        // The first run: the start loads nothing, so the read answers null and the caller uses the empty set.
        Assert.Null(EnabledModsSettings.Read(GameSettingsFile.Default));
    }

    [Fact]
    public void The_enabled_set_round_trips_through_the_settings_file()
    {
        var path = TempSettings();
        var file = EnabledModsSettings.Write(GameSettingsFile.Default, new ModSet(new[] { "ModB", "ModA" }));

        GameSettingsStore.Save(file, path);
        var read = EnabledModsSettings.Read(GameSettingsStore.Load(path));

        Assert.NotNull(read);
        Assert.Equal(new[] { "ModA", "ModB" }, read!.Folders);
    }

    [Fact]
    public void An_empty_enabled_set_is_saved_and_is_not_the_same_as_no_set()
    {
        // Everything switched off is a choice the player made; it must not read back as "never chosen".
        var path = TempSettings();
        GameSettingsStore.Save(EnabledModsSettings.Write(GameSettingsFile.Default, ModSet.NoneOf), path);

        var read = EnabledModsSettings.Read(GameSettingsStore.Load(path));

        Assert.NotNull(read);
        Assert.Empty(read!.Folders);
    }

    [Fact]
    public void Saving_the_mods_keeps_other_head_sections_and_their_values()
    {
        var path = TempSettings();
        var other = GameSettingsFile.Default.WithHead("othermod", HeadSettings.Empty.With("kept", "yes"));

        GameSettingsStore.Save(EnabledModsSettings.Write(other, new ModSet(new[] { "ModA" })), path);
        var loaded = GameSettingsStore.Load(path);

        Assert.Equal("yes", loaded.HeadSection("othermod")?.Get("kept"));
        Assert.Equal(new[] { "ModA" }, EnabledModsSettings.Read(loaded)!.Folders);
    }

    [Fact]
    public void A_normal_start_enables_the_saved_mods_and_leaves_a_newly_installed_one_off()
    {
        // Plan 1802: saved ModA and ModB; ModNew was installed after the save. Read back from the file, the start set lists ModA and ModB only.
        var path = TempSettings();
        GameSettingsStore.Save(EnabledModsSettings.Write(GameSettingsFile.Default, new ModSet(new[] { "ModA", "ModB" })), path);
        var installed = new[] { "ModA", "ModB", "ModNew" };

        var start = EnabledModsSettings.StartSet(GameSettingsStore.Load(path));

        Assert.Equal(new[] { "ModA", "ModB" }, installed.Where(start.Includes).ToArray());
    }

    [Fact]
    public void A_start_with_no_saved_set_enables_no_installed_mod()
    {
        // Plan 1802: the first run (no key in the file) starts with every installed mod off.
        var installed = new[] { "ModA", "ModB" };

        var start = EnabledModsSettings.StartSet(GameSettingsFile.Default);

        Assert.Empty(installed.Where(start.Includes));
    }

    [Fact]
    public void A_mod_missing_from_the_saved_set_is_disabled_and_stock_folders_never_enter_it()
    {
        // A mod installed since the save is not in the set, so it is not read: it starts disabled.
        var path = TempSettings();
        GameSettingsStore.Save(EnabledModsSettings.Write(GameSettingsFile.Default, new ModSet(new[] { "Squad", "ModA" })), path);

        var read = EnabledModsSettings.Read(GameSettingsStore.Load(path))!;

        Assert.Equal(new[] { "ModA" }, read.Folders);
        Assert.False(read.Includes("ModNew"));
        Assert.True(read.Includes("Squad"));
    }
}
