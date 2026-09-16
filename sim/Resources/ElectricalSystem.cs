using System;
using System.Collections.Generic;
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Per-instance EC generator entry as resolved at step time, carrying the
/// effective (sun-angle-attenuated) output rate.
/// </summary>
public readonly record struct EcGeneratorEntry(
    /// <summary>Part name that identified this generator.</summary>
    string PartName,
    /// <summary>Module type name (e.g. "ModuleSolarPanel").</summary>
    string ModuleType,
    /// <summary>EC generated per second at current sun angle (EC/sec). Zero when shadowed or stowed.</summary>
    double GenerationRate);

/// <summary>
/// Pure static engine for the pooled-buffer electrical system (docs/040).
/// Reads solar panel, battery, and EC consumer data off a vessel's part list, then steps the
/// pooled EC state forward one tick.
/// </summary>
/// <remarks>
/// <see cref="EcState"/> carries the vessel's pooled EC charge. This class does NOT
/// mutate the <see cref="ResourceInventory"/> directly — callers must apply the returned
/// state to the inventory's <c>ElectricCharge</c> tank.
/// </remarks>
public static class ElectricalSystem
{
    /// <summary>
    /// Total EC storage capacity across all batteries on the vessel.
    /// Zero when the vessel has no battery parts or when the join is unavailable.
    /// </summary>
    public static double SumBatteryCapacity(
        IReadOnlyList<string> vesselPartNames,
        IReadOnlyDictionary<string, BatteryEntry> batteryDataByPartName)
    {
        if (vesselPartNames is null)
            throw new ArgumentNullException(nameof(vesselPartNames));

        if (batteryDataByPartName is null)
            return 0;

        double total = 0;
        foreach (var name in vesselPartNames)
        {
            if (name is null || !batteryDataByPartName.TryGetValue(name, out var entry))
                continue;
            total += entry.MaxAmount;
        }
        return total;
    }

    /// <summary>
    /// Builds per-part effective generator entries for all solar panels on the vessel,
    /// each attenuated by the cosine of the sun-panel angle in the panel's local frame.
    ///
    ///<paramref name="sunDirection"/> is the unit vector FROM the vessel TO the sun,
    /// expressed in the VESSEL body frame (the inverse of the vessel's attitude quaternion
    /// applied to the inertial sun-bearing).
    /// </summary>
    public static IReadOnlyList<EcGeneratorEntry> BuildSolarGenerators(
        IReadOnlyList<string> vesselPartNames,
        IReadOnlyDictionary<string, SolarPanelEntry> solarDataByPartName,
        Vec3 sunDirectionBodyFrame)
    {
        if (vesselPartNames is null)
            throw new ArgumentNullException(nameof(vesselPartNames));
        if (solarDataByPartName is null)
            throw new ArgumentNullException(nameof(solarDataByPartName));

        // No per-panel normal available at this layer (SolarPanelEntry does not expose one yet),
        // so treat every panel as +Y-facing in the vessel body frame. Deployable tracking panels
        // have their effective normal rotated toward the sun at a higher layer — here we
        // approximate by using the vessel's own body-frame +Y axis as each panel's normal.
        // This is a known approximation; tracking panels will slightly under-report when the
        // vessel is not aligned with the sun.
        var vesselUp = Vec3.UnitY;
        var entries = new List<EcGeneratorEntry>(vesselPartNames.Count);

        foreach (var name in vesselPartNames)
        {
            if (name is null || !solarDataByPartName.TryGetValue(name, out var entry))
                continue;

            // Cosine angle between panel normal and sun direction, clamped to [0, 1].
            var cosine = Vec3.Dot(vesselUp, sunDirectionBodyFrame);
            if (cosine <= 0)
                continue; // Shadowed — panel contributes nothing this tick.

            var effective = entry.GenerationRate * cosine;
            entries.Add(new EcGeneratorEntry(name,
                entry.IsDeployable
                    ? "ModuleDeployableSolarPanel"
                    : "ModuleSolarPanel",
                effective));
        }

        return entries;
    }

    /// <summary>
    /// Steps the pooled EC state forward by <paramref name="deltaTime"/> seconds.
    /// Adds solar generation up to <see cref="EcState.MaxEc"/>, then deducts consumer draw.
    /// Charge is always clamped to <c>[0, MaxEc]</c>.
    /// </summary>
    /// <returns>
    /// The updated <see cref="EcState"/> and a bool indicating whether the state is depleted
    /// (charge is exactly zero) at the end of the step. Depletion is sticky: once depleted,
    /// the state remains at zero until some external source adds charge.
    /// </returns>
    public static (EcState State, bool DepletedAfter) Step(
        EcState state,
        IReadOnlyList<EcGeneratorEntry> generators,
        IReadOnlyList<EcConsumerEntry> consumers,
        double deltaTime)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Delta time must be non-negative.");

        if (deltaTime == 0)
            return (state, state.Ec <= 0);

        var maxEc = state.MaxEc;
        var ec = state.Ec;

        // Add solar generation, capped at max capacity.
        foreach (var gen in generators)
        {
            if (gen.GenerationRate > 0)
                ec = System.Math.Min(ec + gen.GenerationRate * deltaTime, maxEc);
        }

        // Deduct consumer draw.
        foreach (var cons in consumers)
        {
            if (cons.RatePerInstance > 0)
                ec -= cons.RatePerInstance * deltaTime;
        }

        // Clamp and determine depletion.
        if (ec < 0)
            ec = 0;
        if (ec > maxEc)
            ec = maxEc;

        var depleted = ec <= 0;
        return (new EcState(ec, maxEc), depleted);
    }

    /// <summary>
    /// Computes the unit vector from the vessel to the sun in the vessel body frame.
    /// The sun is identified as the root body in the world (the body with <c>ParentId == null</c>).
    /// Falls back to <c>+Z</c> when the sun body cannot be located or the direction is zero.
    /// </summary>
    public static Vec3 ComputeSunDirectionBodyFrame(
        SimWorld world,
        Vec3 vesselPositionInertial,
        Quat vesselOrientationInertial)
    {
        if (world is null)
            throw new ArgumentNullException(nameof(world));

        // Find the sun: root body with no parent.
        int sunBodyId = -1;
        foreach (var body in world.Bodies)
        {
            if (body.ParentId is null)
            {
                sunBodyId = body.Id;
                break;
            }
        }

        if (sunBodyId == -1
            || !world.BodyPositions.TryGetValue(sunBodyId, out var sunPos))
        {
            return Vec3.UnitZ;
        }

        var toSunInertial = sunPos - vesselPositionInertial;
        if (toSunInertial.SqrMagnitude < 1e-12)
            return Vec3.UnitZ;

        // Transform to vessel body frame: apply the inverse (conjugate) of the vessel's
        // orientation quaternion, which maps world-frame vectors into body-local ones.
        var sunDirBodyFrame = vesselOrientationInertial.Inverse.Rotate(toSunInertial);
        return sunDirBodyFrame.Normalized;
    }
}
