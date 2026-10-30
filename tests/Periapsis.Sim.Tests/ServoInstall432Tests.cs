// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 432 against the install's own parts: the 12 posable servos, the drag-cube label positions of plan 396, and a real hinge's straight and folded poses (each test returns early without an install).</summary>
[Trait("Tier", "Install")]
public class ServoInstall432Tests
{
    private static (PartCatalogue Catalogue, ServoCatalogue Servos)? Install()
    {
        var root = Periapsis.Data.Tests.KspCorpus.InstallRoot;
        if (root == null)
            return null;
        var catalogue = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData")).Catalogue;
        var geometry = RoboticJointGeometry.BuildByPartName(catalogue.Parts.ToList(), root);
        return (catalogue, new ServoCatalogue(catalogue.ByName, geometry));
    }

    [InstallFact]
    public void Thirteen_of_21_robotic_parts_are_posable_servos_and_the_8_rotors_wait_for_step_6()
    {
        if (Install() is not { } install)
            return;
        var posable = install.Catalogue.Parts.Where(p => install.Servos.IsServo(p.JoinKey)).Select(p => p.JoinKey).OrderBy(n => n, StringComparer.Ordinal).ToList();
        // 5 hinges, 4 pistons and 4 rotation servos: 13 (the roadmap says 12 servo types; hinge_01_s makes 13 with the 4 + 4 + 5).
        Assert.Equal(13, posable.Count);
        Assert.Equal(5, posable.Count(n => n.StartsWith("hinge", StringComparison.Ordinal)));
        Assert.Equal(4, posable.Count(n => n.StartsWith("piston", StringComparison.Ordinal)));
        Assert.Equal(4, posable.Count(n => n.StartsWith("rotoServo", StringComparison.Ordinal)));
        Assert.False(install.Servos.IsServo("rotor_01"));
    }

    [InstallFact]
    public void The_travel_fraction_at_the_launch_target_equals_plan_396s_initial_fraction_on_all_7_cube_parts()
    {
        if (Install() is not { } install)
            return;
        var checkedParts = 0;
        foreach (var name in new[] { "hinge_03", "hinge_03_s", "hinge_04", "piston_01", "piston_02", "piston_03", "piston_04" })
        {
            Assert.True(install.Catalogue.TryGet(name, out var def));
            Assert.True(install.Servos.TryGet(name, out var servo));
            var initial = ServoDragCubes.InitialFraction(def!)!.Value;
            var live = ServoMotion.TravelFraction(servo.Spec, ServoMotion.EffectiveTarget(servo.Spec, new RoboticSettings()));
            Assert.Equal(initial, live, 1e-12);
            checkedParts++;
        }
        Assert.Equal(7, checkedParts);
        // hinge_03: 90 of 0..180 is the 50 cube; at 0 the 0 cube, at 180 the 100 cube.
        install.Servos.TryGet("hinge_03", out var hinge);
        Assert.Equal(0.0, ServoMotion.TravelFraction(hinge.Spec, 0.0), 1e-12);
        Assert.Equal(1.0, ServoMotion.TravelFraction(hinge.Spec, 180.0), 1e-12);
    }

    [InstallFact]
    public void A_real_hinge_between_two_tanks_straightens_at_zero_and_the_tip_follows()
    {
        if (Install() is not { } install)
            return;
        var catalogue = install.Catalogue;
        if (!catalogue.TryGet("fuelTank", out var tankDef) || tankDef is null || !catalogue.TryGet("hinge_03", out var hingeDef) || hingeDef is null)
            return;
        AttachmentNode Node(PartDefinition d, string key) => d.GetAttachmentNodes().First(n => n.Key == key);
        var draft = new EditorAssemblyDraft();
        var root = draft.PlaceRoot("fuelTank", tankDef.MassTonnes);
        var hinge = draft.Attach(root, Node(tankDef, "node_stack_top"), "hinge_03", Node(hingeDef, "node_stack_bottom"), hingeDef.MassTonnes);
        var tip = draft.Attach(hinge, Node(hingeDef, "node_stack_top"), "fuelTank", Node(tankDef, "node_stack_bottom"), tankDef.MassTonnes);

        // The part window: hinge_03 offers target, speed, soft limits, spring, damper, increment and preview, and starts at its authored 90 degrees.
        var model = PartWindowModel.BuildEditor(draft, hinge, hingeDef, "Hinge", servos: install.Servos);
        Assert.Equal(90.0, model.Sliders.First(s => s.Id == PartWindowModel.EditorActionServoTarget).Value, 1e-9);
        Assert.Contains(model.Sliders, s => s.Id == PartWindowModel.EditorActionServoSpring);
        Assert.Contains(model.Sliders, s => s.Id == PartWindowModel.EditorActionServoDamping);
        Assert.False(EditorServoRules.IsLoopLocked(draft, hinge, install.Servos));

        var tipBefore = draft.TryGetEntry(tip, out var t0) ? t0.AssemblyPose : default;
        Assert.Null(PartWindowModel.ApplyEditor(draft, hinge, hingeDef, PartWindowModel.EditorActionServoTarget, 0.0, install.Servos));
        draft.TryGetEntry(tip, out var straight);
        draft.TryGetEntry(hinge, out var hingeEntry);
        // Straight: the tip's stack axis points where the base node points (both plates side by side, the data test's falsification), in the assembly frame.
        var baseNode = Node(hingeDef, "node_stack_bottom");
        var expected = hingeEntry.AssemblyPose.Rotation.Rotate(new Vec3(baseNode.DirX, baseNode.DirY, baseNode.DirZ));
        var tipAxis = straight.AssemblyPose.Rotation.Rotate(Vec3.UnitY);
        Assert.True((tipAxis - expected).Magnitude < 1e-6, $"{tipAxis} vs {expected}");
        Assert.True((straight.AssemblyPose.Position - tipBefore.Position).Magnitude > 0.5, "the tip moved");

        // Folded (180): the tip's axis is opposite the base node's.
        Assert.Null(PartWindowModel.ApplyEditor(draft, hinge, hingeDef, PartWindowModel.EditorActionServoTarget, 180.0, install.Servos));
        draft.TryGetEntry(tip, out var folded);
        Assert.True((folded.AssemblyPose.Rotation.Rotate(Vec3.UnitY) + expected).Magnitude < 1e-6);

        // The preview slider: the same poses without touching the draft; and a save and load keeps the pose and the target.
        var preview = EditorServoRules.PreviewPoses(draft, hinge, install.Servos, 90.0);
        Assert.True((preview[2].Position - tipBefore.Position).Magnitude < 1e-6, "90 is where the part was placed");
        var text = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "t").ToConfigString();
        var reloaded = ((EditorAssemblyDraftCraftLoader.LoadResult.Success)EditorAssemblyDraftCraftLoader.Load(Periapsis.Data.Craft.CraftDocument.Parse(text), catalogue)).Draft;
        Assert.Equal(180.0, reloaded.Entries.First(e => e.PartName == "hinge_03").LaunchSettings!.Value.Robotics!.Target!.Value);
        Assert.True((reloaded.Entries[2].AssemblyPose.Position - folded.AssemblyPose.Position).Magnitude < 1e-5);
    }

    [InstallFact]
    public void A_real_piston_slides_the_part_on_its_top_node_by_the_extension()
    {
        if (Install() is not { } install)
            return;
        var catalogue = install.Catalogue;
        if (!catalogue.TryGet("fuelTank", out var tankDef) || tankDef is null || !catalogue.TryGet("piston_01", out var pistonDef) || pistonDef is null)
            return;
        AttachmentNode Node(PartDefinition d, string key) => d.GetAttachmentNodes().First(n => n.Key == key);
        var draft = new EditorAssemblyDraft();
        var root = draft.PlaceRoot("fuelTank", tankDef.MassTonnes);
        var piston = draft.Attach(root, Node(tankDef, "node_stack_top"), "piston_01", Node(pistonDef, "node_stack_bottom"), pistonDef.MassTonnes);
        var tip = draft.Attach(piston, Node(pistonDef, "node_stack_top"), "fuelTank", Node(tankDef, "node_stack_bottom"), tankDef.MassTonnes);
        draft.TryGetEntry(tip, out var before);
        Assert.Null(PartWindowModel.ApplyEditor(draft, piston, pistonDef, PartWindowModel.EditorActionServoTarget, 1.2, install.Servos));
        draft.TryGetEntry(tip, out var after);
        draft.TryGetEntry(piston, out var pistonEntry);
        var slide = after.AssemblyPose.Position - before.AssemblyPose.Position;
        var axis = pistonEntry.AssemblyPose.Rotation.Rotate(Vec3.UnitY);
        Assert.Equal(1.2, slide.Magnitude, 1e-9);
        Assert.Equal(1.2, Vec3.Dot(slide, axis), 1e-9);
    }
}
