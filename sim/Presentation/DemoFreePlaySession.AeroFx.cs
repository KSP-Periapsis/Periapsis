// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Physics;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// Plan 610: the air effects round the primary vessel now (condensation and plasma, <see cref="AeroFxRules"/>), from the air's density and the
    /// craft's speed through it. All zero in vacuum, without an atmosphere, or below Mach 0.7. Cheap (one atmosphere sample), read once a frame by the head.
    /// </summary>
    public AeroFxLevels PrimaryAeroFx(out double mach)
    {
        mach = 0;
        if (!TryPrimaryPhys(out var phys, out var body) || PrimaryAtmosphere() is not { } atm)
            return default;
        var speed = (phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod)).Magnitude;
        if (speed < 100)
            return default;
        var altitude = atm.Altitude(phys.Position.Magnitude);
        var density = atm.SampleAltitude(altitude).Density;
        if (density <= 0)
            return default;
        mach = PhysicsIntegrator.ComputeMach(atm, altitude, speed);
        return AeroFxRules.Levels(_physicsConfig, density, speed, mach);
    }
}
