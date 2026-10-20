// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Parts;

namespace Periapsis.Data.Robotics;

/// <summary>
/// Reads the robotic modules of a part config (plan 432, robotics step 1) into typed records. The config keys are byte-matched data literals (including the data's own
/// misspelt <c>...Mutliplier</c>). Every module node is checked against the keys this reader knows: a key it does not know is listed in <see cref="RoboticServoSpec.UnknownKeys"/>,
/// never ignored, so a new field shows up as a finding in the corpus test.
/// </summary>
public static class RoboticReader
{
    public const string HingeModule = "ModuleRoboticServoHinge";
    public const string PistonModule = "ModuleRoboticServoPiston";
    public const string RotationServoModule = "ModuleRoboticRotationServo";
    public const string RotorModule = "ModuleRoboticServoRotor";
    public const string ControllerModule = "ModuleRoboticController";
    public const string DynamicNodesModule = "ModuleDynamicNodes";
    public const string AutoShiftModule = "ModuleResourceAutoShiftState";
    public const string IntakeModule = "ModuleResourceIntake";
    public const string AlternatorModule = "ModuleAlternator";

    private static readonly HashSet<string> CommonKeys = new(StringComparer.Ordinal)
    {
        "name", "servoTransformName", "baseTransformName", "servoAttachNodes", "servoSrfMeshNames", "traverseVelocityLimits", "maxMotorOutput",
        "motorizedMassPerKN", "motorizedCostPerDriveUnit", "efficiency", "baseResourceConsumptionRate", "referenceConsumptionVelocity", "mainAxis",
    };

    private static readonly HashSet<string> AngularKeys = new(StringComparer.Ordinal)
    {
        "hardMinMaxLimits", "softMinMaxAngles", "targetAngle", "driveSpringMutliplier", "driveDampingMutliplier", "connectedMassScale",
        "modelInitialAngle", "servoCoMOffset", "useMultipleDragCubes",
    };

    private static readonly HashSet<string> PistonKeys = new(StringComparer.Ordinal)
    {
        "hardMinMaxLimits", "softMinMaxExtension", "targetExtension", "positionSpringMutliplier", "positionDampingMutliplier", "servoMass",
        "slaveTransformNames",
    };

    private static readonly HashSet<string> RotorKeys = new(StringComparer.Ordinal)
    {
        "rpmLimit", "brakeTorque", "rotorSpoolTime", "rotationMatch", "angularPositionSpring", "angularPositionDamper", "maxTorque", "rotorTorqueCurve",
    };

    private static readonly HashSet<string> NodeSetKeys = new(StringComparer.Ordinal) { "DisplayText", "NodePrefix", "SetCount", "Symmetry" };

    private static readonly HashSet<string> AutoShiftKeys = new(StringComparer.Ordinal)
    {
        "name", "affectedResourceName", "affectedModuleName", "resourceShutOffHandler", "resourceStartUpHandler", "resourceShutOffStartUpUsePercent",
        "resourceShutOffAmount", "resourceShutOffPercent", "resourceStartUpAmount", "resourceStartUpPercent",
    };

    private static readonly HashSet<string> ResourceKeys = new(StringComparer.Ordinal) { "name", "rate", "resourceFlowMode" };

    /// <summary>The kind of a module name, or null when it is not one of the four servo and rotor modules.</summary>
    public static RoboticKind? KindOf(string moduleName) => moduleName switch
    {
        HingeModule => RoboticKind.Hinge,
        PistonModule => RoboticKind.Piston,
        RotationServoModule => RoboticKind.RotationServo,
        RotorModule => RoboticKind.Rotor,
        _ => null,
    };

    /// <summary>True for the names of the modules this reader owns (the servo and rotor modules, the controller).</summary>
    public static bool IsRoboticModule(string moduleName) => KindOf(moduleName) is not null || moduleName == ControllerModule;

    /// <summary>The robotic modules of <paramref name="part"/>, or null when it has none.</summary>
    public static RoboticPartData? Read(PartDefinition part)
    {
        Guard.ThrowIfNull(part);
        RoboticServoSpec? servo = null;
        RoboticNodeSets? nodeSets = null;
        AutoShiftSpec? autoShift = null;
        RoboticControllerSpec? controller = null;
        string? intakeResource = null;
        double intakeArea = 0, alternatorRate = 0;
        var roboticAlternator = false;
        var unknown = new List<string>();

        foreach (var module in part.SourceNode.Nodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal) || module.GetValues("name") is not { Count: > 0 } names)
                continue;
            var name = names[0].Trim();
            if (KindOf(name) is { } kind)
            {
                servo = ReadServo(module, name, kind, unknown);
                continue;
            }
            switch (name)
            {
                case ControllerModule:
                    controller = ReadController(part, module, unknown);
                    break;
                case DynamicNodesModule:
                    nodeSets = ReadNodeSets(module, unknown);
                    break;
                case AutoShiftModule:
                    autoShift = ReadAutoShift(module, unknown);
                    break;
                case IntakeModule:
                    intakeResource = Text(module, "resourceName");
                    intakeArea = Number(module, "area") ?? 0.0;
                    break;
                case AlternatorModule:
                    if (string.Equals(Text(module, "roboticRotorMode"), "true", StringComparison.OrdinalIgnoreCase))
                    {
                        roboticAlternator = true;
                        foreach (var r in module.Nodes)
                        {
                            if (string.Equals(r.Name, "RESOURCE", StringComparison.Ordinal) && string.Equals(Text(r, "name"), "ElectricCharge", StringComparison.Ordinal))
                                alternatorRate += Number(r, "rate") ?? 0.0;
                        }
                    }
                    break;
            }
        }

        if (servo is null && controller is null)
            return null;
        return new RoboticPartData
        {
            Servo = servo,
            NodeSets = servo is not null ? nodeSets : null,
            AutoShift = servo is not null ? autoShift : null,
            Controller = controller,
            RotorEngine = servo?.Kind == RoboticKind.Rotor && roboticAlternator && intakeResource is not null
                ? new RotorEngineCompanions(intakeResource, intakeArea, alternatorRate) : null,
            BreakingForce = PartNumber(part, "breakingForce"),
            BreakingTorque = PartNumber(part, "breakingTorque"),
            UnknownKeys = unknown,
        };
    }

    private static RoboticServoSpec ReadServo(ConfigNode module, string name, RoboticKind kind, List<string> unknown)
    {
        var known = new HashSet<string>(CommonKeys, StringComparer.Ordinal);
        known.UnionWith(kind == RoboticKind.Piston ? PistonKeys : kind == RoboticKind.Rotor ? RotorKeys : AngularKeys);
        var own = new List<string>();
        foreach (var pair in module.Pairs)
        {
            if (!known.Contains(pair.Key) && !own.Contains(pair.Key))
                own.Add(pair.Key);
        }
        var resources = new List<RoboticResourceRow>();
        foreach (var child in module.Nodes)
        {
            if (child.Name is "RESOURCE" or "INPUT_RESOURCE" or "OUTPUT_RESOURCE")
            {
                foreach (var pair in child.Pairs)
                {
                    // RotorEngine_02's first RESOURCE has a stray line "==" that the config reader keeps as a pair with an empty key: a typo in the file, not a field.
                    if (pair.Key.Length > 0 && !ResourceKeys.Contains(pair.Key))
                        own.Add(child.Name + "." + pair.Key);
                }
                if (Text(child, "name") is { } resourceName)
                    resources.Add(new RoboticResourceRow(child.Name, resourceName, Number(child, "rate") ?? 0.0, Text(child, "resourceFlowMode")));
            }
            else
            {
                own.Add("node " + child.Name);
            }
        }
        foreach (var key in own)
            unknown.Add(name + "." + key);

        var traverse = Pair(module, "traverseVelocityLimits");
        var hard = Pair(module, "hardMinMaxLimits");
        var soft = kind == RoboticKind.Piston ? Pair(module, "softMinMaxExtension") : Pair(module, "softMinMaxAngles");
        return new RoboticServoSpec
        {
            ModuleName = name,
            Kind = kind,
            ServoTransformName = Text(module, "servoTransformName"),
            BaseTransformName = Text(module, "baseTransformName"),
            ServoAttachNodes = List(Text(module, "servoAttachNodes")),
            ServoSrfMeshNames = List(Text(module, "servoSrfMeshNames")),
            MainAxis = Text(module, "mainAxis")?.ToUpperInvariant(),
            TraverseMin = traverse?.Item1 ?? 0.0,
            TraverseMax = traverse?.Item2 ?? 0.0,
            HardMin = hard?.Item1,
            HardMax = hard?.Item2,
            SoftMin = soft?.Item1,
            SoftMax = soft?.Item2,
            Target = Number(module, kind == RoboticKind.Piston ? "targetExtension" : "targetAngle"),
            MaxMotorOutput = Number(module, "maxMotorOutput") ?? 0.0,
            MotorizedMassPerKN = Number(module, "motorizedMassPerKN"),
            MotorizedCostPerDriveUnit = Number(module, "motorizedCostPerDriveUnit"),
            Efficiency = Number(module, "efficiency"),
            BaseResourceConsumptionRate = Number(module, "baseResourceConsumptionRate"),
            ReferenceConsumptionVelocity = Number(module, "referenceConsumptionVelocity"),
            ConnectedMassScale = Number(module, "connectedMassScale"),
            SpringMultiplier = Number(module, kind == RoboticKind.Piston ? "positionSpringMutliplier" : "driveSpringMutliplier"),
            DampingMultiplier = Number(module, kind == RoboticKind.Piston ? "positionDampingMutliplier" : "driveDampingMutliplier"),
            ServoMass = Number(module, "servoMass"),
            ModelInitialAngle = Number(module, "modelInitialAngle"),
            ServoCoMOffset = Triple(Text(module, "servoCoMOffset")),
            UseMultipleDragCubes = string.Equals(Text(module, "useMultipleDragCubes"), "true", StringComparison.OrdinalIgnoreCase),
            SlaveTransformNames = List(Text(module, "slaveTransformNames")),
            RpmLimit = Number(module, "rpmLimit"),
            BrakeTorque = Number(module, "brakeTorque"),
            RotorSpoolTime = Number(module, "rotorSpoolTime"),
            RotationMatch = Number(module, "rotationMatch"),
            AngularPositionSpring = Number(module, "angularPositionSpring"),
            AngularPositionDamper = Number(module, "angularPositionDamper"),
            MaxTorque = Number(module, "maxTorque"),
            RotorTorqueCurve = Number(module, "rotorTorqueCurve") is > 0,
            Resources = resources,
        };
    }

    private static RoboticNodeSets ReadNodeSets(ConfigNode module, List<string> unknown)
    {
        var sets = new List<NodeSetSpec>();
        foreach (var child in module.Nodes)
        {
            if (!string.Equals(child.Name, "NODE_SET", StringComparison.Ordinal))
            {
                unknown.Add(DynamicNodesModule + ".node " + child.Name);
                continue;
            }
            foreach (var pair in child.Pairs)
            {
                if (!NodeSetKeys.Contains(pair.Key))
                    unknown.Add(DynamicNodesModule + ".NODE_SET." + pair.Key);
            }
            sets.Add(new NodeSetSpec(Text(child, "DisplayText") ?? string.Empty, Text(child, "NodePrefix") ?? string.Empty,
                (int)System.Math.Round(Number(child, "SetCount") ?? 0), (int)System.Math.Round(Number(child, "Symmetry") ?? 0)));
        }
        foreach (var pair in module.Pairs)
        {
            if (pair.Key is not ("name" or "autostrut"))
                unknown.Add(DynamicNodesModule + "." + pair.Key);
        }
        return new RoboticNodeSets(string.Equals(Text(module, "autostrut"), "true", StringComparison.OrdinalIgnoreCase), sets);
    }

    private static AutoShiftSpec ReadAutoShift(ConfigNode module, List<string> unknown)
    {
        foreach (var pair in module.Pairs)
        {
            if (!AutoShiftKeys.Contains(pair.Key))
                unknown.Add(AutoShiftModule + "." + pair.Key);
        }
        return new AutoShiftSpec(
            Text(module, "affectedResourceName") ?? string.Empty,
            Text(module, "affectedModuleName") ?? string.Empty,
            string.Equals(Text(module, "resourceShutOffStartUpUsePercent"), "true", StringComparison.OrdinalIgnoreCase),
            Number(module, "resourceShutOffPercent") ?? 0.0,
            Number(module, "resourceStartUpPercent") ?? 0.0,
            Number(module, "resourceShutOffAmount") ?? 0.0,
            Number(module, "resourceStartUpAmount") ?? 0.0);
    }

    private static RoboticControllerSpec ReadController(PartDefinition part, ConfigNode module, List<string> unknown)
    {
        var rate = 0.0;
        foreach (var child in module.Nodes)
        {
            if (string.Equals(child.Name, "RESOURCE", StringComparison.Ordinal))
            {
                if (string.Equals(Text(child, "name"), "ElectricCharge", StringComparison.Ordinal))
                    rate += Number(child, "rate") ?? 0.0;
            }
            else
            {
                unknown.Add(ControllerModule + ".node " + child.Name);
            }
        }
        foreach (var pair in module.Pairs)
        {
            if (pair.Key != "name")
                unknown.Add(ControllerModule + "." + pair.Key);
        }
        var map = !string.Equals(PartText(part, "mapActionsToSymmetryParts"), "false", StringComparison.OrdinalIgnoreCase);
        return new RoboticControllerSpec(rate, map);
    }

    private static string? Text(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[0].Trim() : null;

    private static string? PartText(PartDefinition part, string key) => Text(part.SourceNode, key);

    private static double? PartNumber(PartDefinition part, string key) => Number(part.SourceNode, key);

    private static double? Number(ConfigNode node, string key) =>
        Text(node, key) is { } t && double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? v : null;

    private static (double, double)? Pair(ConfigNode node, string key)
    {
        if (Text(node, key) is not { } t)
            return null;
        var parts = t.Split(',');
        return parts.Length == 2
            && double.TryParse(parts[0].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var a)
            && double.TryParse(parts[1].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var b)
            ? (a, b) : null;
    }

    private static IReadOnlyList<double>? Triple(string? text)
    {
        if (text is null)
            return null;
        var parts = text.Split(',');
        if (parts.Length != 3)
            return null;
        var v = new double[3];
        for (var i = 0; i < 3; i++)
        {
            if (!double.TryParse(parts[i].Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v[i]))
                return null;
        }
        return v;
    }

    private static IReadOnlyList<string> List(string? commaList)
    {
        if (string.IsNullOrWhiteSpace(commaList))
            return Array.Empty<string>();
        var list = new List<string>();
        foreach (var token in commaList.Split(','))
        {
            var t = token.Trim();
            if (t.Length > 0)
                list.Add(t);
        }
        return list;
    }
}
