// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Aero;

/// <summary>
/// One part's share of a <see cref="VesselAeroSampler.Sample"/> result (plan 127). Diagnostic only: nothing in the
/// physics reads it.
/// </summary>
/// <param name="PartInstanceId">The part's instance id.</param>
/// <param name="PartName">The part's short name.</param>
/// <param name="CubeDragNewtons">Magnitude of the drag-cube force, N (0 when the part has no cube).</param>
/// <param name="CubeForce">The drag-cube force, vessel frame, N. The parts' sums equal <see cref="VesselAeroResult.DragForce"/>.</param>
/// <param name="DragArea">The cube's <c>Σ area·Cd·facing</c>, m²: the effective drag area before dynamic pressure and the global scalars.</param>
/// <param name="DominantFace">Index 0..5 (+X, -X, +Y, -Y, +Z, -Z in the part's own axes) of the face with the largest area·Cd·facing term; -1 when no face contributes.</param>
/// <param name="DominantFaceArea">That face's area after occlusion, m².</param>
/// <param name="DominantFaceRawArea">That face's area before occlusion, m².</param>
/// <param name="DominantShare">That face's share (0..1) of <paramref name="DragArea"/>.</param>
/// <param name="ProjectedArea">Σ over windward faces of (area after occlusion)·cos to the flow, m²: the frontal area the flow sees.</param>
/// <param name="LiftNewtons">Magnitude of the lifting-surface force component perpendicular to the flow, N.</param>
/// <param name="InducedDragNewtons">Lifting-surface induced drag, N (along the flow, opposing it).</param>
/// <param name="BodyLiftNewtons">Magnitude of the body-lift force, N (0 while body lift is off).</param>
/// <param name="SurfaceForce">Lifting-surface plus body-lift force, vessel frame, N. The parts' sums equal <see cref="VesselAeroResult.LiftForce"/>.</param>
/// <param name="CubeTorque">Plan 155: the about-CoM moment the drag cube adds to <see cref="VesselAeroResult.DragTorque"/> for this part, N·m, in the frame <see cref="VesselAeroSampler.Sample"/> works in (the BODY frame when called as the session calls it: identity orientation, body-frame parts; control frame = <c>ControlFrame.Inverse</c> applied to it). Zero when the part has no cube or flies its internal drag model. The parts' sums equal <c>DragTorque</c>.</param>
/// <param name="SurfaceTorque">Plan 155: the about-CoM moment of the lifting surface plus body lift, N·m, same frame. The parts' sums equal <see cref="VesselAeroResult.LiftTorque"/>.</param>
public readonly record struct PartAeroBreakdown(
    string PartInstanceId,
    string PartName,
    double CubeDragNewtons,
    Vec3 CubeForce,
    double DragArea,
    int DominantFace,
    double DominantFaceArea,
    double DominantFaceRawArea,
    double DominantShare,
    double ProjectedArea,
    double LiftNewtons,
    double InducedDragNewtons,
    double BodyLiftNewtons,
    Vec3 SurfaceForce,
    Vec3 CubeTorque = default,
    Vec3 SurfaceTorque = default)
{
    /// <summary>The names of face indices 0..5, in the part's own axes.</summary>
    public static readonly string[] FaceNames = { "+X", "-X", "+Y", "-Y", "+Z", "-Z" };

    /// <summary>The dominant face as text ("+Y"), or "-" when none.</summary>
    public string DominantFaceName => DominantFace >= 0 && DominantFace < 6 ? FaceNames[DominantFace] : "-";
}

/// <summary>
/// Opt-in sink for <see cref="VesselAeroSampler.Sample"/>'s per-part breakdown (plan 127). Pass one to
/// <c>Sample</c> (or carry it on <see cref="VesselDragOcclusion.BreakdownSink"/>) and each call replaces
/// <see cref="Parts"/> with that call's parts. With no sink nothing is computed or allocated.
/// </summary>
public sealed class VesselAeroBreakdown
{
    private readonly List<PartAeroBreakdown> _parts = new();

    /// <summary>The parts of the most recent sample, in vessel part order.</summary>
    public IReadOnlyList<PartAeroBreakdown> Parts => _parts;

    internal void Clear() => _parts.Clear();

    internal void Add(PartAeroBreakdown part) => _parts.Add(part);
}
