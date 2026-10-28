// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 697: the <c>asteroid-grab</c> scenario (<c>-site orbit</c>): a small probe with a grabbing unit (<c>GrapplingDevice</c>) on its nose is armed through the part menu, a class B rock is placed so its
/// surface is 5 cm into the unit's open face and closing at 0.3 m/s, and the sim's own contact path does the rest: the rock is a body (the craft is pushed out of it), the unit meets it squarely and slowly
/// and grabs it, the rock becomes a part of the vessel (its mass added, drawn as a rock at the pose of the part), the save text carries its module state, and a release gives it back as an asteroid vessel,
/// drawn as before. One screenshot, of the craft holding the rock.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string AsteroidGrabScenario = "asteroid-grab";

    /// <summary>The rock's size class (B: radius 5.5 m, an 11 m rock beside a 2 m probe).</summary>
    private const int GrabRockClass = 1;

    /// <summary>The camera's yaw for the picture (found with PERIAPSIS_ASTEROID_SWEEP=1).</summary>
    private const double GrabShotYaw = 90.0;

    private IEnumerator<int> AsteroidGrabScript()
    {
        yield return 30;
        var craftFile = System.IO.Path.Combine(_outDir, "grab-probe.craft");
        System.IO.File.WriteAllText(craftFile, GrappleCraftText);
        var spawned = _boot.SpawnDockingPair(craftFile);
        yield return 10;
        // The pair's second craft is not wanted here: only one craft goes after the rock.
        var removed = Session.VesselCount > 1 ? Session.RemoveVessel(1, VesselRemoval.Terminate) : "no second vessel";
        yield return 5;
        var claw = ClawId(0);
        if (!spawned || claw is null)
        {
            Step("craft", new Dictionary<string, object?> { ["spawned"] = spawned, ["clawFound"] = claw is not null, ["removed"] = removed ?? "ok" }, false);
            yield break;
        }

        var armResult = Session.ExecuteAction(0, claw, DemoFreePlaySession.ActionToggleAnimation);
        foreach (var wait in Until(() => Session.IsGrappleArmed(0, claw), 30.0))
            yield return wait;
        var craftKg = Session.PrimaryInventory!.TotalMassKg;
        Step("armed", new Dictionary<string, object?>
        {
            ["vessels"] = Session.VesselCount,
            ["removedSecond"] = removed ?? "ok",
            ["result"] = armResult ?? "ok",
            ["armed"] = Session.IsGrappleArmed(0, claw),
            ["craftKg"] = Round(craftKg, 1),
        }, removed is null && Session.VesselCount == 1 && armResult is null && Session.IsGrappleArmed(0, claw));

        // The rock: its surface 0.4 m off the unit's open face, moving toward the craft at 0.3 m/s (the stock limit is 1 m/s), on the craft's orbit: it is seen free for a second, then touches.
        Session.TryPrimaryPhys(out var phys, out var body);
        var attitude = Session.EffectiveAttitude;
        var clawPart = Session.World.Vessels[0].AssemblyParts!.First(p => p.PartInstanceId == claw);
        var open = GrappleCapture.WorldOut(clawPart, attitude);
        var box = Session.PartBoxesOfControlled().First(b => b.PartInstanceId == claw).Box;
        var halfAlong = Math.Abs(Vec3.Dot(open, box.AxisX)) * box.HalfExtents.X + Math.Abs(Vec3.Dot(open, box.AxisY)) * box.HalfExtents.Y + Math.Abs(Vec3.Dot(open, box.AxisZ)) * box.HalfExtents.Z;
        var radius = SpaceObjectRules.Radius(GrabRockClass);
        // Plan 711: the rock is touched as its hull, so its surface toward the craft is the hull's radius along that line, not the class radius.
        var shapeSeed = AsteroidGenerator.GenerateAt(20261027, 9002, Session.UniversalTime, TwoBody.ElementsFromState(body.Mu, new StateVector(phys.Position, phys.Velocity), Session.UniversalTime, body.Id), GrabRockClass).ShapeSeed;
        var hullRadius = radius * RockCollider.For(shapeSeed).RadiusAlong(open * -1.0);
        var centre = phys.Position + box.Centre + open * (halfAlong + hullRadius + 0.4);
        var elements = TwoBody.ElementsFromState(body.Mu, new StateVector(centre, phys.Velocity - open * 0.3), Session.UniversalTime, body.Id);
        var rock = AsteroidGenerator.GenerateAt(20261027, 9002, Session.UniversalTime, elements, GrabRockClass);
        var rockKg = rock.MassTonnes * 1000.0;
        var index = Session.AddSpaceObject(rock);
        yield return 6;
        var simDistance = SimDistance(index);
        var freeNode = _boot.Asteroids?.NodeFor(index);
        var drawnDistance = freeNode is null || _boot.ControlledRoot is not { } controlledRoot ? double.NaN : freeNode.GlobalPosition.DistanceTo(controlledRoot.GlobalPosition);
        Step("rockNear", new Dictionary<string, object?>
        {
            ["name"] = rock.Name,
            ["class"] = rock.SizeLetter.ToString(),
            ["radiusMetres"] = radius,
            ["massTonnes"] = Round(rock.MassTonnes, 2),
            ["simDistanceMetres"] = Round(simDistance),
            ["drawnDistanceMetres"] = Round(drawnDistance),
            ["drawn"] = _boot.Asteroids?.Count,
            ["contactsSoFar"] = Session.RockContactCount,
        }, _boot.Asteroids?.Count == 1 && freeNode is not null && Math.Abs(drawnDistance - simDistance) <= DistanceToleranceMetres && Session.RockContactCount == 0);

        _boot.FlightCamera!.Distance = 17.0;
        _boot.FlightCamera.PitchDegrees = 6.0;
        _boot.FlightCamera.YawDegrees = 120.0;
        var startUt = Session.UniversalTime;
        foreach (var wait in Until(() => Session.RockContactCount > 0, 40.0))
            yield return wait;
        _boot.FlightCamera.YawDegrees = GrabShotYaw;
        yield return 1;
        Shot("asteroid-contact.png"); // plan 711: the craft against the hull at first touch
        foreach (var wait in Until(() => Session.GrappleLatchCount > 0, 40.0))
            yield return wait;
        yield return 8;

        var vessel = Session.World.Vessels[0];
        var held = Session.HeldAsteroidsOf(0);
        var heldPart = HeldAsteroid.FindRock(vessel.AssemblyParts);
        var drawnPart = _boot.Vessel?.PartNodes.FirstOrDefault(n => n.Name == SpaceObjectRules.PartName);
        var drawnRock = drawnPart?.GetChildren().OfType<MeshInstance3D>().FirstOrDefault();
        var massAfter = Session.PrimaryInventory!.TotalMassKg;
        Step("grabbed", new Dictionary<string, object?>
        {
            ["grabbed"] = Session.GrappleLatchCount > 0,
            ["seconds"] = Round(Session.UniversalTime - startUt, 2),
            ["vessels"] = Session.VesselCount,
            ["event"] = Session.LastGrappleEvent,
            ["rockContacts"] = Session.RockContactCount,
            ["closingMetresPerSecond"] = Round(Session.LastGrappleClosingSpeed, 3),
            ["facingDot"] = Round(Session.LastGrappleFacingDot, 3),
            ["heldRocks"] = held.Count,
            ["heldMassTonnes"] = held.Count > 0 ? Round(held[0].Rock.MassTonnes, 3) : null,
            ["vesselMassBeforeKg"] = Round(craftKg, 1),
            ["vesselMassAfterKg"] = Round(massAfter, 1),
            ["expectedKg"] = Round(craftKg + rockKg, 1),
            ["rockPartParent"] = heldPart?.ParentInstanceId,
            ["isLatched"] = Session.IsGrappleLatched(0, claw),
            ["drawnPartNode"] = drawnPart is not null,
            ["drawnRockMesh"] = drawnRock is not null,
            ["drawnRockRadiusMetres"] = drawnRock is null ? null : Round(drawnRock.Transform.Basis.Scale.X, 2),
            ["freeAsteroidsDrawn"] = _boot.Asteroids?.Count,
            ["partPositions"] = _boot.Vessel?.PartNodes.Select(n => n.Name + "@" + n.Position.X.ToString("0.0") + "," + n.Position.Y.ToString("0.0") + "," + n.Position.Z.ToString("0.0")).ToArray(),
            ["cameraPivot"] = _boot.FlightCamera is { } cam ? cam.GlobalPosition.ToString() : null,
        }, Session.GrappleLatchCount == 1 && Session.VesselCount == 1 && held.Count == 1 && Math.Abs(massAfter - (craftKg + rockKg)) < 1.0
            && heldPart?.ParentInstanceId == claw && drawnRock is not null && Math.Abs(drawnRock.Transform.Basis.Scale.X - radius) < 0.05 && _boot.Asteroids?.Count == 0
            && Session.LastGrappleClosingSpeed <= 1.0 && Session.LastGrappleFacingDot >= 0.733);
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ASTEROID_SWEEP") == "1")
        {
            for (var yaw = 0; yaw < 360; yaw += 45)
            {
                _boot.FlightCamera!.YawDegrees = yaw;
                yield return 6;
                Shot($"asteroid-grab-sweep-{yaw:000}.png");
            }
        }
        _boot.FlightCamera!.YawDegrees = GrabShotYaw;
        yield return 6;
        Shot("asteroid-grab-held.png");

        // The save: the held rock is a part with its module state, in the text.
        var text = Session.World.ToFlightSaveText();
        Step("saved", new Dictionary<string, object?>
        {
            ["hasAsteroidModule"] = text.Contains("ModuleAsteroidInfo", StringComparison.Ordinal),
            ["hasCurrentMass"] = text.Contains("currentMass", StringComparison.Ordinal),
            ["hasName"] = text.Contains(rock.Name, StringComparison.Ordinal),
            ["hasDockedNames"] = text.Contains("PERIAPSIS_DOCKED_NAMES", StringComparison.Ordinal),
        }, text.Contains("ModuleAsteroidInfo", StringComparison.Ordinal) && text.Contains("currentMass", StringComparison.Ordinal)
            && text.Contains(rock.Name, StringComparison.Ordinal) && text.Contains("PERIAPSIS_DOCKED_NAMES", StringComparison.Ordinal));

        // Release: the rock is its own vessel again, tracked, with the mass it had, and drawn as a free rock.
        var releaseResult = Session.ExecuteAction(0, claw, DemoFreePlaySession.ActionGrappleRelease);
        yield return 10;
        var back = Session.VesselCount > 1 ? Session.SpaceObjectAt(1) : null;
        Step("released", new Dictionary<string, object?>
        {
            ["result"] = releaseResult ?? "ok",
            ["vessels"] = Session.VesselCount,
            ["asteroidBack"] = back?.Name,
            ["tracked"] = back?.IsTracked,
            ["massTonnes"] = back is null ? null : Round(back.MassTonnes, 3),
            ["vesselMassKg"] = Round(Session.PrimaryInventory!.TotalMassKg, 1),
            ["freeAsteroidsDrawn"] = _boot.Asteroids?.Count,
            ["heldNodeGone"] = _boot.Vessel?.PartNodes.All(n => n.Name != SpaceObjectRules.PartName),
        }, releaseResult is null && Session.VesselCount == 2 && back is not null && back.Name == rock.Name && back.IsTracked
            && Math.Abs(back.MassTonnes - rock.MassTonnes) < 1e-6 && Math.Abs(Session.PrimaryInventory!.TotalMassKg - craftKg) < 1.0
            && _boot.Asteroids?.Count == 1 && _boot.Vessel?.PartNodes.All(n => n.Name != SpaceObjectRules.PartName) == true);
    }
}
