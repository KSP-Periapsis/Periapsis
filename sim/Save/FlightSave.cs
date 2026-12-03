// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Save;

/// <summary>
/// Partial extract of <c>VESSEL</c> nodes from save-shaped config text (docs/01 §12.4).
/// Vessels may sit under <c>FLIGHTSTATE</c> / <c>GAME</c> or at file scope.
/// Vessels without a parseable <c>ORBIT</c> child are <b>skipped</b> (not thrown).
/// </summary>
public static class FlightSave
{
    public const string VesselNodeName = "VESSEL";
    public const string PartNodeName = "PART";

    /// <summary>Parse text and return all vessels that have a valid ORBIT child.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(string configText)
    {
        var result = ConfigParser.Parse(configText);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Config parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return FindVessels(result.File);
    }

    /// <summary>Walk the tree for <c>VESSEL</c> nodes; skip those without ORBIT.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(ConfigFile file)
    {
        Guard.ThrowIfNull(file);
        var list = new List<FlightVesselSnapshot>();
        Collect(file.Nodes, list);
        return list;
    }

    /// <summary>Also accept a single parent node (e.g. FLIGHTSTATE) as search root.</summary>
    public static IReadOnlyList<FlightVesselSnapshot> FindVessels(ConfigNode root)
    {
        Guard.ThrowIfNull(root);
        var list = new List<FlightVesselSnapshot>();
        if (string.Equals(root.Name, VesselNodeName, StringComparison.Ordinal))
        {
            if (TryMapVessel(root, out var snap) && snap is not null)
                list.Add(snap);
        }
        else
        {
            Collect(root.Nodes, list);
        }

        return list;
    }

    private static void Collect(IEnumerable<ConfigNode> nodes, List<FlightVesselSnapshot> list)
    {
        foreach (var n in nodes)
        {
            if (string.Equals(n.Name, VesselNodeName, StringComparison.Ordinal))
            {
                if (TryMapVessel(n, out var snap) && snap is not null)
                    list.Add(snap);
            }
            else
            {
                Collect(n.Nodes, list);
            }
        }
    }

    private static bool TryMapVessel(ConfigNode vessel, out FlightVesselSnapshot? snapshot)
    {
        snapshot = null;
        ConfigNode? orbitNode = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, OrbitConfigMap.NodeName, StringComparison.Ordinal))
            {
                orbitNode = child;
                break;
            }
        }

        if (orbitNode is null)
            return false;

        OrbitalElements orbit;
        try
        {
            orbit = OrbitConfigMap.FromNode(orbitNode);
        }
        catch
        {
            // Malformed ORBIT → skip vessel
            return false;
        }

        var name = FirstPair(vessel, "name");
        var sit = FirstPair(vessel, "sit");
        var partNames = ExtractPartNames(vessel);
        var inventory = ExtractInventory(vessel);
        var attitude = ExtractAttitude(vessel);
        var stagingIndex = ExtractStagingIndex(vessel);
        var onRails = ExtractOnRails(vessel);
        var assemblyParts = ExtractAssemblyParts(vessel);
        var activatedPartIds = ExtractActivatedPartIds(vessel);
        var parachuteStates = ExtractParachuteStates(vessel);
        var partTemperatures = ExtractPartTemperatures(vessel);
        var manoeuvreData = ExtractManoeuvreNodes(vessel);
        double? throttle = double.TryParse(FirstPair(vessel, "PERIAPSIS_THROTTLE"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
            out var t) ? System.Math.Clamp(t, 0.0, 1.0) : null;
        var partCrew = ExtractPartCrew(vessel);
        var kind = ExtractKind(vessel);
        // Plan 688: an asteroid keeps its whole node (a vessel typed SpaceObject that does not read as one stays a plain craft, as before).
        var spaceObjectNode = Periapsis.Sim.SpaceObjects.AsteroidState.TryFromNode(vessel, out _) ? vessel : null;
        if (spaceObjectNode is not null)
            kind = VesselKind.SpaceObject;
        var thrustLimits = ExtractThrustLimits(vessel);
        var deployStates = ExtractDeployStates(vessel);
        double? lastEcAdvanceUt = double.TryParse(FirstPair(vessel, "PERIAPSIS_LAST_EC_ADVANCE_UT"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture,
            out var ecUt) ? ecUt : null;

        snapshot = new FlightVesselSnapshot(
            name, sit, orbit, partNames, inventory, attitude, stagingIndex, onRails, assemblyParts,
            parachuteStates, partTemperatures, manoeuvreData.Nodes, manoeuvreData.SelectedIndex, activatedPartIds, throttle,
            partCrew, kind, FirstPair(vessel, "PERIAPSIS_FLAG_PLANTER"),
            FirstPair(vessel, "PERIAPSIS_LAUNCH_SITE"),
            thrustLimits, deployStates, lastEcAdvanceUt,
            ExtractPartBools(vessel, "PERIAPSIS_ENGINE_MODES"),
            ExtractPartBools(vessel, "PERIAPSIS_ENGINE_AUTO_SWITCH"),
            DockedNamesCodec.Parse(FirstPair(vessel, "PERIAPSIS_DOCKED_NAMES")),
            ExtractPartBools(vessel, "PERIAPSIS_LIGHT_STATES"),
            ExtractPartDoubles(vessel, "PERIAPSIS_PANEL_ANGLES"),
            ExtractPartBools(vessel, "PERIAPSIS_CONVERTER_STATES"),
            ExtractPartBools(vessel, "PERIAPSIS_HIBERNATION_STATES"),
            ExtractPartBools(vessel, "PERIAPSIS_HIBERNATE_ON_WARP"),
            DockedNamesCodec.Parse(FirstPair(vessel, "PERIAPSIS_SELECTED_VARIANTS")),
            EvaLadderHoldCodec.Parse(FirstPair(vessel, "PERIAPSIS_EVA_HOLD")),
            ExtractPartBools(vessel, "PERIAPSIS_WHEEL_STEER_ENABLED"),
            ExtractPartBools(vessel, "PERIAPSIS_WHEEL_STEER_INVERT"),
            ExtractPartBools(vessel, "PERIAPSIS_WHEEL_STEER_AUTO"),
            kind == VesselKind.Craft ? FirstPair(vessel, "type") : null,
            FirstPair(vessel, "PERIAPSIS_PLAQUE"),
            ExtractActionAssignments(vessel),
            vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, ActionGroupStates.NodeName, StringComparison.Ordinal)) is { } groupsNode
                ? ActionGroupStates.FromNode(groupsNode) : null,
            scienceStates: DockedNamesCodec.Parse(FirstPair(vessel, "PERIAPSIS_SCIENCE")),
            target: FirstPair(vessel, "PERIAPSIS_TARGET"),
            brokenParts: ExtractPartBools(vessel, "PERIAPSIS_BROKEN_PARTS"),
            grappleFreePivot: ExtractPartBools(vessel, "PERIAPSIS_GRAPPLE_FREE_PIVOT"),
            servoStates: Periapsis.Sim.Robotics.RoboticModuleCodec.ReadStates(
                vessel.Nodes.FirstOrDefault(n => string.Equals(n.Name, Periapsis.Sim.Robotics.RoboticModuleCodec.StatesNode, StringComparison.Ordinal))),
            inventoryStates: Periapsis.Sim.Inventory.InventoryStateCodec.Parse(FirstPair(vessel, Periapsis.Sim.Inventory.InventoryStateCodec.SaveKey)),
            partSkinTemperatures: ExtractPartSkinTemperatures(vessel),
            angularVelocity: TryParseVec3(FirstPair(vessel, "PERIAPSIS_ANG_VEL") ?? ""),
            coreEnergies: ExtractPartDoubles(vessel, "PERIAPSIS_CORE_ENERGY"))
        {
            SpaceObjectNode = spaceObjectNode,
            ExternalModuleStates = Periapsis.Sim.World.ExternalModules.Parse(FirstPair(vessel, Periapsis.Sim.World.ExternalModules.SaveKey)),
            Pid = FirstPair(vessel, "pid") is { Length: > 0 } pid ? pid : null,
            ControlPartId = FirstPair(vessel, "ref") is { Length: > 0 } refId ? refId : null,
        };
        return true;
    }

    /// <summary>Plan 579: each PART node's <c>tempExt</c> (the original's key for the skin temperature) by part instance id, or null when none has one (an old save).</summary>
    private static IReadOnlyDictionary<string, double>? ExtractPartSkinTemperatures(ConfigNode vessel)
    {
        Dictionary<string, double>? result = null;
        foreach (var child in vessel.Nodes)
        {
            if (!string.Equals(child.Name, PartNodeName, StringComparison.Ordinal))
                continue;
            var id = FirstPair(child, "partInstanceId");
            var text = FirstPair(child, "tempExt");
            if (string.IsNullOrWhiteSpace(id) || text is null)
                continue;
            if (!double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k)
                || double.IsNaN(k) || double.IsInfinity(k) || k <= 0)
                continue;
            (result ??= new Dictionary<string, double>(StringComparer.Ordinal))[id] = k;
        }
        return result;
    }

    /// <summary>Plan 375: the <c>PERIAPSIS_ACTION_GROUPS</c> key, escaped <c>partId=text</c> pairs, or null.</summary>
    private static IReadOnlyDictionary<string, ActionAssignments>? ExtractActionAssignments(ConfigNode vessel)
    {
        if (DockedNamesCodec.Parse(FirstPair(vessel, "PERIAPSIS_ACTION_GROUPS")) is not { } texts)
            return null;
        Dictionary<string, ActionAssignments>? result = null;
        foreach (var (partId, text) in texts)
            if (ActionAssignments.Parse(text) is { } a)
                (result ??= new Dictionary<string, ActionAssignments>(StringComparer.Ordinal))[partId] = a;
        return result;
    }

    private static IReadOnlyList<string> ExtractPartNames(ConfigNode vessel)
    {
        var names = new List<string>();
        foreach (var child in vessel.Nodes)
        {
            if (!string.Equals(child.Name, PartNodeName, StringComparison.Ordinal))
                continue;

            // Save PART: name = typeId
            var saveName = child.GetValues("name");
            if (saveName.Count > 0 && !string.IsNullOrWhiteSpace(saveName[0]))
            {
                names.Add(saveName[0].Trim());
                continue;
            }

            // Fallback: craft-style part = type_id
            var craftPart = child.GetValues("part");
            if (craftPart.Count > 0 && !string.IsNullOrWhiteSpace(craftPart[0]))
                names.Add(CraftDocument.GetPartName(craftPart[0].Trim()));
        }

        return names;
    }

    private static string? FirstPair(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }

    private static ResourceInventory? ExtractInventory(ConfigNode vessel)
    {
        ConfigNode? inventoryNode = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, "INVENTORY", StringComparison.Ordinal))
            {
                inventoryNode = child;
                break;
            }
        }

        if (inventoryNode is null)
            return null;

        var dryMassStr = FirstPair(inventoryNode, "dryMass");
        if (!double.TryParse(dryMassStr, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var dryMass) || dryMass <= 0)
            return null;

        var currentStageStr = FirstPair(inventoryNode, "currentStage");
        var currentStage = 0;
        if (currentStageStr != null && int.TryParse(currentStageStr,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var stage))
            currentStage = stage;

        var tanks = new List<ResourceTank>();
        foreach (var tankNode in inventoryNode.Nodes)
        {
            if (!string.Equals(tankNode.Name, "TANK", StringComparison.Ordinal))
                continue;

            var resourceName = FirstPair(tankNode, "name");
            var densityStr = FirstPair(tankNode, "density");
            var amountStr = FirstPair(tankNode, "amount");
            var maxAmountStr = FirstPair(tankNode, "maxAmount");
            var tankStageStr = FirstPair(tankNode, "stage");
            var flowModeStr = FirstPair(tankNode, "flowMode");
            var ownerStr = FirstPair(tankNode, "owner");

            if (string.IsNullOrWhiteSpace(resourceName) ||
                !double.TryParse(densityStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var density) ||
                !double.TryParse(amountStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var amount) ||
                !double.TryParse(maxAmountStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var maxAmount))
                continue;

            var tankStage = 0;
            if (tankStageStr != null && int.TryParse(tankStageStr,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var ts))
                tankStage = ts;

            var flowMode = ResourceFlowMode.AllVessel;
            if (flowModeStr != null && Enum.TryParse<ResourceFlowMode>(flowModeStr, out var fm))
                flowMode = fm;

            var def = new ResourceDefinition(resourceName, density);
            tanks.Add(new ResourceTank(def, amount, maxAmount, tankStage, flowMode,
                OwnerPartInstanceId: string.IsNullOrEmpty(ownerStr) ? null : ownerStr));
        }

        return new ResourceInventory(dryMass, tanks, currentStage);
    }

    private static Quat? ExtractAttitude(ConfigNode vessel)
    {
        var attitudeStr = FirstPair(vessel, "attitude");
        if (string.IsNullOrWhiteSpace(attitudeStr))
            return null;
        return Quat.TryParseCraft(attitudeStr);
    }

    private static int? ExtractStagingIndex(ConfigNode vessel)
    {
        var stagingStr = FirstPair(vessel, "stagingIndex");
        if (stagingStr != null && int.TryParse(stagingStr,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var idx))
            return idx;
        return null;
    }

    private static bool ExtractOnRails(ConfigNode vessel)
    {
        var modeStr = FirstPair(vessel, "mode");
        if (modeStr != null && string.Equals(modeStr, "Physics", StringComparison.Ordinal))
            return false;
        return true;
    }

    private static IReadOnlyList<CraftAssemblyPart> ExtractAssemblyParts(ConfigNode vessel)
    {
        var parts = new List<CraftAssemblyPart>();
        foreach (var child in vessel.Nodes)
        {
            if (!string.Equals(child.Name, PartNodeName, StringComparison.Ordinal))
                continue;

            var instanceId = FirstPair(child, "partInstanceId");
            var partName = FirstPair(child, "partName");
            var posStr = FirstPair(child, "pos");
            var rotStr = FirstPair(child, "rot");
            var massStr = FirstPair(child, "mass");
            var stageStr = FirstPair(child, "stage");
            var parentId = FirstPair(child, "parentInstanceId");
            var fuelLineTarget = FirstPair(child, "fuelLineTarget");
            var strutTarget = FirstPair(child, "strutTarget");

            if (string.IsNullOrWhiteSpace(instanceId) || string.IsNullOrWhiteSpace(partName))
                continue;

            var pos = Vec3.Zero;
            if (!string.IsNullOrWhiteSpace(posStr))
                pos = TryParseVec3(posStr) ?? Vec3.Zero;

            var rot = Quat.Identity;
            if (!string.IsNullOrWhiteSpace(rotStr))
                rot = Quat.TryParseCraft(rotStr) ?? Quat.Identity;

            var mass = (double?)null;
            if (massStr != null && double.TryParse(massStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var m))
                mass = m;

            var stage = (int?)null;
            if (stageStr != null && int.TryParse(stageStr,
                    System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var s))
                stage = s;

            var pose = new Pose(pos, rot);
            // Plan 048: "nodeKey,otherInstanceId,stack|surface" per occupied attachment node.
            List<CraftAttachLink>? attachLinks = null;
            foreach (var raw in child.GetValues("attachLink"))
            {
                var fields = raw.Split(',');
                if (fields.Length != 3 || fields[0].Length == 0 || fields[1].Length == 0)
                    continue;
                (attachLinks ??= new List<CraftAttachLink>()).Add(new CraftAttachLink(
                    fields[0].Trim(), fields[1].Trim(),
                    string.Equals(fields[2].Trim(), "surface", StringComparison.Ordinal)));
            }

            // Plan 237: where a fuel line or strut reaches.
            LinkedMeshAttachment? linkedMesh = null;
            var linkedPosStr = FirstPair(child, "linkedPos");
            if (!string.IsNullOrWhiteSpace(linkedPosStr) && TryParseVec3(linkedPosStr) is { } linkedPos)
            {
                var linkedRotStr = FirstPair(child, "linkedRot");
                var linkedDirStr = FirstPair(child, "linkedDir");
                var linkedDir = !string.IsNullOrWhiteSpace(linkedDirStr) ? TryParseVec3(linkedDirStr) : null;
                linkedMesh = new LinkedMeshAttachment(
                    linkedPos,
                    Quat.TryParseCraft(linkedRotStr) ?? Quat.Identity,
                    linkedDir ?? (linkedPos.Magnitude > 1e-12 ? linkedPos / linkedPos.Magnitude : new Vec3(0, 1, 0)));
            }

            var comOffsetStr = FirstPair(child, "comOffset");
            var flagUrl = FirstPair(child, "flag");
            var flagShown = FirstPair(child, "flagShown");
            var flagMirrored = FirstPair(child, "flagMirrored");
            var crossFeedStr = FirstPair(child, "crossFeed");
            var mirrorAxisStr = FirstPair(child, "mirrorAxis");
            // Plan 663: the MODULE nodes under a saved PART are the ones this build kept unread (modules it does not implement), written back as they came.
            var keptModules = child.Nodes.Where(n => string.Equals(n.Name, "MODULE", StringComparison.Ordinal)).ToList();
            parts.Add(new CraftAssemblyPart(instanceId, partName, pose, mass, stage,
                KeptModules: keptModules.Count > 0 ? keptModules : null,
                SymmetryGroupId: FirstPair(child, "symmetryGroup") is { Length: > 0 } sgText ? sgText.Trim() : null, // plan 1732
                MirrorAxis: int.TryParse(mirrorAxisStr?.Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var mirrorAxisOn) && mirrorAxisOn is >= 0 and <= 2 ? mirrorAxisOn : -1,
                CrossFeed: bool.TryParse(crossFeedStr?.Trim(), out var crossFeedOn) ? crossFeedOn : null,
                CoMOffset: string.IsNullOrWhiteSpace(comOffsetStr) ? null : TryParseVec3(comOffsetStr),
                ParentInstanceId: string.IsNullOrWhiteSpace(parentId) ? null : parentId,
                AttachLinks: attachLinks,
                FuelLineTargetInstanceId: string.IsNullOrWhiteSpace(fuelLineTarget) ? null : fuelLineTarget,
                LinkedMesh: linkedMesh,
                StrutTargetInstanceId: string.IsNullOrWhiteSpace(strutTarget) ? null : strutTarget,
                Flag: string.IsNullOrWhiteSpace(flagUrl) ? null : flagUrl!.Trim(),
                FlagShown: string.Equals(flagShown?.Trim(), "False", StringComparison.OrdinalIgnoreCase) ? false : null,
                FlagMirrored: string.Equals(flagMirrored?.Trim(), "True", StringComparison.OrdinalIgnoreCase) ? true : null,
                ShroudHidden: string.Equals(FirstPair(child, "shroudHidden")?.Trim(), "True", StringComparison.OrdinalIgnoreCase) ? true : null,
                CradleReleased: string.Equals(FirstPair(child, "cradleReleased")?.Trim(), "True", StringComparison.OrdinalIgnoreCase) ? true : null,
                CradleOnly: string.Equals(FirstPair(child, "cradleOnly")?.Trim(), "True", StringComparison.OrdinalIgnoreCase) ? true : null,
                JettisonedObjects: FirstPair(child, "jettisonedObjects") is { Length: > 0 } jettisoned ? jettisoned.Trim() : null,
                JettisonOnly: FirstPair(child, "jettisonOnly") is { Length: > 0 } jettisonOnly ? jettisonOnly.Trim() : null));
        }

        return parts;
    }

    private static Vec3? TryParseVec3(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var parts = raw.Split(',');
        if (parts.Length != 3)
            return null;
        if (!double.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var x) ||
            !double.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var y) ||
            !double.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out var z))
            return null;
        return new Vec3(x, y, z);
    }

    /// <summary>Extract activated part ids from PERIAPSIS_ACTIVATED_PART_IDS key (plan 051 Block 3).</summary>
    private static HashSet<string>? ExtractActivatedPartIds(ConfigNode vessel)
    {
        var ids = FirstPair(vessel, "PERIAPSIS_ACTIVATED_PART_IDS");
        if (string.IsNullOrWhiteSpace(ids))
            return null;
        var parts = ids.Split(',');
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
        {
            var trimmed = part.Trim();
            if (!string.IsNullOrEmpty(trimmed))
                result.Add(trimmed);
        }
        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract parachute states from PERIAPSIS_PARACHUTE_STATES node (plan 051 Block 3).</summary>
    private static IReadOnlyDictionary<string, Craft.ParachuteState>? ExtractParachuteStates(ConfigNode vessel)
    {
        ConfigNode? parachuteNode = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, "PERIAPSIS_PARACHUTE_STATES", StringComparison.Ordinal))
            {
                parachuteNode = child;
                break;
            }
        }

        if (parachuteNode is null)
            return null;

        var result = new Dictionary<string, Craft.ParachuteState>(StringComparer.Ordinal);
        foreach (var parachuteChild in parachuteNode.Nodes)
        {
            if (!string.Equals(parachuteChild.Name, "PARACHUTE", StringComparison.Ordinal))
                continue;

            var partId = FirstPair(parachuteChild, "partId");
            var phaseStr = FirstPair(parachuteChild, "phase");
            var fractionStr = FirstPair(parachuteChild, "deployFraction");

            if (string.IsNullOrWhiteSpace(partId) || string.IsNullOrWhiteSpace(phaseStr))
                continue;

            var phase = Craft.ParachutePhase.Stowed;
            if (Enum.TryParse<Craft.ParachutePhase>(phaseStr, out var p))
                phase = p;

            var fraction = 0.0;
            if (fractionStr != null && double.TryParse(fractionStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var f))
                fraction = f;

            var mode = Craft.ChuteDeployMode.WhenSafe;
            if (int.TryParse(FirstPair(parachuteChild, "automateSafeDeploy"), System.Globalization.NumberStyles.Integer,
                    System.Globalization.CultureInfo.InvariantCulture, out var modeValue) && modeValue is >= 0 and <= 2)
                mode = (Craft.ChuteDeployMode)modeValue;

            result[partId] = new Craft.ParachuteState(phase, fraction, Mode: mode);
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract part temperatures from PERIAPSIS_PART_TEMPERATURES node (plan 070 Block 4).</summary>
    private static IReadOnlyDictionary<string, double>? ExtractPartTemperatures(ConfigNode vessel)
    {
        ConfigNode? temperatureNode = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, "PERIAPSIS_PART_TEMPERATURES", StringComparison.Ordinal))
            {
                temperatureNode = child;
                break;
            }
        }

        if (temperatureNode is null)
            return null;

        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var tempPair in temperatureNode.Pairs)
        {
            if (!string.Equals(tempPair.Key, "part", StringComparison.Ordinal))
                continue;

            var valueParts = tempPair.Value?.Split(',');
            if (valueParts?.Length != 2)
                continue;

            var partId = valueParts[0]?.Trim();
            if (string.IsNullOrWhiteSpace(partId))
                continue;

            if (!double.TryParse(valueParts[1], System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var temp))
                continue;

            result[partId] = temp;
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Manoeuvre nodes and selected index (plan 051 Block 3).</summary>
    private record struct ManoeuvreData(IReadOnlyList<Vessel.ManoeuvreNode>? Nodes, int SelectedIndex);

    /// <summary>Extract manoeuvre nodes and selected index from PERIAPSIS_MANOEUVRE_NODES (plan 051 Block 3).</summary>
    private static ManoeuvreData ExtractManoeuvreNodes(ConfigNode vessel)
    {
        ConfigNode? nodeContainer = null;
        foreach (var child in vessel.Nodes)
        {
            if (string.Equals(child.Name, "PERIAPSIS_MANOEUVRE_NODES", StringComparison.Ordinal))
            {
                nodeContainer = child;
                break;
            }
        }

        var selectedIndexStr = FirstPair(vessel, "PERIAPSIS_MANOEUVRE_SELECTED_INDEX");
        var selectedIndex = -1;
        if (selectedIndexStr != null && int.TryParse(selectedIndexStr,
                System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture, out var idx))
            selectedIndex = idx;

        if (nodeContainer is null)
            return new ManoeuvreData(null, selectedIndex);

        var nodes = new List<Vessel.ManoeuvreNode>();
        foreach (var nodeChild in nodeContainer.Nodes)
        {
            if (!string.Equals(nodeChild.Name, "NODE", StringComparison.Ordinal))
                continue;

            var utStr = FirstPair(nodeChild, "ut");
            var progStr = FirstPair(nodeChild, "prograde");
            var normStr = FirstPair(nodeChild, "normal");
            var radStr = FirstPair(nodeChild, "radial");

            if (string.IsNullOrWhiteSpace(utStr) || string.IsNullOrWhiteSpace(progStr) ||
                string.IsNullOrWhiteSpace(normStr) || string.IsNullOrWhiteSpace(radStr))
                continue;

            if (!double.TryParse(utStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var ut) ||
                !double.TryParse(progStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var prog) ||
                !double.TryParse(normStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var norm) ||
                !double.TryParse(radStr, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var rad))
                continue;

            nodes.Add(new Vessel.ManoeuvreNode(ut, prog, norm, rad));
        }

        return new ManoeuvreData(nodes.Count > 0 ? nodes : null, selectedIndex);
    }

    /// <summary>Extract crew occupants from each PART's crew = lines (plan 071a).</summary>
    private static IReadOnlyDictionary<string, IReadOnlyList<string>>? ExtractPartCrew(ConfigNode vessel)
    {
        var result = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var child in vessel.Nodes)
        {
            if (!string.Equals(child.Name, PartNodeName, StringComparison.Ordinal))
                continue;

            var instanceId = FirstPair(child, "partInstanceId");
            if (string.IsNullOrWhiteSpace(instanceId))
                continue;

            var crewNames = child.GetValues("crew");
            if (crewNames.Count > 0)
                result[instanceId] = crewNames;
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract vessel kind from type = EVA/Flag (plan 071a); default Craft.</summary>
    private static VesselKind ExtractKind(ConfigNode vessel)
    {
        var typeStr = FirstPair(vessel, "type");
        if (typeStr != null)
        {
            if (string.Equals(typeStr, "EVA", StringComparison.Ordinal))
                return VesselKind.Eva;
            if (string.Equals(typeStr, "Flag", StringComparison.Ordinal))
                return VesselKind.Flag;
        }
        return VesselKind.Craft;
    }

    /// <summary>Extract per-engine thrust limits from PERIAPSIS_THRUST_LIMITS key (plan 072b).
    /// Format: <c>partId1=0.5,partId2=0.75</c>.</summary>
    private static IReadOnlyDictionary<string, double>? ExtractThrustLimits(ConfigNode vessel)
    {
        var raw = FirstPair(vessel, "PERIAPSIS_THRUST_LIMITS");
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in raw.Split(','))
        {
            var kv = entry.Split('=', 2);
            if (kv.Length != 2)
                continue;
            var partId = kv[0].Trim();
            if (string.IsNullOrWhiteSpace(partId))
                continue;
            if (!double.TryParse(kv[1].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var limit))
                continue;
            result[partId] = System.Math.Clamp(limit, 0.0, 1.0);
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract a per-part boolean map from <paramref name="key"/> (plan 092 engine modes and auto-switch).
    /// Format: <c>partId1=true,partId2=false</c>.</summary>
    private static IReadOnlyDictionary<string, bool>? ExtractPartBools(ConfigNode vessel, string key)
    {
        var raw = FirstPair(vessel, key);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var result = new Dictionary<string, bool>(StringComparer.Ordinal);
        foreach (var entry in raw.Split(','))
        {
            var kv = entry.Split('=', 2);
            if (kv.Length != 2)
                continue;
            var partId = kv[0].Trim();
            if (string.IsNullOrWhiteSpace(partId))
                continue;
            result[partId] = string.Equals(kv[1].Trim(), "true", StringComparison.OrdinalIgnoreCase);
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract a per-part number map from <paramref name="key"/> (plan 121 panel angles).
    /// Format: <c>partId1=0.5,partId2=-1.25</c>. Unparseable and non-finite entries are skipped.</summary>
    private static IReadOnlyDictionary<string, double>? ExtractPartDoubles(ConfigNode vessel, string key)
    {
        var raw = FirstPair(vessel, key);
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var entry in raw.Split(','))
        {
            var kv = entry.Split('=', 2);
            if (kv.Length != 2)
                continue;
            var partId = kv[0].Trim();
            if (string.IsNullOrWhiteSpace(partId))
                continue;
            if (!double.TryParse(kv[1].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var v) || double.IsNaN(v) || double.IsInfinity(v))
                continue;
            result[partId] = v;
        }

        return result.Count > 0 ? result : null;
    }

    /// <summary>Extract per-part deploy states from PERIAPSIS_DEPLOY_STATES key (plan 072c).
    /// Format: <c>partId1=Extended,partId2=Retracting:0.5</c>.</summary>
    private static IReadOnlyDictionary<string, Craft.DeployState>? ExtractDeployStates(ConfigNode vessel)
    {
        var raw = FirstPair(vessel, "PERIAPSIS_DEPLOY_STATES");
        if (string.IsNullOrWhiteSpace(raw))
            return null;

        var result = new Dictionary<string, Craft.DeployState>(StringComparer.Ordinal);
        foreach (var entry in raw.Split(','))
        {
            var kv = entry.Split('=', 2);
            if (kv.Length != 2)
                continue;
            var partId = kv[0].Trim();
            if (string.IsNullOrWhiteSpace(partId))
                continue;

            var valueParts = kv[1].Split(':', 2);
            var phaseStr = valueParts[0].Trim();
            if (!System.Enum.TryParse<Craft.DeployPhase>(phaseStr, out var phase))
                continue;

            var progress = 0.0;
            if (valueParts.Length > 1
                && double.TryParse(valueParts[1].Trim(), System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var p))
                progress = p;

            result[partId] = new Craft.DeployState(phase, progress);
        }

        return result.Count > 0 ? result : null;
    }
}

