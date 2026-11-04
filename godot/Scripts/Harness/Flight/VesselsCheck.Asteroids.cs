// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 688: the <c>asteroids</c> scenario (<c>-site orbit</c>, Kerbal X): the game's own spawn pass makes the untracked asteroids around the home body within the install's limits and the orbit
/// ranges the saved ones show; none is drawn from 150 Gm; the tracking station's model lists them as unknown objects; a rock of class E is put 90 m from the craft on its orbit and is drawn where the sim has
/// it (the install's asteroid textures applied); tracking it gives it its name and its numbers; the world's save text carries every asteroid and reads back as the same asteroids. One screenshot, of the rock
/// beside the craft, at the quality the run was started at.
/// </summary>
public sealed partial class VesselsCheck
{
    public const string AsteroidsScenario = "asteroids";

    private IEnumerator<int> AsteroidsScript()
    {
        yield return 30;
        var world = Session.World;
        var home = world.Bodies.First(b => b.Id == Session.PadBodyId);
        var homeSma = home.Ephemeris!.Value.Elements.SemiMajorAxis;
        var starId = home.ParentId!.Value;

        // The spawn pass: the minimum at once, all untracked, every orbit inside the ranges of docs/41 §3.4.
        var spawningOn = Session.SpaceObjectSpawning;
        Session.RunSpaceObjectPass();
        var rocks = Rocks();
        // A comet spawns beside the asteroids at the install's chance (plan 799) and has orbit ranges of its own (CometRules, by orbit type); drawing one made this check fail at random (a class H "asteroid" with a comet's
        // orbit), so the asteroid ranges are checked on the asteroids and a comet only has to be of a comet's classes (E to I).
        var inRange = rocks.Where(r => r.Rock.IsComet).All(r => r.Rock.SizeClass >= 4) && rocks.Where(r => !r.Rock.IsComet).All(r =>
        {
            var o = r.Rock.Orbit;
            var ratio = o.SemiMajorAxis / homeSma;
            return o.BodyRefId == starId && ratio >= SpaceObjectRules.SmaRatioMin - 1e-9 && ratio <= SpaceObjectRules.SmaRatioMax + 1e-9
                && o.Eccentricity <= SpaceObjectRules.EccentricityMax + 1e-9 && o.InclinationDegrees < SpaceObjectRules.InclinationMaxDegrees + 1e-9;
        });
        Step("spawn", new Dictionary<string, object?>
        {
            ["spawning"] = spawningOn,
            ["asteroids"] = rocks.Count,
            ["untracked"] = Session.UntrackedSpaceObjectCount(),
            ["limitMin"] = SpaceObjectRules.HomeMinUntracked,
            ["limitMax"] = SpaceObjectRules.HomeMaxUntracked,
            ["ordersInRange"] = inRange,
            ["sizeClasses"] = rocks.Select(r => r.Rock.SizeLetter.ToString()).ToArray(),
            ["nextPassUt"] = Round(Session.SpaceObjectWorkUt, 1),
        }, spawningOn && rocks.Count >= SpaceObjectRules.HomeMinUntracked && rocks.Count <= SpaceObjectRules.HomeMaxUntracked && Session.UntrackedSpaceObjectCount() == rocks.Count && inRange);

        // Plan 1456: what a survey telescope's "passing near a body" asks of an object: every asteroid the spawn pass made passes near the home body (the group it was drawn for) and not near a body twice as far out.
        var passHome = rocks.Where(r => !r.Rock.IsComet).All(r => SpaceObjectRules.PassesNear(r.Rock.Orbit.SemiMajorAxis, r.Rock.Orbit.Eccentricity, homeSma));
        var passFar = rocks.Where(r => !r.Rock.IsComet).Any(r => SpaceObjectRules.PassesNear(r.Rock.Orbit.SemiMajorAxis, r.Rock.Orbit.Eccentricity, homeSma * 2.0));
        Step("passingNear", new Dictionary<string, object?> { ["allNearHome"] = passHome, ["anyNearTwiceAsFar"] = passFar }, passHome && !passFar);

        // Nothing is drawn: they are 1.5e11 m from the craft.
        yield return 5;
        var drawnFar = _boot.Asteroids?.Count ?? -1;
        Step("farNotDrawn", new Dictionary<string, object?> { ["drawn"] = drawnFar, ["othersDrawn"] = _boot.OtherVessels?.Count }, drawnFar == 0 && _boot.OtherVessels?.Count == 0);

        // The station's rows: unknown objects until tracked.
        var rows = TrackingStationModel.Rows(Session.VesselList());
        var asteroidRows = rows.Where(r => TrackingStationModel.ClassOf(r) == TrackingClass.Asteroid).ToList();
        var counts = TrackingStationModel.Counts(rows);
        var first = asteroidRows.FirstOrDefault();
        var infoBefore = first is null ? null : TrackingStationModel.InfoRows(first, Session.TrackingInfoFor(first.Index)!);
        Step("stationRows", new Dictionary<string, object?>
        {
            ["rows"] = rows.Count,
            ["asteroidRows"] = asteroidRows.Count,
            ["filterCounts"] = counts.Select(c => c.ToString()).ToArray(),
            ["displayName"] = first is null ? null : TrackingStationModel.DisplayName(first),
            ["infoBefore"] = infoBefore?.Select(l => l.Caption + "=" + l.Value).ToArray(),
            ["canFly"] = first is null ? null : TrackingStationRules.Fly(first),
            ["trackText"] = first is null ? null : TrackingStationRules.TrackText(first),
        }, asteroidRows.Count == rocks.Count && counts[(int)TrackingFilter.Asteroids] == rocks.Count && first is not null
            && TrackingStationModel.DisplayName(first) == "Unknown Object" && TrackingStationRules.Fly(first) is not null && TrackingStationRules.TrackText(first) == "Track"
            && infoBefore!.Any(l => l.Caption == "Mass" && l.Value == "unknown"));

        // The craft is turned a quarter of an orbit about the body's axis, eastward, so that it is in sunlight when the picture is taken (the run starts at night over this longitude).
        Session.TryPrimaryPhys(out var start, out _);
        Session.SetPrimaryPhysics(start with { Position = new Vec3(-start.Position.Y, start.Position.X, start.Position.Z), Velocity = new Vec3(-start.Velocity.Y, start.Velocity.X, start.Velocity.Z) });
        yield return 4;

        // A rock of class E on the craft's own orbit, 90 m to the side.
        Session.TryPrimaryPhys(out var phys, out var body);
        var normal = Vec3.Cross(phys.Position, phys.Velocity).Normalized;
        var elements = TwoBody.ElementsFromState(body.Mu, new StateVector(phys.Position + normal * 90.0, phys.Velocity), epoch: world.UniversalTime, bodyRefId: body.Id);
        var near = AsteroidGenerator.GenerateAt(20261027, 9001, world.UniversalTime, elements, 4);
        var index = Session.AddSpaceObject(near);
        yield return 6;
        var drawn = _boot.Asteroids?.Count ?? -1;
        var simDistance = SimDistance(index);
        var node = _boot.Asteroids?.NodeFor(index);
        var drawnDistance = node is null || _boot.ControlledRoot is not { } root ? double.NaN : node.GlobalPosition.DistanceTo(root.GlobalPosition);
        Step("nearDrawn", new Dictionary<string, object?>
        {
            ["drawn"] = drawn,
            ["meshes"] = _boot.Asteroids?.MeshCount,
            ["installTextures"] = _boot.Asteroids?.UsesInstallTextures,
            ["simDistanceMetres"] = Round(simDistance),
            ["drawnDistanceMetres"] = Round(drawnDistance),
            ["radiusMetres"] = near.RadiusMetres,
            ["massTonnes"] = Round(near.MassTonnes, 1),
            ["othersDrawn"] = _boot.OtherVessels?.Count,
        }, drawn == 1 && node is not null && Math.Abs(drawnDistance - simDistance) <= DistanceToleranceMetres && _boot.OtherVessels?.Count == 0);

        // The framing: the craft and the rock side by side, the planet's limb behind. PERIAPSIS_ASTEROID_SWEEP=1 takes one picture per camera yaw (a way to find a framing).
        _boot.FlightCamera!.Distance = AsteroidShotDistance;
        _boot.FlightCamera.PitchDegrees = AsteroidShotPitch;
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_ASTEROID_SWEEP") == "1")
        {
            for (var yaw = 0; yaw < 360; yaw += 45)
            {
                _boot.FlightCamera.YawDegrees = yaw;
                yield return 6;
                Shot($"asteroids-sweep-{yaw:000}.png");
            }
        }
        _boot.FlightCamera.YawDegrees = AsteroidShotYaw;
        yield return 8;
        Shot("asteroids-near-craft.png");

        // Tracking: the name and the numbers come out, the list says so, the orbit is drawn.
        var error = Session.SetSpaceObjectTracked(index, true);
        yield return 3;
        var rowsAfter = TrackingStationModel.Rows(Session.VesselList());
        var row = rowsAfter.FirstOrDefault(r => r.Index == index);
        var infoAfter = row is null ? null : TrackingStationModel.InfoRows(row, Session.TrackingInfoFor(index)!);
        Step("tracked", new Dictionary<string, object?>
        {
            ["error"] = error,
            ["displayName"] = row is null ? null : TrackingStationModel.DisplayName(row),
            ["trackText"] = row is null ? null : TrackingStationRules.TrackText(row),
            ["infoAfter"] = infoAfter?.Select(l => l.Caption + "=" + l.Value).ToArray(),
            ["untrackedNow"] = Session.UntrackedSpaceObjectCount(),
        }, error is null && row is not null && TrackingStationModel.DisplayName(row) == near.Name && TrackingStationRules.TrackText(row) == "Stop tracking"
            && infoAfter!.Any(l => l.Caption == "Mass" && l.Value.EndsWith(" t", StringComparison.Ordinal)));

        // The save text: every asteroid is in it, as the node it was, and reads back as the same asteroid.
        var text = world.ToFlightSaveText();
        var back = FlightSave.FindVessels(text).Where(v => v.Kind == VesselKind.SpaceObject).ToList();
        var asteroidsNow = Rocks();
        var same = back.Count == asteroidsNow.Count && back.All(b => asteroidsNow.Any(r => r.Rock.Name == b.Name && b.SpaceObjectNode is not null
            && Periapsis.Data.Config.ConfigTreeEquality.Equals(b.SpaceObjectNode, r.Rock.Node)));
        Step("save", new Dictionary<string, object?> { ["written"] = back.Count, ["asteroids"] = asteroidsNow.Count, ["identical"] = same }, same && back.Count > 0);

        // Plan 1465: the survey telescope. Off until started; refused without a generator and an antenna aboard; mapping the home body from an orbit near its band; a telescope at the next planet out gets a spawn group of its own.
        var outerPlanet = world.Bodies.Where(b => b.ParentId == starId && b.Id != home.Id && b.Ephemeris is { } e && e.Elements.SemiMajorAxis > homeSma).OrderBy(b => b.Ephemeris!.Value.Elements.SemiMajorAxis).First();
        var outerSma = outerPlanet.Ephemeris!.Value.Elements.SemiMajorAxis;
        var homeElements = home.Ephemeris!.Value.Elements;
        int AddScope(double sma, string[] parts, string name)
        {
            world.AddVessel(new Periapsis.Sim.Vessel.RailsVessel(starId, homeElements with { SemiMajorAxis = sma }, world.UniversalTime, name: name), null, parts);
            return world.Vessels.Count - 1;
        }
        var bare = AddScope(homeSma * 1.05, new[] { "InfraredTelescope" }, "Bare scope");
        var bareRefusal = Session.SetSurveyTelescope(bare, true);
        var full = AddScope(homeSma * 1.05, new[] { "InfraredTelescope", "solarPanelOX10C", "SurfAntenna" }, "Scope");
        var offLine = Session.SurveyTelescopeLine(full);
        var startRefusal = Session.SetSurveyTelescope(full, true);
        var homeLine = Session.SurveyTelescopeLine(full);
        var countHome = Session.ActiveSurveyTelescopeCount();
        var far = AddScope(outerSma * 1.05, new[] { "InfraredTelescope", "solarPanelOX10C", "SurfAntenna" }, "Outer scope");
        var farRefusal = Session.SetSurveyTelescope(far, true);
        var farInfo = Session.SurveyTelescopeOf(far);
        var before = Rocks().Count(r => r.Rock.Orbit.SemiMajorAxis >= SpaceObjectRules.SmaRatioMin * outerSma);
        for (var pass = 0; pass < 12; pass++)
        {
            world.SetUniversalTime(world.UniversalTime + 30000.0);
            Session.RunSpaceObjectPass();
        }
        var after = Rocks().Count(r => r.Rock.Orbit.SemiMajorAxis >= SpaceObjectRules.SmaRatioMin * outerSma && r.Rock.Orbit.SemiMajorAxis <= SpaceObjectRules.SmaRatioMax * outerSma + 1.0 && !r.Rock.IsComet);
        Step("telescope", new Dictionary<string, object?>
        {
            ["bareRefusal"] = bareRefusal,
            ["offLine"] = offLine,
            ["startRefusal"] = startRefusal,
            ["homeLine"] = homeLine,
            ["mappingCount"] = countHome,
            ["outerBody"] = outerPlanet.Name,
            ["outerRefusal"] = farRefusal,
            ["outerMaps"] = farInfo?.BodyName,
            ["outerGroupBefore"] = before,
            ["outerGroupAfter"] = after,
        }, bareRefusal is not null && bareRefusal.Contains("power generator", StringComparison.Ordinal) && offLine == "Off" && startRefusal is null && homeLine == "Mapping " + home.Name
            && countHome == 1 && farRefusal is null && farInfo?.BodyName == outerPlanet.Name && after > before);
    }

    /// <summary>The camera's yaw and pitch for the screenshot (found by looking at it).</summary>
    private const double AsteroidShotYaw = 135.0;
    private const double AsteroidShotPitch = 12.0;
    private const double AsteroidShotDistance = 120.0;

    private List<(int Index, AsteroidState Rock)> Rocks()
    {
        var list = new List<(int, AsteroidState)>();
        for (var i = 0; i < Session.World.Vessels.Count; i++)
        {
            if (Session.SpaceObjectAt(i) is { } rock)
                list.Add((i, rock));
        }
        return list;
    }
}
