// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// One parameter, requirement or behaviour type the config layer knows by name: the slice of plan 1394's ranking it belongs to (1 core, 2 progress requirements and the data store, 3 waypoints and generated orbits, 4 kerbals
/// and passengers, 5 science subjects, 6 dialogs, 7 other mods), whether the runtime has a body for it yet, the keys the 102 contracts of plan 1394's corpus give it, and the sub-node names it takes.
/// </summary>
public sealed record ConfigTypeInfo(ConfigNodeKind Kind, string Name, int Slice, bool Implemented, IReadOnlySet<string> Keys, IReadOnlySet<string> SubNodes);

/// <summary>
/// Plan 1396: the names this layer knows. A name that is in the registry is "known" (its keys and sub-nodes are checked); one that is not is "unknown" and the validator lists it: it is what a newly installed pack still needs.
/// The names and keys are the ones the nine packs of plan 1394's corpus use (CKAN installs of FieldResearch, KerbinSpaceStation, Tourism, CommNetRelays, AnomalySurveyor, ExplorationPlus and Spacetux's GrandTours, RoverMissions,
/// UnmannedContracts), measured with <c>installprobes contract-census</c>; what each means is on https://github.com/jrossignol/ContractConfigurator/wiki (one page per parameter, requirement and behaviour) [P].
/// <see cref="ConfigTypeInfo.Implemented"/> is the progress meter: follow-ups B to F flip it as each type gets a runtime body. In plan 1396 only the two <c>Expression</c> types are (the language is here).
/// </summary>
public static class ConfigTypeRegistry
{
    /// <summary>Keys every parameter may carry.</summary>
    private static readonly string[] GenericParameterKeys =
    {
        "name", "type", "title", "notes", "hidden", "hideChildren", "optional", "completeInSequence", "disableOnStateChange", "disableOnStageChange",
        "rewardFunds", "rewardScience", "rewardReputation", "failureFunds", "failureScience", "failureReputation",
    };

    private static readonly string[] GenericRequirementKeys = { "name", "type", "title", "invertRequirement", "checkOnActiveContract" };

    private static readonly string[] GenericBehaviourKeys = { "name", "type", "onState" };

    /// <summary>The keys a <c>CONTRACT_TYPE</c> or <c>CONTRACT_GROUP</c> carries in the corpus.</summary>
    public static readonly IReadOnlySet<string> ContractKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "name", "group", "title", "synopsis", "completedMessage", "description", "genericTitle", "genericDescription", "notes", "motivation", "topic", "subject", "tag", "sortKey", "agent", "prestige", "targetBody",
        "rewardFunds", "rewardReputation", "rewardScience", "advanceFunds", "failureFunds", "failureReputation", "failureScience", "maxSimultaneous", "maxCompletions", "minExpiry", "maxExpiry", "deadline",
        "cancellable", "declinable", "autoAccept", "displayName", "minVersion", "preRequisites", "weight", "tip", "disabledContractType",
    };

    /// <summary>The contract keys whose text is prose (title, description, ...): read as text with embedded <c>@</c> references unless it starts with one.</summary>
    public static readonly IReadOnlySet<string> ProseKeys = new HashSet<string>(StringComparer.Ordinal)
    {
        "title", "genericTitle", "description", "genericDescription", "synopsis", "completedMessage", "notes", "motivation", "topic", "tip", "message", "hint", "text", "failedMessage", "preDescription",
        "completionText", "preWaitText", "waitingText", "displayName", "tooltip", "agent", "url", "characterName", "animation",
        // names and paths: text, where a '-' or a '/' must not read as arithmetic
        "name", "group", "icon", "tag", "sortKey", "disabledContractType",
        // plan 1399: part and module names carry dashes (<c>scansat-radar-1</c>): text, not a difference
        "part", "partModule", "partModuleType", "contractType",
    };

    /// <summary>What type a contract key's value is converted to: the keys the stock contract machinery reads (rewards, expiry, counts, flags, the target).</summary>
    public static readonly IReadOnlyDictionary<string, string> ContractKeyTypes = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["targetBody"] = "CelestialBody",
        ["rewardFunds"] = "double", ["rewardReputation"] = "double", ["rewardScience"] = "double", ["advanceFunds"] = "double",
        ["failureFunds"] = "double", ["failureReputation"] = "double", ["failureScience"] = "double",
        ["maxSimultaneous"] = "int", ["maxCompletions"] = "int",
        ["minExpiry"] = "double", ["maxExpiry"] = "double", ["deadline"] = "Duration",
        ["prestige"] = "Prestige", ["cancellable"] = "bool", ["declinable"] = "bool", ["autoAccept"] = "bool",
    };

    private static readonly Dictionary<(ConfigNodeKind, string), ConfigTypeInfo> Table = Build();

    /// <summary>Every known type, in kind then name order.</summary>
    public static IReadOnlyList<ConfigTypeInfo> All => Table.Values.OrderBy(t => t.Kind).ThenBy(t => t.Name, StringComparer.Ordinal).ToList();

    /// <summary>Plan 1446: the keys every node of <paramref name="kind"/> may carry (so a reference can list only what a type adds).</summary>
    public static IReadOnlySet<string> GenericKeys(ConfigNodeKind kind) =>
        new HashSet<string>(kind switch { ConfigNodeKind.Parameter => GenericParameterKeys, ConfigNodeKind.Requirement => GenericRequirementKeys, _ => GenericBehaviourKeys }, StringComparer.Ordinal);

    public static ConfigTypeInfo? Find(ConfigNodeKind kind, string name) => Table.TryGetValue((kind, name), out var info) ? info : null;

    private static Dictionary<(ConfigNodeKind, string), ConfigTypeInfo> Build()
    {
        var t = new Dictionary<(ConfigNodeKind, string), ConfigTypeInfo>();
        void Add(ConfigNodeKind kind, string name, int slice, string keys, string subNodes = "", bool implemented = false)
        {
            var generic = kind switch { ConfigNodeKind.Parameter => GenericParameterKeys, ConfigNodeKind.Requirement => GenericRequirementKeys, _ => GenericBehaviourKeys };
            var all = new HashSet<string>(generic, StringComparer.Ordinal);
            foreach (var k in keys.Split(',', StringSplitOptions.RemoveEmptyEntries))
                all.Add(k);
            t[(kind, name)] = new ConfigTypeInfo(kind, name, slice, implemented, all, subNodes.Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.Ordinal));
        }
        // plan 1405: the people types of slice 4 that have a runtime body, and the SCANsat ones (slice 7)
        var bodiesBeyondSlice1 = new HashSet<string>(StringComparer.Ordinal) { "HasPassengers", "RecoverKerbal", "SCANsatCoverage", "SpawnPassengers", "RemoveKerbal", "ChangeKerbalType", "AwardExperience", "Expression", "VisitWaypoint", "WaypointGenerator", "DialogBox", "CollectScience", "ReachSpecificOrbit", "OrbitGenerator", "SpawnKerbal", "ChangeVesselOwnership", "SpawnVessel", "Monolith" };
        void P(string name, int slice, string keys, string subNodes = "") => Add(ConfigNodeKind.Parameter, name, slice, keys, subNodes, slice == 1 || bodiesBeyondSlice1.Contains(name));
        void R(string name, string keys, int slice = 2) => Add(ConfigNodeKind.Requirement, name, slice, keys, "", true);
        void B(string name, int slice, string keys, string subNodes = "") => Add(ConfigNodeKind.Behaviour, name, slice, keys, subNodes, bodiesBeyondSlice1.Contains(name));

        // parameters (slice numbers: plan 1394 section 5, ContractRank)
        P("All", 1, "");
        P("Any", 1, "");
        P("Sequence", 1, "hiddenParameter");
        P("VesselParameterGroup", 1, "define,defineList,dissassociateVesselsOnContractCompletion,duration,hideVesselName,targetBody,vessel");
        P("ReachState", 1, "failWhenUnmet,maxAltitude,maxSpeed,maxTerrainAltitude,minAltitude,minSpeed,situation,targetBody");
        P("ReturnHome", 1, "");
        P("HasCrew", 1, "kerbal,maxCrew,minCrew,minExperience,trait");
        P("VesselIsType", 1, "vesselType");
        P("Orbit", 1, "maxAltitude,maxApA,maxPeA,minAltitude,minApA,minEccentricity,minInclination,minPeA,situation,targetBody");
        P("NewVessel", 1, "");
        P("Duration", 1, "completionText,duration,parameter,preWaitText,startCriteria,waitingText");
        P("PlantFlag", 1, "");
        P("HasCrewCapacity", 1, "minCapacity");
        P("HasResource", 1, "minQuantity,resource");
        P("PartValidation", 1, "minCount,part,partModule", "VALIDATE");
        P("VesselDestroyed", 1, "mustImpactTerrain");
        P("HasAntenna", 1, "antennaType,minAntennaPower");
        P("Docking", 1, "vessel");
        P("Rendezvous", 1, "distance,vessel");
        P("VisitWaypoint", 3, "distance,horizontalDistance,hideOnCompletion,index,showMessages");
        P("ReachSpecificOrbit", 3, "deviationWindow,index");
        P("RecoverKerbal", 4, "index,kerbal");
        P("HasPassengers", 4, "count,index,kerbal");
        P("CollectScience", 5, "biome,experiment,location,recoveryMethod,situation,subject,targetBody");
        P("PerformOrbitalSurvey", 5, "targetBody");
        P("Monolith", 7, "");
        P("SCANsatCoverage", 7, "coverage,scanType,targetBody");

        // requirements (slice 2)
        R("Expression", "expression");
        R("ReachSpace", "");
        R("CompleteContract", "contractType,cooldownDuration,minCount");
        R("Orbit", "targetBody");
        R("Any", "hideChildren");
        R("FlyBy", "targetBody");
        R("Facility", "facility,minLevel");
        R("PartModuleUnlocked", "partModule");
        R("FirstLaunch", "");
        R("Landing", "targetBody");
        R("Escape", "targetBody");
        R("PartUnlocked", "part");
        R("TechResearched", "part");
        R("AtLeast", "count");
        R("Docking", "");
        R("HasAstronaut", "minExperience");
        R("PartModuleTypeUnlocked", "partModuleType");
        R("Rendezvous", "");
        R("ReturnFromOrbit", "checkType,targetBody");
        R("ReturnFromSurface", "checkType,targetBody");
        R("Spacewalk", "");
        R("SplashDown", "targetBody");
        R("SurfaceEVA", "targetBody");
        R("All", "hideChildren");
        R("SCANsatCoverage", "maxCoverage,minCoverage,scanType,targetBody", 7);
        R("SCANsatLocationCoverage", "latitude,longitude,pqsCity,scanType,targetBody", 7);

        // behaviours
        B("Expression", 2, "", "CONTRACT_OFFERED,CONTRACT_ACCEPTED,CONTRACT_COMPLETED_SUCCESS,CONTRACT_COMPLETED_FAILURE,PARAMETER_COMPLETED");
        B("WaypointGenerator", 3, "", "WAYPOINT,RANDOM_WAYPOINT,RANDOM_WAYPOINT_NEAR,PQS_CITY");
        B("OrbitGenerator", 3, "", "RANDOM_ORBIT,ORBIT");
        B("SpawnPassengers", 4, "count,kerbal,kerbalType,removePassengers");
        B("SpawnKerbal", 4, "", "KERBAL,KERBAL_INFO");
        B("RemoveKerbal", 4, "kerbal");
        B("ChangeKerbalType", 4, "kerbal,kerbalType", "KERBAL_INFO");
        B("AwardExperience", 4, "awardImmediately,experience,kerbal,parameter");
        B("SpawnVessel", 4, "deferVesselCreation", "VESSEL");
        B("ChangeVesselOwnership", 4, "owned,vessel");
        B("DialogBox", 6, "", "DIALOG_BOX");
        return t;
    }
}
