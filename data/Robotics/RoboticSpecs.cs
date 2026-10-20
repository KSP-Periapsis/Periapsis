// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;

namespace Periapsis.Data.Robotics;

/// <summary>Which robotic module a servo record was read from (plan 432, robotics step 1).</summary>
public enum RoboticKind
{
    /// <summary>A hinge (<c>ModuleRoboticServoHinge</c>): the moving side turns about an axis, a joint angle in degrees.</summary>
    Hinge,

    /// <summary>A piston (<c>ModuleRoboticServoPiston</c>): the moving side slides along an axis, an extension in metres.</summary>
    Piston,

    /// <summary>A rotation servo (<c>ModuleRoboticRotationServo</c>): the moving side turns about the stack axis, an angle in degrees.</summary>
    RotationServo,

    /// <summary>A rotor or rotor engine (<c>ModuleRoboticServoRotor</c>): the moving side spins; the settings are saved, the spin itself is robotics step 6.</summary>
    Rotor,
}

/// <summary>One resource row of a servo module: <c>RESOURCE</c>, <c>INPUT_RESOURCE</c> or <c>OUTPUT_RESOURCE</c> (the node name), the resource, the rate and the flow mode when the file gives one.</summary>
public sealed record RoboticResourceRow(string NodeName, string Name, double Rate, string? FlowMode);

/// <summary>
/// One robotic module of a part as the install states it (plan 432, robotics step 1; every value <c>[C]</c> as read, units as the file's: degrees, metres, degrees per second, metres per second, rpm, kilonewtons).
/// Hinges, pistons, rotation servos and rotors share the one record: the fields a kind does not have are null. What a value <i>means</i> at run time is <c>[P]</c> or <c>[H]</c> and lives with the code that uses it.
/// </summary>
public sealed class RoboticServoSpec
{
    /// <summary>The module name as written in the part config (a byte-matched data literal).</summary>
    public string ModuleName { get; init; } = string.Empty;

    public RoboticKind Kind { get; init; }

    /// <summary>The model object the moving side hangs from (<c>servoTransformName</c>, <c>TopJoint</c> in all 21 parts).</summary>
    public string? ServoTransformName { get; init; }

    /// <summary>The model object the fixed side hangs from (<c>baseTransformName</c>; absent on the rotors and rotation servos).</summary>
    public string? BaseTransformName { get; init; }

    /// <summary>The attach nodes on the moving side (<c>servoAttachNodes</c>): <c>top</c>, a rotation servo's <c>N1</c> to <c>N4</c>, a rotor's ring prefixes.</summary>
    public IReadOnlyList<string> ServoAttachNodes { get; init; } = System.Array.Empty<string>();

    /// <summary>The model objects whose surface belongs to the moving side (<c>servoSrfMeshNames</c>): a part surface-attached there is carried by the servo.</summary>
    public IReadOnlyList<string> ServoSrfMeshNames { get; init; } = System.Array.Empty<string>();

    /// <summary>The joint axis the file names (<c>mainAxis</c>: <c>X</c>, <c>Y</c> or <c>Z</c>), or null when it gives none (the two <c>hinge_03*</c> and <c>hinge_04</c> families).</summary>
    public string? MainAxis { get; init; }

    /// <summary>The lowest and highest traverse speed the player may set (<c>traverseVelocityLimits</c>): degrees or metres per second, rpm for a rotor.</summary>
    public double TraverseMin { get; init; }

    public double TraverseMax { get; init; }

    /// <summary>The joint's mechanical travel (<c>hardMinMaxLimits</c>): degrees or metres. Null for a rotor.</summary>
    public double? HardMin { get; init; }

    public double? HardMax { get; init; }

    /// <summary>The default travel the player may narrow (<c>softMinMaxAngles</c> or <c>softMinMaxExtension</c>). Null for a rotor.</summary>
    public double? SoftMin { get; init; }

    public double? SoftMax { get; init; }

    /// <summary>The position the part is authored and launches at (<c>targetAngle</c> or <c>targetExtension</c>); null when the file gives none (a piston: its low end).</summary>
    public double? Target { get; init; }

    /// <summary>The motor's largest output (<c>maxMotorOutput</c>); kilonewtons or kilonewton metres <c>[H]</c> (roadmap observation 2).</summary>
    public double MaxMotorOutput { get; init; }

    /// <summary>Mass added per kilonewton of motor output (<c>motorizedMassPerKN</c>); whether it adds to the part's mass is <c>[H]</c> (roadmap observation 3).</summary>
    public double? MotorizedMassPerKN { get; init; }

    public double? MotorizedCostPerDriveUnit { get; init; }

    /// <summary>The motor's efficiency (<c>efficiency</c>).</summary>
    public double? Efficiency { get; init; }

    /// <summary>The charge draw base (<c>baseResourceConsumptionRate</c>), and the speed it is quoted at (<c>referenceConsumptionVelocity</c>).</summary>
    public double? BaseResourceConsumptionRate { get; init; }

    public double? ReferenceConsumptionVelocity { get; init; }

    /// <summary><c>connectedMassScale</c> (hinges).</summary>
    public double? ConnectedMassScale { get; init; }

    /// <summary>The drive spring and damper multipliers: a hinge's or rotation servo's <c>driveSpringMutliplier</c> and <c>driveDampingMutliplier</c>, a piston's <c>positionSpringMutliplier</c> and <c>positionDampingMutliplier</c> (the data spells them so).</summary>
    public double? SpringMultiplier { get; init; }

    public double? DampingMultiplier { get; init; }

    /// <summary>A piston's <c>servoMass</c>, tonnes.</summary>
    public double? ServoMass { get; init; }

    /// <summary>The rotor fields: <c>rpmLimit</c>, <c>brakeTorque</c>, <c>rotorSpoolTime</c>, <c>rotationMatch</c>, <c>angularPositionSpring</c>, <c>angularPositionDamper</c>, <c>maxTorque</c>, <c>rotorTorqueCurve</c>.</summary>
    public double? RpmLimit { get; init; }

    public double? BrakeTorque { get; init; }

    public double? RotorSpoolTime { get; init; }

    public double? RotationMatch { get; init; }

    public double? AngularPositionSpring { get; init; }

    public double? AngularPositionDamper { get; init; }

    public double? MaxTorque { get; init; }

    /// <summary><c>rotorTorqueCurve = 1</c>: a flag on the <c>_s</c> twins, not a curve <c>[H]</c>.</summary>
    public bool RotorTorqueCurve { get; init; }

    /// <summary>The module's resource rows, in file order.</summary>
    public IReadOnlyList<RoboticResourceRow> Resources { get; init; } = System.Array.Empty<RoboticResourceRow>();

    /// <summary>Keys of the module node this reader does not know (a new field is a finding, so none is ignored).</summary>
    public IReadOnlyList<string> UnknownKeys { get; init; } = System.Array.Empty<string>();

    /// <summary>A piston slides; the others turn.</summary>
    public bool IsLinear => Kind == RoboticKind.Piston;

    /// <summary>A hinge, piston or rotation servo: the kinematic servos of robotics step 4. A rotor is a spin and waits for step 6.</summary>
    public bool IsPositionServo => Kind != RoboticKind.Rotor;

    /// <summary>The position the part launches at: the file's target, else the low end of its travel.</summary>
    public double DefaultTarget => Target ?? SoftMin ?? HardMin ?? 0.0;

    /// <summary>The angle the model is drawn at (<c>modelInitialAngle</c>, 90 on the three hinges whose model is an L; absent on the others, whose model is drawn at 0 <c>[C]</c> for the 3, <c>[P]</c> for the rest). A pose is the model turned by the coordinate minus this.</summary>
    public double? ModelInitialAngle { get; init; }

    /// <summary><c>servoCoMOffset</c> (hinge_03, hinge_03_s, hinge_04): where the moving link's own mass sits, in the part's frame at the model's pose. Read and kept; whether the part's mass moves with its link is <c>[H]</c> (roadmap observation 3).</summary>
    public IReadOnlyList<double>? ServoCoMOffset { get; init; }

    /// <summary><c>useMultipleDragCubes = true</c> in the hinge module (the same 3 hinges): the part flies the cube of its position.</summary>
    public bool UseMultipleDragCubes { get; init; }

    /// <summary><c>slaveTransformNames</c> (piston_03, piston_04: <c>Sleave0, Sleave1</c>): the telescoping sleeves that follow the piston's extension.</summary>
    public IReadOnlyList<string> SlaveTransformNames { get; init; } = System.Array.Empty<string>();

    /// <summary>The coordinate the model is drawn at: <see cref="ModelInitialAngle"/>, else 0.</summary>
    public double AuthoredCoordinate => ModelInitialAngle ?? 0.0;

    /// <summary>The EC a moving servo draws per second at <paramref name="speed"/> (deg/s, m/s): the first <c>ElectricCharge</c> row's rate scaled by speed over the reference speed and by one over the efficiency, plus the base rate <c>[H]</c> (roadmap observation 4).</summary>
    public double ElectricChargeRate(double speed)
    {
        var rate = 0.0;
        foreach (var r in Resources)
        {
            if (r.NodeName != "OUTPUT_RESOURCE" && string.Equals(r.Name, "ElectricCharge", System.StringComparison.Ordinal))
            {
                rate = r.Rate;
                break;
            }
        }
        if (rate <= 0)
            return 0.0;
        var reference = ReferenceConsumptionVelocity is > 0 ? ReferenceConsumptionVelocity.Value : 1.0;
        var efficiency = Efficiency is > 0 ? Efficiency.Value : 1.0;
        var scaled = System.Math.Abs(speed) / reference * rate / efficiency;
        return scaled + (BaseResourceConsumptionRate ?? 0.0);
    }
}

/// <summary>One node set of a <c>ModuleDynamicNodes</c> (a rotor's ring): the label, the prefix of the node names, how many nodes and the placement symmetry it sets.</summary>
public sealed record NodeSetSpec(string DisplayText, string NodePrefix, int SetCount, int Symmetry);

/// <summary>A rotor's <c>ModuleDynamicNodes</c>: the node sets and the <c>autostrut</c> flag.</summary>
public sealed record RoboticNodeSets(bool Autostrut, IReadOnlyList<NodeSetSpec> Sets);

/// <summary>A <c>ModuleResourceAutoShiftState</c>: the pool fraction at which the affected module shuts off and starts again (<c>[P]</c> from the names; roadmap section 2: 0 % and 5 % on all 21 parts).</summary>
public sealed record AutoShiftSpec(
    string AffectedResourceName,
    string AffectedModuleName,
    bool UsesPercent,
    double ShutOffPercent,
    double StartUpPercent,
    double ShutOffAmount,
    double StartUpAmount);

/// <summary>The KAL controller module: the charge it draws and the part-level <c>mapActionsToSymmetryParts</c>. The config holds no program (a KAL's timeline is vessel data, robotics step 7).</summary>
public sealed record RoboticControllerSpec(double ElectricChargeRate, bool MapActionsToSymmetryParts);

/// <summary>What a rotor engine adds to the rotor module: an air intake and a robotic-mode alternator (<c>[C]</c> as read; use is robotics step 6).</summary>
public sealed record RotorEngineCompanions(string IntakeResource, double IntakeArea, double AlternatorRate);

/// <summary>
/// Every robotic module of one part (plan 432, robotics step 1): the servo, the rotor's node sets, the auto-shift rule, the controller, the part's own breaking limits, and the keys no reader knew.
/// Null from <see cref="RoboticReader.Read"/> for a part with none of them.
/// </summary>
public sealed class RoboticPartData
{
    public RoboticServoSpec? Servo { get; init; }

    public RoboticNodeSets? NodeSets { get; init; }

    public AutoShiftSpec? AutoShift { get; init; }

    public RoboticControllerSpec? Controller { get; init; }

    public RotorEngineCompanions? RotorEngine { get; init; }

    /// <summary>The part's <c>breakingForce</c> and <c>breakingTorque</c> (200 on all 21 servo, rotor and rotor-engine parts).</summary>
    public double? BreakingForce { get; init; }

    public double? BreakingTorque { get; init; }

    /// <summary>All unknown keys of every robotic module of the part, prefixed with the module name.</summary>
    public IReadOnlyList<string> UnknownKeys { get; init; } = System.Array.Empty<string>();
}
