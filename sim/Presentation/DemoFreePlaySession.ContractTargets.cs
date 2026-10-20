// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 426: where the contracts want the player to be, for the map, the tracking station and the flight view.</summary>
public sealed partial class DemoFreePlaySession
{
    private ContractTargetSet? _contractTargets;
    private double _contractTargetsUt = double.NaN;
    private bool _contractTargetsOffered;
    private bool _contractTargetsStale = true;

    /// <summary>How often the targets are made again while nothing about the contracts changed, universal seconds.</summary>
    public const double ContractTargetsRefreshSeconds = 0.5;

    /// <summary>
    /// The orbit targets and waypoints of the accepted contracts, and also of the offered ones with <paramref name="includeOffered"/> (the tracking station shows those, as the install's settings say). Cached for half a
    /// second of game time and made again when a contract changes. Empty outside a career game.
    /// </summary>
    public ContractTargetSet ContractTargets(bool includeOffered)
    {
        if (!ContractsActive)
            return ContractTargetSet.Empty;
        var ut = World.UniversalTime;
        if (_contractTargets is not null && !_contractTargetsStale && _contractTargetsOffered == includeOffered && System.Math.Abs(ut - _contractTargetsUt) < ContractTargetsRefreshSeconds)
            return _contractTargets;
        _contractTargets = BuildContractTargets(includeOffered, ut);
        _contractTargetsUt = ut;
        _contractTargetsOffered = includeOffered;
        _contractTargetsStale = false;
        return _contractTargets;
    }

    /// <summary>The contracts changed: the next <see cref="ContractTargets"/> is made again.</summary>
    private void InvalidateContractTargets() => _contractTargetsStale = true;

    private BodyRecord? BodyNamed(string? name)
    {
        foreach (var b in World.Bodies)
        {
            if (string.Equals(b.Name, name, StringComparison.Ordinal))
                return b;
        }
        return null;
    }

    private ContractTargetSet BuildContractTargets(bool includeOffered, double ut)
    {
        var engine = Contracts!;
        var orbits = new List<ContractOrbitTarget>();
        var waypoints = new List<ContractWaypointTarget>();
        var bodyIds = new HashSet<int>();
        VesselObservation? primary = PrimaryVesselIndex >= 0 && PrimaryVesselIndex < World.Vessels.Count ? ContractObservationOf(PrimaryVesselIndex) : null;
        var inv = CultureInfo.InvariantCulture;
        foreach (var contract in engine.Active.Concat(includeOffered ? engine.Offered : Enumerable.Empty<Contract>()))
        {
            var offered = contract.State == ContractState.Offered;
            if (!offered && !contract.IsMilestone && BodyNamed(contract.Body) is { } contractBody)
                bodyIds.Add(contractBody.Id);
            var title = MissionControl.TitleOf(contract);
            foreach (var p in contract.Parameters)
            {
                if (p.State != ParameterState.Incomplete || BodyNamed(p.Body) is not { } body || (body.EquatorialRadius ?? 0.0) <= 0.0)
                    continue;
                if (!offered)
                    bodyIds.Add(body.Id);
                switch (p.Kind)
                {
                    case ParameterKind.ReachOrbit when p.PeriapsisAltitude is double pe && p.ApoapsisAltitude is double ap:
                    {
                        var radius = body.EquatorialRadius!.Value;
                        var rPe = radius + pe;
                        var rAp = radius + System.Math.Max(ap, pe);
                        var elements = new OrbitalElements((rPe + rAp) / 2.0, (rAp - rPe) / (rAp + rPe), (p.InclinationDegrees ?? 0.0) * OrbitalMath.DegToRad, 0.0, 0.0, 0.0, ut, body.Id);
                        var match = !offered && primary is { } vessel ? engine.OrbitMatchOf(p, vessel) : null;
                        var peLabel = ContractTexts.Render(ContractTextKeys.PeriapsisLine, new[] { "", pe.ToString("N0", inv), "" }).Trim();
                        var apLabel = ContractTexts.Render(ContractTextKeys.ApoapsisLine, new[] { "", ap.ToString("N0", inv), "" }).Trim();
                        // The inclination is asked for only when the contract states one; it is marked at the orbit's highest point.
                        var incLabel = p.InclinationDegrees is double wantedInclination ? "Inclination: " + wantedInclination.ToString("0.#", inv) + " degrees" : "";
                        if (match is { } m)
                        {
                            peLabel += m.PeriapsisOk ? "  ok" : "  " + Signed(m.PeriapsisError) + " m";
                            apLabel += m.ApoapsisOk ? "  ok" : "  " + Signed(m.ApoapsisError) + " m";
                            if (incLabel.Length > 0)
                                incLabel += m.InclinationOk ? "  ok" : "  " + m.InclinationError.ToString("+0.0;-0.0", inv) + " degrees";
                        }
                        orbits.Add(new ContractOrbitTarget(contract.Id, p.Id, body.Id, body.Name ?? "", elements, pe, ap, p.InclinationDegrees ?? 0.0, offered, title, match, peLabel, apLabel, incLabel));
                        break;
                    }
                    case ParameterKind.SurveyPoint when p.Latitude is double lat && p.Longitude is double lon:
                        waypoints.Add(new ContractWaypointTarget(
                            contract.Id, p.Id, body.Id, body.Name ?? "", lat, lon,
                            p.SiteName is { } site ? ContractTexts.Text(site) : title,
                            p.ExperimentId ?? "", ContractTexts.Render(p.TitleKey, p.TitleArgs),
                            p.RangeMetres ?? 0.0, p.Band ?? WaypointBand.Ground, p.BandThreshold ?? 0.0, offered, title));
                        break;
                }
            }
        }
        return new ContractTargetSet(orbits, waypoints, bodyIds);
    }

    /// <summary>
    /// The distance from the centre of a waypoint's body to the ground at the waypoint (the dry ground or the sea, as a craft rests on it), metres; the equatorial radius when the body has no height map. Null for an unknown
    /// body. The flight view stands its marker on it.
    /// </summary>
    public double? ContractWaypointSurfaceRadius(ContractWaypointTarget waypoint)
    {
        if (BodyNamed(waypoint.Body) is not { } body || body.EquatorialRadius is not double radius || radius <= 0.0)
            return null;
        var (elevationLatitude, elevationLongitude, _) = BodyFixedFrame.ToElevationSpherical(waypoint.BodyFixedUnit);
        return SurfaceQuery.ContactRadius(body, ElevationSampler, elevationLatitude, elevationLongitude);
    }

    private static string Signed(double value) => (value >= 0 ? "+" : "-") + System.Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture);

    /// <summary>
    /// The surface distance in metres from the controlled vessel to each waypoint of its body that is within <paramref name="rangeMetres"/> (plan 426: the flight view marks the ones near enough to see). Nearest first;
    /// empty when the vessel has no position or no waypoint is near.
    /// </summary>
    public IReadOnlyList<(ContractWaypointTarget Waypoint, double DistanceMetres)> ContractWaypointsNear(double rangeMetres)
    {
        if (!ContractsActive || PrimaryVesselIndex < 0 || PrimaryVesselIndex >= World.Vessels.Count || ContractObservationOf(PrimaryVesselIndex) is not { BodyFixed: { } fixedPosition } vessel)
            return Array.Empty<(ContractWaypointTarget, double)>();
        var result = new List<(ContractWaypointTarget, double)>();
        foreach (var waypoint in ContractTargets(false).Waypoints)
        {
            if (!string.Equals(waypoint.Body, vessel.Body, StringComparison.Ordinal) || fixedPosition.Magnitude <= 0.0)
                continue;
            var cosine = System.Math.Clamp(Vec3.Dot(fixedPosition, waypoint.BodyFixedUnit) / fixedPosition.Magnitude, -1.0, 1.0);
            var distance = System.Math.Acos(cosine) * fixedPosition.Magnitude;
            if (distance <= rangeMetres)
                result.Add((waypoint, distance));
        }
        result.Sort((a, b) => a.Item2.CompareTo(b.Item2));
        return result;
    }
}
