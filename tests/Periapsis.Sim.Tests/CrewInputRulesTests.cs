// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 285: the crew keys, the person's own controls, the camera rule on a control switch and the figure look, with the expected values written out by hand
/// (the same rules the Unity host used to hold, now shared with the Godot head).
/// </summary>
public class CrewInputRulesTests
{
    private const double Eps = 1e-12;

    [Fact]
    public void Ground_forward_is_the_nose_down_key_and_turn_is_the_yaw_keys()
    {
        var walk = CrewInputRules.EvaInputFor(new CrewKeyFrame { PitchNoseDownHeld = true, YawPositiveHeld = true }, holdingLadder: false, onGround: true);
        Assert.Equal(1.0, walk.Forward, Eps);
        Assert.Equal(1.0, walk.Turn, Eps);
        Assert.Equal(0.0, walk.Right, Eps);

        var back = CrewInputRules.EvaInputFor(new CrewKeyFrame { PitchNoseUpHeld = true, YawNegativeHeld = true }, false, true);
        Assert.Equal(-1.0, back.Forward, Eps);
        Assert.Equal(-1.0, back.Turn, Eps);
    }

    [Fact]
    public void Ground_up_key_jumps_but_the_down_key_does_nothing()
    {
        Assert.Equal(1.0, CrewInputRules.EvaInputFor(new CrewKeyFrame { ThrottleUpHeld = true }, false, true).Up, Eps);
        Assert.Equal(0.0, CrewInputRules.EvaInputFor(new CrewKeyFrame { ThrottleDownHeld = true }, false, true).Up, Eps);
    }

    [Fact]
    public void Ladder_climbs_with_forward_and_ignores_turn()
    {
        var climb = CrewInputRules.EvaInputFor(new CrewKeyFrame { PitchNoseDownHeld = true, YawPositiveHeld = true, ThrottleUpHeld = true }, holdingLadder: true, onGround: true);
        Assert.Equal(1.0, climb.Forward, Eps);
        Assert.Equal(0.0, climb.Turn, Eps);
        Assert.Equal(1.0, climb.Up, Eps);
    }

    [Fact]
    public void Free_flight_translates_with_the_wasd_and_shift_ctrl_axes_and_rotates_with_the_ijkl_and_qe_axes()
    {
        var fly = CrewInputRules.EvaInputFor(new CrewKeyFrame
        {
            PitchNoseDownHeld = true,
            YawNegativeHeld = true,
            ThrottleDownHeld = true,
            TranslateUpPositiveHeld = true,
            TranslateRightNegativeHeld = true,
            RollPositiveHeld = true,
        }, holdingLadder: false, onGround: false);
        Assert.Equal(1.0, fly.Forward, Eps);
        Assert.Equal(-1.0, fly.Right, Eps);
        Assert.Equal(-1.0, fly.Up, Eps);
        Assert.Equal(1.0, fly.Pitch, Eps);
        Assert.Equal(-1.0, fly.Turn, Eps);
        Assert.Equal(1.0, fly.Roll, Eps);
    }

    [Fact]
    public void Opposite_keys_on_one_axis_cancel()
    {
        var fly = CrewInputRules.EvaInputFor(new CrewKeyFrame { PitchNoseDownHeld = true, PitchNoseUpHeld = true, RollPositiveHeld = true, RollNegativeHeld = true }, false, false);
        Assert.Equal(0.0, fly.Forward, Eps);
        Assert.Equal(0.0, fly.Roll, Eps);
    }

    [Fact]
    public void Go_outside_then_board_through_the_keys_blocks_the_craft_controls_only_while_outside()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var aboard = CrewInputRules.Apply(session, new CrewKeyFrame(), null);
        Assert.False(aboard.BlockCraftControls);

        var out1 = CrewInputRules.Apply(session, new CrewKeyFrame { GoOutsidePressed = true }, null);
        Assert.True(out1.BlockCraftControls); // the frame that went outside is already the person's
        Assert.Equal(VesselKind.Eva, session.PrimaryKind);
        Assert.Empty(out1.Messages);

        var walking = CrewInputRules.Apply(session, new CrewKeyFrame { PitchNoseDownHeld = true }, null);
        Assert.True(walking.BlockCraftControls);

        var back = CrewInputRules.Apply(session, new CrewKeyFrame { BoardPressed = true }, null);
        Assert.True(back.BlockCraftControls);
        Assert.Equal(VesselKind.Craft, session.PrimaryKind);
    }

    [Fact]
    public void Flags_are_numbered_from_the_flags_already_planted()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        Assert.Equal("Flag 1", CrewInputRules.NextFlagName(session));
    }

    [Fact]
    public void Camera_goes_close_for_a_person_and_far_when_control_returns_to_the_craft()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var rules = new CameraSwitchRules();
        Assert.Equal(CameraRetarget.None, rules.Observe(session)); // the first look only takes note
        Assert.Equal(CameraRetarget.None, rules.Observe(session));

        Assert.Null(session.GoEva(CrewInputRules.FirstCrewName(session)!));
        Assert.Equal(CameraRetarget.FocusPerson, rules.Observe(session));
        Assert.Equal(CameraRetarget.None, rules.Observe(session));

        Assert.Null(session.Board());
        Assert.Equal(CameraRetarget.FocusCraft, rules.Observe(session));
        Assert.Equal(6.0, CameraSwitchRules.EvaCameraMetres, Eps);
        Assert.Equal(25.0, CameraSwitchRules.CraftCameraMetres, Eps);
    }

    [Fact]
    public void Figures_are_built_from_hand_values()
    {
        var person = CrewFigureRules.Person(CrewFigureRules.RoleColour("Engineer"));
        Assert.Equal(4, person.Count);
        // The body's centre is 0.35 below the person's centre of mass by 0.45 up from the feet: 0.10 above it.
        Assert.Equal(0.10, person[0].Y, 1e-9);
        // Helmet: 1.05 above the feet, so 0.70 above the centre.
        Assert.Equal(0.70, person[1].Y, 1e-9);
        // The backpack sits behind (negative facing), the visor in front.
        Assert.True(person[3].Z < 0 && person[2].Z > 0);
        Assert.Equal(new FigureColour(0.95, 0.65, 0.15), person[0].Colour);
        Assert.Equal(new FigureColour(0.2, 0.45, 0.95), CrewFigureRules.RoleColour("Pilot"));
        Assert.Equal(3, CrewFigureRules.Flag().Count);
        Assert.True(CrewFigureRules.IsCrewOrFlagPart("kerbalEVA"));
        Assert.True(CrewFigureRules.IsCrewOrFlagPart("flag"));
        Assert.False(CrewFigureRules.IsCrewOrFlagPart("mk1pod"));
    }

    [Fact]
    public void Crew_panel_lists_the_people_aboard_then_the_person_outside()
    {
        var session = EvaSessionTests.CreatePodOnTheGround();
        var aboard = CrewPanelModel.Build(session, "O");
        Assert.Equal(CrewPanelMode.Aboard, aboard.Mode);
        Assert.Single(aboard.Rows);
        Assert.Equal("O: first one outside", aboard.Header);
        Assert.Equal("1 crew", aboard.Badge);
        Assert.Equal("Pilot", aboard.Rows[0].Role);

        var name = CrewInputRules.FirstCrewName(session)!;
        Assert.Null(session.GoEva(name));
        var outside = CrewPanelModel.Build(session, "O");
        Assert.Equal(CrewPanelMode.Outside, outside.Mode);
        Assert.Equal("Outside: " + name, outside.Header);
        Assert.Equal(name.Split(' ')[0], outside.Badge);
        Assert.NotEqual(aboard.Signature, outside.Signature);
    }
}
