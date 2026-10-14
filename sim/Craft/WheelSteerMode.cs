// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Which way a steerable wheel turns for a steering command (plan 227). <see cref="Auto"/> is the default and is what
/// an absent setting means.
/// </summary>
public enum WheelSteerMode
{
    /// <summary>
    /// With the command ahead of the centre of mass along the nose axis; behind it, opposite to the command when the part
    /// carries <c>autoSteeringAdjust</c>, else it does not steer.
    /// </summary>
    Auto = 0,
    /// <summary>With the command.</summary>
    Normal = 1,
    /// <summary>Opposite to the command.</summary>
    Inverted = 2,
    /// <summary>The wheel does not steer.</summary>
    Off = 3,
}

/// <summary>Resolution, parsing and cycling of <see cref="WheelSteerMode"/> (plan 227).</summary>
public static class WheelSteering
{
    /// <summary>The craft-file module that carries the setting.</summary>
    public const string ModuleName = "ModuleWheelSteering";

    /// <summary>
    /// The craft-file key this project chose for the setting (plan 227): no saved craft in the corpus shows a
    /// steering-direction field. Values are the <see cref="WheelSteerMode"/> names; absent is Auto.
    /// </summary>
    public const string SteeringModeKey = "steeringMode";

    /// <summary>
    /// The sign a wheel applies to the steering command: -1, 0 (the wheel stays straight) or +1. [H] Auto: +1 for a wheel
    /// ahead of the wheelbase midpoint along the nose; behind it -1 with <c>autoSteeringAdjust</c>, else 0. The midpoint
    /// (<see cref="Reference"/>) does not move as fuel burns, unlike the centre of mass (owner design choice, 2026-10-14).
    /// </summary>
    /// <param name="mode">The wheel's setting.</param>
    /// <param name="footAlongNose">The wheel's foot position along the nose axis (metres), on the same origin as <paramref name="referenceAlongNose"/>.</param>
    /// <param name="autoSteeringAdjust">The part's <c>autoSteeringAdjust</c>.</param>
    /// <param name="referenceAlongNose">From <see cref="Reference"/>; a wheel at or beyond it counts as ahead.</param>
    public static double Resolve(WheelSteerMode mode, double footAlongNose, bool autoSteeringAdjust, double referenceAlongNose = 0.0) => mode switch
    {
        WheelSteerMode.Normal => 1.0,
        WheelSteerMode.Inverted => -1.0,
        WheelSteerMode.Off => 0.0,
        _ => footAlongNose >= referenceAlongNose ? 1.0 : autoSteeringAdjust ? -1.0 : 0.0,
    };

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

    /// <summary>The next mode in the cycle Auto, Normal, Inverted, Off, Auto.</summary>
    public static WheelSteerMode Next(WheelSteerMode mode) => mode switch
    {
        WheelSteerMode.Auto => WheelSteerMode.Normal,
        WheelSteerMode.Normal => WheelSteerMode.Inverted,
        WheelSteerMode.Inverted => WheelSteerMode.Off,
        _ => WheelSteerMode.Auto,
    };

    /// <summary>Parse a mode name (case-insensitive); null when it is not one.</summary>
    public static WheelSteerMode? Parse(string? text) =>
        text is not null && System.Enum.TryParse<WheelSteerMode>(text.Trim(), true, out var m) && System.Enum.IsDefined(typeof(WheelSteerMode), m)
            ? m : null;

    /// <summary>Read a mode from a sparse part-id to mode-name map; Auto when absent or unreadable.</summary>
    public static WheelSteerMode Lookup(System.Collections.Generic.IReadOnlyDictionary<string, string>? modes, string partInstanceId) =>
        modes is not null && modes.TryGetValue(partInstanceId, out var s) && Parse(s) is { } m ? m : WheelSteerMode.Auto;
}
