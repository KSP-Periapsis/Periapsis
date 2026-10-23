// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Runtime.CompilerServices;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Aero;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The centre of lift of an editor draft, in the assembly frame (plan 353): the point the craft's lifting surfaces lift at, as the vessel editor's third marker. It is the shared lift
/// model's own number, not a second formula: every wing, fin and control surface is run through <see cref="VesselAeroSampler.SampleLiftingSurface"/> (the call flight's physics makes)
/// at one reference flight condition, and the surfaces' lift points (the part origin plus its <c>CoLOffset</c>, plan 233) are averaged weighted by the size of the lift each makes.
/// <para>
/// Reference condition <c>[H]</c> (the original's editor marker is a fixed-condition reading too; its numbers are not in the install): level flight along the nose at
/// <see cref="ReferenceSpeedMetresPerSecond"/> and sea-level air, the nose pitched up <see cref="ReferenceAngleOfAttackDegrees"/>. The weights depend on speed only through the Mach
/// curves, and on the angle only through the lift curve, so the point barely moves with either for an ordinary wing-and-tail craft. Body lift of non-wing parts is not included (the
/// marker shows what the wings do, as a pilot reads it); the control surfaces count undeflected.
/// </para>
/// </summary>
public static class EditorCentreOfLift
{
    /// <summary>The airspeed of the reference condition, m/s. [H]</summary>
    public const double ReferenceSpeedMetresPerSecond = 100.0;

    /// <summary>The angle of attack of the reference condition, degrees, nose up. [H]</summary>
    public const double ReferenceAngleOfAttackDegrees = 5.0;

    /// <summary>Sea-level air density of the reference condition, kg/m^3.</summary>
    public const double ReferenceDensity = 1.225;

    /// <summary>The speed of sound the reference condition's Mach number uses, m/s (sea level, 15 degrees C).</summary>
    public const double ReferenceSpeedOfSound = 340.3;

    private static readonly ConditionalWeakTable<PartCatalogue, IReadOnlyDictionary<string, LiftingSurfaceEntry>> SurfaceCache = new();

    /// <summary>
    /// The centre of lift of a draft, or null when it has no lifting surface making lift. A surface that needs a free node (a capsule bottom, a heat shield) does not count while that
    /// node is occupied, as in flight.
    /// </summary>
    public static Vec3? Compute(EditorAssemblyDraft draft, PartCatalogue catalogue, PhysicsConfig physics)
    {
        var surfaces = SurfaceCache.GetValue(catalogue, c => LiftingSurfaceData.Build(c.Parts).Entries.ToDictionary(e => e.PartName, StringComparer.Ordinal));
        var parts = draft.CopyConnectedToRoot().Snapshot(catalogue.ByName).Parts; // plan 573: a loose part does not lift
        return Compute(
            parts, surfaces, physics,
            part => surfaces.TryGetValue(part.PartName, out var entry) && entry.RequiredFreeNodeKey is { } key && draft.IsNodeOccupied(part.PartInstanceId, key),
            name => catalogue.TryGet(name, out var definition) && definition is not null ? DragOcclusion.ReadCentreOfLiftOffset(definition) : null);
    }

    /// <summary>The centre of lift of assembly-frame parts (see the type's remarks), in the assembly frame.</summary>
    /// <param name="parts">The parts, with poses in the assembly frame.</param>
    /// <param name="surfaces">The lifting-surface entries by part name.</param>
    /// <param name="physics">The install's <c>Physics.cfg</c>.</param>
    /// <param name="isDisabled">True for a part whose surface does not act (its required node is occupied), or null.</param>
    /// <param name="centreOfLiftOffset">A part's <c>CoLOffset</c> in its own axes by name, or null.</param>
    /// <param name="speed">The airspeed, m/s.</param>
    /// <param name="angleOfAttackDegrees">The angle of attack, degrees, nose up.</param>
    public static Vec3? Compute(
        IReadOnlyList<CraftAssemblyPart> parts,
        IReadOnlyDictionary<string, LiftingSurfaceEntry> surfaces,
        PhysicsConfig physics,
        Func<CraftAssemblyPart, bool>? isDisabled = null,
        Func<string, Vec3?>? centreOfLiftOffset = null,
        double speed = ReferenceSpeedMetresPerSecond,
        double angleOfAttackDegrees = ReferenceAngleOfAttackDegrees)
    {
        // The air's velocity relative to the craft in the body frame (nose +Z, roof +Y): with the nose pitched up by alpha the craft moves along (nose cos a, roof -sin a) of its own
        // axes, so the air meets it from ahead and below: v = speed (0, sin a, -cos a).
        var alpha = angleOfAttackDegrees * System.Math.PI / 180.0;
        var airflow = new Vec3(0, 0, -1) * (speed * System.Math.Cos(alpha)) + new Vec3(0, 1, 0) * (speed * System.Math.Sin(alpha));
        var flowDirection = airflow.Normalized;
        var mach = speed / ReferenceSpeedOfSound;
        var weighted = Vec3.Zero;
        var total = 0.0;
        foreach (var part in parts)
        {
            if (!surfaces.TryGetValue(part.PartName, out var entry) || isDisabled?.Invoke(part) == true || physics.ResolveSurfaceCurveSet(entry) is not { } curveSet)
                continue;
            var offset = centreOfLiftOffset?.Invoke(part.PartName);
            var bodyPart = part with { LocalPose = CraftAssembly.AssemblyToBodyPose(part.LocalPose) };
            var (force, _) = VesselAeroSampler.SampleLiftingSurface(bodyPart, entry, curveSet, Quat.Identity, airflow, speed, mach, ReferenceDensity, physics, 0, offset);
            var lift = (force - flowDirection * Vec3.Dot(force, flowDirection)).Magnitude;
            if (lift <= 0)
                continue;
            var point = bodyPart.LocalPose.Position;
            if (offset is { } col)
                point += bodyPart.LocalPose.Rotation.Rotate(CraftAssembly.AssemblyToBodyPosition(col));
            weighted += point * lift;
            total += lift;
        }
        return total > 0 ? CraftAssembly.BodyToAssemblyPosition(weighted / total) : null;
    }
}
