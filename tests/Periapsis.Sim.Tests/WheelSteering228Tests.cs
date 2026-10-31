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
/// Plan 228: a steerable wheel's sign comes from the craft's own <c>steeringEnabled</c>, <c>steeringInvert</c> and
/// <c>autoSteeringAdjust</c>; the fields are saved with the craft and with flight saves and are offered as two part actions.
/// </summary>
public class WheelSteering228Tests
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

    private static ContactElement Element(bool enabled, bool invert, double footAlongNose, bool autoAdjust) =>
        ContactElement.FromSpec("w", Spec("test.noseGear"),
            new Vec3(0, 0, footAlongNose), -Vec3.UnitY, Vec3.UnitZ, 1000.0, enabled, invert, autoSteeringAdjust: autoAdjust);

    // --- Rule ---

    [Theory]
    [InlineData(true, false, 2.0, false, 1.0)]
    [InlineData(true, false, -2.0, false, 1.0)]
    [InlineData(true, false, 2.0, true, 1.0)]
    [InlineData(true, false, -2.0, true, -1.0)]
    [InlineData(true, true, 2.0, false, -1.0)]
    [InlineData(true, true, -2.0, false, -1.0)]
    [InlineData(true, true, 2.0, true, -1.0)]
    [InlineData(true, true, -2.0, true, 1.0)]
    [InlineData(false, false, 2.0, true, 0.0)]
    [InlineData(false, true, -2.0, true, 0.0)]
    [InlineData(false, true, 2.0, false, 0.0)]
    public void Rule_table_disabled_is_zero_else_invert_sign_flipped_behind_the_midpoint_with_auto(
        bool enabled, bool invert, double foot, bool auto, double sign)
    {
        Assert.Equal(sign, Element(enabled, invert, foot, auto).SteerSign);
        Assert.Equal(sign, WheelSteering.Resolve(enabled, invert, foot, auto));
    }

    [Theory]
    [InlineData(-6.5, false, 1.0)]   // nose gear: the nose is body -Y, so a foot at y = -6.5 is 6.5 m ahead
    [InlineData(0.18, false, 1.0)]   // main gear just aft of the CoM (z = -1.33 is its height, not its position)
    [InlineData(0.18, true, -1.0)]
    public void An_SPH_plane_decides_ahead_and_behind_along_the_control_frame_nose_not_body_Z(double y, bool adjust, double sign)
    {
        var nose = new Vec3(0, -1, 0);
        var spec = Spec("test.noseGear");
        var e = ContactElement.FromSpec("w", spec, new Vec3(0.5, y, -1.35), new Vec3(0, 0, -1), new Vec3(0, -1, 0), 1000.0,
            true, false, nose, 0.0, adjust);
        Assert.Equal(sign, e.SteerSign);
        // Measured along body +Z, every one of these feet is "behind".
        Assert.Equal(adjust ? -1.0 : 1.0, ContactElement.FromSpec("w", spec, new Vec3(0.5, y, -1.35), new Vec3(0, 0, -1),
            new Vec3(0, -1, 0), 1000.0, autoSteeringAdjust: adjust).SteerSign);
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
            Assert.Equal(1.0, WheelSteering.Resolve(true, false, f, true, reference));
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
        ContactElement At(double y, bool adjust) => ContactElement.FromSpec("w", spec,
            new Vec3(0.5, -y, -1.35), new Vec3(0, 0, -1), new Vec3(0, -1, 0), 1000.0, true, false, nose, reference, adjust);
        Assert.Equal(1.0, At(6.5, true).SteerSign);
        Assert.Equal(1.0, At(mainFoot, false).SteerSign);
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
    public void A_part_config_without_autoSteeringAdjust_defaults_to_True_and_a_stated_False_is_kept()
    {
        Assert.True(Spec("test.noseGear").AutoSteeringAdjust);
        var off = PartCatalogue.FromText(PartsText.Replace("steeringRange = 20", "steeringRange = 20\n autoSteeringAdjust = False"));
        Assert.True(off.TryGet("test.noseGear", out var def));
        Assert.True(WheelPartData.TryParseWheel(def!, out var spec));
        Assert.False(spec.AutoSteeringAdjust);
    }

    // --- Launch settings ---

    [Fact]
    public void Steering_fields_are_part_of_launch_settings_equality_and_emptiness()
    {
        var plain = new PartLaunchSettings();
        var inverted = new PartLaunchSettings().WithSteering(null, true);
        Assert.True(plain.IsEmpty);
        Assert.False(inverted.IsEmpty);
        Assert.NotEqual(plain, inverted);
        Assert.NotEqual(plain.GetHashCode(), inverted.GetHashCode());
        Assert.Equal(inverted, new PartLaunchSettings().WithSteering(null, true));
        Assert.True(inverted.WithSteering(null, null).IsEmpty);
        Assert.False(new PartLaunchSettings().WithSteering(false, null).IsEmpty);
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
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void Set_fields_survive_craft_write_and_read(bool enabled, bool invert)
    {
        var draft = new EditorAssemblyDraft();
        var id = draft.PlaceRoot("test.noseGear", massTonnes: 0.05);
        draft.SetLaunchSettings(id, new PartLaunchSettings().WithSteering(enabled, invert));

        var loaded = RoundTrip(draft, out var text);

        Assert.Contains("steeringEnabled = " + (enabled ? "True" : "False"), text);
        Assert.Contains("steeringInvert = " + (invert ? "True" : "False"), text);
        Assert.Contains("autoSteeringAdjust = True", text);
        Assert.DoesNotContain("steeringMode", text);
        var entry = Assert.Single(loaded.Draft.Entries);
        var settings = entry.LaunchSettings ?? new PartLaunchSettings();
        Assert.Equal(enabled, settings.SteeringEnabled ?? true);
        Assert.Equal(invert, settings.SteeringInvert ?? false);
        var (en, inv, _) = CraftDeployStates.ReadWheelSteering(CraftDocument.Parse(text));
        Assert.Equal(enabled, Assert.Single(en).Value); // plan 808: both True and False are kept as stated
        Assert.Equal(enabled, settings.SteeringEnabled);
        Assert.Equal(invert, inv.Count == 1 && inv.Values.Single());
    }

    [Fact]
    public void A_steerable_wheel_always_writes_all_three_fields_and_a_default_wheel_reads_back_empty()
    {
        var draft = new EditorAssemblyDraft();
        draft.PlaceRoot("test.noseGear", massTonnes: 0.05);

        var loaded = RoundTrip(draft, out var text);

        Assert.Contains("ModuleWheelSteering", text);
        Assert.Contains("steeringEnabled = True", text);
        Assert.Contains("steeringInvert = False", text);
        Assert.Contains("autoSteeringAdjust = True", text);
        var entry = Assert.Single(loaded.Draft.Entries);
        var settings = entry.LaunchSettings ?? new PartLaunchSettings();
        Assert.True(settings.SteeringEnabled); // plan 808: the default is written out as an explicit value (a lone wheel is ahead of the wheelbase midpoint)
        Assert.Null(settings.SteeringInvert);
        Assert.Null(settings.AutoSteeringAdjust);
    }

    /// <summary>Plan 808: the editor decides the rear default at placement, the window shows it, the file stores it, and a player's True or False on the rear wheel survives write and read.</summary>
    [Fact]
    public void The_editor_decides_the_rear_default_and_an_enabled_rear_wheel_round_trips()
    {
        var catalogue = PartCatalogue.FromText(PartsText + Environment.NewLine + MainGearPart);
        var draft = new EditorAssemblyDraft { WheelCatalogue = catalogue };
        var pod = draft.PlaceRoot("test.pod", massTonnes: 1.0);
        var nose = Attach(draft, pod, "test.noseGear", new Pose(new Vec3(0, 2, 0), Quat.Identity));
        var main = Attach(draft, pod, "test.mainGear", new Pose(new Vec3(0, -2, 0), Quat.Identity));
        Assert.NotEqual(draft.EffectiveSteeringEnabled(nose), draft.EffectiveSteeringEnabled(main));
        var rear = draft.EffectiveSteeringEnabled(nose) ? main : nose;
        Assert.False(draft.EffectiveSteeringEnabled(rear));
        Assert.Contains("Steering: Disabled", PartWindowModel.BuildEditor(draft, rear, DefOf(catalogue, draft, rear), "g").Actions.Select(a => a.Label));

        // The written file carries the explicit default: the rear wheel False.
        var written = ConfigWriter.WriteToString(EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "T").ToConfigFile());
        Assert.Contains("steeringEnabled = False", written);

        // The player enables it: the window says Enabled, and the file says True and reads back True.
        Assert.Null(PartWindowModel.ApplyEditor(draft, rear, DefOf(catalogue, draft, rear), PartWindowModel.EditorActionSteering));
        Assert.True(draft.EffectiveSteeringEnabled(rear));
        var text = ConfigWriter.WriteToString(EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "T").ToConfigFile());
        var loaded = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), catalogue));
        var rearIndex = draft.Entries.ToList().FindIndex(x => x.EntryId == rear);
        var reloadedRear = loaded.Draft.Entries[rearIndex];
        Assert.True(loaded.Draft.EffectiveSteeringEnabled(reloadedRear.EntryId));
        var (en, _, _) = CraftDeployStates.ReadWheelSteering(CraftDocument.Parse(text));
        Assert.Contains(true, en.Values);
    }

    /// <summary>A craft file with no <c>steeringEnabled</c> key takes the position default.</summary>
    [Fact]
    public void A_craft_without_the_key_takes_the_position_default()
    {
        var catalogue = PartCatalogue.FromText(PartsText + Environment.NewLine + MainGearPart);
        var text = "ship = T\nversion = periapsis-test\ntype = SPH\n"
            + "\nPART\n{\npart = test.pod_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = test.noseGear_2\nlink = test.mainGear_3\n}\n"
            + "\nPART\n{\npart = test.noseGear_2\npos = 0,2,0\nrot = 0,0,0,1\n}\n"
            + "\nPART\n{\npart = test.mainGear_3\npos = 0,-2,0\nrot = 0,0,0,1\n}\n";
        var loaded = Assert.IsType<EditorAssemblyDraftCraftLoader.LoadResult.Success>(EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), catalogue));
        var enabled = loaded.Draft.Entries.Where(e => e.PartName.Contains("Gear")).Select(e => loaded.Draft.EffectiveSteeringEnabled(e.EntryId)).ToList();
        Assert.Equal(1, enabled.Count(x => x));
        Assert.Equal(1, enabled.Count(x => !x));
    }

    private static string Attach(EditorAssemblyDraft draft, string parent, string part, Pose pose)
    {
        var node = new AttachmentNode("node_attach", 0, 0, 0, 0, 1, 0, null);
        return draft.AttachAt(parent, node, part, node, pose, 0.05);
    }

    private static PartDefinition DefOf(PartCatalogue catalogue, EditorAssemblyDraft draft, string entryId)
    {
        Assert.True(catalogue.TryGet(draft.Entries.Single(e => e.EntryId == entryId).PartName, out var def));
        return def!;
    }

    [Fact]
    public void A_wheel_that_cannot_steer_never_writes_the_module()
    {
        var draft = new EditorAssemblyDraft();
        var fixedId = draft.PlaceRoot("test.fixedGear", massTonnes: 0.05);
        draft.SetLaunchSettings(fixedId, new PartLaunchSettings().WithSteering(false, true));

        RoundTrip(draft, out var text);

        Assert.DoesNotContain("ModuleWheelSteering", text);
    }

    // --- Session: launch, flight save, action ---

    private static string Steer(bool enabled, bool invert, string? auto = null) =>
        "MODULE\n{\nname = ModuleWheelSteering\n" + (auto is null ? "" : "autoSteeringAdjust = " + auto + "\n")
        + "steeringEnabled = " + (enabled ? "True" : "False") + "\nsteeringInvert = " + (invert ? "True" : "False") + "\n}\n";

    private static string CraftText(string noseModule = "", string mainModule = "") =>
        "ship = T\nversion = periapsis-test\ntype = SPH\n"
        + "\nPART\n{\npart = test.pod_1\npos = 0,0,0\nrot = 0,0,0,1\nlink = test.noseGear_2\nlink = test.mainGear_3\nlink = test.leg_4\n}\n"
        + "\nPART\n{\npart = test.noseGear_2\npos = 0,2,0\nrot = 0,0,0,1\n" + noseModule + "}\n"
        + "\nPART\n{\npart = test.mainGear_3\npos = 0,-2,0\nrot = 0,0,0,1\n" + mainModule + "}\n"
        + "\nPART\n{\npart = test.leg_4\npos = 1,0,0\nrot = 0,0,0,1\n}\n";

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
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-228-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var craftPath = Path.Combine(dir, "steer228.craft");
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
    public void The_craft_values_reach_the_world_and_a_flight_save_keeps_them()
    {
        var s = Session(CraftText(Steer(true, true, "False"), Steer(false, false)));
        Assert.True(s.WheelSteeringInverted(P, Nose));
        Assert.True(s.WheelSteeringEnabled(P, Nose));
        Assert.False(s.WheelAutoSteeringAdjust(P, Nose));
        Assert.False(s.WheelSteeringEnabled(P, Main));
        Assert.True(s.WheelAutoSteeringAdjust(P, Main), "unstated: the part config's value, else True");

        var saved = s.World.ToFlightSaveText();
        Assert.Contains("PERIAPSIS_WHEEL_STEER_ENABLED", saved);
        Assert.Contains("PERIAPSIS_WHEEL_STEER_INVERT", saved);
        var v = SimWorld.FromFlightSave(saved, s.World.Bodies).Vessels[P];
        Assert.Equal(2, v.WheelSteerEnabled!.Count); // plan 808: both stated values are kept
        Assert.True(v.WheelSteerEnabled[Nose]);
        Assert.False(v.WheelSteerEnabled[Main]);
        Assert.True(Assert.Single(v.WheelSteerInvert!).Value);
        Assert.Equal(Nose, v.WheelSteerInvert!.Keys.Single());
        Assert.False(Assert.Single(v.WheelSteerAutoAdjust!).Value);

        s.World.SetWheelSteering(P, null, null, null);
        var cleared = SimWorld.FromFlightSave(s.World.ToFlightSaveText(), s.World.Bodies).Vessels[P];
        Assert.Null(cleared.WheelSteerEnabled);
        Assert.Null(cleared.WheelSteerInvert);
        Assert.Null(cleared.WheelSteerAutoAdjust);
    }

    /// <summary>Owner, 2026-10-31: with no saved steering fields a rear gear stays straight; the player's toggle still turns it on.</summary>
    [Fact]
    public void An_unset_rear_wheel_does_not_steer_by_default_and_the_toggle_enables_it()
    {
        var s = Session(CraftText());
        Assert.NotEqual(0.0, s.ResolvedWheelSteerSign(P, Nose));
        var nose = s.WheelFootAlongNose(P, Nose);
        var main = s.WheelFootAlongNose(P, Main);
        Assert.True(System.Math.Abs(nose - main) > 1.0, "the fixture's two gears are on different axles");
        var rear = nose > main ? Main : Nose;
        var front = rear == Main ? Nose : Main;
        Assert.True(s.WheelSteeringEnabled(P, front));
        Assert.False(s.WheelSteeringEnabled(P, rear));
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, rear));
        Assert.Null(s.ToggleWheelSteeringEnabled(P, rear));
        Assert.True(s.WheelSteeringEnabled(P, rear));
        Assert.NotEqual(0.0, s.ResolvedWheelSteerSign(P, rear));
    }

    /// <summary>Plan 807: a Radial twin flipped along its own Y draws its strut down the part's +Y, so its hinge turn must be given the other way round; the primary and a twin flipped along another axis are not.</summary>
    [Theory]
    [InlineData(-1, 1.0)]
    [InlineData(0, 1.0)]
    [InlineData(2, 1.0)]
    [InlineData(1, -1.0)]
    public void The_drawn_steer_angle_follows_which_way_the_hinge_points(int mirrorAxis, double expected)
    {
        var part = new CraftAssemblyPart("w", "test.noseGear", new Pose(Vec3.Zero, Quat.Identity), 1.0, MirrorAxis: mirrorAxis);
        var axis = CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Rotation.Rotate(part.Flipped(-Vec3.UnitY))).Normalized;
        var e = ContactElement.FromSpec("w", Spec("test.noseGear"), Vec3.Zero, axis, Vec3.UnitZ, 1000.0);
        Assert.Equal(expected, DemoFreePlaySession.HingeSignOf(new[] { part }, 0, e));
    }

    /// <summary>A stock Aeris 4A in miniature: the nose gear enabled, the main gear saved disabled, no autoSteeringAdjust key.</summary>
    [Fact]
    public void A_stock_Aeris_style_craft_steers_only_its_nose_wheel()
    {
        var s = Session(CraftText(
            "MODULE\n{\nname = ModuleWheelSteering\nsteeringEnabled = True\n}\n",
            "MODULE\n{\nname = ModuleWheelSteering\nsteeringEnabled = False\n}\n"));
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Nose));
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, Main));
    }

    /// <summary>Rover + Skycrane style: front and rear both saved Inverted with auto on turn opposite ways, so the craft turns instead of crabbing.</summary>
    [Fact]
    public void Front_and_rear_both_inverted_with_auto_on_get_opposite_signs()
    {
        var s = Session(CraftText(Steer(true, true, "True"), Steer(true, true, "True")));
        Assert.True(s.WheelFootAlongNose(P, Nose) > s.WheelSteerReference(P));
        Assert.True(s.WheelFootAlongNose(P, Main) < s.WheelSteerReference(P));
        Assert.Equal(-1.0, s.ResolvedWheelSteerSign(P, Nose));
        // Plan 808: a saved steeringEnabled = True is an explicit choice, so the rear wheel steers (opposite to the front).
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Main));
    }

    [Fact]
    public void Only_steerable_wheels_are_offered_the_two_toggles_and_they_flip_the_fields()
    {
        var s = Session(CraftText());
        Assert.Equal(new[] { Nose, Main }, s.SteerableWheelIds(P).ToArray());
        Assert.DoesNotContain(s.GetAvailableActions(P, Leg), a => a.ActionId == DemoFreePlaySession.ActionToggleWheelSteering
            || a.ActionId == DemoFreePlaySession.ActionToggleWheelSteerDirection);
        Assert.Equal("ToggleWheelSteering", DemoFreePlaySession.ActionToggleWheelSteering);
        Assert.Equal("ToggleWheelSteerDirection", DemoFreePlaySession.ActionToggleWheelSteerDirection);

        // The pod sits at the origin, the nose gear ahead of it and the main gear behind: the fixture's part config states
        // no autoSteeringAdjust, so it defaults on and the main gear flips; the rear main gear is off by default (owner, 2026-10-31).
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Nose));
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, Main));
        Assert.Equal("Steering: Disabled", Action(s, Main, DemoFreePlaySession.ActionToggleWheelSteering).Label);
        Assert.Equal("Direction: Normal", Action(s, Main, DemoFreePlaySession.ActionToggleWheelSteerDirection).Label);

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionToggleWheelSteering));
        Assert.Equal("Steering: Enabled", Action(s, Main, DemoFreePlaySession.ActionToggleWheelSteering).Label);
        Assert.Equal(-1.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionToggleWheelSteerDirection));
        Assert.Equal("Direction: Inverted", Action(s, Main, DemoFreePlaySession.ActionToggleWheelSteerDirection).Label);
        Assert.Equal(1.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionToggleWheelSteering));
        Assert.Equal("Steering: Disabled", Action(s, Main, DemoFreePlaySession.ActionToggleWheelSteering).Label);
        Assert.Equal(0.0, s.ResolvedWheelSteerSign(P, Main));

        Assert.Null(s.ExecuteAction(P, Main, DemoFreePlaySession.ActionToggleWheelSteerDirection));
        Assert.False(Assert.Single(s.World.Vessels[P].WheelSteerEnabled!).Value); // plan 808: the player's choice is kept as stated
        Assert.Null(s.World.Vessels[P].WheelSteerInvert);

        Assert.NotNull(s.ExecuteAction(P, Leg, DemoFreePlaySession.ActionToggleWheelSteering));
    }

    private static PartAction Action(DemoFreePlaySession s, string id, string actionId) =>
        s.GetAvailableActions(P, id).Single(a => a.ActionId == actionId);
}
