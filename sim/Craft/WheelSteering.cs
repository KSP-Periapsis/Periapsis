// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Resolution of a steerable wheel's steering sign from the craft's own <c>ModuleWheelSteering</c> fields (plan 228, which
/// replaced plan 227's project-chosen four-way mode): <c>steeringEnabled</c>, <c>steeringInvert</c>, <c>autoSteeringAdjust</c>.
/// </summary>
public static class WheelSteering
{
    /// <summary>The craft-file module that carries the settings.</summary>
    public const string ModuleName = "ModuleWheelSteering";

    /// <summary>Craft-file key: the wheel steers at all. Default True.</summary>
    public const string EnabledKey = "steeringEnabled";

    /// <summary>Craft-file key: the wheel turns opposite to the command. Default False.</summary>
    public const string InvertKey = "steeringInvert";

    /// <summary>Craft-file key: the wheel flips once more when behind the wheelbase midpoint. Default from the part config, else True.</summary>
    public const string AutoAdjustKey = "autoSteeringAdjust";

    /// <summary>
    /// The sign a wheel applies to the steering command: -1, 0 (the wheel stays straight) or +1. [P] Disabled: 0. Otherwise
    /// -1 when inverted else +1, multiplied by -1 again when <paramref name="autoSteeringAdjust"/> is on and the wheel is
    /// behind the wheelbase midpoint (<see cref="Reference"/>, which does not move as fuel burns, unlike the centre of mass).
    /// </summary>
    /// <param name="enabled">The wheel's <c>steeringEnabled</c>.</param>
    /// <param name="invert">The wheel's <c>steeringInvert</c>.</param>
    /// <param name="footAlongNose">The wheel's foot position along the nose axis (metres), on the same origin as <paramref name="referenceAlongNose"/>.</param>
    /// <param name="autoSteeringAdjust">The wheel's <c>autoSteeringAdjust</c>.</param>
    /// <param name="referenceAlongNose">From <see cref="Reference"/>; a wheel at or beyond it counts as ahead.</param>
    public static double Resolve(bool enabled, bool invert, double footAlongNose, bool autoSteeringAdjust, double referenceAlongNose = 0.0)
    {
        if (!enabled)
            return 0.0;
        var sign = invert ? -1.0 : 1.0;
        return autoSteeringAdjust && footAlongNose < referenceAlongNose ? -sign : sign;
    }

    /// <summary>
    /// Whether a wheel that has no explicit <c>steeringEnabled</c> steers: only a wheel at or ahead of the wheelbase midpoint (owner, 2026-10-31: a rear gear stays
    /// straight by default). The player's toggle stores an explicit value that wins.
    /// </summary>
    public static bool DefaultEnabled(double footAlongNose, double referenceAlongNose) => footAlongNose >= referenceAlongNose;

    /// <summary>
    /// The ahead/behind axis of a vessel (body frame, unit) (plan 1732). The control nose when the steerable wheels spread along it; otherwise body
    /// -Y, the direction a wheel rolls when its suspension runs along body Z (the contact model's own fallback). A rover whose command pod sits across
    /// its wheelbase (the stock Crater Crawler: the nose is body Z, the wheels line up along Y) had every wheel on one nose line, so none was behind and
    /// the rear ones never inverted. <paramref name="wheelPositionsBody"/> holds the wheels' body-frame positions relative to the centre of mass.
    /// </summary>
    public static Periapsis.Sim.Math.Vec3 SteerAxis(Periapsis.Sim.Math.Vec3 nose, System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Math.Vec3> wheelPositionsBody)
    {
        if (wheelPositionsBody.Count < 2)
            return nose;
        if (SpreadAlong(nose, wheelPositionsBody) >= SingleAxleSpreadMetres)
            return nose;
        var rolling = -Periapsis.Sim.Math.Vec3.UnitY;
        return SpreadAlong(rolling, wheelPositionsBody) >= SingleAxleSpreadMetres ? rolling : nose;
    }

    /// <summary>
    /// The ahead/behind axis with the controlling part's facing first (plan 1738): <paramref name="facing"/> when the wheels spread along it, else
    /// <see cref="SteerAxis"/> with the control nose. A facing that is vertical, or along which the wheels do not spread, falls to the old rule.
    /// </summary>
    public static Periapsis.Sim.Math.Vec3 AheadAxis(Periapsis.Sim.Math.Vec3? facing, Periapsis.Sim.Math.Vec3 nose, System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Math.Vec3> wheelPositionsBody)
    {
        if (facing is { } f && wheelPositionsBody.Count >= 2 && SpreadAlong(f, wheelPositionsBody) >= SingleAxleSpreadMetres)
            return f;
        return SteerAxis(nose, wheelPositionsBody);
    }

    private static double SpreadAlong(Periapsis.Sim.Math.Vec3 axis, System.Collections.Generic.IReadOnlyList<Periapsis.Sim.Math.Vec3> positions)
    {
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var p in positions)
        {
            var d = Periapsis.Sim.Math.Vec3.Dot(p, axis);
            lo = System.Math.Min(lo, d);
            hi = System.Math.Max(hi, d);
        }
        return hi - lo;
    }

    /// <summary>Read a flag from a sparse part-id to bool map; <paramref name="fallback"/> when absent.</summary>
    public static bool Flag(System.Collections.Generic.IReadOnlyDictionary<string, bool>? map, string partInstanceId, bool fallback) =>
        map is not null && map.TryGetValue(partInstanceId, out var v) ? v : fallback;

    /// <summary>Wheels closer together than this along the nose count as one axle: all ahead.</summary>
    public const double SingleAxleSpreadMetres = 0.1;

    /// <summary>
    /// The ahead/behind reference for a vessel: the midpoint of the wheelbase, from the feet (along the nose) of every wheel
    /// that is not a leg, steerable or not. When they all lie within <see cref="SingleAxleSpreadMetres"/> of each other the
    /// reference sits below them all, so every wheel is ahead.
    /// </summary>
    public static double Reference(System.Collections.Generic.IReadOnlyList<double> wheelFeetAlongNose)
    {
        if (wheelFeetAlongNose.Count == 0)
            return 0.0;
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var f in wheelFeetAlongNose)
        {
            lo = System.Math.Min(lo, f);
            hi = System.Math.Max(hi, f);
        }
        return hi - lo < SingleAxleSpreadMetres ? lo - 1.0 : (lo + hi) / 2.0;
    }

    /// <summary>The word for a resolved sign: <c>normal</c>, <c>inverted</c> or <c>off</c>.</summary>
    public static string SignWord(double sign) => sign > 0 ? "normal" : sign < 0 ? "inverted" : "off";

    /// <summary>True for a wheel that can steer (not a leg, with a steering range): the only ones that get a setting.</summary>
    public static bool IsSteerable(Periapsis.Data.Parts.WheelSpec spec) =>
        spec.Kind != Periapsis.Data.Parts.WheelKind.Leg && Periapsis.Sim.Physics.ContactElement.SteerRange(spec) > 0;

    /// <summary>
    /// A part's position along the nose axis relative to the centre of mass, from assembly-frame positions.
    /// <paramref name="noseBody"/> is the nose in the body frame: the control frame's +Z
    /// (<c>ControlFrames.Compute(...).Rotate(Vec3.UnitZ)</c>), which is body -Y for an SPH plane, not body +Z.
    /// </summary>
    public static double FootAlongNose(
        Periapsis.Sim.Math.Vec3 partAssemblyPosition, Periapsis.Sim.Math.Vec3 centreOfMassAssembly, Periapsis.Sim.Math.Vec3 noseBody) =>
        Periapsis.Sim.Math.Vec3.Dot(CraftAssembly.AssemblyToBodyPosition(partAssemblyPosition - centreOfMassAssembly), noseBody);
}
