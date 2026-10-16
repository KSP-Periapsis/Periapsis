// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Scene;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The frame a building's draft is kept in against the frame its <c>.craft</c> files are written in (plan 299). A craft file's numbers are the craft as it
/// stands in the world: a stock plane is level, nose along +Z, up +Y, and the editor draws it as it is. The spaceplane hangar's presentation root (a quarter turn about X,
/// <see cref="SphRoot"/>) lays a <i>stack built along +Y</i> along the floor, so a draft there keeps a plane in the pre-root frame, <c>root⁻¹ · file</c>. A file read straight into a
/// draft was drawn through the root a second time, which put the stock <c>Aeris 4A</c> (80.9 degrees nose-down) and wrote a plane built in the hangar as a rocket standing on
/// its tail. Every file boundary of the editor (<see cref="EditorAssemblyDraftCraftLoader"/>, <see cref="EditorAssemblyDraftCraftWriter"/>) converts through here, so a head only
/// has to draw <c>root · draft</c>. The assembly building's two frames are the same.
/// </summary>
public static class EditorFacilityFrame
{
    /// <summary>The rotation of the hangar's presentation root: +90 degrees about X (the Unity head's <c>Quaternion.Euler(90, 0, 0)</c>, the Godot head's <c>EditorFrames.Root</c>).</summary>
    public static readonly Quat SphRoot = Quat.FromAxisAngle(Vec3.UnitX, System.Math.PI / 2.0);

    /// <summary>The presentation root's rotation of a building: the identity in the assembly building, <see cref="SphRoot"/> in the hangar.</summary>
    public static Quat RootOf(EditorFacility facility) => facility == EditorFacility.SPH ? SphRoot : Quat.Identity;

    /// <summary>A pose as a craft file stores it, in the draft's frame.</summary>
    public static Pose FileToDraft(EditorFacility facility, Pose file)
    {
        if (facility != EditorFacility.SPH)
            return file;
        var inverse = SphRoot.Inverse;
        return new Pose(inverse.Rotate(file.Position), (inverse * file.Rotation).Normalized);
    }

    /// <summary>A draft pose as a craft file stores it.</summary>
    public static Pose DraftToFile(EditorFacility facility, Pose draft)
    {
        if (facility != EditorFacility.SPH)
            return draft;
        return new Pose(SphRoot.Rotate(draft.Position), (SphRoot * draft.Rotation).Normalized);
    }
}
