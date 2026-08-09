using Periapsis.Sim.Math;

namespace Periapsis.Sim.Orbit;

/// <summary>Position and velocity in an inertial frame (body- or star-inertial).</summary>
public readonly record struct StateVector(Vec3 Position, Vec3 Velocity);
