// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 2088: what the head draws of a turning craft, read once a frame for the launch harness's pivot trace. The vessel root is the rotation pivot of the picture,
/// and it sits at the centre of mass (the parts are posed rebased to it, so their mass-weighted mean is the root's origin). Each part's drawn position is checked
/// against the snapshot's body-frame position through the head's own map, the root's nose and up against the snapshot's camera-local axes, and the top and bottom
/// parts' drawn positions in the root frame are recorded, so a turn about the top of the stack (the owner's report) shows as the top's drawn offset staying put.
/// </summary>
public static class PivotCheck
{
    /// <summary>One reading of the drawn craft; null when there is no primary vessel with parts drawn.</summary>
    public static Dictionary<string, object?>? Read(VesselNodes? vessel, DemoFreePlaySession? session)
    {
        if (vessel is null || session is null)
            return null;
        var frame = session.CaptureFrame();
        if (frame.Vessels.Count == 0)
            return null;
        var snapshot = frame.Vessels[0];
        var parts = snapshot.Parts;
        var nodes = vessel.PartNodes;
        if (parts is null || parts.Count == 0 || nodes.Count != parts.Count)
            return null;

        var root = vessel.Root;
        var basis = root.GlobalBasis;
        var maxPoseError = 0.0;
        var top = 0;
        var bottom = 0;
        for (var i = 0; i < parts.Count; i++)
        {
            var body = parts[i].VesselBodyLocalPosition;
            var expected = GodotFrames.Position(body);
            maxPoseError = Math.Max(maxPoseError, (nodes[i].Position - expected).Length());
            if (body.Z > parts[top].VesselBodyLocalPosition.Z)
                top = i;
            if (body.Z < parts[bottom].VesselBodyLocalPosition.Z)
                bottom = i;
        }

        // The drawn nose and roof against the snapshot's camera-local axes (the sim's attitude as the frame carries it).
        var noseDrawn = (basis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitZ)).Normalized();
        var upDrawn = (basis * GodotFrames.Direction(Periapsis.Sim.Math.Vec3.UnitY)).Normalized();
        var noseSim = GodotFrames.Direction(snapshot.CameraLocalForward).Normalized();
        var upSim = GodotFrames.Direction(snapshot.CameraLocalUp).Normalized();
        var noseErrorDeg = Math.Acos(Math.Clamp(noseDrawn.Dot(noseSim), -1.0, 1.0)) * 180.0 / Math.PI;
        var upErrorDeg = Math.Acos(Math.Clamp(upDrawn.Dot(upSim), -1.0, 1.0)) * 180.0 / Math.PI;

        var origin = root.GlobalPosition;
        var topWorld = root.GlobalTransform * nodes[top].Position;
        var bottomWorld = root.GlobalTransform * nodes[bottom].Position;
        return new Dictionary<string, object?>
        {
            ["rootOrigin"] = Vec(origin),
            ["maxPoseErrorM"] = Math.Round(maxPoseError, 6),
            ["noseErrorDeg"] = Math.Round(noseErrorDeg, 4),
            ["upErrorDeg"] = Math.Round(upErrorDeg, 4),
            ["topPart"] = parts[top].PartName,
            ["topRelOrigin"] = Vec(topWorld - origin),
            ["bottomPart"] = parts[bottom].PartName,
            ["bottomRelOrigin"] = Vec(bottomWorld - origin),
        };
    }

    private static double[] Vec(Vector3 v) => new[] { Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4) };
}
