// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Godot;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>What <see cref="AsymmetricCheck.Measure"/> found for the most off-centre part.</summary>
/// <param name="PartName">The part chosen: the one farthest from the vessel centre along body X.</param>
/// <param name="BodyPosition">Its sim body-frame position relative to the centre of mass, metres (x, y, z), from the snapshot.</param>
/// <param name="BodyXWorld">Godot-world direction of body +X, from the snapshot axes (up x nose), not from any node.</param>
/// <param name="CameraRightWorld">The camera right axis in the Godot world.</param>
/// <param name="ExpectedSide">"left" or "right" of the vessel centre on screen, from the sim body position and body axes alone.</param>
/// <param name="PartScreenX">Screen x of the rendered part node, pixels.</param>
/// <param name="VesselScreenX">Screen x of the vessel root (the centre of mass), pixels.</param>
/// <param name="RenderedSide">"left" or "right" from the two screen positions.</param>
/// <param name="Agree">True when the rendered side equals the expected one.</param>
public sealed record AsymmetricReport(
    string PartName,
    double[] BodyPosition,
    double[] BodyXWorld,
    double[] CameraRightWorld,
    string ExpectedSide,
    double PartScreenX,
    double VesselScreenX,
    string RenderedSide,
    bool Agree);

/// <summary>
/// Plan 260, corrected by plan 278: which screen side an off-centre radial part falls on, compared with its sim body-frame position (docs/23 section 1).
/// The expectation is computed from sim numbers only (the snapshot body position and its nose and up axes), then compared with where the rendered node projects.
/// The craft file's numbers are the left-handed ones read right-handed, so a part at body +X (the file's right) is drawn on the craft's right, which in the sim's
/// right-handed frame is the direction forward x up = -X: the drawn vessel is the body frame mirrored in X (<see cref="GodotFrames.VesselPartTransform"/>). Plan 260
/// expected the part on the +X side, which is the craft's left, and the render chain matched it; the wings and every rotated part were drawn wrong with it
/// (the Aeris wings edge-on). The expectation here is the craft's own right; <see cref="MirrorParityCheck"/> checks every part's pose against the file.
/// </summary>
public static class AsymmetricCheck
{
    /// <summary>Measures the part with the largest |body X|. Returns null when the vessel has no parts.</summary>
    public static AsymmetricReport? Measure(RenderFrameSnapshot frame, Camera3D camera, VesselNodes vessel)
    {
        if (frame.Vessels.Count == 0 || frame.Vessels[0].Parts is not { Count: > 0 } parts)
            return null;
        var snapshot = frame.Vessels[0];
        var nodes = vessel.PartNodes;

        var best = -1;
        var bestAbsX = -1.0;
        for (var i = 0; i < parts.Count && i < nodes.Count; i++)
        {
            var ax = Math.Abs(parts[i].VesselBodyLocalPosition.X);
            if (ax > bestAbsX)
            {
                bestAbsX = ax;
                best = i;
            }
        }
        if (best < 0)
            return null;

        var p = parts[best].VesselBodyLocalPosition;
        var f = snapshot.CameraLocalForward;
        var u = snapshot.CameraLocalUp;
        var upSim = new Vec3(u.X, u.Y, u.Z);
        var z = new Vec3(f.X, f.Y, f.Z).Normalized;
        var y = (upSim - z * Vec3.Dot(upSim, z)).Normalized;
        var x = Vec3.Cross(y, z);
        var offsetSim = x * p.X + y * p.Y + z * p.Z;
        var offsetWorld = GodotFrames.Direction(offsetSim);
        var right = camera.GlobalBasis.X;
        // offsetWorld is the part's place along the sim's +X axis (the direction up x nose); the craft's right is the opposite way (forward x up), and a part at +X is drawn there.
        var expectedRight = offsetWorld.Dot(right) < 0;

        var partScreen = camera.UnprojectPosition(nodes[best].GlobalPosition);
        var rootScreen = camera.UnprojectPosition(vessel.Root.GlobalPosition);
        var renderedRight = partScreen.X > rootScreen.X;
        var bodyX = GodotFrames.Direction(x);

        return new AsymmetricReport(
            parts[best].PartName,
            new[] { R(p.X), R(p.Y), R(p.Z) },
            new[] { R(bodyX.X), R(bodyX.Y), R(bodyX.Z) },
            new[] { R(right.X), R(right.Y), R(right.Z) },
            expectedRight ? "right" : "left",
            R(partScreen.X),
            R(rootScreen.X),
            renderedRight ? "right" : "left",
            expectedRight == renderedRight);
    }

    private static double R(double v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);
}
