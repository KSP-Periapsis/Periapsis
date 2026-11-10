// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Txt = Periapsis.Data.Localization.OwnText;
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Science;
using Periapsis.Sim.Scanning;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1402 (docs/plans/1400-scansat.md S1, S3): the generic scan coverage layer in the session. Every vessel that carries a scanner module (<see cref="ScannerSpecs"/>: the SCANsat parts, and any mod's module registered
/// as a <see cref="ScannerModuleDefinition"/>) scans the body it is over whenever time advances, loaded or not: <see cref="StepScanning"/> walks the ground track from the last scan to now along the vessel's orbit,
/// stepped by angle (<see cref="ScanPass"/>), so the warp rate does not change the result. The coverage is a <see cref="ScanCoverageStore"/>, saved in the resource scenario node, and read through
/// <see cref="ScanPercent(string, int)"/>, <see cref="ScanIsScanned"/> and <see cref="ScanMaps"/>. A landed vessel scans nothing [H] (the mod's own rule skips its time refinement; a landed sensor is below every
/// minimum altitude of the shipped parts). Altitude is above sea level, not above the terrain [H] (the mod's first sample uses the radar altitude).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The least game seconds between two scans of a vessel (the mod scans once a real second; ours once a game second, which at 1x is the same).</summary>
    public const double ScanIntervalSeconds = 1.0;

    /// <summary>The share of an orbit a scan interval may span before it is split, whatever the ground points say (aliasing guard).</summary>
    private const double ScanOrbitFraction = 1.0 / 16.0;

    private ScanCoverageStore? _scanStore;
    private double? _lastScanUt;

    // Plan 1559: Gated names the modules of the part that wait for its deploy animation (null: none).
    private sealed record ScanPart(string PartInstanceId, IReadOnlyList<(string Module, ScannerSpec Spec)> Specs, IReadOnlySet<string>? Gated = null);

    private static readonly ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, IReadOnlyList<ScanPart>> ScanPartTables = new();

    /// <summary>The coverage of every body for every scan type (plan 1402), read from the saved game on first use.</summary>
    public ScanCoverageStore ScanMaps => _scanStore ??= ScanCoverageStore.ReadFrom(World.ResourceScenario);

    /// <summary>The coverage of a body (name) for a set of scan-type bits (<see cref="ScanTypes"/>) as a percent, 0 to 100.</summary>
    public double ScanPercent(string bodyName, int scanTypeBits) => ScanMaps.Percent(bodyName, scanTypeBits);

    /// <summary>The coverage of a body for a scan type by name (<c>AltimetryLoRes</c>, <c>Biome</c>, <c>ResourceHiRes</c>, ...; an unknown name reads 0).</summary>
    public double ScanPercent(string bodyName, string scanType) => ScanMaps.Percent(bodyName, ScanTypes.Parse(scanType));

    /// <summary>Whether the cell under a point of a body is covered for every bit of the set.</summary>
    public bool ScanIsScanned(string bodyName, int scanTypeBits, double latitudeDegrees, double longitudeDegrees) =>
        ScanMaps.IsScanned(bodyName, scanTypeBits, latitudeDegrees, longitudeDegrees);

    private IReadOnlyList<ScanPart> ScanPartsOf(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_partCatalogueByName is not { } catalogue)
            return Array.Empty<ScanPart>();
        return ScanPartTables.GetValue(parts, list =>
        {
            List<ScanPart>? found = null;
            foreach (var part in list)
            {
                if (part.PartName is not { } name || !catalogue.TryGetValue(name, out var def))
                    continue;
                var bound = part.BoundDefinition(def);
                var specs = ScannerSpecs.Of(bound);
                if (specs.Count > 0)
                    (found ??= new List<ScanPart>()).Add(new ScanPart(part.PartInstanceId, specs, ModuleBehaviourRegistry.DeployGatedModules(bound)));
            }
            return found is null ? Array.Empty<ScanPart>() : found;
        });
    }

    /// <summary>The scanners of a vessel that are on and powered now (a stopped one, or one that needs charge when the pool is empty, is left out).</summary>
    private List<ScannerSpec> ActiveScanners(int vesselIndex, WorldVessel entry)
    {
        var active = new List<ScannerSpec>();
        if (entry.AssemblyParts is not { } parts)
            return active;
        var carriers = ScanPartsOf(parts);
        if (carriers.Count == 0)
            return active;
        var inventory = vesselIndex == PrimaryVesselIndex ? PrimaryInventory : entry.Inventory;
        var pool = inventory is null ? 0.0 : PoolChargeOf(inventory);
        foreach (var carrier in carriers)
            foreach (var (module, spec) in carrier.Specs)
            {
                if (carrier.Gated is { } gated && gated.Contains(module) && !IsPartDeployed(entry, carrier.PartInstanceId))
                    continue; // plan 1559: a scanner on a stowed boom scans nothing
                if (ScannerSpecs.StoppedFlagOf(module) is { } stopFlag && entry.ConverterStates is { } flags && flags.TryGetValue(ConverterKey.ModuleFlag(carrier.PartInstanceId, module, stopFlag), out var stopped) && stopped)
                    continue;
                if (spec.EcRate > 0.0 && pool <= 0.0)
                    continue;
                active.Add(spec);
            }
        return active;
    }

    private bool TryScanBody(int vesselIndex, WorldVessel entry, out BodyRecord body, out Vec3 position, out Vec3 velocity)
    {
        body = default;
        position = Vec3.Zero;
        velocity = Vec3.Zero;
        if (vesselIndex == PrimaryVesselIndex && TryPrimaryPhys(out var phys, out body))
        {
            position = phys.Position;
            velocity = phys.Velocity;
            return true;
        }
        body = FindBody(World, entry.Vessel.DominantBodyId);
        if (PositionOf(vesselIndex, body) is not { } state)
            return false;
        position = state.Position;
        velocity = state.Velocity;
        return true;
    }

    /// <summary>The scan sample of a body-relative inertial position at <paramref name="ut"/>.</summary>
    private ScanSample SampleAt(BodyRecord body, Vec3 relativePosition, double ut, bool needLight)
    {
        var fixedPoint = BodyFixedFrame.FromInertial(relativePosition, body.RotationAngleAt(ut));
        var (lat, lon, radius) = BodyFixedFrame.ToElevationSpherical(fixedPoint);
        var sunlit = true;
        if (needLight)
        {
            var sunId = FindSunBodyId();
            if (sunId >= 0 && sunId != body.Id)
            {
                var positions = BodyPropagator.ComputePositions(World.Bodies, ut);
                if (positions.TryGetValue(body.Id, out var bodyPosition) && positions.TryGetValue(sunId, out var sunPosition))
                    sunlit = Vec3.Dot(relativePosition, sunPosition - bodyPosition) > 0.0;
            }
        }
        return new ScanSample(lat * 180.0 / System.Math.PI, lon * 180.0 / System.Math.PI, radius - (body.EquatorialRadius ?? 0.0), sunlit);
    }

    /// <summary>Scans every vessel's ground track from <paramref name="fromUt"/> to <paramref name="toUt"/>.</summary>
    private void ScanVessels(double fromUt, double toUt)
    {
        for (var i = 0; i < World.Vessels.Count; i++)
        {
            var entry = World.Vessels[i];
            if (entry.Kind == VesselKind.GroundFixture || entry.AssemblyParts is null)
                continue;
            var specs = ActiveScanners(i, entry);
            if (specs.Count == 0 || IsVesselLanded(i) || !TryScanBody(i, entry, out var body, out var position, out var velocity) || body.Name is not { Length: > 0 } bodyName || body.Mu <= 0.0)
                continue;
            var radius = body.EquatorialRadius ?? 0.0;
            var el = TwoBody.ElementsFromState(body.Mu, new StateVector(position, velocity), toUt, body.Id);
            var period = el.Eccentricity < 1.0 && el.SemiMajorAxis > 0.0 ? 2.0 * System.Math.PI * System.Math.Sqrt(el.SemiMajorAxis * el.SemiMajorAxis * el.SemiMajorAxis / body.Mu) : 600.0;
            var needLight = false;
            foreach (var s in specs)
                needLight |= s.RequireLight;
            var scanBody = new ScanBody(bodyName, radius, body.SphereOfInfluenceRadius - radius);
            ScanPass.Run(ScanMaps, scanBody, specs, fromUt, toUt, period * ScanOrbitFraction, t =>
            {
                var state = TwoBody.StateFromElements(body.Mu, el, t);
                return SampleAt(body, state.Position, t, needLight);
            });
        }
    }

    /// <summary>Runs the scan for the game time that passed since the last one (once a game second at least). Called every step.</summary>
    private void StepScanning()
    {
        var ut = World.UniversalTime;
        if (_lastScanUt is not { } last || ut < last)
        {
            _lastScanUt = ut;
            return;
        }
        if (ut - last < ScanIntervalSeconds)
            return;
        _lastScanUt = ut;
        ScanVessels(last, ut);
    }

    /// <summary>Brings the scan up to now and writes the coverage into the saved scenario (called before a save).</summary>
    private void SaveScanCoverage()
    {
        if (_scanStore is null && World.ResourceScenario is null)
            return;
        var ut = World.UniversalTime;
        if (_lastScanUt is { } last && ut > last)
        {
            _lastScanUt = ut;
            ScanVessels(last, ut);
        }
        if (_scanStore is { Changed: true } store)
        {
            _ = ResourceSeed;
            store.WriteTo(World.ResourceScenario!);
            store.ClearChanged();
        }
    }

    /// <summary>The place readout of a vessel for a scanner's part window; null when it has no body position or is landed.</summary>
    private ScanReadout? ScanReadoutOf(int vesselIndex, WorldVessel entry, bool landed = false)
    {
        if (!TryScanBody(vesselIndex, entry, out var body, out var position, out _) || body.Name is not { Length: > 0 } bodyName)
            return null;
        var sample = SampleAt(body, position, World.UniversalTime, true);
        // Plan 1464: the spot under the vessel (coverage by cell, abundance there) for a resource display's row.
        return new ScanReadout(bodyName, sample.Altitude, sample.Sunlit, bits => ScanMaps.Percent(bodyName, bits))
        {
            Landed = landed,
            CoveredHere = bits => ScanMaps.IsScanned(bodyName, bits, sample.LatitudeDegrees, sample.LongitudeDegrees),
            AbundanceHere = resource => AbundanceAt(entry, resource),
        };
    }

    /// <summary>
    /// Plan 1402: collects the science of a <c>SCANexperiment</c> module into the part's store (the rule of the registered <see cref="ScanScienceModuleDefinition"/>): the experiment's science cap times the
    /// share the coverage is worth, as data. Returns null when it ran, else why not. Each body is its own subject; the ledger counts what the subject already earned.
    /// </summary>
    public string? CollectScanScience(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return Txt.Get("#PERI_sc_invalid_vessel");
        var entry = World.Vessels[vesselIndex];
        if (entry.AssemblyParts is null || !TryFindPart(entry, partInstanceId, out var part) || part.PartName is not { } name || _partCatalogueByName is null || !_partCatalogueByName.TryGetValue(name, out var def))
            return Txt.Get("#PERI_sc_no_part");
        string? experimentId = null;
        var bits = 0;
        ScanScienceModuleDefinition? scanScience = null;
        foreach (var node in part.BoundDefinition(def).SourceNode.Nodes)
        {
            var names = node.GetValues("name");
            if (string.Equals(node.Name, "MODULE", StringComparison.Ordinal) && names.Count > 0 && ModuleBehaviourRegistry.TryGet(names[0].Trim(), out var registered) && registered is ScanScienceModuleDefinition found)
            {
                // The last scan experiment module of the part wins (as before); one that names no known experiment leaves none.
                var spec = found.ReadExperiment(node);
                experimentId = spec?.ExperimentId;
                bits = spec?.TypeBits ?? 0;
                scanScience = found;
            }
        }
        if (experimentId is null || bits == 0 || scanScience is null)
            return Txt.Get("#PERI_sc_scan_no_exp");
        if (ScienceExperiments?.Find(experimentId) is not { } experiment)
            return Txt.Get("#PERI_sc_unknown_exp");
        if (!TryScanBody(vesselIndex, entry, out var body, out _, out _) || body.Name is not { Length: > 0 } bodyName)
            return Txt.Get("#PERI_sc_no_body");
        var fraction = scanScience.ScienceFraction(ScanMaps.Percent(bodyName, bits));
        if (fraction <= 0.0)
            return Txt.Get("#PERI_sc_scan_cov_low", bodyName);
        var situation = vesselIndex == PrimaryVesselIndex && CurrentScienceSituation() is { } s ? s : ScienceSituation.InSpaceHigh;
        var subject = ScienceSubjects.Build(experiment, bodyName, situation, null);
        if (HeldSubject(vesselIndex, subject.Id) is not null)
            return Txt.Get("#PERI_sc_have_result");
        var data = new ScienceData(subject.Id, experiment.Id, experiment.Title, fraction * experiment.ScienceCap * experiment.DataScale, 0.0, 1.0,
            ScienceResultText.Pick(experiment, subject) ?? "", bodyName, situation);
        AddToContainer(vesselIndex, partInstanceId, data);
        PostMessage(MessageCategory.Science, MessageSeverity.Good, Txt.Get("#PERI_sc_scan_recorded", experiment.Title),
            Txt.Get("#PERI_sc_scan_recorded_body", bodyName, (fraction * 100.0).ToString("0", CultureInfo.InvariantCulture)), toast: true);
        return null;
    }
}
