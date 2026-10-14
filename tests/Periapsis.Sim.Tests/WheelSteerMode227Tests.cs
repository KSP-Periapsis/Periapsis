// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Xunit;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 227: a steerable wheel steers <c>Auto</c> (by position and the part's flag), <c>Normal</c>, <c>Inverted</c> or <c>Off</c>;
/// the choice is saved with the craft and with flight saves and is offered as a part action.
/// </summary>
public class WheelSteerMode227Tests
{
    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Nose = "test.noseGear_2", Main = "test.mainGear_3", Leg = "test.leg_4";

    private const string PartsText = """
        PART
        {
            name = test.pod
            title = Pod
            category = Pods
            mass = 1
        }
        PART
        {
            name = test.noseGear
            title = Steerable Gear
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = FREE
                radius = 0.2
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.2
            }
            MODULE
            {
                name = ModuleWheelSteering
                steeringRange = 20
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        PART
        {
            name = test.fixedGear
            title = Fixed Gear
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = FREE
                radius = 0.2
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.2
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        PART
        {
            name = test.leg
            title = Leg
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = LEG
                radius = 0.1
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.3
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        """;

    private static PartCatalogue Catalogue => PartCatalogue.FromText(PartsText);

    private static WheelSpec Spec(string partName)
    {
        Assert.True(Catalogue.TryGet(partName, out var def));
        Assert.True(WheelPartData.TryParseWheel(def!, out var spec));
        return spec;
    }

    private static ContactElement Element(WheelSteerMode mode, double footAlongNose, bool autoAdjust = false) =>
        ContactElement.FromSpec("w", Spec("test.noseGear") with { AutoSteeringAdjust = autoAdjust },
            new Vec3(0, 0, footAlongNose), -Vec3.UnitY, Vec3.UnitZ, 1000.0, mode);

    // --- Rule ---

    [Theory]
    [InlineData(2.0, false, 1.0)]
    [InlineData(2.0, true, 1.0)]
    [InlineData(-2.0, true, -1.0)]
    [InlineData(-2.0, false, 0.0)]
    public void Auto_steers_ahead_of_the_centre_of_mass_and_behind_it_only_with_autoSteeringAdjust(double foot, bool adjust, double sign)
    {
        Assert.Equal(sign, Element(WheelSteerMode.Auto, foot, adjust).SteerSign);
    }

    [Theory]
    [InlineData(-2.0, false)]
    [InlineData(-2.0, true)]
    [InlineData(2.0, false)]
    [InlineData(2.0, true)]
    public void Normal_Inverted_and_Off_override_the_position_and_the_part_flag(double foot, bool adjust)
    {
        Assert.Equal(1.0, Element(WheelSteerMode.Normal, foot, adjust).SteerSign);
        Assert.Equal(-1.0, Element(WheelSteerMode.Inverted, foot, adjust).SteerSign);
        Assert.Equal(0.0, Element(WheelSteerMode.Off, foot, adjust).SteerSign);
    }

    [Theory]
    [InlineData(-6.5, false, 1.0)]   // nose gear: the nose is body -Y, so a foot at y = -6.5 is 6.5 m ahead
    [InlineData(0.18, false, 0.0)]   // main gear just aft of the CoM (z = -1.33 is its height, not its position)
    [InlineData(0.18, true, -1.0)]
    public void An_SPH_plane_decides_ahead_and_behind_along_the_control_frame_nose_not_body_Z(double y, bool adjust, double sign)
    {
        var nose = new Vec3(0, -1, 0);
        var spec = Spec("test.noseGear") with { AutoSteeringAdjust = adjust };
        var e = ContactElement.FromSpec("w", spec, new Vec3(0.5, y, -1.35), new Vec3(0, 0, -1), new Vec3(0, -1, 0), 1000.0,
            WheelSteerMode.Auto, nose);
        Assert.Equal(sign, e.SteerSign);
        // Measured along body +Z, as before, every one of these feet is "behind".
        Assert.Equal(adjust ? -1.0 : 0.0, ContactElement.FromSpec("w", spec, new Vec3(0.5, y, -1.35), new Vec3(0, 0, -1),
            new Vec3(0, -1, 0), 1000.0).SteerSign);
    }

    [Fact]
    public void FootAlongNose_follows_the_given_nose_axis()
    {
        // Assembly +Z maps to body -Y: a part 3 m out along assembly +Z is 3 m ahead of an SPH plane's CoM.
        Assert.Equal(3.0, WheelSteering.FootAlongNose(new Vec3(0, 0, 3), Vec3.Zero, new Vec3(0, -1, 0)), 9);
        Assert.Equal(-3.0, WheelSteering.FootAlongNose(new Vec3(0, 0, -3), Vec3.Zero, new Vec3(0, -1, 0)), 9);
    }

    [Fact]
    public void Reference_is_the_wheelbase_midpoint_and_a_single_axle_counts_as_all_ahead()
    {
        Assert.Equal(3.16, WheelSteering.Reference(new[] { 6.5, -0.18, 0.1 }), 9);
        // One axle (a spread under 0.1 m): the reference sits below every wheel, so all are ahead.
        var axle = new[] { 1.0, 1.05, 1.02 };
        var reference = WheelSteering.Reference(axle);
        foreach (var f in axle)
            Assert.Equal(1.0, WheelSteering.Resolve(WheelSteerMode.Auto, f, false, reference));
        Assert.Equal(0.0, WheelSteering.Reference(Array.Empty<double>()));
    }

    [Theory]
    [InlineData(-0.18)]  // mains 0.18 m aft of the CoM
    [InlineData(0.10)]   // fuel burned, the CoM slid aft: the mains are now 0.10 m ahead of it
    public void Mains_next_to_the_CoM_stay_behind_the_wheelbase_midpoint(double mainFoot)
    {
        var nose = new Vec3(0, -1, 0);
        var feet = new[] { 6.5, mainFoot, mainFoot };
        var reference = WheelSteering.Reference(feet);
        var spec = Spec("test.noseGear");
        ContactElement At(double y, bool adjust) => ContactElement.FromSpec("w", spec with { AutoSteeringAdjust = adjust },
            new Vec3(0.5, -y, -1.35), new Vec3(0, 0, -1), new Vec3(0, -1, 0), 1000.0, WheelSteerMode.Auto, nose, reference);
        Assert.Equal(1.0, At(6.5, false).SteerSign);
        Assert.Equal(0.0, At(mainFoot, false).SteerSign);
        Assert.Equal(-1.0, At(mainFoot, true).SteerSign);
    }

    [Fact]
    public void Only_a_wheel_with_a_steering_range_is_steerable()
    {
        Assert.True(WheelSteering.IsSteerable(Spec("test.noseGear")));
        Assert.False(WheelSteering.IsSteerable(Spec("test.fixedGear")));
        Assert.False(WheelSteering.IsSteerable(Spec("test.leg")));
    }

    [Fact]
    public void The_cycle_is_Auto_Normal_Inverted_Off_and_names_parse_back()
    {
        var m = WheelSteerMode.Auto;
        var seen = new List<WheelSteerMode>();
        for (var i = 0; i < 5; i++)
        {
            m = WheelSteering.Next(m);
            seen.Add(m);
        }
        Assert.Equal(new[] { WheelSteerMode.Normal, WheelSteerMode.Inverted, WheelSteerMode.Off, WheelSteerMode.Auto, WheelSteerMode.Normal }, seen);
        Assert.Equal(WheelSteerMode.Off, WheelSteering.Parse("off"));
        Assert.Equal(WheelSteerMode.Inverted, WheelSteering.Parse(" inverted "));
        Assert.Null(WheelSteering.Parse("sideways"));
        Assert.Null(WheelSteering.Parse("7"));
        Assert.Equal(WheelSteerMode.Auto, WheelSteering.Lookup(null, "x"));
    }

    // --- Launch settings ---

    [Fact]
    public void Steer_mode_is_part_of_launch_settings_equality_and_emptiness()
    {
        var auto = new PartLaunchSettings();
        var inverted = new PartLaunchSettings().WithSteerMode(WheelSteerMode.Inverted);
        Assert.True(auto.IsEmpty);
        Assert.False(inverted.IsEmpty);
        Assert.NotEqual(auto, inverted);
        Assert.NotEqual(auto.GetHashCode(), inverted.GetHashCode());
        Assert.Equal(inverted, new PartLaunchSettings().WithSteerMode(WheelSteerMode.Inverted));
        Assert.True(inverted.WithSteerMode(WheelSteerMode.Auto).IsEmpty);
    }

    // --- Craft file ---

    private static EditorAssemblyDraftCraftLoader.LoadResult.Success RoundTrip(EditorAssemblyDraft draft, out string text)
    {
        var doc = EditorAssemblyDraftCraftWriter.Write(draft, Catalogue, "Test");
        text = ConfigWriter.WriteToString(doc.ToConfigFile());
        return Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(
            EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), Catalogue));
    }

    [Theory]
    [InlineData(WheelSteerMode.Normal)]
    [InlineData(WheelSteerMode.Inverted)]
    [InlineData(WheelSteerMode.Off)]
    public void A_set_mode_survives_craft_write_and_read(WheelSteerMode mode)
    {
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("test.noseGear", massTonnes: 0.05);
        draft.SetLaunchSettings(id, new PartLaunchSettings().WithSteerMode(mode));

        var loaded = RoundTrip(draft, out var text);

        Assert.Contains("steeringMode = " + mode, text);
        var entry = Assert.Single(loaded.Draft.Entries);
        Assert.Equal(mode, entry.LaunchSettings!.Value.SteerMode);
        var read = CraftDeployStates.ReadWheelSteerModes(CraftDocument.Parse(text));
        Assert.Equal(mode.ToString(), Assert.Single(read).Value);
    }

    [Fact]
    public void Auto_writes_nothing_and_reads_back_as_Auto()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("test.noseGear", massTonnes: 0.05);

        var loaded = RoundTrip(draft, out var text);

        Assert.DoesNotContain("steeringMode", text);
        Assert.DoesNotContain("ModuleWheelSteering", text);
        var entry = Assert.Single(loaded.Draft.Entries);
        Assert.True(entry.LaunchSettings is null || entry.LaunchSettings.Value.SteerMode == WheelSteerMode.Auto);
        Assert.Empty(CraftDeployStates.ReadWheelSteerModes(CraftDocument.Parse(text)));
    }

    [Fact]
    public void A_wheel_that_cannot_steer_never_writes_the_key()
    {
        var draft = new EditorAssemblyDraft();
        var fixedId = draft.PlaceRoot("test.fixedGear", massTonnes: 0.05);
        draft.SetLaunchSettings(fixedId, new PartLaunchSettings().WithSteerMode(WheelSteerMode.Inverted));

        RoundTrip(draft, out var text);

        Assert.DoesNotContain("steeringMode", text);
    }

    // --- Session: launch, flight save, action ---

    private static string CraftText(string noseModule = "") =>
        "ship = T\nversion = periapsis-test\ntype = SPH\n"
        + "\nPART\n{\npart = test.pod_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = test.noseGear_2\nlink = test.mainGear_3\nlink = test.leg_4\n}\n"
        + "\nPART\n{\npart = test.noseGear_2\npos = 0,2,0\nrot = 0,0,0,1\n" + noseModule + "}\n"
        + "\nPART\n{\npart = test.mainGear_3\npos = 0,-2,0\nrot = 0,0,0,1\n}\n"
        + "\nPART\n{\npart = test.leg_4\npos = 1,0,0\nrot = 0,0,0,1\n}\n";

    private const string Inverted = "MODULE\n{\nname = ModuleWheelSteering\nsteeringMode = Inverted\n}\n";

    /// <summary>The fixture plus a steerable main gear (the part-only tests use the fixed one).</summary>
    private const string MainGearPart = """
        PART
        {
            name = test.mainGear
            title = Main Gear
            category = Ground
            mass = 0.05
            MODULE
            {
                name = ModuleWheelBase
                wheelType = FREE
                radius = 0.2
            }
            MODULE
            {
                name = ModuleWheelSuspension
                suspensionDistance = 0.2
            }
            MODULE
            {
                name = ModuleWheelSteering
                steeringRange = 5
            }
            MODULE
            {
                name = ModuleWheelDeployment
            }
        }
        """;

    private static DemoFreePlaySession Session(string craftText)
    {
        var parts = PartsText + Environment.NewLine + MainGearPart;
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-227-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "steer227.craft");
        File.WriteAllText(craftPath, craftText);
        return DemoFreePlaySession.Create(
            bodyId: 2,
            altitudeAboveSurface: 200_000,
            bodiesConfigText: TestCraftHelper.TestBodiesText,
            spawnOnPad: false,
            elevationSampler: null,
            externalCraftPath: craftPath,
            externalPartCatalogue: PartCatalogue.FromText(parts),
            externalResourceDensities: new Dictionary<string, double>(StringComparer.Ordinal),
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
    }

    [Fact]
    public void The_craft_value_reaches_the_world_and_a_flight_save_keeps_it()
    {
        var s = Session(CraftText(Inverted));
        Assert.Equal(WheelSteerMode.Inverted, s.WheelSteerModeOf(P, Nose));
        Assert.Equal(WheelSteerMode.Auto, s.WheelSteerModeOf(P, Main));

        var loaded = SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies).Vessels[P].WheelSteerModes!;
        Assert.Equal("Inverted", Assert.Single(loaded).Value);
        Assert.Equal(Nose, loaded.Keys.Single());

        s.World.SetWheelSteerModes(P, null);
        Assert.Null(SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies).Vessels[P].WheelSteerModes);
    }

    [Fact]
    public void Only_steerable_wheels_are_offered_the_action_and_it_cycles_with_a_resolved_label()
    {
        var s = Session(CraftText());
        Assert.Equal(new[] { Nose, Main }, s.SteerableWheelIds(P).ToArray());
        Assert.DoesNotContain(s.GetAvailableActions(P, Leg), a => a.ActionId == DemoFreePlaySession.ActionCycleWheelSteering);

        // The pod sits at the origin, the nose gear ahead of it and the main gear behind: Auto splits them.
        Assert.True(s.WheelFootAlongNose(P, Nose) > 0);
        Assert.True(s.WheelFootAlongNose(P, Main) < 0);
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Nose));
        // The fixture's main gear has no autoSteeringAdjust, so behind the CoM Auto leaves it straight.
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, Main));
        Assert.Equal("Steering: Auto (normal)", Action(s, Nose).Label);
        Assert.Equal("Steering: Auto (off)", Action(s, Main).Label);

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionCycleWheelSteering));
        Assert.Equal(WheelSteerMode.Normal, s.WheelSteerModeOf(P, Main));
        Assert.Equal("Steering: Normal", Action(s, Main).Label);
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionCycleWheelSteering));
        Assert.Equal("Steering: Inverted", Action(s, Main).Label);
        Assert.Equal(-1.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionCycleWheelSteering));
        Assert.Equal("Steering: Off", Action(s, Main).Label);
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionCycleWheelSteering));
        Assert.Equal(WheelSteerMode.Auto, s.WheelSteerModeOf(P, Main));
        Assert.Null(s.World.Vessels[P].WheelSteerModes);

        Assert.NotNull(s.ExecuteAction(P, Leg, DemoFreePlaySession.ActionCycleWheelSteering));
    }

    private static PartAction Action(DemoFreePlaySession s, string id) =>
        s.GetAvailableActions(P, id).Single(a => a.ActionId == DemoFreePlaySession.ActionCycleWheelSteering);
}
