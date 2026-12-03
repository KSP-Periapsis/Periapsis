// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

// Plan 1642 (ADR-020): the rotation helper of the game's first-pass assembly the autopilot mod calls (modsigs of MechJeb2.dll).

/// <summary>Rotation helpers.</summary>
public static class QuaternionExtensions
{
    /// <summary>The inverse rotation.</summary>
    public static Quaternion Inverse(this Quaternion q) => Quaternion.Inverse(q);
}
