// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Frames;

/// <summary>
/// Project vocabulary for coordinate frames (docs/09 §1.1). Not original-game type names.
/// </summary>
public enum FrameId
{
    /// <summary>Non-rotating; origin at system primary (star) centre approximation.</summary>
    StarInertial = 0,

    /// <summary>Non-rotating; origin at a named body's centre.</summary>
    BodyInertial = 1,

    /// <summary>Rotates with the body (surface long/lat/alt, ground tracks).</summary>
    BodyFixed = 2,

    /// <summary>Part-attachment and thrust frames relative to vessel reference.</summary>
    VesselLocal = 3,

    /// <summary>Presentation only: float32 after subtracting a recentring origin.</summary>
    CameraLocal = 4,
}
