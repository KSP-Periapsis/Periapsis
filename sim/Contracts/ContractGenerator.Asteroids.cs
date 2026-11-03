// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.SpaceObjects;

namespace Periapsis.Sim.Contracts;

/// <summary>
/// Plan 790 (docs/41 section 10): the install's two asteroid contract types. <c>ARM</c> asks to capture a new asteroid of a size class and bring it to a body (an orbit of any body reached; a landing on the home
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
        // Plan 1120 (the install's solar ejection, 10 % at two stars and 20 % at three): the rock is to leave the solar system instead of being brought to a body.
        if (def.Flag("AllowSolarEjections", true) && world.Bodies.FirstOrDefault(b => b.IsSun) is { } star
            && rng.NextDouble() * 100.0 < def.Number(prestige + "SolarEjectionChance"))
            return MakeEjection(book, def, prestige, sizeClass, star, home);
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

    /// <summary>
    /// Plan 1120: the solar ejection of ARM: hold a captured asteroid of a size class while on an escape trajectory from the star. Paid as a recovery to the home body times the install's
    /// <c>SolarEjectionMultiplier</c> of funds, science and reputation (1.25, 1, 1.25 <c>[C]</c>).
    /// </summary>
    private Contract? MakeEjection(ContractBook book, ContractTypeDef def, ContractPrestige prestige, int sizeClass, ContractBodyInfo star, ContractBodyInfo home)
    {
        if (Duplicate(book, def.Name, c => c.Parameters.Any(p => p.Ejection == true && p.RockClass == sizeClass)))
            return null;
        var letter = SpaceObjectRules.Letter(sizeClass).ToString();
        var contract = new Contract
        {
            Body = star.Name,
            Prestige = prestige,
            TitleKey = ContractTextKeys.ArmEjectTitle,
            TitleArgs = new List<string> { letter },
            SynopsisKey = ContractTextKeys.ArmEjectSynopsis,
            SynopsisArgs = new List<string> { letter },
            CompleteKey = ContractTextKeys.ArmEjectComplete,
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.DeliverAsteroid,
            Body = star.Name,
            Goal = SituationGoal.Space,
            Ejection = true,
            RockClass = sizeClass,
            TitleKey = ContractTextKeys.ArmEjectTitle,
            TitleArgs = new List<string> { letter },
        });
        double Multiplier(string block) => def.Block(block, "SolarEjectionMultiplier") is var m and > 0.0 ? m : 1.0;
        contract.Rewards = Priced(def, prestige, Pricing.ArmPay(home, sizeClass, false) * Multiplier("Funds"), 1.0, Multiplier("Science"), Multiplier("Reputation"));
        return contract;
    }

    private static double TierMultiplier(ContractTypeDef def, ContractPrestige prestige, string key) =>
        def.Tiers.TryGetValue(prestige.ToString(), out var tier) && tier.TryGetValue(key, out var m) && m > 0.0 ? m : 1.0;

    /// <summary>
    /// Plan 1120 (the install's <c>CometDetection</c>): find unknown comets with a survey telescope. The install gives no count, so one, two or three by stars <c>[H]</c> (its funds multipliers are 1, 2 and 3, so the
    /// pay is the install's base times the tier multiplier, the same for each comet). Null without a survey telescope unlocked.
    /// </summary>
    private Contract? MakeCometDetection(ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng, double rep)
    {
        if (!Unlocked(world, TelescopeModule) || world.Home is not { } home)
            return null;
        var prestige = PickPrestige(allowed, rep, rng);
        var count = 1 + (int)prestige;
        var star = world.Bodies.FirstOrDefault(b => b.IsSun) ?? home;
        var telescope = "#autoLOC_6002284";
        var contract = new Contract
        {
            Body = star.Name,
            Prestige = prestige,
            TitleKey = ContractTextKeys.CometDetectTitle,
            TitleArgs = new List<string> { Id(count) },
            SynopsisKey = ContractTextKeys.CometDetectSynopsis,
            SynopsisArgs = new List<string> { Id(count), telescope },
            CompleteKey = ContractTextKeys.CometDetectComplete,
            CompleteArgs = new List<string> { "Mission Control" },
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.MapComets,
            Body = star.Name,
            Count = count,
            TitleKey = ContractTextKeys.CometDetectParameter,
            TitleArgs = new List<string> { Id(count), telescope },
        });
        var funds = (def.Block("Funds", "BaseAdvance") + def.Block("Funds", "BaseReward")) * TierMultiplier(def, prestige, "FundsMultiplier");
        contract.Rewards = Priced(def, prestige, funds, 1.0, TierMultiplier(def, prestige, "ScienceMultiplier"), TierMultiplier(def, prestige, "ReputationMultiplier"));
        return contract;
    }

    /// <summary>The prestige a comet sample of an orbit type is offered at <c>[H]</c>: by how hard the orbit is to reach (the install's hints: short easy, intermediate difficult, long and interstellar one chance).</summary>
    public static ContractPrestige CometSamplePrestige(string type) => type switch
    {
        "short" => ContractPrestige.Trivial,
        "intermediate" => ContractPrestige.Significant,
        _ => ContractPrestige.Exceptional,
    };

    /// <summary>
    /// Plan 1120 (the install's <c>CometSample</c>): a person takes a sample of a comet, transmitted or recovered. Offered for a comet the player knows of; done by a sample of that comet (plan 1456: the sample result
    /// names the object it came from, <c>[H]</c>). Pay is the install's base times the tier multiplier (1, 1, 2).
    /// </summary>
    private Contract? MakeCometSample(ContractBook book, ContractWorldInfo world, ContractTypeDef def, IReadOnlyList<ContractPrestige> allowed, ContractRandom rng)
    {
        var comets = world.CometsNow.Where(c => allowed.Contains(CometSamplePrestige(c.Type))).ToList();
        if (comets.Count == 0 || world.Home is null)
            return null;
        var comet = rng.Pick(comets);
        var prestige = CometSamplePrestige(comet.Type);
        var star = world.Bodies.FirstOrDefault(b => b.IsSun) ?? world.Home;
        var hint = comet.Type switch
        {
            "short" => ContractTextKeys.CometShortHint,
            "intermediate" => ContractTextKeys.CometIntermediateHint,
            _ => ContractTextKeys.CometLongHint,
        };
        var contract = new Contract
        {
            Body = star.Name,
            Prestige = prestige,
            TitleKey = ContractTextKeys.CometSampleTitle,
            TitleArgs = new List<string> { comet.Name },
            SynopsisKey = ContractTextKeys.CometSampleSynopsis,
            SynopsisArgs = new List<string> { comet.Name, hint },
            CompleteKey = ContractTextKeys.CometSampleComplete,
            CompleteArgs = new List<string> { comet.Name },
        };
        contract.Parameters.Add(new ContractParameter
        {
            Id = 1,
            Kind = ParameterKind.SampleComet,
            Body = star.Name,
            CometType = comet.Type,
            CometName = comet.Name,
            TitleKey = ContractTextKeys.CometSampleParameter,
            TitleArgs = new List<string> { comet.Name },
        });
        var funds = (def.Block("Funds", "BaseAdvance") + def.Block("Funds", "BaseReward")) * TierMultiplier(def, prestige, "FundsMultiplier");
        contract.Rewards = Priced(def, prestige, funds, 1.0, TierMultiplier(def, prestige, "ScienceMultiplier"), TierMultiplier(def, prestige, "ReputationMultiplier"));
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
        double? minInclination = null, minEccentricity = null;
        var draw = rng.NextDouble() * 100.0;
        if (draw < _tuning.SentinelClassChance)
            rockClass = rng.PickWeighted(SpaceObjectRules.SizeWeights.Take(5).ToList());
        else if (draw < _tuning.SentinelClassChance + _tuning.SentinelOrbitChance)
        {
            // Plan 1120: the install's inclination and eccentricity variants. The limit is a share of the ceiling the spawner draws below (1/6, 1/3 or 1/2 by stars, [H]); the draws lean toward 0, so a half is rare but exists.
            var share = (1.0 + (int)prestige) / 6.0;
            if (rng.NextDouble() < 0.5)
                minInclination = System.Math.Round(SpaceObjectRules.InclinationMaxDegrees * share, 2);
            else
                minEccentricity = System.Math.Round(SpaceObjectRules.EccentricityMax * share, 3);
        }
        // Plan 1456 (the install's "passing near <body> orbit", #autoLOC_6002285): the body the objects pass near. One the game says objects pass near now, drawn last so the other draws stay as they were [H]; the home body otherwise.
        var passing = world.ObjectBodiesNow;
        if (passing.Count > 0 && world.Find(rng.Pick(passing)) is { } chosen)
            home = chosen;
        var around = ContractTextKeys.ScanAround;
        var titleKey = rockClass is not null ? ContractTextKeys.ScanClassTitle
            : minInclination is not null ? ContractTextKeys.ScanInclinationTitle
            : minEccentricity is not null ? ContractTextKeys.ScanEccentricityTitle
            : ContractTextKeys.ScanTitle;
        var contract = new Contract
        {
            Body = home.Name,
            Prestige = prestige,
            TitleKey = titleKey,
            TitleArgs = rockClass is not null
                ? new List<string> { Id(count), SpaceObjectRules.Letter(rockClass.Value).ToString(), around, home.Name }
                : minInclination is not null ? new List<string> { Id(count), around, home.Name, minInclination.Value.ToString("0.##", Inv) + "°" }
                : minEccentricity is not null ? new List<string> { Id(count), around, home.Name, minEccentricity.Value.ToString("0.###", Inv) }
                : new List<string> { Id(count), around, home.Name },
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
            MinInclination = minInclination,
            MinEccentricity = minEccentricity,
            TitleKey = contract.TitleKey,
            TitleArgs = new List<string>(contract.TitleArgs),
        });
        var multiplier = rockClass is not null ? def.Number("ScanTypeClassMultiplier", 0.3)
            : minInclination is not null ? def.Number("ScanTypeInclinationMultiplier", 0.35)
            : minEccentricity is not null ? def.Number("ScanTypeEccentricityMultiplier", 0.35)
            : def.Number("ScanTypeBaseMultiplier", 0.25);
        contract.Rewards = Priced(def, prestige, Pricing.SentinelPay(count, multiplier), 1.0, 1.0, 1.0);
        return contract;
    }
}
