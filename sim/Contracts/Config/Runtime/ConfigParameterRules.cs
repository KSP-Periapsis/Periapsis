// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1399: what each vessel parameter asks of one vessel. Keys, defaults and meanings are from the parameters' wiki pages
/// (https://github.com/jrossignol/ContractConfigurator/wiki, <c>ReachState-Parameter</c>, <c>Orbit-Parameter</c>, <c>HasCrew-Parameter</c>, <c>ReturnHome-Parameter</c>, <c>NewVessel-Parameter</c>, <c>HasAntenna-Parameter</c>,
/// <c>Docking-Parameter</c>, <c>Rendezvous-Parameter</c>, <c>PartValidation-Parameter</c>) and <c>Parameter/VesselParameter/ReachState.cs</c> in the published source (speed is the surface speed on the ground and in the air, the orbital speed
/// elsewhere; the limits are inclusive) [P].
/// </summary>
public static class ConfigParameterRules
{
    public static bool Met(ConfigRun run, ConfigContractNode n, VesselObservation v) => n.Type switch
    {
        "ReachState" => ReachState(run, n, v),
        "Orbit" => Orbit(run, n, v),
        "ReturnHome" => string.Equals(v.Body, run.Home, StringComparison.Ordinal) && v.Situation is ContractSituation.Landed or ContractSituation.Splashed,
        "HasCrew" => HasCrew(run, n, v),
        "HasPassengers" => HasPassengers(run, n, v),
        "VesselIsType" => run.Strings(n, "vesselType").Any(t => string.Equals(t, v.VesselType, StringComparison.OrdinalIgnoreCase)),
        "NewVessel" => !v.IsPerson && !run.Data.Existing.Contains(v.Key, StringComparer.Ordinal),
        "HasCrewCapacity" => v.CrewCapacity >= run.Number(n, "minCapacity", 0.0),
        "HasResource" => HasResource(run, n, v),
        "PartValidation" => PartValidation(run, n, v),
        "HasAntenna" => HasAntenna(run, n, v),
        "Docking" => Docking(run, n, v),
        "Rendezvous" => Rendezvous(run, n, v),
        "VisitWaypoint" => VisitWaypoint(run, n, v),
        "ReachSpecificOrbit" => ReachSpecificOrbit(run, n, v),
        _ => false,
    };

    /// <summary>
    /// Plan 1429 (<c>ReachSpecificOrbit-Parameter</c> wiki, [P]): the vessel orbits the body of orbit number <c>index</c> (default 0) of the contract's generators, with apoapsis and periapsis (from the body's centre) each within
    /// <c>deviationWindow</c> (default 3) percent of the target's and the inclination within that many degrees [H].
    /// </summary>
    private static bool ReachSpecificOrbit(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var all = run.Eval.AllOrbits();
        var index = (int)run.Number(n, "index", 0.0);
        if (index < 0 || index >= all.Count)
            return false;
        var target = all[index];
        if (v.Situation != ContractSituation.Orbiting || v.ApoapsisAltitude is not double ap || v.PeriapsisAltitude is not double pe || v.InclinationDegrees is not double inc)
            return false;
        if (target.Body is not null && !string.Equals(v.Body, target.Body, StringComparison.Ordinal) || run.World.Body(v.Body) is not { } body)
            return false;
        var window = run.Number(n, "deviationWindow", 3.0);
        bool Near(double actual, double wanted) => System.Math.Abs(actual - wanted) <= wanted * window / 100.0;
        return Near(ap + body.Radius, target.Apoapsis + body.Radius) && Near(pe + body.Radius, target.Periapsis + body.Radius) && System.Math.Abs(inc - target.Inclination) <= window;
    }

    /// <summary>
    /// Plan 1415 (<c>VisitWaypoint-Parameter</c> wiki, [P]): the vessel is within <c>distance</c> of waypoint number <c>index</c> (default 0) of the contract's generators; the default is 500 m for a waypoint on the ground and 5 m for one
    /// in the air. The page does not say how the distance is taken, so [H]: the straight line (ground distance and height difference) unless <c>horizontalDistance</c> is given, which bounds the ground distance alone (and
    /// <c>distance</c>, when also given, bounds the line).
    /// </summary>
    private static bool VisitWaypoint(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var all = run.Eval.AllWaypoints();
        var index = (int)run.Number(n, "index", 0.0);
        if (index < 0 || index >= all.Count)
            return false;
        var wp = all[index];
        if (!string.Equals(v.Body, wp.Body, StringComparison.Ordinal) || run.World.VesselLocation?.Invoke(v) is not { } place || run.World.Body(wp.Body) is not { } body)
            return false;
        var ground = System.Math.Max(0.0, run.World.TerrainHeight?.Invoke(wp.Body, wp.Latitude, wp.Longitude) ?? 0.0);
        var onGround = wp.Altitude - ground < 1.0;
        var horizontal = ConfigContractEvaluator.GroundDistance(place.Latitude, place.Longitude, wp.Latitude, wp.Longitude, body.Radius);
        var line = System.Math.Sqrt(horizontal * horizontal + (v.AltitudeMetres - wp.Altitude) * (v.AltitudeMetres - wp.Altitude));
        var hasHorizontal = n.Has("horizontalDistance");
        if (hasHorizontal && horizontal > run.Number(n, "horizontalDistance", 0.0))
            return false;
        if (n.Has("distance") || !hasHorizontal)
            return line <= run.Number(n, "distance", onGround ? 500.0 : 5.0);
        return true;
    }

    /// <summary>The vessel situations a <c>situation</c> key lists (<c>LANDED</c>, <c>SUB_ORBITAL</c>, ...).</summary>
    public static IReadOnlyList<ContractSituation> Situations(ConfigRun run, ConfigContractNode n)
    {
        var list = new List<ContractSituation>();
        foreach (var word in run.Strings(n, "situation"))
        {
            switch (word.Trim().ToUpperInvariant().Replace("_", ""))
            {
                case "LANDED": list.Add(ContractSituation.Landed); break;
                case "SPLASHED": list.Add(ContractSituation.Splashed); break;
                case "PRELAUNCH": list.Add(ContractSituation.PreLaunch); break;
                case "FLYING": list.Add(ContractSituation.Flying); break;
                case "SUBORBITAL": list.Add(ContractSituation.SubOrbital); break;
                case "ORBITING": list.Add(ContractSituation.Orbiting); break;
                case "ESCAPING": list.Add(ContractSituation.Escaping); break;
                default: throw new ExprException($"unknown situation '{word}'");
            }
        }
        return list;
    }

    private static IReadOnlyList<string> Bodies(ConfigRun run, ConfigContractNode n)
    {
        var named = run.Strings(n, "targetBody");
        return named.Count > 0 ? named : run.ContractBody is { } b ? new[] { b } : System.Array.Empty<string>();
    }

    private static bool Within(double value, double min, double max) => value >= min && value <= max;

    private static bool ReachState(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var bodies = Bodies(run, n);
        if (bodies.Count > 0 && !bodies.Contains(v.Body, StringComparer.Ordinal))
            return false;
        var situations = Situations(run, n);
        if (situations.Count > 0 && !situations.Contains(v.Situation))
            return false;
        if (!Within(v.AltitudeMetres, run.Number(n, "minAltitude", double.MinValue), run.Number(n, "maxAltitude", double.MaxValue)))
            return false;
        // speed is the surface speed where the vessel is on or near the ground, the orbital speed in space (what the observation carries) [P]
        var speed = System.Math.Round(v.SpeedMetresPerSecond, run.Number(n, "maxSpeed", double.MaxValue) > 0.5 ? 1 : 0);
        if (!Within(speed, run.Number(n, "minSpeed", 0.0), run.Number(n, "maxSpeed", double.MaxValue)))
            return false;
        if (n.Has("minTerrainAltitude") || n.Has("maxTerrainAltitude"))
        {
            if (!Within(TerrainAltitude(run, v), run.Number(n, "minTerrainAltitude", 0.0), run.Number(n, "maxTerrainAltitude", double.MaxValue)))
                return false;
        }
        if (run.String(n, "biome") is { Length: > 0 } biome && !string.Equals(v.Biome, biome, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

    /// <summary>The height above the ground: the altitude less the terrain under the vessel (the altitude itself without terrain data; zero on the ground).</summary>
    private static double TerrainAltitude(ConfigRun run, VesselObservation v)
    {
        if (v.Situation is ContractSituation.Landed or ContractSituation.PreLaunch or ContractSituation.Splashed)
            return 0.0;
        if (v.BodyFixed is { } p && p.Magnitude > 0.0 && run.World.TerrainHeight is { } height)
        {
            var latitude = System.Math.Asin(System.Math.Clamp(p.Z / p.Magnitude, -1.0, 1.0)) * 180.0 / System.Math.PI;
            var longitude = System.Math.Atan2(p.Y, p.X) * 180.0 / System.Math.PI;
            if (height(v.Body, latitude, longitude) is double ground)
                return System.Math.Max(0.0, v.AltitudeMetres - ground);
        }
        return v.AltitudeMetres;
    }

    private static bool Orbit(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var bodies = Bodies(run, n);
        if (bodies.Count > 0 && !bodies.Contains(v.Body, StringComparer.Ordinal))
            return false;
        var situations = Situations(run, n);
        if (situations.Count == 0)
            situations = new[] { ContractSituation.Orbiting };
        if (!situations.Contains(v.Situation))
            return false;
        if (v.Situation == ContractSituation.Orbiting && (v.ApoapsisAltitude is null || v.PeriapsisAltitude is null))
            return false;
        var ap = v.ApoapsisAltitude ?? double.NaN;
        var pe = v.PeriapsisAltitude ?? double.NaN;
        bool Check(double value, string min, string max, double minDefault, double maxDefault) => double.IsNaN(value)
            ? !n.Has(min) && !n.Has(max)
            : Within(value, run.Number(n, min, minDefault), run.Number(n, max, maxDefault));
        if (n.Has("minAltitude") || n.Has("maxAltitude"))
        {
            // both the apoapsis and the periapsis above the minimum and below the maximum
            if (double.IsNaN(ap) || double.IsNaN(pe))
                return false;
            var lo = run.Number(n, "minAltitude", 0.0);
            var hi = run.Number(n, "maxAltitude", double.MaxValue);
            if (!Within(ap, lo, hi) || !Within(pe, lo, hi))
                return false;
        }
        if (!Check(ap, "minApA", "maxApA", 0.0, double.MaxValue) || !Check(pe, "minPeA", "maxPeA", 0.0, double.MaxValue))
            return false;
        if (n.Has("minInclination") || n.Has("maxInclination"))
        {
            if (v.InclinationDegrees is not double inc || !Within(inc, run.Number(n, "minInclination", 0.0), run.Number(n, "maxInclination", 180.0)))
                return false;
        }
        if (n.Has("minEccentricity") || n.Has("maxEccentricity"))
        {
            if (double.IsNaN(ap) || double.IsNaN(pe) || run.World.Body(v.Body) is not { } body)
                return false;
            var ra = ap + body.Radius;
            var rp = pe + body.Radius;
            if (!Within((ra - rp) / (ra + rp), run.Number(n, "minEccentricity", 0.0), run.Number(n, "maxEccentricity", double.MaxValue)))
                return false;
        }
        return true;
    }

    private static bool HasCrew(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var named = run.Strings(n, "kerbal");
        if (named.Count > 0)
            return named.All(name => v.Crew.Contains(name, StringComparer.Ordinal));
        var trait = run.String(n, "trait");
        var minExperience = run.Number(n, "minExperience", 0.0);
        var maxExperience = run.Number(n, "maxExperience", 5.0);
        var count = 0;
        for (var i = 0; i < v.Crew.Count; i++)
        {
            var kerbal = run.World.Kerbals.FirstOrDefault(k => k.Name == v.Crew[i]);
            var kind = trait ?? "";
            var crewTrait = i < v.TraitsAboard.Count ? v.TraitsAboard[i] : kerbal?.Trait ?? "";
            if (kind.Length > 0 && !string.Equals(kind, crewTrait, StringComparison.OrdinalIgnoreCase))
                continue;
            var level = kerbal?.ExperienceLevel ?? 0;
            if (level < minExperience || level > maxExperience)
                continue;
            count++;
        }
        return Within(count, run.Number(n, "minCrew", 0.0), run.Number(n, "maxCrew", int.MaxValue));
    }

    /// <summary>Plan 1405: met when the vessel's crew holds every passenger asked for; with none to ask for it is never met [P, source <c>HasPassengers.cs</c>].</summary>
    private static bool HasPassengers(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var names = run.PassengerNames(n);
        return names.Count > 0 && names.All(name => v.Crew.Contains(name, StringComparer.Ordinal));
    }

    private static bool HasResource(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var minimum = run.Number(n, "minQuantity", 0.0);
        var maximum = run.Number(n, "maxQuantity", double.MaxValue);
        return run.Strings(n, "resource").All(r => v.Resources?.ContainsKey(r) == true && Within(v.ResourceAmount(r), minimum, maximum));
    }

    private static bool PartValidation(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        bool Matches(PartRef p, ConfigContractNode filter)
        {
            var parts = run.Strings(filter, "part");
            if (parts.Count > 0 && !parts.Any(name => ContractPartNames.Same(p.Name, name)))
                return false;
            return run.Strings(filter, "partModule").All(module => run.World.PartHasModule?.Invoke(p.Name, module) ?? false);
        }
        var simple = v.Parts.Count(p => Matches(p, n));
        var hasSimple = n.Has("part") || n.Has("partModule");
        if (hasSimple && !Within(simple, run.Number(n, "minCount", 1.0), run.Number(n, "maxCount", int.MaxValue)))
            return false;
        foreach (var validate in n.Children.Where(c => c.NodeName == "VALIDATE"))
        {
            var count = v.Parts.Count(p => Matches(p, validate));
            if (!Within(count, run.Number(validate, "minCount", 1.0), run.Number(validate, "maxCount", int.MaxValue)))
                return false;
        }
        return hasSimple || n.Children.Any(c => c.NodeName == "VALIDATE");
    }

    private static bool HasAntenna(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var kind = run.String(n, "antennaType");
        double power;
        if (run.World.AntennaPower is not { } read)
            return false;
        if (string.Equals(kind, "RELAY", StringComparison.OrdinalIgnoreCase))
            power = read(v, "relay");
        else if (string.Equals(kind, "TRANSMIT", StringComparison.OrdinalIgnoreCase))
            power = read(v, "transmit");
        else
            power = System.Math.Max(read(v, "relay"), read(v, "transmit"));
        return power > 0.0 && Within(power, run.Number(n, "minAntennaPower", 0.0), run.Number(n, "maxAntennaPower", double.MaxValue));
    }

    private static string? KeyOf(ConfigRun run, object? item) => item switch
    {
        VesselObservation o => o.Key,
        null => null,
        _ => run.Book.Defined.TryGetValue(ExprValues.Text(item), out var key) ? key : null,
    };

    private static bool Docking(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        var wanted = run.Objects(n, "vessel").Select(o => KeyOf(run, o)).Where(k => k is not null).ToList();
        foreach (var pair in run.Data.Docked)
        {
            var bar = pair.IndexOf('|');
            var a = pair[..bar];
            var b = pair[(bar + 1)..];
            if (a != v.Key && b != v.Key)
                continue;
            var other = a == v.Key ? b : a;
            if (wanted.Count == 0 || wanted.Contains(other) || wanted.Contains(a) && wanted.Contains(b))
                return true;
        }
        return false;
    }

    private static bool Rendezvous(ConfigRun run, ConfigContractNode n, VesselObservation v)
    {
        if (v.BodyFixed is not { } here)
            return false;
        var distance = run.Number(n, "distance", 2000.0);
        var wanted = run.Objects(n, "vessel").Select(o => KeyOf(run, o)).Where(k => k is not null).ToList();
        foreach (var other in run.World.Vessels)
        {
            if (other.Key == v.Key || other.IsPerson || other.BodyFixed is not { } there || !string.Equals(other.Body, v.Body, StringComparison.Ordinal))
                continue;
            if (wanted.Count > 0 && !wanted.Contains(other.Key))
                continue;
            if ((here - there).Magnitude <= distance)
                return true;
        }
        return false;
    }
}
