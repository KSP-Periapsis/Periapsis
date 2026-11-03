// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1429: the <c>OrbitGenerator</c> behaviour and <c>ReachSpecificOrbit</c> parameter of Contract Configurator. Keys and defaults are from the wiki pages
/// https://github.com/jrossignol/ContractConfigurator/wiki/OrbitGenerator-Behaviour and <c>ReachSpecificOrbit-Parameter</c> (read 2026-11-03, [P]): a <c>RANDOM_ORBIT</c> node has <c>targetBody</c> (default the contract's),
/// <c>type</c> (EQUATORIAL, KOLNIYA, POLAR, RANDOM, STATIONARY, SYNCHRONOUS, TUNDRA; required), <c>altitudeFactor</c> (default 0.8; 0 the lowest altitude, 1 up to the sphere of influence), <c>inclinationFactor</c> (default 0.8;
/// 0 equatorial, 1 up to 90 degrees; ignored for EQUATORIAL, POLAR and STATIONARY), <c>eccentricity</c> (default 0, SYNCHRONOUS only) and <c>deviationWindow</c>; an <c>ORBIT</c> node (<c>FIXED_ORBIT</c> on the wiki) gives
/// <c>SMA</c>, <c>ECC</c>, <c>INC</c> and <c>REF</c> (the body is the node's <c>targetBody</c> or the contract's; a body index in <c>REF</c> is not read); the parameter has <c>index</c> (default 0) and <c>deviationWindow</c> (default 3, "higher values give more room").
/// The page names the orbit types without describing them, so chosen here [H]: the lowest altitude is the top of the atmosphere (10 percent of the radius over the ground with none) and the highest is ten body radii
/// above it (the sphere of influence of the home world is not an altitude anyone flies to), a factor scales between them; STATIONARY is circular, equatorial, with the body's rotation period; SYNCHRONOUS has that period too,
/// with <c>eccentricity</c> and the inclination of RANDOM; KOLNIYA is inclined 63.4 degrees, eccentricity 0.74, and TUNDRA 63.4 degrees, 0.27, both with that period; POLAR is 90 degrees and EQUATORIAL 0, both circular.
/// A vessel reaches the orbit when it orbits the body with its apoapsis and periapsis (taken from the centre) each within <c>deviationWindow</c> percent of the target's and its inclination within <c>deviationWindow</c> degrees
/// [H]: the node and the argument of periapsis are not in a vessel observation.
/// </summary>
public sealed partial class ConfigContractEvaluator
{
    private const double GravitationalConstant = 6.6743e-11;

    /// <summary>Every orbit of the contract in order: those of each <c>OrbitGenerator</c> (what <c>ReachSpecificOrbit index</c> counts by).</summary>
    public List<OrbitValue> AllOrbits() => BehavioursOf("OrbitGenerator").SelectMany(b => OrbitsOf(b)).ToList();

    /// <summary>The orbits a generator makes: made once, remembered with the contract's other values.</summary>
    public List<OrbitValue> OrbitsOf(ConfigContractNode behaviour)
    {
        var id = (behaviour, "$orbits");
        if (_memo.TryGetValue(id, out var done) && done is List<object?> saved)
            return saved.OfType<OrbitValue>().ToList();
        var made = new List<OrbitValue>();
        foreach (var node in behaviour.Children.Where(c => c.NodeName is "RANDOM_ORBIT" or "ORBIT" or "FIXED_ORBIT"))
            made.Add(MakeOrbit(node));
        _memo[id] = made.Cast<object?>().ToList();
        return made;
    }

    private OrbitValue MakeOrbit(ConfigContractNode node)
    {
        var inner = node.NodeName == "RANDOM_ORBIT" ? node : null;
        var bodyName = ExprValues.Text(Key(node, "targetBody") ?? Value("targetBody"));
        var info = World.Body(bodyName) ?? throw new ExprException($"orbit around unknown body '{bodyName}'");
        double apAlt, peAlt, inc;
        if (inner is null)
        {
            // a fixed orbit: SMA and ECC (and INC) as they stand in a save
            var sma = Num(node, "SMA", double.NaN);
            var ecc = Num(node, "ECC", 0.0);
            if (double.IsNaN(sma))
                throw new ExprException("an ORBIT needs SMA");
            apAlt = sma * (1.0 + ecc) - info.Radius;
            peAlt = sma * (1.0 - ecc) - info.Radius;
            inc = Num(node, "INC", 0.0);
        }
        else
        {
            var type = ExprValues.Text(Key(node, "type") ?? throw new ExprException("a RANDOM_ORBIT needs a type")).Trim().ToUpperInvariant();
            var low = info.AtmosphereTop > 0.0 ? info.AtmosphereTop + 10_000.0 : info.Radius * 0.1;
            var high = low + 10.0 * info.Radius;
            var altitude = low + System.Math.Clamp(Num(node, "altitudeFactor", 0.8), 0.0, 1.0) * (high - low);
            var factor = System.Math.Clamp(Num(node, "inclinationFactor", 0.8), 0.0, 1.0);
            double Period()
            {
                var t = World.RotationPeriodOf?.Invoke(bodyName) ?? 0.0;
                return t > 0.0 ? t : throw new ExprException($"{bodyName} has no rotation period for a {type} orbit");
            }
            double RadiusFor(double period)
            {
                var mass = World.MassOf?.Invoke(bodyName) ?? 0.0;
                return mass > 0.0 ? System.Math.Cbrt(GravitationalConstant * mass * period * period / (4.0 * System.Math.PI * System.Math.PI)) : throw new ExprException($"{bodyName} has no mass for a {type} orbit");
            }
            double ecc;
            switch (type)
            {
                case "EQUATORIAL":
                    (inc, ecc) = (0.0, 0.0);
                    break;
                case "POLAR":
                    (inc, ecc) = (90.0, 0.0);
                    break;
                case "RANDOM":
                    (inc, ecc) = (factor * 90.0 * World.Random.NextDouble(), 0.0);
                    break;
                case "STATIONARY":
                    (inc, ecc) = (0.0, 0.0);
                    altitude = RadiusFor(Period()) - info.Radius;
                    break;
                case "SYNCHRONOUS":
                    (inc, ecc) = (factor * 90.0 * World.Random.NextDouble(), System.Math.Clamp(Num(node, "eccentricity", 0.0), 0.0, 0.95));
                    break;
                case "KOLNIYA":
                    (inc, ecc) = (63.4, 0.74);
                    break;
                case "TUNDRA":
                    (inc, ecc) = (63.4, 0.27);
                    break;
                default:
                    throw new ExprException($"unknown orbit type '{type}'");
            }
            if (type is "SYNCHRONOUS" or "KOLNIYA" or "TUNDRA")
            {
                var a = RadiusFor(Period());
                (apAlt, peAlt) = (a * (1.0 + ecc) - info.Radius, a * (1.0 - ecc) - info.Radius);
            }
            else
            {
                (apAlt, peAlt) = (altitude, altitude);
            }
        }
        var ra = apAlt + info.Radius;
        var rp = peAlt + info.Radius;
        return new OrbitValue(apAlt, peAlt, inc, (ra - rp) / (ra + rp), info.Name);
    }
}
