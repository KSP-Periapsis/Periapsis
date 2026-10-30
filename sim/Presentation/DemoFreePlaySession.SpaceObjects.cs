// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Data.Config;
using Periapsis.Sim.Career;
using Periapsis.Sim.SpaceObjects;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What the tracking station knows of an asteroid row (plan 688, docs/41 §5): whether it is tracked, its size class and, once tracked, its radius and mass.</summary>
/// <param name="Tracked">True when somebody tracks it; an untracked one shows as an unknown object [P].</param>
/// <param name="SizeClass">0..8 for the classes A..I.</param>
/// <param name="RadiusMetres">The class's radius [H].</param>
/// <param name="MassTonnes">The rock's mass.</param>
/// <param name="SecondsLeft">Seconds until an untracked object runs out; null when tracked or never.</param>
public sealed record SpaceObjectRow(bool Tracked, int SizeClass, double RadiusMetres, double MassTonnes, double? SecondsLeft);

/// <summary>
/// Plan 688 (docs/41): asteroids in the session. They are world vessels of kind <see cref="VesselKind.SpaceObject"/> on fixed rails elements; this part spawns them within the
/// untracked limits, lets an untracked one run out, and tracks and untracks one. Nothing here runs per frame for an idle rock: the pass looks at the clock against the next time
/// anything can change (the next spawn or the nearest expiry) and does nothing before then.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// True when the game spawns asteroids (the original does; a harness or a test fixture leaves it off unless it is about asteroids). The host sets it for a real game.
    /// </summary>
    public bool SpaceObjectSpawning { get; set; }

    private double _spaceObjectWorkUt;

    /// <summary>The universal time of the next spawn pass or expiry; the pass does nothing before it (for tests).</summary>
    public double SpaceObjectWorkUt => _spaceObjectWorkUt;

    /// <summary>Called each step with time passing: does the pass only when its time has come.</summary>
    private void TickSpaceObjects()
    {
        if (World.UniversalTime < _spaceObjectWorkUt)
            return;
        RunSpaceObjectPass();
    }

    /// <summary>Makes the next pass run at once (a load, a tracking change).</summary>
    public void WakeSpaceObjects() => _spaceObjectWorkUt = 0.0;

    /// <summary>The asteroid vessel <paramref name="index"/> is, or null for any other vessel.</summary>
    public AsteroidState? SpaceObjectAt(int index) =>
        index >= 0 && index < World.Vessels.Count && World.Vessels[index].Kind == VesselKind.SpaceObject ? World.Vessels[index].SpaceObject : null;

    /// <summary>The module the infrared survey telescope part carries (a byte-matched install name, docs/41 section 2.1).</summary>
    public const string SurveyTelescopeModule = "SentinelModule";

    /// <summary>
    /// Plan 772 (owner): whether objects nobody tracks can be detected now: the tracking station's level allows it (<see cref="FacilityLimitKeys.TrackedObjectClass"/>; a game without levels
    /// allows it), or a vessel with the infrared survey telescope is in space (orbiting, escaping or on a sub-orbital path, not landed).
    /// </summary>
    public bool UnknownObjectsDetectable
    {
        get
        {
            if (LimitsOf(FacilityBuildings.TrackingStation).TrackedObjectClass != 0)
                return true;
            if (_partCatalogueByName is null)
                return false;
            for (var i = 0; i < World.Vessels.Count; i++)
            {
                var entry = World.Vessels[i];
                if (entry.Kind == VesselKind.SpaceObject || entry.Kind == VesselKind.GroundFixture || !CarriesSurveyTelescope(entry))
                    continue;
                var body = FindBody(World, entry.Vessel.DominantBodyId);
                var situation = ClassifySituation(IsVesselLanded(i), body, PositionOf(i, body), IsSplashedVessel(i));
                if (situation is VesselSituation.Orbiting or VesselSituation.Escaping or VesselSituation.SubOrbital)
                    return true;
            }
            return false;
        }
    }

    private bool CarriesSurveyTelescope(WorldVessel entry)
    {
        if (entry.AssemblyParts is { } parts)
        {
            foreach (var part in parts)
            {
                if (_partCatalogueByName!.TryGetValue(part.PartName, out var def) && Periapsis.Sim.Contracts.ContractModules.Has(def, SurveyTelescopeModule))
                    return true;
            }
        }
        else if (entry.PartNames is { } names)
        {
            foreach (var name in names)
            {
                if (_partCatalogueByName!.TryGetValue(name, out var def) && Periapsis.Sim.Contracts.ContractModules.Has(def, SurveyTelescopeModule))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Plan 772: whether the object at <paramref name="index"/> is known to the player: not an unknown object, one somebody tracks, or one that <see cref="UnknownObjectsDetectable"/> lets be seen.</summary>
    public bool SpaceObjectKnown(int index) =>
        SpaceObjectAt(index) is not { IsTracked: false } || UnknownObjectsDetectable;

    /// <summary>How many asteroids nobody tracks.</summary>
    public int UntrackedSpaceObjectCount()
    {
        var n = 0;
        foreach (var entry in World.Vessels)
        {
            if (entry.Kind == VesselKind.SpaceObject && entry.SpaceObject is { IsTracked: false })
                n++;
        }
        return n;
    }

    /// <summary>The row the station shows for vessel <paramref name="index"/>, or null when it is not an asteroid.</summary>
    internal SpaceObjectRow? SpaceObjectRowOf(int index)
    {
        if (SpaceObjectAt(index) is not { } a)
            return null;
        var left = a.ExpiresAt;
        return new SpaceObjectRow(a.IsTracked, a.SizeClass, a.RadiusMetres, a.MassTonnes,
            double.IsInfinity(left) ? null : System.Math.Max(0.0, left - World.UniversalTime));
    }

    /// <summary>
    /// One pass: untracked asteroids past their lifetime go (docs/41 §3.2 [P]); then, when the game spawns them, enough are made to hold the untracked count between the limits
    /// (<see cref="SpaceObjectScenario.SpawnsDue"/>). Public for tests and the harness, which call it directly.
    /// </summary>
    public void RunSpaceObjectPass()
    {
        var ut = World.UniversalTime;
        var next = double.PositiveInfinity;
        var untracked = 0;
        for (var i = World.Vessels.Count - 1; i > PrimaryVesselIndex; i--)
        {
            var entry = World.Vessels[i];
            if (entry.Kind != VesselKind.SpaceObject || entry.SpaceObject is not { } a)
                continue;
            if (a.IsExpired(ut))
            {
                RemoveVesselAt(i);
                continue;
            }
            if (!a.IsTracked)
            {
                untracked++;
                next = System.Math.Min(next, a.ExpiresAt);
            }
        }

        if (SpaceObjectSpawning && TryHomeOrbit(out var starId, out var homeSma))
        {
            var seed = ResourceSeed;
            var scenario = World.ResourceScenario!;
            var spawned = SpaceObjectScenario.ReadSpawnCount(scenario);
            var nextSpawn = SpaceObjectScenario.ReadNextSpawn(scenario);
            var due = SpaceObjectScenario.SpawnsDue(ut, untracked, nextSpawn);
            if (due > 0 || double.IsNaN(nextSpawn))
            {
                for (var k = 0; k < due; k++)
                {
                    var asteroid = AsteroidGenerator.Generate(seed, spawned++, ut, starId, homeSma);
                    World.AddVessel(AsteroidEntry(asteroid, ut));
                    untracked++;
                    next = System.Math.Min(next, asteroid.ExpiresAt);
                }
                nextSpawn = ut + SpaceObjectScenario.NextInterval(seed, spawned);
                SpaceObjectScenario.Write(scenario, nextSpawn, spawned);
            }
            next = System.Math.Min(next, untracked < SpaceObjectRules.HomeMaxUntracked ? nextSpawn : double.PositiveInfinity);
        }

        // Nothing can change before the nearest of the two; an hour of rest is only a safety net (a tracking change wakes the pass at once).
        _spaceObjectWorkUt = double.IsInfinity(next) ? ut + 3600.0 : next;
    }

    /// <summary>The star's body id and the home body's semi-major axis about it, from the body data; false when the home body has no orbit about a parent.</summary>
    private bool TryHomeOrbit(out int starId, out double homeSemiMajorAxis)
    {
        starId = 0;
        homeSemiMajorAxis = 0.0;
        var home = FindBody(World, PadBodyId);
        if (home.ParentId is not int parent || home.Ephemeris is not { } ephemeris || ephemeris.Elements.SemiMajorAxis <= 0.0)
            return false;
        starId = parent;
        homeSemiMajorAxis = ephemeris.Elements.SemiMajorAxis;
        return true;
    }

    /// <summary>Adds an asteroid to the world (a scenario or a test placing one; the spawner uses the same entry). Returns its vessel index.</summary>
    public int AddSpaceObject(AsteroidState asteroid)
    {
        World.AddVessel(AsteroidEntry(asteroid, World.UniversalTime));
        WakeSpaceObjects();
        return World.Vessels.Count - 1;
    }

    /// <summary>The world entry of an asteroid: on rails at its elements, no parts of its own.</summary>
    internal static WorldVessel AsteroidEntry(AsteroidState asteroid, double universalTime) =>
        new(new RailsVessel(asteroid.Orbit.BodyRefId, asteroid.Orbit, universalTime, asteroid.Name), null,
            PartNames: new[] { asteroid.PartName }, Sit: SpaceObjectRules.Situation, Kind: VesselKind.SpaceObject, SpaceObject: asteroid);

    /// <summary>
    /// Tracks or stops tracking asteroid <paramref name="index"/> (the station's Track and Stop Tracking, <c>#autoLOC_901019</c>, <c>#autoLOC_481620</c>). Both start the object's clock
    /// afresh [P]. Returns null, or why not.
    /// </summary>
    public string? SetSpaceObjectTracked(int index, bool tracked)
    {
        if (SpaceObjectAt(index) is not { } a)
            return "not an asteroid";
        if (a.IsTracked == tracked)
            return null;
        World.SetSpaceObject(index, a.WithDiscovery(tracked ? SpaceObjectRules.StateTracked : SpaceObjectRules.StateUntracked, World.UniversalTime));
        WakeSpaceObjects();
        return null;
    }
}
