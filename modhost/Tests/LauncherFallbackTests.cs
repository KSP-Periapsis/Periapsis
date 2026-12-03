// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using KSP.UI.Screens;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2161: the host's toolbar-button fallback (plan 2024) is given only where a toolbar exists. The main menu has none, so a mod's null button field
/// stays null there (Kopernicus's <c>ToolbarButton.OnDestroy</c> reads <c>ApplicationLauncher.Instance</c> only for a set button). No install is needed.
/// </summary>
[Collection("NativeWorld")]
public sealed class LauncherFallbackTests
{
    private sealed class HoldsButton : MonoBehaviour
    {
        public ApplicationLauncherButton? Button = null; // set by the fallback, through reflection
    }

    private static HoldsButton Make() => new GameObject("holder").AddComponent<HoldsButton>();

    [Fact]
    public void In_the_main_menu_a_null_button_field_stays_null()
    {
        var old = HighLogic.LoadedScene;
        try
        {
            ApplicationLauncher.ResetForHost();
            HighLogic.LoadedScene = GameScenes.MAINMENU;
            var holder = Make();
            NativeModuleProvider.GiveLauncherFallback(holder);
            Assert.Null(holder.Button);
        }
        finally
        {
            HighLogic.LoadedScene = old;
        }
    }

    [Fact]
    public void In_a_scene_with_a_toolbar_a_null_button_field_gets_the_unlisted_host_button()
    {
        var old = HighLogic.LoadedScene;
        try
        {
            ApplicationLauncher.ResetForHost();
            HighLogic.LoadedScene = GameScenes.SPACECENTER;
            var holder = Make();
            NativeModuleProvider.GiveLauncherFallback(holder);
            Assert.NotNull(holder.Button);
            Assert.DoesNotContain(holder.Button, ApplicationLauncher.Instance.Buttons);
        }
        finally
        {
            HighLogic.LoadedScene = old;
        }
    }
}
