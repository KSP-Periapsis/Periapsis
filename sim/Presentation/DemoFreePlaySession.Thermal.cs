// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Thermal;

namespace Periapsis.Sim.Presentation;

/// <summary>One part's temperature for the HUD, overlay and harness (plan 070 §G).</summary>
/// <param name="ExposedFraction">Windward face area over total face area: how much of the part meets the flow.</param>
/// <param name="AblatorUnits">Ablator left on the part, resource units (plan 118); 0 with none.</param>
/// <param name="AblatorMaxUnits">Ablator the part holds when full, resource units; 0 for a part with no ablator.</param>
public readonly record struct PartThermalReadout(
    string InstanceId,
    string Title,
    double Kelvin,
    double LimitKelvin,
    double ExposedFraction,
    double ExposedArea,
    double AblatorUnits = 0,
    double AblatorMaxUnits = 0)
{
    /// <summary>True when the part carries ablator (full or spent).</summary>
    public bool HasAblator => AblatorMaxUnits > 0;

    /// <summary>Ablator left as a fraction of full, 0 with none.</summary>
    public double AblatorFraction => AblatorMaxUnits > 0 ? AblatorUnits / AblatorMaxUnits : 0;

    /// <summary>Temperature as a fraction of the limit.</summary>
    public double Ratio => LimitKelvin > 0 ? Kelvin / LimitKelvin : 0;
}

/// <summary>Plan 070: per-part heating of the active vessel, overheat destruction and on-rails relaxation.</summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Dictionary<string, PartThermalKeys> _thermalKeysByPartName = new(StringComparer.Ordinal);
    private IReadOnlyList<PartThermalReadout> _thermalReadouts = Array.Empty<PartThermalReadout>();
    private (double Time, IReadOnlyList<string> PartIds, string Message)? _lastOverheat;

    /// <summary>Per-part temperatures of the active vessel after the last step, hottest (by ratio) first.</summary>
    public IReadOnlyList<PartThermalReadout> ThermalReadouts => _thermalReadouts;

    /// <summary>The hottest part's temperature over its limit, 0 with no readout.</summary>
    public double HottestThermalRatio => _thermalReadouts.Count > 0 ? _thermalReadouts[0].Ratio : 0;

    /// <summary>The last overheat that destroyed parts: when, which, and the HUD text ("X overheated").</summary>
    public (double Time, IReadOnlyList<string> PartIds, string Message)? LastOverheat => _lastOverheat;

    /// <summary>Wall time of the last thermal step, ms (plan 070 performance row).</summary>
    public double LastThermalMilliseconds { get; private set; }

    /// <summary>The thermal keys of a part (plan 070 §B), cached by part name; fallbacks without a catalogue entry.</summary>
    private PartThermalKeys ThermalKeys(string partName)
    {
        if (_thermalKeysByPartName.TryGetValue(partName, out var keys))
            return keys;
        PartDefinition? def = null;
        _partCatalogueByName?.TryGetValue(partName, out def);
        keys = PartThermal.Read(def!);
        _thermalKeysByPartName[partName] = keys;
        return keys;
    }

    /// <summary>
    /// Test and harness seam: set one part's temperature on the active vessel. Returns false when no
    /// such part exists.
    /// </summary>
    public bool SetPartTemperature(string partInstanceId, double kelvin)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return false;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { } parts || !parts.Any(p => p.PartInstanceId == partInstanceId))
            return false;
        var map = entry.PartTemperatures is { } existing
            ? new Dictionary<string, double>(existing, StringComparer.Ordinal)
            : new Dictionary<string, double>(StringComparer.Ordinal);
        map[partInstanceId] = kelvin;
        World.SetPartTemperatures(PrimaryVesselIndex, map);
        RefreshThermalReadouts(map, null);
        return true;
    }

    /// <summary>
    /// Ambient temperature at the vessel: the atmosphere's where it has one, else the designed space
    /// value (<see cref="PartThermalModel.SpaceAmbientKelvin"/>).
    /// </summary>
    private static double AmbientKelvin(AtmosphereSource? atmosphere, PhysicsState phys, out double density, out double altitude)
    {
        density = 0;
        altitude = 0;
        if (atmosphere is not { } atm)
            return PartThermalModel.SpaceAmbientKelvin;
        altitude = atm.Altitude(phys.Position.Magnitude);
        var sample = atm.SampleAltitude(altitude);
        density = sample.Density;
        return sample.Temperature is double t && t > 0 && density > 0 ? t : PartThermalModel.SpaceAmbientKelvin;
    }

    /// <summary>
    /// Plan 070 §C/§E: one thermal step for the active vessel after its physics step. Exposure comes
    /// from the drag cubes and occlusion the aero uses, in the same body frame; temperatures live on
    /// the <see cref="World"/> vessel (so staging, part loss and saves carry them). Parts above their
    /// limit are destroyed in one batch.
    /// </summary>
    private void StepThermal(double deltaTime, AtmosphereSource? atmosphere, BodyRecord body)
    {
        if (deltaTime <= 0 || IsCrashed || World.Vessels.Count <= PrimaryVesselIndex || !TryPrimaryPhys(out var phys, out _))
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return;

        if (_physicsConfig is { } cfg && _currentWarpRate > cfg.ThermalMaxIntegrationWarp)
        {
            RelaxThermalOnRails(deltaTime, atmosphere);
            return;
        }

        var start = System.Diagnostics.Stopwatch.GetTimestamp();

        var snap = BuildThermalSnapshot(entry, parts, phys, atmosphere, body);
        var ambient = snap.Ambient;
        var flow = snap.Flow;
        var inputs = snap.Inputs;
        var temps = snap.Temps;
        var index = snap.Index;
        var links = snap.Links;
        var inventory = snap.Inventory;
        var ablatorTankIndex = snap.AblatorTankIndex;
        var exposure = snap.Exposure;
        var bodyParts = snap.BodyParts;
        var occlusion = snap.Occlusion;
        var velocityBody = snap.VelocityBody;

        var stepResult = PartThermalModel.StepAblating(inputs, temps, links, flow, deltaTime);
        var next = stepResult.Temperatures;
        var overheated = stepResult.Overheated;
        var map = new Dictionary<string, double>(parts.Count, StringComparer.Ordinal);
        for (var i = 0; i < parts.Count; i++)
            map[parts[i].PartInstanceId] = next[i];
        World.SetPartTemperatures(PrimaryVesselIndex, map);
        DrainAblator(inventory, ablatorTankIndex, stepResult.AblatorLostKg);
        StepCanopies(parts, bodyParts, occlusion, velocityBody, temps, index, flow, ambient, deltaTime);
        RefreshThermalReadouts(map, exposure);
        LastThermalMilliseconds = (System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;

        if (overheated.Count > 0)
            ApplyOverheat(overheated.Select(i => parts[i].PartInstanceId).ToList(), body);
    }

    /// <summary>Everything one thermal step reads, built from the current state (plan 129 split it out so the budget can be read).</summary>
    private sealed record ThermalSnapshot(
        double Ambient, double Density, double Speed, double Mach, ThermalFlow Flow,
        PartThermalInput[] Inputs, double[] Temps, Dictionary<string, int> Index, List<ThermalLink> Links,
        ResourceInventory? Inventory, int[] AblatorTankIndex,
        IReadOnlyDictionary<string, (double ExposedArea, double TotalArea)> Exposure,
        IReadOnlyList<CraftAssemblyPart>? BodyParts, VesselDragOcclusion? Occlusion, Vec3 VelocityBody);

    private sealed class ThermalStatic
    {
        public Dictionary<string, int> Index = new(StringComparer.Ordinal);
        public List<ThermalLink> Links = new();
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<IReadOnlyList<CraftAssemblyPart>, ThermalStatic> ThermalStaticCache = new();

    /// <summary>The part index and the conduction links (each part to its parent) of a part list, cached by the list's identity. Read-only for every caller.</summary>
    private ThermalStatic ThermalListStatic(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var made = ThermalStaticCache.GetOrCreateValue(PartListLineage.RootOf(parts));
        lock (made)
        {
            if (made.Index.Count > 0 || parts.Count == 0)
                return made;
            var index = made.Index;
            for (var i = 0; i < parts.Count; i++)
                index[parts[i].PartInstanceId] = i;
            var links = made.Links;
            for (var i = 0; i < parts.Count; i++)
            {
                if (parts[i].ParentInstanceId is { } parent && index.TryGetValue(parent, out var j) && j != i)
                    links.Add(new ThermalLink(i, j, PartThermalModel.Conductance(
                        ThermalKeys(parts[i].PartName).Conductivity, ThermalKeys(parts[j].PartName).Conductivity)));
            }
            return made;
        }
    }

    private ThermalSnapshot BuildThermalSnapshot(Periapsis.Sim.World.WorldVessel entry, IReadOnlyList<CraftAssemblyPart> parts,
        PhysicsState phys, AtmosphereSource? atmosphere, BodyRecord body)
    {
        // The flow, in the frame the atmosphere co-rotates with (plan 021a).
        var ambient = AmbientKelvin(atmosphere, phys, out var density, out var altitude);
        var vAtm = phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        var speed = vAtm.Magnitude;
        var flow = ThermalFlow.Vacuum(ambient);
        var machNumber = 0.0;
        if (atmosphere is { } atm && density > 0 && speed > 0)
        {
            var mach = machNumber = PhysicsIntegrator.ComputeMach(atm, altitude, speed);
            var scalar = _physicsConfig?.MachTemperatureScalar ?? 21.0;
            var exponent = _physicsConfig?.MachTemperatureVelocityExponent ?? 0.75;
            flow = new ThermalFlow(ambient,
                PartThermalModel.RecoveryTemperature(ambient, speed, mach, scalar, exponent,
                    _physicsConfig?.MachTempLerpStartMach ?? PartThermalModel.MachBandLow,
                    _physicsConfig?.MachTempLerpEndMach ?? PartThermalModel.MachBandHigh,
                    _physicsConfig?.MachTempLerpExponent ?? 1.0),
                PartThermalModel.ConvectiveCoefficient(density, speed) * ReentryHeatScale);
        }

        // Exposure: the same cubes, occlusion and body frame VesselAeroSampler.Sample is fed (StepPowered).
        IReadOnlyDictionary<string, (double ExposedArea, double TotalArea)> exposure =
            new Dictionary<string, (double, double)>(StringComparer.Ordinal);
        IReadOnlyList<CraftAssemblyPart>? bodyParts = null;
        VesselDragOcclusion? occlusion = null;
        var velocityBody = Vec3.Zero;
        if (_dragCubesByPartName is not null)
        {
            bodyParts = ToBodyFrameAboutCom(parts, MassOf(parts).Com);
            occlusion = ReferenceEquals(_dragOcclusionParts, parts) ? _dragOcclusion
                : _partCatalogueByName is not null
                    ? DragOcclusion.Compute(parts, _partCatalogueByName, _dragCubesByPartName,
                        VesselAeroSampler.DefaultDragCubeLabel, _liftingSurfacesByPartName, entry.SelectedVariants, ServoFractions(entry, ServoParts))
                    : null;
            if (occlusion is not null)
            {
                occlusion = ApplyEnclosures(occlusion, entry);
                // Plan 493: the heat area follows the same deploy cubes the drag flies (an inflated shield's A cube, an open bay,
                // extended gear), not the folded cube every part was heated by before.
                if (DeployCubeOverrides(PrimaryVesselIndex, parts, null) is { } deployCubes)
                    occlusion = occlusion with { CubeOverrides = deployCubes };
            }
            velocityBody = EffectiveAttitude.Inverse.Rotate(vAtm);
            exposure = VesselAeroSampler.SampleExposure(Quat.Identity, velocityBody, bodyParts, _dragCubesByPartName,
                dragOcclusion: occlusion);
        }

        var stored = entry.PartTemperatures;
        var inventory = entry.Inventory as ResourceInventory;
        var ablatorTankIndex = new int[parts.Count];
        var inputs = new PartThermalInput[parts.Count];
        var temps = new double[parts.Count];
        // Plan 401: the index and the conduction links depend on the part list alone; built once per list.
        var listStatic = ThermalListStatic(parts);
        var index = listStatic.Index;
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var keys = ThermalKeys(p.PartName);
            var (exposed, total) = exposure.TryGetValue(p.PartInstanceId, out var e) ? e : (0.0, FallbackRadiatingArea);
            var heat = _burningEnginePartIds.Contains(p.PartInstanceId)
                ? PartThermalModel.EngineHeat(keys.HeatProduction, _controls.Throttle)
                : 0;
            ablatorTankIndex[i] = -1;
            double ablatorKg = 0;
            AblatorSpec? ablatorSpec = null;
            double ablatorMaxKg = 0;
            if (_ablatorsByPartName is not null && inventory is not null
                && _ablatorsByPartName.TryGetValue(p.PartName, out var ablator))
            {
                ablatorTankIndex[i] = AblatorTankIndex(inventory, p.PartInstanceId, ablator.ResourceName);
                if (ablatorTankIndex[i] >= 0)
                {
                    var at = inventory.Tanks[ablatorTankIndex[i]];
                    ablatorKg = AblatorKg(at, at.Amount);
                    ablatorMaxKg = AblatorKg(at, at.MaxAmount);
                    ablatorSpec = new AblatorSpec(ablator.LossExp, ablator.LossConst,
                        ablator.PyrolysisLossFactor * 1000.0, ablator.ReentryConductivity, ablator.AblationTempThresh);
                }
            }
            inputs[i] = new PartThermalInput(p.PartInstanceId,
                PartThermalModel.HeatCapacity(p.MassKg ?? FallbackPartMassKg, keys.ThermalMassModifier),
                keys.LimitKelvin, keys.Emissivity, exposed, total > 0 ? total : FallbackRadiatingArea, heat,
                ablatorKg, ablatorSpec, ablatorMaxKg);
            temps[i] = stored is not null && stored.TryGetValue(p.PartInstanceId, out var t) ? t : ambient;
        }

        var links = listStatic.Links;

        return new ThermalSnapshot(ambient, density, speed, machNumber, flow, inputs, temps, index, links, inventory,
            ablatorTankIndex, exposure, bodyParts, occlusion, velocityBody);
    }

    /// <summary>One conduction link of a part: the partner, and the conductance, W/K.</summary>
    public readonly record struct ThermalLinkReadout(string PartnerInstanceId, string PartnerName, double ConductanceWattsPerKelvin);

    /// <summary>
    /// One part's heat budget at the current state (plan 129): the thermal inputs the next step would use and the flows
    /// they give at the part's current temperature. Read-only. Flows are W into the part (convective and conductive
    /// positive when the part gains heat, radiative positive when it loses it).
    /// </summary>
    public sealed record PartThermalBudget(
        string InstanceId, string PartName, string Title, string? ParentInstanceId,
        double MassKg, double HeatCapacity, double Kelvin, double LimitKelvin, double Emissivity,
        double ExposedArea, double TotalArea,
        double AmbientKelvin, double Density, double Speed, double Mach, double RecoveryKelvin, double ConvectiveCoefficient,
        double ConvectiveWatts, double RadiativeWatts, double ConductiveWatts, double InternalWatts,
        IReadOnlyList<ThermalLinkReadout> Links);

    /// <summary>
    /// Plan 129: the heat budget of every part of the active vessel whose part name or title contains
    /// <paramref name="partNameFragment"/> (case-insensitive). Empty with no match or no vessel. No behaviour change.
    /// </summary>
    public IReadOnlyList<PartThermalBudget> ThermalBudget(string partNameFragment)
    {
        var result = new List<PartThermalBudget>();
        if (World.Vessels.Count <= PrimaryVesselIndex || !TryPrimaryPhys(out var phys, out var body))
            return result;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { Count: > 0 } parts)
            return result;
        var snap = BuildThermalSnapshot(entry, parts, phys, PrimaryAtmosphere(), body);
        for (var i = 0; i < parts.Count; i++)
        {
            var p = parts[i];
            var title = PartTitle(p.PartName);
            if (p.PartName.IndexOf(partNameFragment, StringComparison.OrdinalIgnoreCase) < 0
                && title.IndexOf(partNameFragment, StringComparison.OrdinalIgnoreCase) < 0)
                continue;
            var input = snap.Inputs[i];
            var t = snap.Temps[i];
            var convective = snap.Flow.ConvectiveCoefficient * input.ExposedArea * (snap.Flow.RecoveryKelvin - t);
            var radiative = input.Emissivity * PartThermalModel.StefanBoltzmann * input.TotalArea
                * (System.Math.Pow(t, 4) - System.Math.Pow(snap.Flow.AmbientKelvin, 4));
            var links = new List<ThermalLinkReadout>();
            var conductive = 0.0;
            foreach (var link in snap.Links)
            {
                var other = link.A == i ? link.B : link.B == i ? link.A : -1;
                if (other < 0)
                    continue;
                links.Add(new ThermalLinkReadout(parts[other].PartInstanceId, parts[other].PartName, link.ConductanceWattsPerKelvin));
                conductive += link.ConductanceWattsPerKelvin * (snap.Temps[other] - t);
            }
            result.Add(new PartThermalBudget(p.PartInstanceId, p.PartName, title, p.ParentInstanceId,
                p.MassKg ?? FallbackPartMassKg, input.HeatCapacity, t, input.LimitKelvin, input.Emissivity,
                input.ExposedArea, input.TotalArea,
                snap.Flow.AmbientKelvin, snap.Density, snap.Speed, snap.Mach, snap.Flow.RecoveryKelvin, snap.Flow.ConvectiveCoefficient,
                convective, radiative, conductive, input.HeatWatts, links));
        }
        return result;
    }

    // ── Plan 119: parachute canopy heat ──
    // Persistence (plan 119 §5): the canopy temperature is NOT saved. It lives here, per session, and a chute that is open
    // with no entry (a loaded game, a vessel switch, a new session) is seeded again from its part's temperature. Entries
    // for chutes that are no longer open are dropped every step.
    private readonly Dictionary<string, double> _canopyKelvin = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _canopyExposedArea = new(StringComparer.Ordinal);

    /// <summary>The canopy temperature of an open chute on the primary, K; false when it has none (stowed, armed, cut, or not a chute).</summary>
    public bool TryGetCanopyKelvin(string partInstanceId, out double kelvin) =>
        _canopyKelvin.TryGetValue(partInstanceId, out kelvin);

    /// <summary>
    /// Test and harness seam: set an open chute's canopy temperature on the active vessel. False when the chute has no
    /// canopy temperature (it is not open).
    /// </summary>
    public bool SetCanopyTemperature(string partInstanceId, double kelvin)
    {
        if (!_canopyKelvin.ContainsKey(partInstanceId))
            return false;
        _canopyKelvin[partInstanceId] = kelvin;
        RefreshThermalReadouts(World.Vessels[PrimaryVesselIndex].PartTemperatures
            ?? new Dictionary<string, double>(StringComparer.Ordinal), null);
        return true;
    }

    /// <summary>
    /// Plan 119 §2/§3: heat every open canopy on the primary one step, seed the ones that just opened from their part's
    /// temperature, drop the ones that closed, and cut any canopy above its limit through the chute's own cut path
    /// (the part stays, the packed cube returns). The message goes out through <see cref="LastOverheat"/>.
    /// </summary>
    private void StepCanopies(IReadOnlyList<CraftAssemblyPart> parts, IReadOnlyList<CraftAssemblyPart>? bodyParts,
        VesselDragOcclusion? occlusion, Vec3 velocityBody, double[] partTemps, Dictionary<string, int> index,
        ThermalFlow flow, double ambient, double deltaTime)
    {
        var states = World.Vessels[PrimaryVesselIndex].ParachuteStates;
        if (_parachuteDataByPartName is not { Count: > 0 } || _dragCubesByPartName is null || bodyParts is null
            || states is not { Count: > 0 })
        {
            _canopyKelvin.Clear();
            _canopyExposedArea.Clear();
            return;
        }

        // The deployed cube of each open chute, as the drag samples it.
        List<CraftAssemblyPart>? openBody = null;
        Dictionary<string, DragCube>? cubes = null;
        for (var i = 0; i < parts.Count; i++)
        {
            var id = parts[i].PartInstanceId;
            if (!_parachuteDataByPartName.ContainsKey(parts[i].PartName)
                || !states.TryGetValue(id, out var state) || !state.IsOpen
                || !_dragCubesByPartName.TryGetValue(parts[i].PartName, out var partCubes)
                || DragCubeBlend.ForParachuteState(state, partCubes) is not { } cube)
                continue;
            (openBody ??= new List<CraftAssemblyPart>()).Add(bodyParts[i]);
            (cubes ??= new Dictionary<string, DragCube>(StringComparer.Ordinal))[id] = cube;
        }

        if (openBody is null || cubes is null)
        {
            _canopyKelvin.Clear();
            _canopyExposedArea.Clear();
            return;
        }

        var chuteOcclusion = occlusion is not null
            ? occlusion with { CubeOverrides = cubes }
            : new VesselDragOcclusion(new Dictionary<string, double[]>(), new Dictionary<string, string>(), CubeOverrides: cubes);
        var areas = VesselAeroSampler.SampleExposure(Quat.Identity, velocityBody, openBody, _dragCubesByPartName,
            dragOcclusion: chuteOcclusion);

        foreach (var stale in _canopyKelvin.Keys.Where(k => !cubes.ContainsKey(k)).ToList())
        {
            _canopyKelvin.Remove(stale);
            _canopyExposedArea.Remove(stale);
        }

        List<string>? burntIds = null;
        List<string>? burntTitles = null;
        foreach (var part in openBody)
        {
            var id = part.PartInstanceId;
            var module = _parachuteDataByPartName[part.PartName];
            var area = areas.TryGetValue(id, out var a) ? a.ExposedArea : 0.0;
            if (!_canopyKelvin.TryGetValue(id, out var kelvin))
                kelvin = index.TryGetValue(id, out var pi) ? partTemps[pi] : ambient;
            kelvin = CanopyThermalModel.Step(kelvin, area, module, flow, deltaTime);
            _canopyKelvin[id] = kelvin;
            _canopyExposedArea[id] = area;
            if (CanopyThermalModel.IsBurnt(kelvin, module))
            {
                (burntIds ??= new List<string>()).Add(id);
                (burntTitles ??= new List<string>()).Add(PartTitle(part.PartName));
            }
        }

        if (burntIds is null || burntTitles is null)
            return;
        var next = new Dictionary<string, ParachuteState>(states, StringComparer.Ordinal);
        foreach (var id in burntIds)
        {
            next[id] = states[id].ManualCut();
            _canopyKelvin.Remove(id);
            _canopyExposedArea.Remove(id);
        }
        World.SetParachuteStates(PrimaryVesselIndex, next);
        _lastOverheat = (UniversalTime, burntIds, FormatCanopyBurnMessage(burntTitles));
    }

    /// <summary>"Mk16 canopy burned"; several at once: "A, B canopies burned".</summary>
    public static string FormatCanopyBurnMessage(IReadOnlyList<string> titles) =>
        titles.Count == 1 ? titles[0] + " canopy burned" : string.Join(", ", titles) + " canopies burned";

    private string PartTitle(string partName) =>
        _partCatalogueByName is not null && _partCatalogueByName.TryGetValue(partName, out var def)
            ? PartNameResolver.ResolveDisplayName(def, Localization)
            : partName;

    /// <summary>Tank index of <paramref name="resourceName"/> owned by the part, or -1.</summary>
    private static int AblatorTankIndex(ResourceInventory inventory, string partInstanceId, string resourceName)
    {
        for (var i = 0; i < inventory.Tanks.Count; i++)
        {
            var t = inventory.Tanks[i];
            if (string.Equals(t.OwnerPartInstanceId, partInstanceId, StringComparison.Ordinal)
                && string.Equals(t.Definition.Name, resourceName, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    /// <summary>Kilograms per unit of a tank's resource; an unknown (zero) density counts as 1 kg per unit (plan 118: the stock figure).</summary>
    private static double AblatorKgPerUnit(ResourceTank tank) =>
        tank.Definition.DensityKgPerUnit > 0 ? tank.Definition.DensityKgPerUnit : 1.0;

    private static double AblatorKg(ResourceTank tank, double units) => units * AblatorKgPerUnit(tank);

    /// <summary>
    /// Plan 118 §5: take each part's ablator loss out of its own tank, so vessel mass, the resource panel and the
    /// save follow. The mass the next physics step reads is the inventory's.
    /// </summary>
    private void DrainAblator(ResourceInventory? inventory, int[] tankIndex, double[] lostKg)
    {
        if (inventory is null)
            return;
        List<ResourceTank>? tanks = null;
        for (var i = 0; i < tankIndex.Length; i++)
        {
            if (tankIndex[i] < 0 || lostKg[i] <= 0)
                continue;
            tanks ??= new List<ResourceTank>(inventory.Tanks);
            var tank = tanks[tankIndex[i]];
            tanks[tankIndex[i]] = tank.WithAmount(tank.Amount - lostKg[i] / AblatorKgPerUnit(tank));
        }
        if (tanks is not null)
            World.ReplaceInventory(PrimaryVesselIndex, inventory.WithTanks(tanks));
    }

    /// <summary>Radiating area for a part with no drag cube, m^2. [H]</summary>
    private const double FallbackRadiatingArea = 1.0;

    /// <summary>Mass for a part with no mass in the assembly, kg. [H]</summary>
    private const double FallbackPartMassKg = 100.0;

    /// <summary>
    /// Plan 070 §E: destroy overheated parts through the plan 062 removal path. The message is
    /// formatted first, while the parts can still be named. Every part gone is a total loss.
    /// </summary>
    private void ApplyOverheat(IReadOnlyList<string> ids, BodyRecord body)
    {
        var message = FormatOverheatMessage(ids);
        var parts = World.Vessels[PrimaryVesselIndex].AssemblyParts;
        if (parts is null || ids.Count >= parts.Count)
        {
            _lastOverheat = (UniversalTime, ids, message);
            IsCrashed = true;
            IsLanded = false;
            return;
        }

        RecordDestruction(PrimaryVesselIndex, null, ids, primary: false); // plan 480
        World.RemoveParts(PrimaryVesselIndex, ids, BuildDryMassByInstanceId());
        RecordCrewLoss(World.LastLostCrew);
        if (_flight is { Mode: FlightMode.Physics } fs)
        {
            var newVessel = World.Vessels[PrimaryVesselIndex].Vessel;
            var mass = PrimaryInventory?.TotalMassKg ?? 1.0;
            _flight = FlightSession.FromPhysics(PhysicsState.FromRails(newVessel, body.Mu, mass), fs.Policy, fs.Name)
                .WithAttitude(fs.Attitude ?? _attitude);
        }
        RecomputeThrusterFromActivated();
        _groundClearanceMetres = null;
        _lastOverheat = (UniversalTime, ids, message);
    }

    /// <summary>"Mk1 Pod overheated", "2 × Tank, Engine overheated": the impact message's names and truncation.</summary>
    public string FormatOverheatMessage(IReadOnlyList<string> partInstanceIds, int maxParts = 3)
    {
        var entries = partInstanceIds.Select(id => new ImpactDestroyedEntry(id, 0, 0)).ToList();
        return FormatImpactMessage(entries, maxParts) + " overheated";
    }

    /// <summary>
    /// Plan 070 §F: on rails (and above the integration warp cap) temperatures relax analytically
    /// toward ambient and nothing is destroyed; a part above its limit is held just below it.
    /// </summary>
    private void RelaxThermalOnRails(double deltaTime, AtmosphereSource? atmosphere)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.PartTemperatures is not { Count: > 0 } stored || entry.AssemblyParts is not { } parts)
            return;
        var ambient = TryPrimaryPhys(out var phys, out _)
            ? AmbientKelvin(atmosphere, phys, out _, out _)
            : PartThermalModel.SpaceAmbientKelvin;
        var rate = _physicsConfig?.AnalyticLerpRateSkin ?? 0.003;
        var map = new Dictionary<string, double>(stored.Count, StringComparer.Ordinal);
        foreach (var p in parts)
        {
            if (stored.TryGetValue(p.PartInstanceId, out var t))
                map[p.PartInstanceId] = PartThermalModel.RelaxOnRails(t, ambient, deltaTime, rate, ThermalKeys(p.PartName).LimitKelvin);
        }
        World.SetPartTemperatures(PrimaryVesselIndex, map);
        if (_canopyKelvin.Count > 0 && _parachuteDataByPartName is not null)
        {
            foreach (var p in parts)
            {
                if (_canopyKelvin.TryGetValue(p.PartInstanceId, out var ck)
                    && _parachuteDataByPartName.TryGetValue(p.PartName, out var chute))
                    _canopyKelvin[p.PartInstanceId] = PartThermalModel.RelaxOnRails(ck, ambient, deltaTime, rate, chute.CanopyMaxTempKelvin);
            }
        }
        RefreshThermalReadouts(map, null);
    }

    /// <summary>The atmosphere of the primary's dominant body, or null.</summary>
    /// <summary>
    /// Plan 138: whether the primary is inside its body's atmosphere (density above zero at its radius). Rails or physics
    /// alike; false with no atmosphere data.
    /// </summary>
    private bool PrimaryInsideAtmosphere() =>
        TryPrimaryPhys(out var phys, out _) && PrimaryAtmosphere() is { } atm
        && atm.SampleRadialDistance(phys.Position.Magnitude).Density > 0;

    private AtmosphereSource? PrimaryAtmosphere() =>
        TryPrimaryPhys(out var phys, out _) && _atmospheresByBodyId is { Count: > 0 }
        && _atmospheresByBodyId.TryGetValue(phys.DominantBodyId, out var atm)
            ? atm
            : null;

    private void RefreshThermalReadouts(IReadOnlyDictionary<string, double> map,
        IReadOnlyDictionary<string, (double ExposedArea, double TotalArea)>? exposure)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].AssemblyParts is not { } parts)
        {
            _thermalReadouts = Array.Empty<PartThermalReadout>();
            return;
        }
        var previous = _thermalReadouts.ToDictionary(r => r.InstanceId, StringComparer.Ordinal);
        var inventory = World.Vessels[PrimaryVesselIndex].Inventory as ResourceInventory;
        var list = new List<PartThermalReadout>(parts.Count);
        foreach (var p in parts)
        {
            if (!map.TryGetValue(p.PartInstanceId, out var t))
                continue;
            double fraction = 0, exposedArea = 0;
            if (exposure is not null && exposure.TryGetValue(p.PartInstanceId, out var e))
            {
                exposedArea = e.ExposedArea;
                fraction = e.TotalArea > 0 ? e.ExposedArea / e.TotalArea : 0;
            }
            else if (previous.TryGetValue(p.PartInstanceId, out var old))
            {
                exposedArea = old.ExposedArea;
                fraction = old.ExposedFraction;
            }
            var title = p.PartName;
            if (_partCatalogueByName is not null && _partCatalogueByName.TryGetValue(p.PartName, out var def))
                title = PartNameResolver.ResolveDisplayName(def, Localization);
            double ablatorLeft = 0, ablatorMax = 0;
            if (inventory is not null && _ablatorsByPartName is not null
                && _ablatorsByPartName.TryGetValue(p.PartName, out var ablatorEntry))
            {
                var ti = AblatorTankIndex(inventory, p.PartInstanceId, ablatorEntry.ResourceName);
                if (ti >= 0)
                {
                    ablatorLeft = inventory.Tanks[ti].Amount;
                    ablatorMax = inventory.Tanks[ti].MaxAmount;
                }
            }
            list.Add(new PartThermalReadout(p.PartInstanceId, title, t, ThermalKeys(p.PartName).LimitKelvin, fraction, exposedArea,
                ablatorLeft, ablatorMax));
        }
        // Plan 119 §4: an open canopy is its own line.
        if (_canopyKelvin.Count > 0 && _parachuteDataByPartName is not null)
        {
            foreach (var p in parts)
            {
                if (!_canopyKelvin.TryGetValue(p.PartInstanceId, out var ck)
                    || !_parachuteDataByPartName.TryGetValue(p.PartName, out var chute))
                    continue;
                var area = _canopyExposedArea.TryGetValue(p.PartInstanceId, out var ca) ? ca : 0.0;
                list.Add(new PartThermalReadout(p.PartInstanceId + CanopyThermalModel.ReadoutSuffix,
                    PartTitle(p.PartName) + " canopy", ck, chute.CanopyMaxTempKelvin, area > 0 ? 1.0 : 0.0, area));
            }
        }
        list.Sort((a, b) => b.Ratio.CompareTo(a.Ratio));
        _thermalReadouts = list;
    }
}
