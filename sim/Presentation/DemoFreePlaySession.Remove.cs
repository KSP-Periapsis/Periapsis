// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>How a vessel leaves the game from the tracking station (plan 334).</summary>
public enum VesselRemoval
{
    /// <summary>Thrown away: the vessel is gone and its crew go missing (they return to the roster after <see cref="CrewRoster.RespawnDelaySeconds"/>).</summary>
    Terminate,

    /// <summary>Taken home: the vessel is gone and its crew are in the roster again.</summary>
    Recover,
}

/// <summary>What <see cref="DemoFreePlaySession.RemoveVessel"/> last removed (plan 334): for the head's message and the harness.</summary>
/// <param name="UniversalTime">When.</param>
/// <param name="Name">The vessel's name.</param>
/// <param name="How">Terminate or recover.</param>
/// <param name="Crew">The people who were aboard.</param>
public sealed record VesselRemovalRecord(double UniversalTime, string Name, VesselRemoval How, IReadOnlyList<string> Crew, bool CrewReturnedAtOnce = false);

/// <summary>Plan 334: removing a vessel on the player's say-so (terminate, recover), the one remover the debris rule shares, and where a vessel is for the map.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The last vessel removed through <see cref="RemoveVessel"/>, or null.</summary>
    public VesselRemovalRecord? LastRemoval { get; private set; }

    /// <summary>How many vessels <see cref="RemoveVessel"/> has removed.</summary>
    public int RemovalCount { get; private set; }

    /// <summary>
    /// Remove vessel <paramref name="index"/> (plan 334). The shared rule (<see cref="TrackingStationRules"/>) says whether it may be: Recover only for a craft or person
    /// landed on the home body, Terminate for anything but a released clamp. Terminate sends the crew missing, Recover returns them to the roster. The controlled vessel
    /// may go too: control then moves to the first other vessel that can be controlled (the vessel left behind is the one removed), and with none the session is left with
    /// no controlled vessel, as a new game has none. Returns null, or why not (nothing is changed then).
    /// </summary>
    public string? RemoveVessel(int index, VesselRemoval how)
    {
        if (index < PrimaryVesselIndex || index >= World.Vessels.Count)
            return "no such vessel";
        VesselListEntry? row = null;
        foreach (var candidate in VesselList())
        {
            if (candidate.Index == index)
            {
                row = candidate;
                break;
            }
        }
        if (row is null)
            return "no such vessel";
        if ((how == VesselRemoval.Recover ? TrackingStationRules.Recover(row, PadBodyId) : TrackingStationRules.Terminate(row)) is { } refusal)
            return refusal;

        var entry = World.Vessels[index];
        var name = row.Name;
        var crew = entry.Crew is { } aboard
            ? aboard.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal).ToList()
            : new List<string>();
        // Plan 609: the parts that go with it, for a stranded-part contract (a part joined to this vessel is recovered or lost with it).
        var partIds = entry.AssemblyParts?.Select(p => p.PartInstanceId).ToList() ?? new List<string>();

        if (index == PrimaryVesselIndex)
        {
            var replacement = -1;
            for (var i = PrimaryVesselIndex + 1; i < World.Vessels.Count && replacement < 0; i++)
            {
                if (SwitchRefusal(i) is null)
                    replacement = i;
            }
            if (replacement >= 0)
            {
                // The incoming vessel is made the controlled one the ordinary way; the one that was controlled is then at index 1.
                if (SwitchControlCore(replacement) is { } failed)
                    return failed;
                index = PrimaryVesselIndex + 1;
            }
            else
            {
                if (how == VesselRemoval.Recover)
                    PrepareRecovery(index, name);
                RemoveControlledVessel();
                FinishRemoval(name, how, crew, partIds);
                return null;
            }
        }
        if (how == VesselRemoval.Recover)
            PrepareRecovery(index, name);
        RemoveVesselCore(index);
        FinishRemoval(name, how, crew, partIds);
        return null;
    }

    /// <summary>
    /// Plan 363: why the active vessel cannot be recovered from the pause menu now (<see cref="TrackingStationRules.RecoverInFlight"/>), or null when it can.
    /// </summary>
    public string? ActiveRecoverRefusal()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return "no vessel to recover";
        foreach (var row in VesselList())
        {
            if (row.Index == PrimaryVesselIndex)
                return TrackingStationRules.RecoverInFlight(row, PadBodyId, BuildFlightHudSnapshot()?.SurfaceSpeedMetresPerSecond ?? 0.0);
        }
        return "no vessel to recover";
    }

    private void FinishRemoval(string name, VesselRemoval how, List<string> crew, IReadOnlyList<string> partIds)
    {
        var returnUt = World.MissingReturnUt;
        // Plan 408: a recovered flight goes into each person's career log.
        // Plan 415: the recovery summary is finished with what the crew gained.
        if (how == VesselRemoval.Recover)
        {
            FinishRecovery(name, CreditRecoveredCrew(crew));
            ContractsVesselRecovered(name, crew, partIds);
        }
        else
        {
            ContractsVesselTerminated(crew, partIds);
        }
        foreach (var person in crew)
        {
            if (how == VesselRemoval.Recover || World.CrewReturnsAtOnce)
                World.Roster.SetStatus(person, CrewStatus.Available);
            else
                World.MarkMissing(person);
        }
        LastRemoval = new VesselRemovalRecord(World.UniversalTime, name, how, crew, World.CrewReturnsAtOnce);
        RemovalCount++;
        // Plan 364: the log says what became of the vessel and its people.
        if (how == VesselRemoval.Recover)
            PostMessage(MessageCategory.Vessel, MessageSeverity.Good, MessageTexts.RecoveredTitle(name), MessageTexts.RecoveredBody(name, crew));
        else
            PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, MessageTexts.TerminatedTitle(name),
                MessageTexts.TerminatedBody(name, crew, World.CrewReturnsAtOnce, returnUt is { } back ? DateText(back) : ""));
        LastCrewEvent = (UniversalTime, how == VesselRemoval.Recover
            ? $"{name} recovered" + (crew.Count > 0 ? $", {crew.Count} crew back at the space centre" : "")
            : $"{name} terminated" + (crew.Count > 0 ? (World.CrewReturnsAtOnce ? $", {crew.Count} crew back in the roster" : $", {crew.Count} crew missing") : ""));
    }

    /// <summary>
    /// The controlled vessel goes and nothing else can be controlled: it leaves the world, the session's flight state is cleared, and a vessel that is left (a flag) is
    /// loaded as the primary as a save would load it.
    /// </summary>
    private void RemoveControlledVessel()
    {
        if (EvaHeld)
            ReleaseLadder();
        RemoveVesselCore(PrimaryVesselIndex);
        _flight = null;
        ResetPrimaryCaches();
        IsLanded = false;
        _evaOnGround = false;
        SpawnedOnPad = false;
        RemoveAllClampFixtures();
        if (World.Vessels.Count > PrimaryVesselIndex)
            ApplyLoadedVesselState();
    }

    /// <summary>Removes the vessel at <paramref name="index"/> from the world and moves every per-index reference after it.</summary>
    private void RemoveVesselCore(int index)
    {
        World.RemoveVessel(index);
        ShiftIndicesAfterRemoval(index);
    }

    /// <summary>Plan 2123: moves every per-index reference after the vessel that was at <paramref name="index"/> went from the world (a merge removes it itself).</summary>
    private void ShiftIndicesAfterRemoval(int index)
    {
        var shifted = new Dictionary<int, PhysicsState>();
        foreach (var kv in _unpacked)
        {
            if (kv.Key == index)
                continue;
            shifted[kv.Key > index ? kv.Key - 1 : kv.Key] = kv.Value;
        }
        _unpacked.Clear();
        foreach (var kv in shifted)
            _unpacked[kv.Key] = kv.Value;
        _crashPieces.Remove(index); // plan 729
        RemapCrashPieces(i => i > index ? i - 1 : i);
        _rolling.Remove(index);
        _leftBodies.Remove(index);
        _leftHeight.Remove(index);
        RemapRolling(i => i > index ? i - 1 : i);
        _heldAttitudeBodyFixed.Remove(index);
        var shiftedHeld = _heldAttitudeBodyFixed.ToDictionary(kv => kv.Key > index ? kv.Key - 1 : kv.Key, kv => kv.Value);
        _heldAttitudeBodyFixed.Clear();
        foreach (var kv in shiftedHeld)
            _heldAttitudeBodyFixed[kv.Key] = kv.Value;
        _debrisOcclusion.Clear();
        if (_limpPersons.Count > 0)
        {
            var shiftedLimp = _limpPersons.Where(kv => kv.Key != index).ToDictionary(kv => kv.Key > index ? kv.Key - 1 : kv.Key, kv => kv.Value);
            _limpPersons.Clear();
            foreach (var kv in shiftedLimp)
                _limpPersons[kv.Key] = kv.Value;
        }

        if (TargetVesselIndex is int target)
            TargetVesselIndex = target == index ? null : target > index ? target - 1 : target;
        if (_pendingAutoCaptureIndex is int capture)
            _pendingAutoCaptureIndex = capture == index ? null : capture > index ? capture - 1 : capture;
    }

    // ---- what the station shows ------------------------------------------------------------------------------------------------------

    /// <summary>True when vessel <paramref name="index"/> rests on a surface (the controlled one by the session's own flag, the rest held at a body-fixed point).</summary>
    public bool IsVesselOnGround(int index) =>
        index >= 0 && index < World.Vessels.Count && IsVesselLanded(index);

    private bool IsVesselLanded(int index)
    {
        // Plan 520: a person holding a ladder has the situation of the craft they hold.
        if (HeldHostIndex(index) is var host and >= 0)
            return IsVesselLanded(host);
        return index == PrimaryVesselIndex ? IsLanded || _evaOnGround : World.Vessels[index].LandedBodyFixed is not null;
    }

    /// <summary>
    /// Plan 520: the index of the craft the person <paramref name="index"/> holds by a ladder, or -1 (not a person, not holding, or the host is gone).
    /// Only the controlled person holds a ladder in the live session; the hold record is the whole truth.
    /// </summary>
    private int HeldHostIndex(int index)
    {
        if (index != PrimaryVesselIndex || index < 0 || index >= World.Vessels.Count)
            return -1;
        var entry = World.Vessels[index];
        if (entry.Kind != VesselKind.Eva || entry.EvaHold is not { } hold)
            return -1;
        var body = FindBody(World, entry.Vessel.DominantBodyId);
        return TryPrimaryPhys(out var phys, out _) ? FindHostIndex(hold, phys.Position, body, phys.UniversalTime) : -1;
    }

    /// <summary>
    /// Where vessel <paramref name="index"/> is now, in inertial metres: a held vessel at its body-fixed point carried round to this time, the controlled one and the ones in the
    /// bubble at their live state, the rest from their rails record. False for an index out of range.
    /// </summary>
    public bool TryVesselInertialPosition(int index, out Vec3 inertial)
    {
        inertial = Vec3.Zero;
        if (index < 0 || index >= World.Vessels.Count)
            return false;
        var vessel = World.Vessels[index].Vessel;
        var body = FindBody(World, vessel.DominantBodyId);
        World.BodyPositions.TryGetValue(body.Id, out var centre);
        Vec3 relative;
        if (index != PrimaryVesselIndex && World.Vessels[index].LandedBodyFixed is not null)
            relative = HeldPieceAt(index, body, World.UniversalTime).Position;
        else if (PositionOf(index, body) is { } state)
            relative = state.Position;
        else
            relative = vessel.RelativeState(body.Mu).Position;
        inertial = centre + relative;
        return true;
    }

    /// <summary>
    /// Plan 334: what the tracking station's info panel says about vessel <paramref name="index"/>: its orbit from the same shared geometry the map's apsis markers use
    /// (<see cref="OrbitLines.ApsisPositions"/>, so the panel and the pills cannot differ), its altitude, and who is aboard. Null for an index out of range.
    /// </summary>
    public TrackingInfo? TrackingInfoFor(int index)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[index];
        var vessel = entry.Vessel;
        var body = FindBody(World, vessel.DominantBodyId);
        var radius = body.EquatorialRadius ?? 0.0;
        var crew = entry.Crew is { } aboard
            ? aboard.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal).ToList()
            : new List<string>();
        var landed = IsVesselLanded(index);
        var position = PositionOf(index, body);
        var altitude = (position?.Position.Magnitude ?? 0.0) - radius;
        if (landed || body.Mu <= 0)
            return new TrackingInfo(index, false, null, null, null, null, null, 0.0, 0.0, 0.0, altitude, crew, CrewDescriptions(crew));

        var el = vessel.Elements;
        OrbitLines.ApsisPositions(body.Mu, el, out var pe, out var ap);
        var peAltitude = pe.Magnitude - radius;
        double? apAltitude = ap is Vec3 apPosition ? apPosition.Magnitude - radius : null;
        double? period = el.Eccentricity < 1.0 - 1e-10 && el.SemiMajorAxis > 0 ? TwoBody.Period(body.Mu, el.SemiMajorAxis) : null;
        var speed = position?.Velocity.Magnitude ?? vessel.RelativeState(body.Mu).Velocity.Magnitude;
        return new TrackingInfo(index, true, apAltitude, peAltitude,
            apAltitude is double a ? OrbitLines.MarkerLabel(OrbitMarkerKind.Apoapsis, a) : null,
            OrbitLines.MarkerLabel(OrbitMarkerKind.Periapsis, peAltitude),
            period, el.Eccentricity, el.InclinationDegrees, speed, altitude, crew, CrewDescriptions(crew));
    }

    /// <summary>Plan 408: each person as the station's panel writes them: name, trait and level stars.</summary>
    private IReadOnlyList<string> CrewDescriptions(IReadOnlyList<string> names) =>
        names.Select(n => Roster.Find(n) is { } m ? n + " (" + m.Role + " " + ExperienceOf(m).Stars + ")" : n).ToList();
}

/// <summary>What the tracking station's info panel reads for one vessel (plan 334).</summary>
/// <param name="Index">The vessel's index in the world.</param>
/// <param name="HasOrbit">False for a vessel on the ground (it has no orbit worth showing).</param>
/// <param name="ApoapsisAltitudeMetres">Height of the apoapsis above the body's equatorial radius; null on an open path or on the ground.</param>
/// <param name="PeriapsisAltitudeMetres">Height of the periapsis above the equatorial radius; null on the ground.</param>
/// <param name="ApoapsisLabel">The map pill's text for the apoapsis ("Ap 150.0 km"), or null.</param>
/// <param name="PeriapsisLabel">The map pill's text for the periapsis, or null.</param>
/// <param name="PeriodSeconds">The orbital period of a bound orbit, else null.</param>
/// <param name="Eccentricity">Eccentricity (0 on the ground).</param>
/// <param name="InclinationDegrees">Inclination in degrees (0 on the ground).</param>
/// <param name="SpeedMetresPerSecond">Speed about the body (0 on the ground).</param>
/// <param name="AltitudeMetres">Distance from the body's centre less its equatorial radius, now.</param>
/// <param name="Crew">Names of the people aboard.</param>
public sealed record TrackingInfo(
    int Index,
    bool HasOrbit,
    double? ApoapsisAltitudeMetres,
    double? PeriapsisAltitudeMetres,
    string? ApoapsisLabel,
    string? PeriapsisLabel,
    double? PeriodSeconds,
    double Eccentricity,
    double InclinationDegrees,
    double SpeedMetresPerSecond,
    double AltitudeMetres,
    IReadOnlyList<string> Crew,
    IReadOnlyList<string>? CrewDescriptions = null);
