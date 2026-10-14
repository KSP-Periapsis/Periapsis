// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Frames;

/// <summary>
/// Pure projection at the sim → presentation boundary (docs/09 §1.1, ADR-001/002).
/// </summary>
public static class CameraProjection
{
    /// <summary>
    /// <c>render = float(world - origin)</c>. Same inputs → bit-identical float32 on the same platform.
    /// </summary>
    public static Float3 ProjectToCameraLocal(Vec3 worldPosition, Vec3 cameraOrigin)
    {
        var d = worldPosition - cameraOrigin;
        return new Float3((float)d.X, (float)d.Y, (float)d.Z);
    }
}
