// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    private Dictionary<string, double?>? _deployableResistanceByPartName;

    /// <summary>The air-pressure and impact tolerance of a deployable part by name (<see cref="DeployableBreakage.ResistanceOf"/>), null when it has none. Cached.</summary>
    private double? DeployableResistance(string? partName)
    {
        if (partName is null || _partCatalogueByName is null)
            return null;
        _deployableResistanceByPartName ??= new Dictionary<string, double?>(StringComparer.Ordinal);
        if (!_deployableResistanceByPartName.TryGetValue(partName, out var resistance))
        {
            resistance = _partCatalogueByName.TryGetValue(partName, out var definition) ? DeployableBreakage.ResistanceOf(definition) : null;
            _deployableResistanceByPartName[partName] = resistance;
        }
        return resistance;
    }

    /// <summary>
    /// Plan 332: an extended panel, antenna or radiator is a plate that sticks out of its part, so it gets its own colliders, following its deploy state: the part's
    /// single sphere is replaced by the spheres that cover the deploy-blended drag cube (<see cref="DeployableBreakage.CoverSpheres"/>), turned by the part's rotation.
    /// A part that is not extended keeps its ordinary sphere.
    /// </summary>
    private IReadOnlyList<CollisionSphere> WithDeployableColliders(IReadOnlyList<CollisionSphere> spheres, IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (spheres.Count == 0 || parts.Count == 0 || _partCatalogueByName is null || _dragCubesByPartName is null
            || World.Vessels.Count <= PrimaryVesselIndex)
            return spheres;

        List<CollisionSphere>? covers = null;
        HashSet<string>? replaced = null;
        Vec3? com = null;
        var entry = World.Vessels[PrimaryVesselIndex];
        foreach (var part in parts)
        {
            if (DeployableResistance(part.PartName) is null || !DeployableBreakage.IsExtended(DeployStateOf(entry, part.PartInstanceId)))
                continue;
            if (DeployDragCubeOf(PrimaryVesselIndex, part.PartInstanceId) is not { } cube)
                continue;
            var cover = DeployableBreakage.CoverSpheres(new Vec3(cube.Extent.X, cube.Extent.Y, cube.Extent.Z));
            if (cover.Count == 0)
                continue;

            com ??= CraftAssembly.ComputeCom(parts);
            covers ??= new List<CollisionSphere>();
            replaced ??= new HashSet<string>(StringComparer.Ordinal);
            replaced.Add(part.PartInstanceId);
            var rotation = part.LocalPose.Rotation;
            var centre = new Vec3(cube.Centre.X, cube.Centre.Y, cube.Centre.Z);
            foreach (var (offset, radius) in cover)
                covers.Add(new CollisionSphere(part.LocalPose.Position + rotation.Rotate(centre + offset) - com.Value, radius, part.PartInstanceId));
        }
        if (covers is null || replaced is null)
            return spheres;
        // The ordinary spheres of the parts that were replaced go, and their covers take their place.
        var result = new List<CollisionSphere>(spheres.Count + covers.Count);
        foreach (var sphere in spheres)
        {
            if (sphere.PartInstanceId is not { } id || !replaced.Contains(id))
                result.Add(sphere);
        }
        result.AddRange(covers);
        return result;
    }

    /// <summary>The impact tolerance of an extended deployable part: its own (fragile), else null (the part's crash tolerance stands).</summary>
    private double? DeployableImpactTolerance(Periapsis.Sim.World.WorldVessel entry, CraftAssemblyPart part)
    {
        if (DeployableResistance(part.PartName) is not { } resistance || !DeployableBreakage.IsExtended(DeployStateOf(entry, part.PartInstanceId)))
            return null;
        return DeployableBreakage.ImpactToleranceMetresPerSecond(resistance);
    }

    /// <summary>
    /// Plan 332: extended panels, antennas and radiators are torn off by the air (<see cref="DeployableBreakage.BrokenByAir"/>). Called every step under physics; rails
    /// and a landed craft in still air break nothing.
    /// </summary>
    private void BreakExtendedDeployablesInAir()
    {
        if (IsCrashed || Frozen || _atmospheresByBodyId is not { Count: > 0 } || World.Vessels.Count <= PrimaryVesselIndex
            || _flight is not { Mode: FlightMode.Physics, ActivePhysics: { } phys }
            || !_atmospheresByBodyId.TryGetValue(phys.DominantBodyId, out var atmosphere))
            return;
        var body = FindBody(World, phys.DominantBodyId);
        var air = JetThrust.AirAt(phys.Position, phys.Velocity, atmosphere, body.RotationPeriod);
        if (air.Density <= 0 || air.Airspeed <= 0)
            return;
        BreakExtendedDeployables(0.5 * air.Density * air.Airspeed * air.Airspeed / 1000.0);
    }

    /// <summary>
    /// Tears every extended panel, antenna and radiator of the primary vessel off whose tolerance is below <paramref name="dynamicPressureKPa"/>: the part leaves
    /// the craft the way a burnt part does and a flight message says so. Returns how many parts went. The air path calls it every step; it is public as the seam
    /// the tests and the harness use to apply a pressure the craft is not flying at.
    /// </summary>
    public int BreakExtendedDeployables(double dynamicPressureKPa)
    {
        if (IsCrashed || World.Vessels.Count <= PrimaryVesselIndex || !TryPrimaryPhys(out _, out var body))
            return 0;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.AssemblyParts is not { Count: > 1 } parts)
            return 0;

        List<string>? broken = null;
        List<string>? brokenPanels = null;
        foreach (var part in parts)
        {
            if (DeployableResistance(part.PartName) is not { } resistance
                || !DeployableBreakage.IsExtended(DeployStateOf(entry, part.PartInstanceId))
                || !DeployableBreakage.BrokenByAir(resistance, dynamicPressureKPa))
                continue;
            // Plan 430: a solar panel stays on the craft, broken, for an engineer to repair; antennas and radiators are still torn off.
            if (IsDeployablePanelName(part.PartName ?? string.Empty))
            {
                (brokenPanels ??= new List<string>()).Add(part.PartInstanceId);
                continue;
            }
            (broken ??= new List<string>()).Add(part.PartInstanceId);
        }
        var panelCount = 0;
        if (brokenPanels is not null)
        {
            foreach (var id in brokenPanels)
            {
                if (BreakPart(PrimaryVesselIndex, id, "Torn by the airflow.") is null)
                    panelCount++;
            }
            DeployableBreakCount += panelCount;
        }
        if (broken is null || broken.Count >= parts.Count)
            return panelCount;

        var message = FormatImpactMessage(broken.Select(id => new ImpactDestroyedEntry(id, 0, 0)).ToList()) + " torn off by the airflow";
        World.RemoveParts(PrimaryVesselIndex, broken, BuildDryMassByInstanceId());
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
        _lastOverheat = (UniversalTime, broken, message);
        DeployableBreakCount += broken.Count;
        return broken.Count + panelCount;
    }

    /// <summary>How many deployable parts the air has torn off the primary vessel so far this session (plan 332; the harness reads it).</summary>
    public int DeployableBreakCount { get; private set; }
}
