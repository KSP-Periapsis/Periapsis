// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.SpaceObjects;

namespace Periapsis.Sim.Contracts;

/// <summary>
/// Plan 786 (docs/41 section 10): the install's two asteroid contract types. <c>ARM</c> asks to capture a new asteroid of a size class and bring it to a body (an orbit of any body reached; a landing on the home
/// body only, at the install's <c>HomeLandingChance</c>); <c>Sentinel</c> asks for a survey telescope to find a number of unknown objects. Both are offered only when the player has the part that does it unlocked (a
/// grabbing unit, the survey telescope). The solar ejection of ARM and the inclination and eccentricity variants of Sentinel are not built.
/// </summary>
public sealed partial class ContractGenerator
{
    private const string GrabModule = "ModuleGrappleNode";
    private const string TelescopeModule = "SentinelModule";

    private static bool Unlocked(ContractWorldInfo world, string module) => world.UnlockedPartHasModule?.Invoke(module) == true;

    /// <summary>The asteroid recovery (<see cref="ContractTypes.Arm"/>): null when no grabbing unit is unlocked or the same offer is already out.</summary>
    private Contract? MakeArm(ContractBook book, ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng, double rep)
    {
        if (!Unlocked(world, GrabModule) || world.Home is not { } home)
            return null;
        var prestige = PickPrestige(allowed, rep, rng);
        var (min, max) = _tuning.ArmClasses.TryGetValue(prestige, out var range) ? range : (0, 2);
        var sizeClass = min + rng.Next(max - min + 1);
        var orbitBodies = world.Bodies.Where(b => !b.IsSun && b.Radius > 0.0 && SituationReachable(book, world, b, ContractSituation.Orbiting)).ToList();
        var landing = orbitBodies.Count == 0 || (def.Flag("AllowHomeLandings", true) && rng.NextDouble() * 100.0 < def.Number("HomeLandingChance"));
        var body = landing ? home : rng.Pick(orbitBodies);
        if (Duplicate(book, def.Name, c => c.Body == body.Name && c.Parameters.Any(p => p.Goal == (landing ? SituationGoal.Landed : SituationGoal.Orbit) && p.RockClass == sizeClass)))
            return null;
        var letter = SpaceObjectRules.Letter(sizeClass).ToString();
        var contract = new Contract
        {
            Body = body.Name,
            Prestige = prestige,
            TitleKey = landing ? ContractTextKeys.ArmLandTitle : ContractTextKeys.ArmOrbitTitle,
            TitleArgs = new List<string> { letter, body.Name },
            SynopsisKey = landing ? ContractTextKeys.ArmLandSynopsis : ContractTextKeys.ArmOrbitSynopsis,
            SynopsisArgs = new List<string> { letter, body.Name },
            CompleteKey = ContractTextKeys.ArmComplete,
            CompleteArgs = new List<string> { body.Name },
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.DeliverAsteroid,
            Body = body.Name,
            Goal = landing ? SituationGoal.Landed : SituationGoal.Orbit,
            RockClass = sizeClass,
            TitleKey = ContractTextKeys.ArmParameter,
            TitleArgs = new List<string> { letter },
        });
        contract.Rewards = Priced(def, prestige, Pricing.ArmPay(body, sizeClass, landing), PlaceFactor(body, landing), 1.0, 1.0);
        return contract;
    }

    /// <summary>The mapping contract (<see cref="ContractTypes.Sentinel"/>): null when no survey telescope is unlocked. Every asteroid here passes near the home body, so that is the body it names.</summary>
    private Contract? MakeSentinel(ContractBook book, ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng, double rep)
    {
        if (!Unlocked(world, TelescopeModule) || world.Home is not { } home)
            return null;
        var prestige = PickPrestige(allowed, rep, rng);
        var tier = def.Tiers.TryGetValue(prestige.ToString(), out var t) ? t : null;
        var low = (int)(tier is not null && tier.TryGetValue("MinAsteroids", out var lo) ? lo : 5);
        var high = (int)(tier is not null && tier.TryGetValue("MaxAsteroids", out var hi) ? hi : 11);
        var count = low + rng.Next(System.Math.Max(1, high - low));
        // A class variant (the install's ScanTypeClassMultiplier): one of the classes the spawner makes often; the big ones are too rare to ask for.
        int? rockClass = null;
        if (rng.NextDouble() * 100.0 < _tuning.SentinelClassChance)
            rockClass = rng.PickWeighted(SpaceObjectRules.SizeWeights.Take(5).ToList());
        var around = ContractTextKeys.ScanAround;
        var contract = new Contract
        {
            Body = home.Name,
            Prestige = prestige,
            TitleKey = rockClass is null ? ContractTextKeys.ScanTitle : ContractTextKeys.ScanClassTitle,
            TitleArgs = rockClass is null
                ? new List<string> { Id(count), around, home.Name }
                : new List<string> { Id(count), SpaceObjectRules.Letter(rockClass.Value).ToString(), around, home.Name },
            SynopsisKey = ContractTextKeys.ScanSynopsis,
            CompleteKey = ContractTextKeys.ScanComplete,
            CompleteArgs = new List<string> { home.Name, "Mission Control" },
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.MapAsteroids,
            Body = home.Name,
            Count = count,
            RockClass = rockClass,
            TitleKey = contract.TitleKey,
            TitleArgs = new List<string>(contract.TitleArgs),
        });
        var multiplier = def.Number(rockClass is null ? "ScanTypeBaseMultiplier" : "ScanTypeClassMultiplier", rockClass is null ? 0.25 : 0.3);
        contract.Rewards = Priced(def, prestige, Pricing.SentinelPay(count, multiplier), 1.0, 1.0, 1.0);
        return contract;
    }
}
