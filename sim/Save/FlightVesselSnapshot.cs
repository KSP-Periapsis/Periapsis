// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Config;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Vessel;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Save;

/// <summary>
/// Partial flight-save vessel extract (docs/01 §12.4): name/sit, ORBIT, part type names,
/// plus optional inventory, attitude, staging index, assembly tree, and flight mode.
/// Not a full career <c>GAME</c> load.
/// </summary>
public sealed class FlightVesselSnapshot
{
    public FlightVesselSnapshot(
        string? name,
        string? sit,
        OrbitalElements orbit,
        IReadOnlyList<string> partNames,
        ResourceInventory? inventory = null,
        Quat? attitude = null,
        int? stagingIndex = null,
        bool onRails = true,
        IReadOnlyList<CraftAssemblyPart>? assemblyParts = null,
        IReadOnlyDictionary<string, ParachuteState>? parachuteStates = null,
        IReadOnlyDictionary<string, double>? partTemperatures = null,
        IReadOnlyList<ManoeuvreNode>? manoeuvreNodes = null,
        int manoeuvreSelectedIndex = -1,
        HashSet<string>? activatedPartIds = null,
        double? throttle = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? partCrew = null,
        VesselKind kind = VesselKind.Craft,
        string? flagPlanter = null,
        string? launchSite = null,
        IReadOnlyDictionary<string, double>? thrustLimits = null,
        IReadOnlyDictionary<string, DeployState>? deployStates = null,
        double? lastEcAdvanceUt = null,
        IReadOnlyDictionary<string, bool>? engineModes = null,
        IReadOnlyDictionary<string, bool>? engineAutoSwitch = null,
        IReadOnlyDictionary<string, string>? dockedNames = null,
        IReadOnlyDictionary<string, bool>? lightStates = null,
        IReadOnlyDictionary<string, double>? panelAngles = null,
        IReadOnlyDictionary<string, bool>? converterStates = null,
        IReadOnlyDictionary<string, bool>? hibernationStates = null,
        IReadOnlyDictionary<string, bool>? hibernateOnWarp = null,
        IReadOnlyDictionary<string, string>? selectedVariants = null,
        Periapsis.Sim.Physics.EvaLadderHold? evaHold = null,
        IReadOnlyDictionary<string, bool>? wheelSteerEnabled = null,
        IReadOnlyDictionary<string, bool>? wheelSteerInvert = null,
        IReadOnlyDictionary<string, bool>? wheelSteerAutoAdjust = null,
        string? typeName = null,
        string? plaqueText = null,
        IReadOnlyDictionary<string, ActionAssignments>? actionAssignmentsByPart = null,
        ActionGroupStates? actionGroups = null,
        IReadOnlyDictionary<string, string>? scienceStates = null,
        string? target = null,
        IReadOnlyDictionary<string, bool>? brokenParts = null,
        IReadOnlyDictionary<string, Periapsis.Sim.Robotics.ServoState>? servoStates = null,
        IReadOnlyDictionary<string, string>? inventoryStates = null,
        IReadOnlyDictionary<string, double>? partSkinTemperatures = null,
        IReadOnlyDictionary<string, bool>? grappleFreePivot = null,
        Periapsis.Sim.Math.Vec3? angularVelocity = null,
        IReadOnlyDictionary<string, double>? coreEnergies = null)
    {
        AngularVelocity = angularVelocity;
        GrappleFreePivot = grappleFreePivot;
        PartSkinTemperatures = partSkinTemperatures;
        InventoryStates = inventoryStates;
        ServoStates = servoStates;
        BrokenParts = brokenParts;
        Name = name;
        Sit = sit;
        Orbit = orbit;
        PartNames = partNames ?? throw new ArgumentNullException(nameof(partNames));
        Inventory = inventory;
        Attitude = attitude;
        StagingIndex = stagingIndex;
        OnRails = onRails;
        AssemblyParts = assemblyParts ?? Array.Empty<CraftAssemblyPart>();
        ParachuteStates = parachuteStates;
        PartTemperatures = partTemperatures;
        ManoeuvreNodes = manoeuvreNodes;
        ManoeuvreSelectedIndex = manoeuvreSelectedIndex;
        ActivatedPartIds = activatedPartIds;
        Throttle = throttle;
        PartCrew = partCrew;
        Kind = kind;
        FlagPlanter = flagPlanter;
        LaunchSite = launchSite;
        ThrustLimits = thrustLimits;
        DeployStates = deployStates;
        LastEcAdvanceUt = lastEcAdvanceUt;
        EngineModes = engineModes;
        EngineAutoSwitch = engineAutoSwitch;
        DockedNames = dockedNames;
        LightStates = lightStates;
        PanelAngles = panelAngles;
        CoreEnergies = coreEnergies;
        ConverterStates = converterStates;
        HibernationStates = hibernationStates;
        HibernateOnWarp = hibernateOnWarp;
        ScienceStates = scienceStates;
        SelectedVariants = selectedVariants;
        EvaHold = evaHold;
        WheelSteerEnabled = wheelSteerEnabled;
        WheelSteerInvert = wheelSteerInvert;
        WheelSteerAutoAdjust = wheelSteerAutoAdjust;
        TypeName = typeName;
        PlaqueText = plaqueText;
        ActionAssignmentsByPart = actionAssignmentsByPart;
        ActionGroups = actionGroups;
        Target = target;
    }

    /// <summary>Plan 688: for a <see cref="VesselKind.SpaceObject"/>, the <c>VESSEL</c> node as read (written back unchanged); null for every other kind.</summary>
    public Periapsis.Data.Config.ConfigNode? SpaceObjectNode { get; init; }

    /// <summary>Plan 777: the vessel's own id (the node's <c>pid</c>); null in a save from before it was written (the world then gives it one).</summary>
    public string? Pid { get; init; }

    /// <summary>Plan 1380: the part chosen with "Control from here" (the node's <c>ref</c>); null when none. An id that matches no part is ignored by the control frame.</summary>
    public string? ControlPartId { get; init; }

    /// <summary>Plan 608: the turning rate (rad/s, body frame) a piece of debris had when saved, or null.</summary>
    public Periapsis.Sim.Math.Vec3? AngularVelocity { get; }

    /// <summary>Plan 579: skin temperatures in kelvin by part instance id (the PART node's <c>tempExt</c>), or null when the save has none.</summary>
    public IReadOnlyDictionary<string, double>? PartSkinTemperatures { get; }

    /// <summary>Plan 446: each part's inventory as the text of its <c>ModuleInventoryPart</c> node (<c>InventoryStateCodec</c>), by part instance id, or null.</summary>
    public IReadOnlyDictionary<string, string>? InventoryStates { get; }

    /// <summary>Plan 416: the target the vessel had (<c>body:5</c>, <c>vessel:Name#0</c>), or null.</summary>
    public string? Target { get; }

    /// <summary>Plan 375: each part's action-group assignments (overrides over the defaults) by part instance id, or null.</summary>
    public IReadOnlyDictionary<string, ActionAssignments>? ActionAssignmentsByPart { get; }

    /// <summary>Plan 375: the state of the seventeen action groups (the save's <c>ACTIONGROUPS</c> node), or null when absent or empty.</summary>
    public ActionGroupStates? ActionGroups { get; }

    /// <summary>Plan 350: the text on a planted flag's plaque (the original's <c>FlagSite</c> <c>PlaqueText</c>), or null.</summary>
    public string? PlaqueText { get; }

    /// <summary>Plan 344: the vessel type a craft was given (<c>type</c> key: Ship, Probe, Rover, ...), or null when the save names none.</summary>
    public string? TypeName { get; }

    /// <summary>Which launch site the vessel left from (<c>"Pad"</c> / <c>"Runway"</c>), or null.</summary>
    public string? LaunchSite { get; }

    /// <summary>Plan 071b: who planted a flag vessel, or null.</summary>
    public string? FlagPlanter { get; }

    public string? Name { get; }

    /// <summary>Raw <c>sit</c> token if present (e.g. ORBITING) — not validated against an enum.</summary>
    public string? Sit { get; }

    public OrbitalElements Orbit { get; }

    /// <summary>
    /// Type names from each PART child: prefer save key <c>name</c>, else craft-style <c>part</c>
    /// (stripped of trailing <c>_digits</c> when that pattern matches).
    /// </summary>
    public IReadOnlyList<string> PartNames { get; }

    /// <summary>Resource inventory, or null if not stored.</summary>
    public ResourceInventory? Inventory { get; }

    /// <summary>Vessel attitude (orientation), or null if not stored.</summary>
    public Quat? Attitude { get; }

    /// <summary>Staging index, or null if not stored.</summary>
    public int? StagingIndex { get; }

    /// <summary>True if vessel is on rails, false if in physics. Default true.</summary>
    public bool OnRails { get; }

    /// <summary>Part attachment tree (assembly geometry), or empty if not stored.</summary>
    public IReadOnlyList<CraftAssemblyPart> AssemblyParts { get; }

    /// <summary>Parachute deployment states by part instance id, or null if not stored.</summary>
    public IReadOnlyDictionary<string, ParachuteState>? ParachuteStates { get; }

    /// <summary>Part temperatures in Kelvin by part instance id, or null if not stored.</summary>
    public IReadOnlyDictionary<string, double>? PartTemperatures { get; }

    /// <summary>Manoeuvre plan nodes, or null if not stored.</summary>
    public IReadOnlyList<ManoeuvreNode>? ManoeuvreNodes { get; }

    /// <summary>Selected manoeuvre node index, or -1 if none selected.</summary>
    public int ManoeuvreSelectedIndex { get; }

    /// <summary>Activated engine part ids, or null if not stored.</summary>
    public HashSet<string>? ActivatedPartIds { get; }

    /// <summary>Commanded throttle at save time (0..1), or null if not stored.</summary>
    public double? Throttle { get; }

    /// <summary>Crew occupants by part instance id, ordered per seat; null if no crew aboard (plan 071a).</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<string>>? PartCrew { get; }

    /// <summary>Vessel kind: Craft, Eva, or Flag (plan 071a).</summary>
    public VesselKind Kind { get; }

    /// <summary>Per-engine thrust limits (0..1) by part instance id, or null if not stored (plan 072b).</summary>
    public IReadOnlyDictionary<string, double>? ThrustLimits { get; }

    /// <summary>Per-part deploy states, or null if not stored (plan 072c).</summary>
    public IReadOnlyDictionary<string, DeployState>? DeployStates { get; }

    /// <summary>Engines running their secondary mode, by part instance id (sparse), or null (plan 092).</summary>
    public IReadOnlyDictionary<string, bool>? EngineModes { get; }

    /// <summary>Explicit per-part auto-switch choices, or null (plan 092).</summary>
    public IReadOnlyDictionary<string, bool>? EngineAutoSwitch { get; }

    /// <summary>Lights that are on, by part instance id (sparse), or null (plan 121).</summary>
    public IReadOnlyDictionary<string, bool>? LightStates { get; }

    /// <summary>Resource converters (fuel cells) that are running, by part instance id (sparse), or null (plan 195).</summary>
    public IReadOnlyDictionary<string, bool>? ConverterStates { get; }

    /// <summary>Command parts that are hibernating, by part instance id (sparse), or null (plan 197).</summary>
    public IReadOnlyDictionary<string, bool>? HibernationStates { get; }

    /// <summary>Plan 430: landing legs, wheels and solar panels that are broken, by part instance id (sparse), or null.</summary>
    public IReadOnlyDictionary<string, bool>? BrokenParts { get; }

    /// <summary>Plan 432: the servos' settings and joint coordinates, by part instance id (sparse), or null.</summary>
    public IReadOnlyDictionary<string, Periapsis.Sim.Robotics.ServoState>? ServoStates { get; }

    /// <summary>Command parts that hibernate by themselves while time is warped, by part instance id (sparse), or null (plan 197).</summary>
    public IReadOnlyDictionary<string, bool>? HibernateOnWarp { get; }

    /// <summary>What science keeps in each part, by part instance id (the text of a <c>PartScienceState</c>), or null (plan 405).</summary>
    public IReadOnlyDictionary<string, string>? ScienceStates { get; }

    /// <summary>Plan 1611: the MODULE nodes an external module provider saved for each part, by part instance id (text), or null.</summary>
    public IReadOnlyDictionary<string, string>? ExternalModuleStates { get; init; }

    /// <summary>The variant each variant part was built in, by part instance id (sparse), or null (plan 209).</summary>
    public IReadOnlyDictionary<string, string>? SelectedVariants { get; }

    /// <summary>Plan 228: part instance id to <c>steeringEnabled</c> for wheels where it is not the default; null when none.</summary>
    public IReadOnlyDictionary<string, bool>? WheelSteerEnabled { get; }

    /// <summary>Plan 228: part instance id to <c>steeringInvert</c> for wheels where it is not the default; null when none.</summary>
    public IReadOnlyDictionary<string, bool>? WheelSteerInvert { get; }

    /// <summary>Plan 228: part instance id to <c>autoSteeringAdjust</c> for wheels whose craft stated it; null when none.</summary>
    public IReadOnlyDictionary<string, bool>? WheelSteerAutoAdjust { get; }

    /// <summary>Plan 606: part id to Free Pivot, for the grabbing units that were set free (sparse).</summary>
    public IReadOnlyDictionary<string, bool>? GrappleFreePivot { get; }

    /// <summary>The ladder a person outside holds (plan 214), or null.</summary>
    public Periapsis.Sim.Physics.EvaLadderHold? EvaHold { get; }

    /// <summary>Saved sun-tracking angles in radians by tracking-panel part id, or null (plan 121).</summary>
    public IReadOnlyDictionary<string, double>? PanelAngles { get; }

    /// <summary>Plan 687: core thermal energy (kJ) by part instance id, from <c>PERIAPSIS_CORE_ENERGY</c>.</summary>
    public IReadOnlyDictionary<string, double>? CoreEnergies { get; }

    /// <summary>Docking-port part id to the name of the vessel that port arrived with, or null (plan 094).</summary>
    public IReadOnlyDictionary<string, string>? DockedNames { get; }

    /// <summary>UT at which EC was last advanced for this vessel (plan 076 Block E), or null if not stored.</summary>
    public double? LastEcAdvanceUt { get; }

    /// <summary>
    /// Map to on-rails vessel. <c>REF</c> must match a body id with μ.
    /// Universal time = orbit <c>EPH</c> (epoch on the ORBIT node).
    /// </summary>
    public RailsVessel ToRailsVessel(IReadOnlyList<BodyRecord> bodies)
    {
        Guard.ThrowIfNull(bodies);
        BodyRecord? found = null;
        foreach (var b in bodies)
        {
            if (b.Id == Orbit.BodyRefId)
            {
                found = b;
                break;
            }
        }

        if (found is null)
            throw new InvalidOperationException(
                $"ORBIT REF={Orbit.BodyRefId} not found in body catalogue.");
        if (found.Value.Mu <= 0)
            throw new InvalidOperationException($"Body {Orbit.BodyRefId} has non-positive μ.");

        return new RailsVessel(Orbit.BodyRefId, Orbit, Orbit.Epoch, Name);
    }

    /// <summary>Resolve against a single body (must match REF).</summary>
    public RailsVessel ToRailsVessel(BodyRecord body)
    {
        if (body.Id != Orbit.BodyRefId)
            throw new InvalidOperationException(
                $"Body id {body.Id} does not match ORBIT REF={Orbit.BodyRefId}.");
        return ToRailsVessel(new[] { body });
    }

    /// <summary>Write ORBIT child via <see cref="OrbitConfigMap"/> (round-trip helper).</summary>
    public Periapsis.Data.Config.ConfigNode ToOrbitNode() => OrbitConfigMap.ToNode(Orbit);
}
