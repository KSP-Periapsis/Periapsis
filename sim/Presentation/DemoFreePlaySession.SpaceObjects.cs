// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Career;
using Periapsis.Sim.Messages;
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
/// <param name="CometType">Plan 799: the orbit type's name when the object is a comet (<c>short</c>..<c>interstellar</c>), else null.</param>
public sealed record SpaceObjectRow(bool Tracked, int SizeClass, double RadiusMetres, double MassTonnes, double? SecondsLeft, string? CometType = null);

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

    /// <summary>
    /// Plan 1646: a planet pack's asteroid groups around its bodies (<see cref="Periapsis.Data.Scene.SpaceObjectSpawnGroups"/>). With spawning on, each pass fills
    /// a group up to its lower limit of untracked objects orbiting its body and, when the spawn time has come, adds one more below its upper limit [H: the pack
    /// mod's interval and probability are not modelled; the stock spawn's clock is used].
    /// </summary>
    public IReadOnlyList<Periapsis.Data.Scene.SpaceObjectSpawnGroup> SpaceObjectGroups { get; set; } = Array.Empty<Periapsis.Data.Scene.SpaceObjectSpawnGroup>();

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
    public bool UnknownObjectsDetectable => LimitsOf(FacilityBuildings.TrackingStation).TrackedObjectClass != 0 || ActiveSurveyTelescopeCount() > 0;

    /// <summary>
    /// Plan 790, 1465: how many vessels have a survey telescope that is on and maps a planet (<see cref="SurveyTelescopeOf"/>: switched on, power and an antenna aboard, on an orbit about the star
    /// that passes near a planet's). Each raises the untracked ceiling of its planet's group (<see cref="SpaceObjectRules.PerSurveyTelescopeUntracked"/>) and counts for the mapping contracts.
    /// </summary>
    public int ActiveSurveyTelescopeCount() => MappingSurveyTelescopes().Count;

    // ---- plan 790: the survey finds unknown objects and says so ------------------------------------------------------------------------

    private HashSet<string>? _foundObjects;

    /// <summary>
    /// Plan 790 (docs/41 section 10): a notification when an object nobody tracks becomes known to the player. The first look after a load or a start takes the objects already detectable as known (no message
    /// for what was there); after it, each pass names the ones newly detectable, in one message for several. A survey telescope in space that finds them also counts them for a mapping contract.
    /// </summary>
    private void AnnounceFoundObjects()
    {
        var telescopes = ActiveSurveyTelescopeCount();
        var detectable = telescopes > 0 || LimitsOf(FacilityBuildings.TrackingStation).TrackedObjectClass != 0;
        var first = _foundObjects is null;
        _foundObjects ??= new HashSet<string>(StringComparer.Ordinal);
        if (!detectable)
            return;
        List<AsteroidState>? fresh = null;
        foreach (var entry in World.Vessels)
        {
            if (entry.Kind != VesselKind.SpaceObject || entry.SpaceObject is not { IsTracked: false } rock || !_foundObjects.Add(rock.Name))
                continue;
            (fresh ??= new List<AsteroidState>()).Add(rock);
        }
        if (fresh is null || first)
            return;
        var by = telescopes > 0 ? "The survey telescope" : "The tracking station";
        var title = fresh.Count == 1 ? "Unknown object detected" : fresh.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " unknown objects detected";
        var detail = fresh.Count == 1
            ? by + " has found a class " + SpaceObjectRules.Letter(fresh[0].SizeClass) + (fresh[0].IsComet ? " comet" : " object") + ". Track it from the tracking station to learn more."
            : by + " has found " + fresh.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " objects, up to class " + SpaceObjectRules.Letter(fresh.Max(r => r.SizeClass)) + ". Track them from the tracking station to learn more.";
        PostMessage(MessageCategory.General,MessageSeverity.Good, title, detail, toast: true);
        if (telescopes > 0 && ContractsActive)
            Contracts!.OnObjectsMapped(fresh.Select(r => new Periapsis.Sim.Contracts.MappedObject(r.SizeClass, r.IsComet, r.Orbit.InclinationDegrees, r.Orbit.Eccentricity, BodiesNearOrbitOf(r))).ToList(), World.UniversalTime);
    }

    /// <summary>Plan 1456: the planets (bodies in orbit about the star) whose orbit <paramref name="rock"/> passes near (<see cref="SpaceObjectRules.PassesNear"/>); the survey telescope's "passing near a body".</summary>
    private List<string> BodiesNearOrbitOf(AsteroidState rock)
    {
        var near = new List<string>();
        if (!TryHomeOrbit(out var starId, out _))
            return near;
        foreach (var body in World.Bodies)
        {
            if (body.ParentId == starId && body.Ephemeris is { } eph && !string.IsNullOrEmpty(body.Name)
                && SpaceObjectRules.PassesNear(rock.Orbit.SemiMajorAxis, rock.Orbit.Eccentricity, eph.Elements.SemiMajorAxis))
                near.Add(body.Name!);
        }
        return near;
    }

    /// <summary>Plan 1456: the planets at least one object the player can find (tracked, or detectable) passes near, for the mapping contracts to name.</summary>
    private IReadOnlyList<string> ContractObjectBodiesNow()
    {
        var names = new List<string>();
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (SpaceObjectAt(i) is not { } rock || !SpaceObjectKnown(i))
                continue;
            foreach (var name in BodiesNearOrbitOf(rock))
                if (!names.Contains(name))
                    names.Add(name);
        }
        return names;
    }

    /// <summary>Plan 1120: the comets the player knows of now (tracked, or detectable), for the comet sample contracts.</summary>
    private IReadOnlyList<Periapsis.Sim.Contracts.ContractComet> ContractCometsNow()
    {
        var list = new List<Periapsis.Sim.Contracts.ContractComet>();
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            if (SpaceObjectAt(i) is { Comet: { } comet } rock && SpaceObjectKnown(i))
                list.Add(new Periapsis.Sim.Contracts.ContractComet(rock.Name, comet.Type));
        }
        return list;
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
            double.IsInfinity(left) ? null : System.Math.Max(0.0, left - World.UniversalTime), a.Comet?.Type);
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
        var untrackedComets = 0;
        var surveyCeiling = SpaceObjectRules.HomeMaxUntracked;
        // Plan 1465: a mapping telescope's planet other than the home body has a group of its own (the install's perSentinelSpawnGroupMaxLimit a telescope); one at the home body raises the home group's ceiling.
        var homeBody = FindBody(World, PadBodyId);
        var telescopes = MappingSurveyTelescopes();
        var homeTelescopes = 0;
        var groups = new List<SpawnGroup>();
        foreach (var t in telescopes)
        {
            if (string.Equals(t.BodyName, homeBody.Name, StringComparison.Ordinal))
            {
                homeTelescopes++;
                continue;
            }
            var group = groups.Find(g => string.Equals(g.Body, t.BodyName, StringComparison.Ordinal));
            if (group is null)
                groups.Add(group = new SpawnGroup(t.BodyName!, t.BodySemiMajorAxis));
            group.Ceiling += SpaceObjectRules.PerSurveyTelescopeUntracked;
        }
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
                // An object belongs to the home group when it passes near the home body (or near no telescope's planet), else to the first telescope planet it passes near.
                SpawnGroup? own = null;
                if (groups.Count > 0 && !(homeBody.Ephemeris is { } homeEph && SpaceObjectRules.PassesNear(a.Orbit.SemiMajorAxis, a.Orbit.Eccentricity, homeEph.Elements.SemiMajorAxis)))
                    own = groups.Find(g => SpaceObjectRules.PassesNear(a.Orbit.SemiMajorAxis, a.Orbit.Eccentricity, g.SemiMajorAxis));
                if (own is null)
                    untracked++;
                else
                    own.Untracked++;
                if (a.IsComet)
                    untrackedComets++;
                next = System.Math.Min(next, a.ExpiresAt);
            }
        }

        if (SpaceObjectSpawning && TryHomeOrbit(out var starId, out var homeSma))
        {
            var seed = ResourceSeed;
            var scenario = World.ResourceScenario!;
            var spawned = SpaceObjectScenario.ReadSpawnCount(scenario);
            var nextSpawn = SpaceObjectScenario.ReadNextSpawn(scenario);
            surveyCeiling = SpaceObjectRules.HomeMaxUntracked + telescopes.Count * SpaceObjectRules.PerSurveyTelescopeUntracked;
            var due = SpaceObjectScenario.SpawnsDue(ut, untracked, nextSpawn, homeTelescopes);
            // Plan 1465: a group around a telescope's planet gets one object when the spawn time has come and the group is under its ceiling [H].
            var groupDue = groups.FindAll(g => SurveyTelescopeRules.GroupSpawnDue(ut, g.Untracked, nextSpawn, g.Ceiling));
            // Plan 1646: a planet pack's groups around its bodies: filled to their lower limit at once, one more on a spawn below the upper limit.
            var packTimeHasCome = due > 0 || double.IsNaN(nextSpawn) || ut >= nextSpawn;
            if (SpaceObjectGroups.Count > 0)
            {
                var before = spawned;
                spawned = SpawnPackGroups(seed, spawned, ut, packTimeHasCome, ref next);
                if (spawned != before)
                    SpaceObjectScenario.Write(scenario, nextSpawn, spawned);
            }
            if (due > 0 || groupDue.Count > 0 || double.IsNaN(nextSpawn))
            {
                foreach (var group in groupDue)
                {
                    var rock = AsteroidGenerator.Generate(seed, spawned, ut, starId, group.SemiMajorAxis);
                    spawned++;
                    if (!SpaceObjectScenario.IsSafeToSpawn(rock, starId, group.SemiMajorAxis))
                        continue;
                    World.AddVessel(AsteroidEntry(rock, ut));
                    group.Untracked++;
                    next = System.Math.Min(next, rock.ExpiresAt);
                }
                for (var k = 0; k < due; k++)
                {
                    // Plan 799: a spawn is a comet with the install's chance, which falls as the allowance of comets fills (docs/41 section 2.2).
                    var comet = SpaceObjectScenario.SpawnsComet(seed, spawned, untrackedComets, surveyCeiling);
                    var asteroid = comet
                        ? CometGenerator.Generate(seed, spawned, ut, starId, homeSma)
                        : AsteroidGenerator.Generate(seed, spawned, ut, starId, homeSma);
                    spawned++;
                    if (!SpaceObjectScenario.IsSafeToSpawn(asteroid, starId, homeSma)) // plan 806: never a rock on a degenerate orbit
                        continue;
                    World.AddVessel(AsteroidEntry(asteroid, ut));
                    untracked++;
                    if (comet)
                        untrackedComets++;
                    next = System.Math.Min(next, asteroid.ExpiresAt);
                }
                nextSpawn = ut + SpaceObjectScenario.NextInterval(seed, spawned);
                SpaceObjectScenario.Write(scenario, nextSpawn, spawned);
            }
            var anyRoom = untracked < SpaceObjectRules.HomeMaxUntracked + homeTelescopes * SpaceObjectRules.PerSurveyTelescopeUntracked || groups.Exists(g => g.Untracked < g.Ceiling);
            next = System.Math.Min(next, anyRoom ? nextSpawn : double.PositiveInfinity);
        }

        AnnounceFoundObjects();

        // Nothing can change before the nearest of the two; ten minutes of rest is only a safety net (a tracking change wakes the pass at once; a telescope reaching space is seen within it).
        _spaceObjectWorkUt = System.Math.Min(double.IsInfinity(next) ? ut + 600.0 : next, ut + 600.0);
    }

    /// <summary>
    /// Plan 1646: one pass over the planet pack's groups. A group counts the untracked objects whose orbit is about its body; below the lower limit it gets
    /// objects until it reaches it, and when <paramref name="timeHasCome"/> one more while under the upper limit. Each object's elements are drawn uniformly from
    /// the group's ranges from the game seed and the spawn count [H]; its class from A to E [H: the pack's size curve is not read]. Returns the new spawn count.
    /// </summary>
    private int SpawnPackGroups(int seed, int spawned, double ut, bool timeHasCome, ref double next)
    {
        foreach (var group in SpaceObjectGroups)
        {
            var body = World.Bodies.FirstOrDefault(b => b.Name == group.BodyName);
            if (body.Name != group.BodyName || body.EquatorialRadius is not double radius)
                continue;
            var count = 0;
            for (var i = PrimaryVesselIndex + 1; i < World.Vessels.Count; i++)
                if (World.Vessels[i] is { Kind: VesselKind.SpaceObject, SpaceObject: { IsTracked: false } a } && a.Orbit.BodyRefId == body.Id)
                    count++;
            var wanted = count < group.MinUntracked ? group.MinUntracked - count : timeHasCome && count < group.MaxUntracked ? 1 : 0;
            for (var k = 0; k < wanted; k++)
            {
                double U(ulong salt) => SpaceObjectRules.Unit(seed ^ (spawned * 7919), salt);
                var sma = group.SemiMajorAxis.At(U(0xA1UL));
                var ecc = group.Eccentricity.At(U(0xA2UL));
                var orbit = OrbitalElements.FromSaveDegrees(sma, ecc, group.Inclination.At(U(0xA3UL)), group.ArgumentOfPeriapsis.At(U(0xA4UL)),
                    group.LongitudeOfAscendingNode.At(U(0xA5UL)), group.MeanAnomalyAtEpoch.At(U(0xA6UL)) * System.Math.PI / 180.0, ut, body.Id);
                var size = (int)System.Math.Min(4, U(0xA7UL) * 5);
                var rock = AsteroidGenerator.GenerateAt(seed, spawned, ut, orbit, size);
                spawned++;
                // Never a rock that meets the body or leaves its sphere.
                var periapsis = sma * (1.0 - ecc);
                var apoapsis = sma * (1.0 + ecc);
                if (!(periapsis > radius * 1.05) || !(apoapsis < body.SphereOfInfluenceRadius) || !double.IsFinite(sma))
                    continue;
                World.AddVessel(AsteroidEntry(rock, ut));
                next = System.Math.Min(next, rock.ExpiresAt);
            }
        }
        return spawned;
    }

    /// <summary>Plan 1465: the objects around a telescope's planet in one spawn pass: its name and orbit size, how many untracked objects pass near it and the ceiling the telescopes give it.</summary>
    private sealed class SpawnGroup
    {
        public SpawnGroup(string body, double semiMajorAxis)
        {
            Body = body;
            SemiMajorAxis = semiMajorAxis;
        }

        public string Body { get; }
        public double SemiMajorAxis { get; }
        public int Untracked { get; set; }
        public int Ceiling { get; set; }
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
