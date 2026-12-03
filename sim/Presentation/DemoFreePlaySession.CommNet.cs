// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Scene;
using Periapsis.Sim.Career;
using Periapsis.Sim.CommNet;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Commnet steps 01 and 02 in the session: a vessel's antenna power, the ground stations and the deep space network's power, and the debug readout of them (plan 428 adds the link lines to it, in DemoFreePlaySession.CommNetwork.cs):
/// nothing here decides whether a vessel is connected.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private GroundStationSet? _groundStations;

    /// <summary>
    /// Reads the install's ground station data, called once on first use (it opens a large scene file, so it is not read at start-up). The head sets it; null leaves the set empty.
    /// </summary>
    public Func<GroundStationData?>? GroundStationReader { get; set; }

    /// <summary>The ground stations of this game, built on first use from <see cref="GroundStationReader"/> and the world's bodies; empty when there is no install data.</summary>
    public GroundStationSet GroundStations
    {
        get
        {
            if (_groundStations is not null)
                return _groundStations;
            GroundStationData? data = null;
            try
            {
                data = GroundStationReader?.Invoke();
            }
            catch (Exception)
            {
                // The install's scene file could not be read: the readout says there are no stations.
            }
            return _groundStations = GroundStationSet.FromInstall(data, World.Bodies);
        }
    }

    /// <summary>Replaces the station set (a test or a head that built its own).</summary>
    public void SetGroundStations(GroundStationSet stations) => _groundStations = stations ?? GroundStationSet.Empty;

    /// <summary>
    /// The tracking station level whose DSN power applies: its level in a career game, the top level elsewhere (sandbox and science have no levels; commnet step 08 may add a
    /// game option) <c>[H]</c>.
    /// </summary>
    public int DsnLevel => Facilities is { Leveled: true } levels ? levels.LevelOf(FacilityBuildings.TrackingStation) : Facilities?.MaxLevelOf(FacilityBuildings.TrackingStation) ?? FacilityBuildings.MaxLevel;

    /// <summary>The DSN power in metres at <see cref="DsnLevel"/>, or null when the limits table records none (the install holds no figure; docs/38).</summary>
    public double? DsnPowerNow => DsnPowerRules.AtLevel(Facilities?.Table ?? FacilityLimitsTable.Current, DsnLevel);

    /// <summary>The antennas of vessel <paramref name="vesselIndex"/>, grouped by type with the combined power; an empty summary for an unknown vessel.</summary>
    public VesselAntennaSummary AntennaSummaryOf(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return VesselAntennas.Summarise(Array.Empty<VesselAntennaPart>());
        var entry = World.Vessels[vesselIndex];
        var antennaParts = new List<VesselAntennaPart>();
        var feedHits = AntennaFeedHitsOf(vesselIndex);
        foreach (var part in parts)
        {
            var modules = WithFeedBonus(TransmitterModulesOf(part.PartName), part.PartInstanceId, feedHits);
            if (modules.Count == 0)
                continue;
            var deployable = IsDeployGatedAntenna(part.PartName ?? ""); // plan 1571: a dish tied to its deploy clip relays only when out
            antennaParts.Add(new VesselAntennaPart(part.PartInstanceId, part.PartName ?? "", modules, deployable, deployable && DeployStateOf(entry, part.PartInstanceId).IsExtended && !IsBroken(entry, part.PartInstanceId)));
        }
        return VesselAntennas.Summarise(antennaParts);
    }

    /// <summary>
    /// The debug readout of a vessel's antennas and the network's home end (commnet steps 01 and 02), one line each: the antenna power by type, every antenna, the DSN power at the
    /// tracking station's level (or that it is not recorded) and the ground stations with their position on the home body.
    /// </summary>
    public IReadOnlyList<string> CommNetReadout(int vesselIndex)
    {
        var lines = new List<string>();
        var summary = AntennaSummaryOf(vesselIndex);
        lines.Add("Antennas: " + summary.DebugLine);
        foreach (var antenna in summary.Antennas)
        {
            var d = antenna.Definition;
            lines.Add(string.Format(CultureInfo.InvariantCulture, "  {0} {1}: {2} {3}{4}{5}", antenna.PartName, antenna.ModuleIndex, AntennaDefinition.TypeWord(d.Type),
                AntennaUnits.Format(d.PowerMetres), d.Combinable ? ", combines" + (d.CombinableStated ? "" : " (default)") : "", antenna.Active ? "" : ", retracted"));
        }
        var dsn = DsnPowerNow;
        lines.Add(string.Format(CultureInfo.InvariantCulture, "DSN power (tracking station level {0}): {1}", DsnLevel, dsn is { } p ? AntennaUnits.Format(p) : "not recorded"));
        var stations = GroundStations;
        lines.Add(stations.Stations.Count == 0 ? "Ground stations: none" : "Ground stations: " + stations.Stations.Count.ToString(CultureInfo.InvariantCulture)
            + " (" + stations.Stations.Count(s => s.IsHome).ToString(CultureInfo.InvariantCulture) + " home)");
        foreach (var s in stations.Stations)
            lines.Add(string.Format(CultureInfo.InvariantCulture, "  {0}{1}: {2:F2}, {3:F2}", s.IsHome ? "home " : "", string.IsNullOrEmpty(s.Name) ? s.Id : s.Name,
                s.LatitudeRadians * 180.0 / System.Math.PI, s.LongitudeRadians * 180.0 / System.Math.PI));
        lines.AddRange(CommNetLinkReadout(vesselIndex));
        return lines;
    }
}
