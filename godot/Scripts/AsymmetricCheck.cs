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
/// <param name="FileSide">"left" or "right" of the craft, from the sign of the part's own X in the craft file (plan 281; the file's +X is the craft's right as built): independent of the sim's body frame.</param>
/// <param name="DrawnSideOfCraft">"left" or "right" of the craft by the rendered nodes alone: the part's offset from the vessel root against the craft's right, <c>nose x up</c> of the drawn vessel.</param>
/// <param name="SimSideOfCraft">"left" or "right" of the craft by the sim's numbers alone: the snapshot body position carried by the attitude to the world, against <c>nose x up</c>.</param>
/// <param name="AgreeWithFile">True when the file, the sim and the drawn nodes name the same side of the craft.</param>
public sealed record AsymmetricReport(
    string PartName,
    double[] BodyPosition,
    double[] BodyXWorld,
    double[] CameraRightWorld,
    string ExpectedSide,
    double PartScreenX,
    double VesselScreenX,
    string RenderedSide,
    bool Agree,
    string FileSide,
    string DrawnSideOfCraft,
    string SimSideOfCraft,
    bool AgreeWithFile);

/// <summary>
/// Plan 260, corrected by plan 278 and plan 281: which screen side an off-centre radial part falls on, compared with its sim body-frame position (docs/23 section 1).
/// The first expectation is computed from sim numbers only (the snapshot body position and its nose and up axes), then compared with where the rendered node projects. Since plan 281
/// the sim's body frame is the craft as built (the file's X negated once, <c>CraftAssembly.AssemblyToBodyPosition</c>) and the node is drawn where the sim puts it, so a part
/// at body +X is drawn on the craft's left (the direction up x nose; the craft's right is forward x up, body -X). The second is independent of the sim's frame: the craft file's own
/// X sign says the side (+X is the craft's right as built), and the drawn nodes and the sim's numbers must both put the part there (plans 260 and 278 each derived the expectation from the
/// numbers under test and passed with the craft mirrored, so the file is the oracle now). <see cref="MirrorParityCheck"/> checks every part's pose against the file.
/// </summary>
public static class AsymmetricCheck
{
    /// <summary>Measures the part with the largest |body X|. Returns null when the vessel has no parts.</summary>
    public static AsymmetricReport? Measure(RenderFrameSnapshot frame, Camera3D camera, VesselNodes vessel, DemoFreePlaySession? session = null)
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
        // offsetWorld is the part's place along the sim's +X axis (the direction up x nose); the part is drawn where the sim puts it, with no mirror in between (plan 281).
        var expectedRight = offsetWorld.Dot(right) > 0;

        var partScreen = camera.UnprojectPosition(nodes[best].GlobalPosition);
        var rootScreen = camera.UnprojectPosition(vessel.Root.GlobalPosition);
        var renderedRight = partScreen.X > rootScreen.X;
        var bodyX = GodotFrames.Direction(x);

        // The independent reading: the craft's right is nose x up in this right-handed world, from the sim's nose and up alone.
        var noseWorld = GodotFrames.Direction(z);
        var upWorld = GodotFrames.Direction(y);
        var craftRight = noseWorld.Cross(upWorld);
        var drawnOffset = nodes[best].GlobalPosition - vessel.Root.GlobalPosition;
        var drawnRight = drawnOffset.Dot(craftRight) > 0;
        var simRight = offsetWorld.Dot(craftRight) > 0;
        var fileRight = true;
        if (session is not null
            && session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].AssemblyParts is { } assemblyParts
            && best < assemblyParts.Count)
        {
            // The snapshot rebases parts to the centre of mass, so the file side is the part's X against the centre of mass, in the file's own numbers.
            double massSum = 0, weightedX = 0;
            foreach (var part in assemblyParts)
            {
                if (part.MassKg is double m && m > 0)
                {
                    massSum += m;
                    weightedX += part.LocalPose.Position.X * m;
                }
            }
            var comX = massSum > 0 ? weightedX / massSum : 0.0;
            fileRight = assemblyParts[best].LocalPose.Position.X - comX > 0;
        }

        return new AsymmetricReport(
            parts[best].PartName,
            new[] { R(p.X), R(p.Y), R(p.Z) },
            new[] { R(bodyX.X), R(bodyX.Y), R(bodyX.Z) },
            new[] { R(right.X), R(right.Y), R(right.Z) },
            expectedRight ? "right" : "left",
            R(partScreen.X),
            R(rootScreen.X),
            renderedRight ? "right" : "left",
            expectedRight == renderedRight,
            fileRight ? "right" : "left",
            drawnRight ? "right" : "left",
            simRight ? "right" : "left",
            fileRight == drawnRight && fileRight == simRight);
    }

    private static double R(double v) => Math.Round(v, 4, MidpointRounding.AwayFromZero);
}
