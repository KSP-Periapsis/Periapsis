// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Linq;
using Periapsis.ModHost.Native.Gui;
using Periapsis.Sim.World;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2069: a player's move of a window is kept while the window is shown, whether the mod keeps the answer it was given or places its window again on
/// every pass (a Kerbal Engineer editor overlay, locked to the bottom of the screen). A Kerbal Engineer overlay's tab, drawn in its screen layer, moves with
/// its window by the same displacement. Each test uses its own window id: the recorder's state is static.
/// </summary>
[Collection("NativeWorld")]
public sealed class GuiPlayerMoveTests
{
    private static readonly Rect Home = new(330, 599, 175, 121);

    /// <summary>One OnGUI pass of the owner: its screen layer's tab (when given), then its window, as the mod's own code draws them.</summary>
    private static Rect Pass(string owner, int id, Rect windowRect, EventType type, bool withTab = false)
    {
        GuiRecorder.BeginPass(type);
        GuiRecorder.BeginBehaviour(owner);
        if (withTab)
            GUI.Toggle(new Rect(330, 584, 86, 15), true, "VESSEL");
        var answer = GUI.Window(id, windowRect, _ => { }, "");
        GuiRecorder.EndPass();
        return answer;
    }

    private static GuiWindow Window(string owner, int id) =>
        GuiRecorder.LastFrame.Single(w => w.Id == id && w.Owner == owner);

    [Fact]
    public void A_window_the_mod_places_again_on_every_pass_keeps_the_players_move()
    {
        const string owner = "KerbalEngineer.Editor.BuildOverlayVessel";
        const int id = 9101;
        Pass(owner, id, Home, EventType.Repaint);
        GuiRecorder.Move(owner, id, -60f, -40f);
        var moved = Pass(owner, id, Home, EventType.MouseDrag);
        Assert.Equal(270f, moved.x, 0.01f);
        Assert.Equal(559f, moved.y, 0.01f);
        for (var i = 0; i < 3; i++)
        {
            // The mod passes its own bottom-locked rectangle again, not the answer.
            var again = Pass(owner, id, Home, EventType.Repaint);
            Assert.Equal(270f, again.x, 0.01f);
            Assert.Equal(559f, again.y, 0.01f);
        }
    }

    [Fact]
    public void A_players_move_is_not_undone_by_a_mod_that_passes_another_place()
    {
        const string owner = "KerbalEngineer.Editor.BuildOverlayResources";
        const int id = 9105;
        Pass(owner, id, Home, EventType.Repaint);
        GuiRecorder.Move(owner, id, -60f, -40f);
        Pass(owner, id, Home, EventType.MouseDrag);
        // The mod's own rectangle moves to another x on a later pass (seen in the Kerbal Engineer overlay): the player's place stays.
        var away = Pass(owner, id, new Rect(-400, 599, 175, 121), EventType.Repaint);
        Assert.Equal(270f, away.x, 0.01f);
        Assert.Equal(559f, away.y, 0.01f);
    }

    [Fact]
    public void A_window_that_keeps_its_answer_gets_the_move_once()
    {
        const string owner = "Test.Plan2069.KeepsAnswer";
        const int id = 9102;
        Pass(owner, id, Home, EventType.Repaint);
        GuiRecorder.Move(owner, id, -60f, -40f);
        var answer = Pass(owner, id, Home, EventType.MouseDrag);
        Assert.Equal(270f, answer.x, 0.01f);
        Assert.Equal(559f, answer.y, 0.01f);
        for (var i = 0; i < 3; i++)
        {
            // The mod passes back the rectangle it was answered with: the move is already in it.
            var kept = Pass(owner, id, answer, EventType.Repaint);
            Assert.Equal(270f, kept.x, 0.01f);
            Assert.Equal(559f, kept.y, 0.01f);
        }
    }

    /// <summary>The overlay's tab in the last published pass (its screen layer's toggle).</summary>
    private static GuiElement Tab(string owner) =>
        GuiRecorder.LastFrame.Single(w => w.Id == GuiRecorder.ScreenWindowId && w.Owner == owner).Elements.Single(e => e.Kind == GuiElementKind.Toggle);

    [Fact]
    public void An_overlay_tab_sits_on_its_window_top_left_corner_after_a_move()
    {
        const string owner = "KerbalEngineer.Editor.BuildOverlayResources";
        const int id = 9103;
        Pass(owner, id, Home, EventType.Repaint, withTab: true);
        Assert.Equal(330f, Tab(owner).X, 0.01f);
        Assert.Equal(584f, Tab(owner).Y, 0.01f);

        GuiRecorder.Move(owner, id, -60f, -40f);
        Pass(owner, id, Home, EventType.MouseDrag, withTab: true);
        // The window is at (270, 559); its tab is 15 px above its top-left corner, as the mod draws it at home.
        Assert.Equal(270f, Window(owner, id).X, 0.01f);
        Assert.Equal(270f, Tab(owner).X, 0.01f);
        Assert.Equal(544f, Tab(owner).Y, 0.01f);
    }

    [Fact]
    public void A_window_of_another_mod_has_no_overlay_tab_placement()
    {
        const string owner = "Test.Plan2069.OtherMod";
        const int id = 9104;
        Pass(owner, id, Home, EventType.Repaint);
        GuiRecorder.Move(owner, id, -60f, -40f);
        Pass(owner, id, Home, EventType.MouseDrag);
        Assert.Equal(270f, Window(owner, id).X, 0.01f);
        Assert.DoesNotContain(GuiRecorder.LastFrame, w => w.Id == GuiRecorder.ScreenWindowId && w.Owner == owner);
    }

    /// <summary>Plan 2086: a Kerbal Engineer flight window (the top readout stack, the DisplayStack) is movable, and keeps the place the player moved it to.</summary>
    [Fact]
    public void A_Kerbal_Engineer_flight_window_is_movable_and_keeps_the_players_place()
    {
        const string owner = "KerbalEngineer.Flight.Sections.SectionWindow";
        const int id = 9110;
        var top = new Rect(413, 0, 240, 140);
        Pass(owner, id, top, EventType.Repaint);
        Assert.True(GuiWindowModels.Movable(Window(owner, id)));
        GuiRecorder.Move(owner, id, 60f, 200f);
        Pass(owner, id, top, EventType.MouseDrag);
        Assert.Equal(473f, Window(owner, id).X, 0.01f);
        Assert.Equal(200f, Window(owner, id).Y, 0.01f);
        for (var i = 0; i < 3; i++)
        {
            // The mod passes its own top place again: the player's place stays.
            Pass(owner, id, top, EventType.Repaint);
            Assert.Equal(473f, Window(owner, id).X, 0.01f);
            Assert.Equal(200f, Window(owner, id).Y, 0.01f);
        }
    }

    /// <summary>
    /// Plan 2102: the mod saves the rectangle it is answered with as its own window position and passes it back next session, so the answer to a Kerbal
    /// Engineer flight window is the mod's own place, not the player's drag: the window is drawn dragged, the mod's saved place stays at the top.
    /// </summary>
    [Fact]
    public void A_Kerbal_Engineer_flight_window_dragged_is_answered_with_the_mods_own_place_so_it_saves_the_top()
    {
        const string owner = "KerbalEngineer.Flight.Sections.SectionWindow";
        const int id = 9111;
        var saved = new Rect(413, 0, 240, 140); // what the mod keeps and would write to its settings
        saved = Pass(owner, id, saved, EventType.Repaint);
        GuiRecorder.Move(owner, id, 60f, 200f);
        saved = Pass(owner, id, saved, EventType.MouseDrag); // the mod assigns the answer to its own field
        for (var i = 0; i < 3; i++)
            saved = Pass(owner, id, saved, EventType.Repaint);
        Assert.Equal(413f, saved.x, 0.01f);
        Assert.Equal(0f, saved.y, 0.01f);
        Assert.Equal(473f, Window(owner, id).X, 0.01f); // drawn where the player put it
        Assert.Equal(200f, Window(owner, id).Y, 0.01f);
        // A window of another mod is answered with the place it is drawn at (its own save follows the player's move).
        const string other = "SomeMod.Window";
        var home = new Rect(413, 0, 240, 140);
        home = Pass(other, 9112, home, EventType.Repaint);
        GuiRecorder.Move(other, 9112, 60f, 200f);
        home = Pass(other, 9112, home, EventType.MouseDrag);
        Assert.Equal(200f, home.y, 0.01f);
    }

    [Fact]
    public void The_stand_in_and_the_sim_name_the_same_Kerbal_Engineer_flight_owners()
    {
        Assert.Equal(ExternalGuiOwners.KerFlightPrefix, GuiRecorder.KeepsOwnPlaceOwnerPrefix);
    }

    [Fact]
    public void The_stand_in_and_the_sim_name_the_same_Kerbal_Engineer_overlay_owners()
    {
        Assert.Equal(ExternalGuiOwners.KerOverlayPrefix, GuiRecorder.OverlayTabOwnerPrefix);
        Assert.StartsWith(ExternalGuiOwners.KerEditorPrefix, ExternalGuiOwners.KerOverlayPrefix, StringComparison.Ordinal);
    }
}
