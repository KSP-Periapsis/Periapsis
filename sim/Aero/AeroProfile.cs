// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Aero;

/// <summary>
/// Simple ballistic aero constants (no lift, no drag cubes — synthetic design).
/// </summary>
public readonly record struct AeroProfile(double DragCoefficient, double ReferenceArea)
{
    public static AeroProfile Create(double dragCoefficient, double referenceArea)
    {
        if (dragCoefficient < 0)
            throw new ArgumentOutOfRangeException(nameof(dragCoefficient));
        if (referenceArea < 0)
            throw new ArgumentOutOfRangeException(nameof(referenceArea));
        return new AeroProfile(dragCoefficient, referenceArea);
    }
}
