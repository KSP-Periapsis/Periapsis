// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using KSP.UI.Screens;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2053: the toolbar stand-in's toggle. A press runs onTrue when the button is off and onFalse when it is on; the mod's own SetTrue and SetFalse
/// set the state; a mod that turns its button off inside its press callback leaves the button off (the stock model), and a press opened window flag
/// (<see cref="ApplicationLauncherButton.PeriapsisOpenedByPress"/>) is cleared by the mod's own SetFalse. No install is needed.
/// </summary>
[Collection("NativeWorld")]
public sealed class ApplicationLauncherToggleTests
{
    public ApplicationLauncherToggleTests() => ApplicationLauncher.ResetForHost();

    private static ApplicationLauncherButton Add(Callback onTrue, Callback? onFalse) =>
        ApplicationLauncher.PeriapsisCurrent.AddModApplication(onTrue, onFalse, null, null, null, null, ApplicationLauncher.AppScenes.ALWAYS, null);

    [Fact]
    public void A_press_turns_the_button_on_and_the_next_one_off_running_each_callback()
    {
        var ons = 0;
        var offs = 0;
        var button = Add(new Callback(() => ons++), new Callback(() => offs++));

        button.Press();
        Assert.True(button.IsOn);
        Assert.Equal(1, ons);
        Assert.Equal(0, offs);

        button.Press();
        Assert.False(button.IsOn);
        Assert.Equal(1, ons);
        Assert.Equal(1, offs);
    }

    [Fact]
    public void A_press_on_a_button_the_mod_turned_off_in_its_own_press_runs_onTrue_again()
    {
        var opens = 0;
        ApplicationLauncherButton? button = null;
        button = Add(new Callback(() =>
        {
            opens++;
            button!.SetFalse(true); // the mod's model: the button is off while its window is open
        }), null);

        button.Press();
        Assert.False(button.IsOn);
        Assert.Equal(1, opens);

        button.Press();
        Assert.Equal(2, opens);
    }

    [Fact]
    public void The_mods_own_SetFalse_clears_the_press_opened_flag()
    {
        var button = Add(new Callback(() => { }), null);
        button.PeriapsisOpenedByPress = true;

        button.SetFalse(false);

        Assert.False(button.PeriapsisOpenedByPress);
        Assert.False(button.IsOn);
    }

    [Fact]
    public void SetTrue_without_a_call_turns_it_on_and_runs_nothing()
    {
        var calls = 0;
        var button = Add(new Callback(() => calls++), null);

        button.SetTrue(false);

        Assert.True(button.IsOn);
        Assert.Equal(0, calls);
    }

    [Fact]
    public void A_press_callback_that_throws_leaves_the_state_it_reached()
    {
        var button = Add(new Callback(() => throw new System.InvalidOperationException("mod")), null);

        Assert.Throws<System.InvalidOperationException>(() => button.Press());
        Assert.True(button.IsOn);
    }
}
