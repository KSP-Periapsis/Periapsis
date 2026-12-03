// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Diagnostics;
using Periapsis.Sim.Bodies;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// How often the controlled vessel's biome is looked up again, in milliseconds of wall time (plan 210). A few
    /// hertz is plenty for a HUD line; the lookup is never per-frame.
    /// </summary>
    public const long BiomeRefreshIntervalMilliseconds = 250;

    private BiomeLookup? _biomes;
    private long _biomeStamp;
    private bool _biomeStamped;
    private int _biomeVessel = -1;
    private BiomeResult? _currentBiome;

    /// <summary>
    /// The install's biome maps (plan 210), built once at load beside the elevation sampler. Null means no biome
    /// is ever reported (a test fixture, or a body-less world).
    /// </summary>
    public BiomeLookup? Biomes
    {
        get => _biomes;
        set
        {
            _biomes = value;
            _biomeStamped = false;
        }
    }

    /// <summary>
    /// The biome under the controlled vessel (sub-vessel point), or null over a body without a map. Refreshed at
    /// most every <see cref="BiomeRefreshIntervalMilliseconds"/>, and at once when control moves to another vessel.
    /// </summary>
    public BiomeResult? CurrentBiome
    {
        get
        {
            var now = Stopwatch.GetTimestamp();
            var elapsedMs = (now - _biomeStamp) * 1000 / Stopwatch.Frequency;
            if (!_biomeStamped || _biomeVessel != PrimaryVesselIndex || elapsedMs >= BiomeRefreshIntervalMilliseconds)
            {
                _biomeStamp = now;
                _biomeStamped = true;
                _biomeVessel = PrimaryVesselIndex;
                _currentBiome = World.Vessels.Count > PrimaryVesselIndex ? BiomeOfVessel(PrimaryVesselIndex) : null;
            }
            return _currentBiome;
        }
    }

    /// <summary>The biome under vessel <paramref name="index"/> right now (not throttled), or null.</summary>
    public BiomeResult? BiomeOfVessel(int index)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return null;
        // Plan 213: touching a building, or standing on the pad or runway, outranks the map biome under it. Only the
        // controlled vessel is measured, so only it can be in a facility.
        if (index == PrimaryVesselIndex && TouchedFacility() is { } facility)
            return FacilityBiomes.ToResult(facility);
        if (_biomes is null)
            return null;
        var body = FindBody(World, World.Vessels[index].Vessel.DominantBodyId);
        if (PositionOf(index, body) is not { } state)
            return null;
        return _biomes.AtInertialPosition(body.Id, state.Position, body.RotationAngleAt(UniversalTime));
    }

    /// <summary>
    /// How long a facility-touch report stays usable, in milliseconds of wall time (plan 213). The probe reports every
    /// frame; a probe that has stopped (map view, geometry not built) means "not measured", not "still touching".
    /// </summary>
    public const long FacilityTouchMaxAgeMilliseconds = 1000;

    private readonly List<string?> _facilityTouch = new();
    private long _facilityTouchStamp;
    private bool _facilityTouchReported;
    private int _facilityTouchVessel = -1;

    /// <summary>
    /// Report which facilities the controlled vessel touches this frame (plan 213): one entry per probe contact, each
    /// the owning facility's roster name (a connector piece or open terrain contributes none), listed in roster order
    /// so a tie goes to the earlier building. The probe's structure hits, the wheel and leg rays that are loaded and
    /// the hull points standing on a slab or roof all count; an empty list is "measured, touching nothing".
    /// </summary>
    public void ReportFacilityTouch(IReadOnlyList<string?> contactFacilities)
    {
        _facilityTouch.Clear();
        for (var i = 0; i < contactFacilities.Count; i++)
            _facilityTouch.Add(contactFacilities[i]);
        _facilityTouchStamp = Stopwatch.GetTimestamp();
        _facilityTouchReported = true;
        _facilityTouchVessel = PrimaryVesselIndex;
    }

    /// <summary>
    /// The facility the controlled vessel touches right now, or null (plan 213). Two sources are merged:
    /// the probe's report, and the pad deck. The probe never sees the pad as a contact, because the deck is a sim-side
    /// surface (<c>_standingOnPadDeck</c>, held at the pad's rest radius) and the pad's slab is ground-tagged, which
    /// the probe's sweep skips; so a landed vessel on the deck counts as one <c>LaunchPad</c> contact.
    /// </summary>
    public string? TouchedFacility()
    {
        var merged = new List<string?>();
        if (_facilityTouchReported && _facilityTouchVessel == PrimaryVesselIndex
            && (Stopwatch.GetTimestamp() - _facilityTouchStamp) * 1000 / Stopwatch.Frequency <= FacilityTouchMaxAgeMilliseconds)
            merged.AddRange(_facilityTouch);
        // Plan 443: a structure of the assembly building or the hangar counts only at the levels it stands at (the heads build the
        // current level's prefab, so this only guards a report made before an upgrade or a downgrade reached the world).
        merged.RemoveAll(n => n is not null && !FacilityStructures.IsAvailable(n, StructureLevelOf));
        if (StandingOnPadDeck)
            merged.Add(FacilityBiomes.LaunchPadName);
        return FacilityBiomes.Pick(merged);
    }

    private int StructureLevelOf(string building) =>
        Facilities is { Leveled: true } levels ? levels.StockLevelOf(building) : Periapsis.Sim.Career.FacilityBuildings.MaxLevel;

    /// <summary>True while the controlled vessel is landed on the launch pad's deck (the sim-side pad rest).</summary>
    public bool StandingOnPadDeck => SpawnedOnPad && IsLanded && !IsCrashed && _standingOnPadDeck;

    /// <summary>Diagnostic (plan 213): where the facility biome came from, for the harness.</summary>
    public string FacilityTouchDiagnostic()
    {
        var ageMs = _facilityTouchReported ? (Stopwatch.GetTimestamp() - _facilityTouchStamp) * 1000 / Stopwatch.Frequency : -1;
        return "padDeck=" + StandingOnPadDeck + ", probe=[" + string.Join(",", _facilityTouch) + "]"
            + (_facilityTouchReported ? ", age " + ageMs + " ms" : ", never reported")
            + ", touched=" + (TouchedFacility() ?? "none");
    }

    /// <summary>The controlled vessel's situation (landed, flying, sub-orbital, orbiting, escaping).</summary>
    public VesselSituation PrimarySituation()
    {
        var body = FindBody(World, World.Vessels[PrimaryVesselIndex].Vessel.DominantBodyId);
        return ClassifySituation(IsVesselLanded(PrimaryVesselIndex), body, PositionOf(PrimaryVesselIndex, body), IsSplashed);
    }
}
