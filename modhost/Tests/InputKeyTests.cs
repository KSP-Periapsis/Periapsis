// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Settings;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2119 (slice 2): the stand-in <c>Input</c> reports the player's keyboard as the head forwards it. KIS reads its keys by name (its settings file's
/// <c>tab</c>, <c>g</c>, <c>Alpha1</c>) through <c>Input.GetKeyDown(string)</c> and the editor rotation keys through the game's key bindings; the edges last until
/// the engine's tick has seen them, so a tap between two physics ticks is not lost.
/// </summary>
[Collection("NativeWorld")]
public sealed class InputKeyTests
{
    /// <summary>The process-wide state the tests change (the held keys, the mouse, the game's editor key bindings), put back when the test ends.</summary>
    private sealed class InputScope : IDisposable
    {
        private readonly KeyCode[] _editor =
        {
            GameSettings.Editor_pitchUp.primary.code, GameSettings.Editor_pitchDown.primary.code, GameSettings.Editor_yawLeft.primary.code, GameSettings.Editor_yawRight.primary.code,
            GameSettings.Editor_rollLeft.primary.code, GameSettings.Editor_rollRight.primary.code, GameSettings.Editor_resetRotation.primary.code, GameSettings.Editor_toggleSymMethod.primary.code,
        };

        public InputScope() => Input.PeriapsisResetInput();

        public void Dispose()
        {
            Input.PeriapsisResetInput();
            GameSettings.Editor_pitchUp.primary.code = _editor[0];
            GameSettings.Editor_pitchDown.primary.code = _editor[1];
            GameSettings.Editor_yawLeft.primary.code = _editor[2];
            GameSettings.Editor_yawRight.primary.code = _editor[3];
            GameSettings.Editor_rollLeft.primary.code = _editor[4];
            GameSettings.Editor_rollRight.primary.code = _editor[5];
            GameSettings.Editor_resetRotation.primary.code = _editor[6];
            GameSettings.Editor_toggleSymMethod.primary.code = _editor[7];
        }
    }

    [Theory]
    [InlineData("tab", KeyCode.Tab)]
    [InlineData("TAB", KeyCode.Tab)]
    [InlineData("g", KeyCode.G)]
    [InlineData("G", KeyCode.G)]
    [InlineData("x", KeyCode.X)]
    [InlineData("Alpha1", KeyCode.Alpha1)]
    [InlineData("alpha8", KeyCode.Alpha8)]
    [InlineData("1", KeyCode.Alpha1)]
    [InlineData("left shift", KeyCode.LeftShift)]
    [InlineData("LeftShift", KeyCode.LeftShift)]
    [InlineData("return", KeyCode.Return)]
    [InlineData("escape", KeyCode.Escape)]
    [InlineData("space", KeyCode.Space)]
    [InlineData("page up", KeyCode.PageUp)]
    [InlineData("up", KeyCode.UpArrow)]
    [InlineData("f5", KeyCode.F5)]
    [InlineData("[1]", KeyCode.Keypad1)]
    [InlineData("mouse0", KeyCode.Mouse0)]
    [InlineData("mouse 1", KeyCode.Mouse1)]
    [InlineData(",", KeyCode.Comma)]
    [InlineData("", KeyCode.None)]
    [InlineData("no such key", KeyCode.None)]
    public void A_key_name_is_the_key_the_engine_means(string name, KeyCode expected) => Assert.Equal(expected, Input.KeyFromName(name));

    [Fact]
    public void Every_neutral_key_name_the_head_can_send_is_a_key_and_comes_back_by_its_name()
    {
        foreach (var name in KeyNameCatalog.All)
        {
            var code = Input.KeyFromNeutral(name);
            Assert.True(code != KeyCode.None, name + " has no key");
            Assert.Equal(name, Input.KeyToNeutral(code));
        }
    }

    [Fact]
    public void A_forwarded_key_is_down_with_one_down_edge_and_an_up_edge_at_its_release()
    {
        using var scope = new InputScope();
        Assert.False(Input.GetKey(KeyCode.Tab));
        Input.PeriapsisKeys(new[] { KeyCode.Tab, KeyCode.G });
        Assert.True(Input.GetKeyDown(KeyCode.Tab));
        Assert.True(Input.GetKeyDown("tab"));
        Assert.True(Input.GetKey("G"));
        Assert.False(Input.GetKeyUp(KeyCode.Tab));
        // The same keys sent again are not a new press, and the edge stays until the tick has seen it.
        Input.PeriapsisKeys(new[] { KeyCode.Tab, KeyCode.G });
        Assert.True(Input.GetKeyDown(KeyCode.Tab));
        Input.PeriapsisEndFrame();
        Assert.False(Input.GetKeyDown(KeyCode.Tab));
        Assert.True(Input.GetKey(KeyCode.Tab));
        Input.PeriapsisKeys(new[] { KeyCode.G });
        Assert.False(Input.GetKey(KeyCode.Tab));
        Assert.True(Input.GetKeyUp(KeyCode.Tab));
        Assert.True(Input.GetKeyUp("tab"));
        Assert.True(Input.GetKey(KeyCode.G));
        Input.PeriapsisEndFrame();
        Assert.False(Input.GetKeyUp(KeyCode.Tab));
    }

    [Fact]
    public void A_tap_between_two_ticks_is_seen_by_the_next_tick_as_a_press_and_a_release()
    {
        using var scope = new InputScope();
        Input.PeriapsisKeys(new[] { KeyCode.X });
        Input.PeriapsisKeys(Array.Empty<KeyCode>());
        Assert.False(Input.GetKey(KeyCode.X));
        Assert.True(Input.GetKeyDown(KeyCode.X));
        Assert.True(Input.GetKeyUp(KeyCode.X));
        Input.PeriapsisEndFrame();
        Assert.False(Input.GetKeyDown(KeyCode.X));
        Assert.False(Input.GetKeyUp(KeyCode.X));
    }

    [Fact]
    public void No_key_is_down_before_anything_is_forwarded_and_an_empty_state_lets_every_key_go()
    {
        using var scope = new InputScope();
        Assert.False(Input.GetKey(KeyCode.W));
        Input.PeriapsisKeys(new[] { KeyCode.W, KeyCode.LeftShift });
        Input.PeriapsisKeys(Array.Empty<KeyCode>());
        Assert.False(Input.GetKey(KeyCode.W));
        Assert.False(Input.GetKey("left shift"));
    }

    [Fact]
    public void The_mouse_keys_are_the_mouse_buttons_and_a_forwarded_mouse_key_is_not_a_keyboard_key()
    {
        using var scope = new InputScope();
        Input.PeriapsisMouse(0, true, 10f, 20f);
        Assert.True(Input.GetKey(KeyCode.Mouse0));
        Assert.True(Input.GetKey("mouse 0"));
        Assert.True(Input.GetKeyDown(KeyCode.Mouse0));
        Input.PeriapsisKeys(new[] { KeyCode.Mouse1 });
        Assert.False(Input.GetKey(KeyCode.Mouse1));
    }

    [Fact]
    public void The_editor_rotation_bindings_are_the_games_defaults_read_from_the_forwarded_keys()
    {
        using var scope = new InputScope();
        Assert.False(GameSettings.Editor_yawLeft.GetKey());
        Input.PeriapsisKeys(new[] { KeyCode.A, KeyCode.Q });
        Assert.True(GameSettings.Editor_yawLeft.GetKeyDown());
        Assert.True(GameSettings.Editor_rollLeft.GetKey());
        Assert.False(GameSettings.Editor_yawRight.GetKey());
        Assert.False(GameSettings.Editor_pitchUp.GetKey());
        Assert.Equal("A", GameSettings.Editor_yawLeft.name);
    }

    [Fact]
    public void The_players_editor_keys_replace_the_defaults_and_an_unknown_name_leaves_one_alone()
    {
        using var scope = new InputScope();
        NativeModuleProvider.ApplyEditorKeys(new Dictionary<string, string> { ["yawLeft"] = "J", ["pitchUp"] = "Digit5", ["rollLeft"] = "NoSuchKey" });
        Input.PeriapsisKeys(new[] { KeyCode.J });
        Assert.True(GameSettings.Editor_yawLeft.GetKey());
        Assert.False(GameSettings.Editor_yawRight.GetKey());
        Input.PeriapsisKeys(new[] { KeyCode.Q, KeyCode.Alpha5 });
        Assert.True(GameSettings.Editor_rollLeft.GetKey());
        Assert.True(GameSettings.Editor_pitchUp.GetKey());
    }

    private static IReadOnlyList<ConfigPair> Pairs(params (string, string)[] pairs) => pairs.Select(p => new ConfigPair(p.Item1, p.Item2)).ToList();

    private static IReadOnlyList<ConfigPair>? InstallSettings(string node) => node switch
    {
        "Global" => Pairs(("hideHintKey", "G"), ("slotHotkeysEnabled", "true"), ("slotHotkey1", "Alpha1"), ("slotHotkey2", "Alpha2"), ("slotHotkey3", "Alpha3"), ("slotHotkey4", "Alpha4"),
            ("slotHotkey5", "Alpha5"), ("slotHotkey6", "Alpha6"), ("slotHotkey7", "Alpha7"), ("slotHotkey8", "Alpha8")),
        "EvaInventory" => Pairs(("inventoryKey", "tab"), ("rightHandKey", "x"), ("helmetKey", "")),
        "EvaPickup" => Pairs(("grabKey", "g"), ("attachKey", "h"), ("redockKey", "y")),
        _ => null,
    };

    [Fact]
    public void Kis_keys_for_a_person_outside_are_the_settings_files_as_neutral_names()
    {
        var uses = NativeModuleProvider.KisKeyUses(InstallSettings);
        var names = uses.Select(u => u.KeyName).ToArray();
        Assert.Equal(new[] { "Tab", "X", "G", "H", "Y", "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8" }, names);
        Assert.All(uses, u => Assert.Equal("KIS", u.Owner));
        Assert.Contains("backpack", uses[0].Action, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Kis_keys_without_a_settings_file_are_its_defaults_and_a_disabled_hotkey_row_is_left_out()
    {
        var defaults = NativeModuleProvider.KisKeyUses(_ => null).Select(u => u.KeyName).ToArray();
        Assert.Equal(new[] { "Tab", "X", "G", "H", "Y", "Digit1", "Digit2", "Digit3", "Digit4", "Digit5", "Digit6", "Digit7", "Digit8", "Digit9" }, defaults);
        var moved = NativeModuleProvider.KisKeyUses(node => node switch
        {
            "Global" => Pairs(("slotHotkey1", "F"), ("slotHotkey2", "None")),
            "EvaInventory" => Pairs(("inventoryKey", "left shift")),
            _ => null,
        }).Select(u => u.KeyName).ToArray();
        // The inventory key moved, the pickup keys are the defaults, slot 1 moved and slot 2 is unbound.
        Assert.Equal(new[] { "LeftShift", "X", "G", "H", "Y", "F" }, moved);
        var off = NativeModuleProvider.KisKeyUses(node => node == "Global" ? Pairs(("slotHotkeysEnabled", "false")) : null).Select(u => u.KeyName).ToArray();
        Assert.Equal(new[] { "Tab", "X", "G", "H", "Y" }, off);
    }
}
