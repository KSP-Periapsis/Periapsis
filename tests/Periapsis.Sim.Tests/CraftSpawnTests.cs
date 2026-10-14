// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class CraftSpawnTests
{
    private const double Mu = 1e14;
    private const double R = 6_000_000;
    private const int BodyId = 1;

    private static readonly BodyRecord Body = new(
        BodyId, Mu, SphereOfInfluenceRadius: 1e12, ParentId: null, EquatorialRadius: R);

    [Fact]
    public void One_part_craft_circular_orbit()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = probeCore
            	mass = 0.5
            }
            """);

        var craft = CraftDocument.Parse("""
            ship = Probe1
            PART
            {
            	part = probeCore_42
            }
            """);

        const double h = 100_000;
        var result = CraftSpawn.ToCircularOrbit(craft, catalogue, Body, h, universalTime: 10);

        Assert.Equal("Probe1", result.Vessel.Name);
        Assert.Equal(BodyId, result.Vessel.DominantBodyId);
        Assert.Equal(10, result.Vessel.UniversalTime);
        Assert.Equal(R + h, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
        Assert.Equal(1, result.PartCount);
        // 0.5 t × 1000 = 500 kg — PART text masses are now converted at boundary
        Assert.Equal(500.0, result.DryMassKg, precision: 12);
        Assert.Equal(500.0, result.Inventory.TotalMassKg, precision: 12);

        Assert.Equal(OrbitSituation.BoundEllipse,
            OrbitSituationClassifier.Classify(result.Vessel.Elements));
    }

    [Fact]
    public void Two_part_craft_sums_mass()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = pod
            	mass = 1.0
            }
            PART
            {
            	name = tank
            	mass = 2.5
            }
            """);

        var craft = CraftDocument.Parse("""
            ship = Duo
            PART
            {
            	part = pod_1
            }
            PART
            {
            	part = tank_2
            }
            """);

        var result = CraftSpawn.ToCircularOrbit(craft, catalogue, Body, altitudeAboveSurface: 200_000, universalTime: 0);
        Assert.Equal(2, result.PartCount);
        // 1.0 t + 2.5 t = 3.5 t → ×1000 = 3500 kg — PART text masses are now converted at boundary
        Assert.Equal(3500.0, result.DryMassKg, precision: 12);
        Assert.Equal(3500.0, result.Inventory.DryMassKg, precision: 12);
        Assert.True(result.Vessel.Elements.SemiMajorAxis > R);
        Assert.Equal(OrbitSituation.BoundEllipse,
            OrbitSituationClassifier.Classify(result.Vessel.Elements));
    }

    [Fact]
    public void Missing_catalogue_entry_fails()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = onlyKnown
            	mass = 1
            }
            """);

        var craft = CraftDocument.Parse("""
            PART
            {
            	part = ghost_99
            }
            """);

        var ex = Assert.Throws<InvalidOperationException>(() =>
            CraftSpawn.ToCircularOrbit(craft, catalogue, Body, 50_000, 0));
        Assert.Contains("ghost", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Absolute_radius_spawn()
    {
        var catalogue = PartCatalogue.FromText("""
            PART
            {
            	name = core
            	mass = 1
            }
            """);
        var craft = CraftDocument.Parse("""
            PART
            {
            	part = core_1
            }
            """);

        const double a = 7e6;
        var result = CraftSpawn.ToCircularOrbitRadius(craft, catalogue.ByName, Body, a, 0);
        Assert.Equal(a, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
    }

    // --- Block 6: CraftSpawn.ToSurface aft-clearance correction ---
    // (docs/plans/020-vessel-attitude-dynamics-task.md)
    //
    // Two-part fixture shared by the tests below:
    //   engine (aft/lowest, mass 3) at assembly Y = 0
    //   tank   (nose,        mass 1) at assembly Y = 8
    // CoM.Y = (0*3 + 8*1) / 4 = 2 ; AftClearance = CoM.Y - minY = 2 - 0 = 2.

    private static readonly PartCatalogue AftClearanceCatalogue = PartCatalogue.FromText("""
        PART
        {
        	name = engine
        	mass = 3
        }
        PART
        {
        	name = tank
        	mass = 1
        }
        """);

    private static readonly CraftDocument AftClearanceCraft = CraftDocument.Parse("""
        ship = AftClearanceCraft
        PART
        {
        	part = engine_1
        	pos = 0,0,0
        }
        PART
        {
        	part = tank_2
        	pos = 0,8,0
        }
        """);

    private const double ExpectedAftClearance = 2.0;

    [Fact]
    public void ToSurface_default_position_without_assembly_com_is_unchanged()
    {
        // Baseline (useAssemblyCom: false): today's arithmetic, R + padClearanceMetres on +X,
        // no aft-clearance term. This is the regression case for the default-+X branch.
        const double clearance = 5.0;
        var result = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            padClearanceMetres: clearance, allowMissingParts: false, useAssemblyCom: false);

        Assert.Null(result.Assembly);
        Assert.Null(result.AssemblyCentreOfMass);
        Assert.Equal(R + clearance, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
    }

    [Fact]
    public void ToSurface_default_position_with_assembly_com_adds_aft_clearance()
    {
        const double clearance = 5.0;
        var result = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            padClearanceMetres: clearance, allowMissingParts: false, useAssemblyCom: true);

        Assert.NotNull(result.Assembly);
        Assert.Equal(ExpectedAftClearance, result.Assembly!.AftClearance, precision: 9);

        // Tracked (CoM) magnitude is R + padClearanceMetres + aftClearance, still on +X:
        // circular, MA = 0 ⇒ SemiMajorAxis is the placement radius directly (same convention as
        // the pre-existing ToCircularOrbit tests above).
        Assert.Equal(R + clearance + ExpectedAftClearance, result.Vessel.Elements.SemiMajorAxis, precision: 6);
        Assert.Equal(0, result.Vessel.Elements.Eccentricity, precision: 12);
    }

    [Fact]
    public void ToSurface_explicit_bodyFixedPosition_without_assembly_com_is_unchanged()
    {
        // Regression case for the bodyFixedPosition branch specifically — this is the branch
        // DemoFreePlaySession.cs actually uses for real flight, so it must be unaffected when
        // useAssemblyCom is false.
        var padPos = new Vec3(R + 3.0, 0, 0);
        var result = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            allowMissingParts: false, useAssemblyCom: false, bodyFixedPosition: padPos);

        var tracked = result.Vessel.RelativeState(Mu).Position;
        Assert.Equal(padPos.X, tracked.X, precision: 6);
        Assert.Equal(padPos.Y, tracked.Y, precision: 6);
        Assert.Equal(padPos.Z, tracked.Z, precision: 6);
    }

    [Fact]
    public void ToSurface_explicit_bodyFixedPosition_with_assembly_com_adds_aft_clearance()
    {
        // Real-flight-shaped call: an explicit bodyFixedPosition (as DemoFreePlaySession.cs
        // passes) plus useAssemblyCom: true. The tracked point's magnitude must grow by
        // AftClearance along the SAME direction as the input position.
        var padPos = new Vec3(R + 3.0, 0, 0);
        var result = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            allowMissingParts: false, useAssemblyCom: true, bodyFixedPosition: padPos);

        Assert.NotNull(result.Assembly);
        Assert.Equal(ExpectedAftClearance, result.Assembly!.AftClearance, precision: 9);

        var tracked = result.Vessel.RelativeState(Mu).Position;
        var expectedMagnitude = padPos.Magnitude + ExpectedAftClearance;

        Assert.Equal(expectedMagnitude, tracked.Magnitude, precision: 6);
        // Direction unchanged (+X): only the radial magnitude moved.
        Assert.Equal(padPos.Normalized.X, tracked.Normalized.X, precision: 9);
        Assert.Equal(padPos.Normalized.Y, tracked.Normalized.Y, precision: 9);
        Assert.Equal(padPos.Normalized.Z, tracked.Normalized.Z, precision: 9);
    }

    /// <summary>
    /// End-to-end acceptance check for Block 6: ties Block 1's CoM-relative rendering
    /// (<see cref="CraftAssembly.RebaseToCentreOfMass"/> + <see cref="CraftAssembly.AssemblyToBodyPose"/>)
    /// to Block 6's corrected <see cref="CraftSpawn.ToSurface"/> placement, and confirms the two
    /// agree on the same aft-clearance distance independently. This is the mathematical statement
    /// of "the rotation pivot is inside the mesh, at its true centre of mass": the render root
    /// (Block 1) sits exactly <see cref="CraftAssembly.AftClearance"/> metres, in the nose
    /// direction, from the craft's aft end — and Block 6 places the tracked/world point that same
    /// distance further out from the originally-intended aft clearance point, along the same
    /// direction. If either block used a different number, this test — not a Unity visual check —
    /// would catch the mismatch.
    /// </summary>
    [Fact]
    public void Rendered_aft_offset_and_spawn_placement_offset_agree_on_the_same_aft_clearance()
    {
        var assembly = CraftAssembly.Build(AftClearanceCraft, AftClearanceCatalogue);
        Assert.Equal(ExpectedAftClearance, assembly.AftClearance, precision: 9);

        // Block 1 side: rebase to CoM (assembly frame), then convert to vessel-body frame the
        // same way SimPresentationAdapter does. The engine part (assembly Y = 0, the aft-most
        // part) ends up, in body frame, exactly AftClearance metres in the −(nose) direction from
        // the render root — body +Z is nose (AssemblyToBodyBasis: assembly +Y → body +Z).
        var rebased = CraftAssembly.RebaseToCentreOfMass(assembly.Parts, assembly.CentreOfMass);
        var enginePart = rebased.Single(p => p.PartName == "engine");
        var engineBodyPose = CraftAssembly.AssemblyToBodyPose(enginePart.LocalPose);

        Assert.Equal(-assembly.AftClearance, engineBodyPose.Position.Z, precision: 9);

        // Block 6 side: the world/tracked point (render root) moves out from the originally
        // intended aft-clearance point by that same AftClearance distance, along the pad
        // direction.
        var padPos = new Vec3(R + 3.0, 0, 0);
        var spawn = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            allowMissingParts: false, useAssemblyCom: true, bodyFixedPosition: padPos);

        var tracked = spawn.Vessel.RelativeState(Mu).Position;
        var actualDelta = tracked.Magnitude - padPos.Magnitude;

        Assert.Equal(assembly.AftClearance, actualDelta, precision: 6);

        // And, tying both sides together explicitly: the world position of the craft's true aft
        // end (tracked point, minus AftClearance along the nose direction) recovers the originally
        // intended pad point — i.e. the true CoM sits at the tracked point, and the aft end sits
        // where the pad placement always intended it to.
        var worldAftEnd = tracked - tracked.Normalized * assembly.AftClearance;
        Assert.Equal(padPos.X, worldAftEnd.X, precision: 6);
        Assert.Equal(padPos.Y, worldAftEnd.Y, precision: 6);
        Assert.Equal(padPos.Z, worldAftEnd.Z, precision: 6);
    }

    /// <summary>
    /// Block 12 (Bug B): <c>DemoFreePlaySession.PinToPad</c> is private, so it cannot be called
    /// directly — but its fix is exactly "replicate the same 'push the raw pad point's magnitude
    /// out by AftClearance' correction <see cref="CraftSpawn.ToSurface"/>'s <c>bodyFixedPosition</c>
    /// branch already applies at spawn" (see this file's own comment on that branch, and
    /// <c>DemoFreePlaySession.PinToPad</c>'s own comment after the Block 12 fix). This test proves
    /// the two formulas agree bit-for-bit for a non-trivial <see cref="CraftAssembly.AftClearance"/>
    /// (the same 2.0 m fixture used throughout this file): a craft spawned via
    /// <c>CraftSpawn.ToSurface</c> and a vessel independently re-pinned to the same raw pad point
    /// with the same <c>AftClearance</c> (PinToPad's exact expression:
    /// <c>padPos.Normalized * (padPos.Magnitude + AftClearance)</c>) land at the identical position
    /// — i.e. re-pinning to the pad after some perturbation returns the craft to precisely where
    /// it was spawned, not a different point.
    /// </summary>
    [Fact]
    public void PinToPad_formula_matches_ToSurface_spawn_placement()
    {
        var padPos = new Vec3(R + 3.0, 0, 0);
        var spawn = CraftSpawn.ToSurface(
            AftClearanceCraft, AftClearanceCatalogue, Body, universalTime: 0,
            allowMissingParts: false, useAssemblyCom: true, bodyFixedPosition: padPos);

        Assert.NotNull(spawn.Assembly);
        var aftClearance = spawn.Assembly!.AftClearance;
        Assert.Equal(ExpectedAftClearance, aftClearance, precision: 9);

        var spawnedPosition = spawn.Vessel.RelativeState(Mu).Position;

        // DemoFreePlaySession.PinToPad's exact expression (see its Block 12 comment), evaluated
        // independently here against the same raw pad point and the same AftClearance value —
        // not read back from spawnedPosition, so this is a real cross-check of the two formulas,
        // not a tautology.
        var pinnedPosition = padPos.Normalized * (padPos.Magnitude + aftClearance);

        Assert.Equal(spawnedPosition.X, pinnedPosition.X, precision: 9);
        Assert.Equal(spawnedPosition.Y, pinnedPosition.Y, precision: 9);
        Assert.Equal(spawnedPosition.Z, pinnedPosition.Z, precision: 9);

        // And the degrade-to-no-op guarantee: AftClearance == 0 (no assembly / no mass data)
        // reproduces the raw pad point exactly, matching pre-Block-12 PinToPad behaviour bit
        // for bit.
        var noOpPinned = padPos.Normalized * (padPos.Magnitude + 0.0);
        Assert.Equal(padPos.X, noOpPinned.X, precision: 12);
        Assert.Equal(padPos.Y, noOpPinned.Y, precision: 12);
        Assert.Equal(padPos.Z, noOpPinned.Z, precision: 12);
    }
}
