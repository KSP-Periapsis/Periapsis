// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;

namespace Periapsis.Sim.Vessel;

/// <summary>
/// Minimal on-rails vessel: dominant body + classical elements about that body + mission time.
/// Elements are always relative to the dominant body's centre in the shared inertial frame
/// (same convention as SOI tests: parent-inertial with fixed child offset).
/// </summary>
public sealed class RailsVessel
{
    public RailsVessel(
        int dominantBodyId,
        OrbitalElements elements,
        double universalTime,
        string? name = null)
    {
        DominantBodyId = dominantBodyId;
        Elements = elements with { BodyRefId = dominantBodyId };
        UniversalTime = universalTime;
        Name = name;
    }

    public int DominantBodyId { get; }
    public OrbitalElements Elements { get; }
    public double UniversalTime { get; }
    public string? Name { get; }

    /// <summary>
    /// Build from an <c>ORBIT</c> node and a synthetic body catalogue.
    /// <c>REF</c> must match a <see cref="BodyRecord.Id"/> (not a stock index).
    /// Mission time starts at <c>EPH</c>.
    /// </summary>
    public static RailsVessel FromOrbitNode(
        ConfigNode orbitNode,
        IReadOnlyList<BodyRecord> bodies,
        string? name = null)
    {
        var elements = OrbitConfigMap.FromNode(orbitNode);
        EnsureBodyExists(bodies, elements.BodyRefId);
        return new RailsVessel(elements.BodyRefId, elements, elements.Epoch, name);
    }

    /// <summary>Parse a snippet containing <c>ORBIT { … }</c> and bind to the synthetic catalogue.</summary>
    public static RailsVessel FromOrbitText(
        string configText,
        IReadOnlyList<BodyRecord> bodies,
        string? name = null)
    {
        var elements = OrbitConfigMap.Parse(configText);
        EnsureBodyExists(bodies, elements.BodyRefId);
        return new RailsVessel(elements.BodyRefId, elements, elements.Epoch, name);
    }

    /// <summary>State relative to the dominant body centre at <see cref="UniversalTime"/>.</summary>
    public StateVector RelativeState(double muDominant) =>
        TwoBody.StateFromElements(muDominant, Elements, UniversalTime);

    /// <summary>
    /// Inertial state: body centre + relative, body velocity + relative velocity.
    /// </summary>
    public StateVector InertialState(
        double muDominant,
        Vec3 dominantBodyCentreInertial,
        Vec3 dominantBodyVelocityInertial)
    {
        var rel = RelativeState(muDominant);
        return new StateVector(
            rel.Position + dominantBodyCentreInertial,
            rel.Velocity + dominantBodyVelocityInertial);
    }

    public ConfigNode ToOrbitNode() => OrbitConfigMap.ToNode(Elements);

    private static void EnsureBodyExists(IReadOnlyList<BodyRecord> bodies, int id)
    {
        foreach (var b in bodies)
        {
            if (b.Id == id)
                return;
        }

        throw new InvalidOperationException(
            $"ORBIT REF={id} is not present in the synthetic body catalogue.");
    }
}
