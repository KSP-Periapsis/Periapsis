// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Contracts;

public sealed partial class ContractEngine
{
    /// <summary>The milestone keys, as stored in <see cref="ContractBook.Milestones"/>.</summary>
    public static class Milestone
    {
        public const string Launch = "Launch";

        public const string Space = "Space";

        public static string Orbit(string body) => "Orbit:" + body;

        public static string Flyby(string body) => "Flyby:" + body;

        public static string Land(string body) => "Land:" + body;

        public static string Splash(string body) => "Splash:" + body;

        public static string Flag(string body) => "Flag:" + body;

        public static string Science(string body) => "Science:" + body;
    }

    /// <summary>Plan 640: the vessels (not crew on foot) seen on the ground at home; not saved, a flight resumed in the air launches on its next ground sighting.</summary>
    private readonly HashSet<string> _groundedAtHome = new(StringComparer.Ordinal);

    private void ObserveMilestones(double ut, IReadOnlyList<VesselObservation> vessels)
    {
        var home = Home;
        foreach (var v in vessels)
        {
            var atHome = string.Equals(v.Body, home, StringComparison.Ordinal);
            var inFlight = v.Situation is ContractSituation.Flying or ContractSituation.SubOrbital or ContractSituation.Orbiting or ContractSituation.Escaping;
            var inSpace = v.Situation is ContractSituation.SubOrbital or ContractSituation.Orbiting or ContractSituation.Escaping;
            // Plan 640: the first launch is the vessel itself leaving the pad or runway (seen on the ground, then flying); a crew member stepping off and jumping is not a launch.
            if (atHome && !v.IsPerson && v.Situation is ContractSituation.PreLaunch or ContractSituation.Landed)
                _groundedAtHome.Add(v.Name);
            // A vessel found in space (a flight resumed there) has launched by any measure.
            if (atHome && !v.IsPerson && (inSpace || (inFlight && _groundedAtHome.Contains(v.Name))))
                ReachMilestone(Milestone.Launch, null, ut);
            if (atHome && inSpace)
                ReachMilestone(Milestone.Space, null, ut);
            if (v.Situation == ContractSituation.Orbiting)
                ReachMilestone(Milestone.Orbit(v.Body), v.Body, ut);
            if (!atHome)
                ReachMilestone(Milestone.Flyby(v.Body), v.Body, ut);
            if (!atHome && v.Situation == ContractSituation.Landed)
                ReachMilestone(Milestone.Land(v.Body), v.Body, ut);
            if (v.Situation == ContractSituation.Splashed)
                ReachMilestone(Milestone.Splash(v.Body), v.Body, ut);
        }
    }

    /// <summary>
    /// Records a first-time milestone and pays it (plan 421): the Progression block's base funds, science and reputation, times the share for the home body or the body's reward factor (<c>[H]</c>, <c>docs/36</c> section 6).
    /// Nothing happens when the milestone was reached before. The milestone is kept as a finished contract so the archive lists it.
    /// </summary>
    public bool ReachMilestone(string key, string? body, double ut)
    {
        if (_book.Has(key))
            return false;
        var def = _tuning.Catalogue.Find(ContractTypes.Progression);
        if (def is null)
            return false;
        _book.Milestones.Add(key);
        var info = World();
        var isHome = body is null || string.Equals(body, Home, StringComparison.Ordinal);
        var kind = key.Contains(':') ? key.Substring(0, key.IndexOf(':')) : key;
        // Plan 782: the funds follow ContractPricing.MilestonePay (goal x the body's own difficulty); science and reputation keep the install's base times the share for home or the body's place factor.
        var bodyInfo = body is null ? null : info?.Find(body);
        var pricing = new ContractPricing(_tuning);
        // Plan 789: the passive share is paid once and the explore offer pays the rest, at home and at another body alike (the other body's was paid in full, then again by the offer).
        var passive = _tuning.MilestoneFraction(isHome);
        var factor = (isHome ? 1.0 : MilestonePlace(pricing, kind, bodyInfo)) * passive;
        var fundsPay = pricing.MilestonePay(kind, bodyInfo) * passive;
        var args = body is null ? new List<string>() : new List<string> { body };
        var (titleKey, parameterKey, synopsisKey, completeKey, goal) = TextsOf(kind);
        var recordKeeper = _tuning.Catalogue.Agents.FirstOrDefault(a => a.Has("Record"))?.Name ?? _tuning.Catalogue.Agents.FirstOrDefault()?.Name ?? "";
        var c = new Contract
        {
            Id = _book.NextId++,
            TypeName = ContractTypes.Progression,
            State = ContractState.Completed,
            Prestige = ContractPrestige.Trivial,
            Agent = recordKeeper,
            Body = body,
            TitleKey = titleKey,
            TitleArgs = args,
            SynopsisKey = synopsisKey,
            SynopsisArgs = new List<string>(args),
            CompleteKey = completeKey,
            CompleteArgs = new List<string>(args),
            OfferedUt = ut,
            AcceptedUt = ut,
            FinishedUt = ut,
            Rewards = new ContractRewards
            {
                RewardFunds = System.Math.Round(fundsPay),
                RewardScience = System.Math.Round(def.Block("Science", "BaseReward") * factor, 1),
                RewardReputation = System.Math.Round(def.Block("Reputation", "BaseReward") * factor),
            },
        };
        // A flag and a science milestone come from events, not from a situation, so they carry no situation goal.
        SituationGoal? shownGoal = kind is "Flag" or "Science" ? null : goal;
        c.Parameters.Add(new ContractParameter { Id = 1, Kind = ParameterKind.ReachSituation, State = ParameterState.Complete, Body = body, Goal = shownGoal, TitleKey = parameterKey, TitleArgs = new List<string>(args) });
        _book.Contracts.Add(c);
        var r = c.Rewards;
        var reward = _rewards.Apply(new CareerReward(RewardReason.Milestone, titleKey, r.RewardFunds, r.RewardScience, r.RewardReputation));
        // Plan 588: the chain's contract for this step. An accepted one is completed (it pays the rest of the node); an unaccepted one is simply gone, the step is done.
        foreach (var explore in _book.Contracts.Where(x => x.TypeName == ContractTypes.Explore && x.IsAlive && x.Milestone == key).ToList())
        {
            if (explore.State == ContractState.Active)
            {
                foreach (var p in explore.Parameters.Where(p => p.State == ParameterState.Incomplete).ToList())
                    MarkComplete(explore, p, null, ut);
            }
            else
            {
                _book.Contracts.Remove(explore); // never taken: the step is in the milestone archive already
            }
        }
        Trim();
        EnsureProgressOffers(ut);
        _save?.Invoke();
        Raise(ContractNoticeKind.Milestone, c, reward: reward);
        return true;
    }

    /// <summary>Plan 782: the factor science and reputation of a milestone scale by: 1 with no body info, a landing's factor for a landing, flag, splash-down or science milestone, else the reach.</summary>
    private static double MilestonePlace(ContractPricing pricing, string kind, ContractBodyInfo? body) =>
        body is null ? 1.0 : kind is "Land" or "Flag" or "Splash" ? pricing.Land(body) : pricing.Reach(body);

    private static (string Title, string Parameter, string Synopsis, string Complete, SituationGoal Goal) TextsOf(string kind) => kind switch
    {
        "Launch" => (ContractTextKeys.LaunchTitle, ContractTextKeys.LaunchParameter, ContractTextKeys.LaunchSynopsis, ContractTextKeys.LaunchComplete, SituationGoal.Flying),
        "Space" => (ContractTextKeys.SpaceTitle, ContractTextKeys.SpaceParameter, ContractTextKeys.SpaceSynopsis, ContractTextKeys.SpaceComplete, SituationGoal.Space),
        "Orbit" => (ContractTextKeys.OrbitTitle, ContractTextKeys.OrbitParameter, ContractTextKeys.OrbitSynopsis, ContractTextKeys.OrbitComplete, SituationGoal.Orbit),
        "Flyby" => (ContractTextKeys.ExploreTitle, ContractTextKeys.FlybyParameter, ContractTextKeys.FlybySynopsis, ContractTextKeys.FlybyComplete, SituationGoal.Flyby),
        "Land" => (ContractTextKeys.ExploreTitle, ContractTextKeys.LandParameter, ContractTextKeys.LandSynopsis, ContractTextKeys.LandComplete, SituationGoal.Landed),
        "Splash" => (ContractTextKeys.ExploreTitle, ContractTextKeys.SplashParameter, ContractTextKeys.SplashSynopsis, ContractTextKeys.SplashComplete, SituationGoal.Splashed),
        "Flag" => (ContractTextKeys.ExploreTitle, ContractTextKeys.FlagMilestoneParameter, ContractTextKeys.FlagMilestoneSynopsis, ContractTextKeys.FlagMilestoneComplete, SituationGoal.Landed),
        _ => (ContractTextKeys.ScienceMilestoneTitle, ContractTextKeys.ScienceMilestoneParameter, ContractTextKeys.ScienceMilestoneSynopsis, ContractTextKeys.ScienceMilestoneComplete, SituationGoal.Landed),
    };

    /// <summary>
    /// Plan 640: the bodies of the explore chain in order: the home body's moons first, then the rest in the world's order (the planets by distance, a planet's moons after it) (<c>[H]</c>: the data names no order).
    /// </summary>
    public static IEnumerable<ContractBodyInfo> ExploreOrder(ContractWorldInfo world)
    {
        var home = world.Home?.Name;
        var others = world.Bodies.Where(b => !b.IsHome && !b.IsSun).ToList();
        return others.Where(b => home is not null && b.ParentName == home).Concat(others.Where(b => home is null || b.ParentName != home));
    }

    /// <summary>
    /// Plan 640: how many stars an explore step is. <c>[H]</c>: the install has no per-body tier (only the body's reward factor, which the pay already uses), so the home body is 1 star, the home body's moons 2 stars
    /// (the first other bodies a rocket reaches) and every other body 3 stars.
    /// </summary>
    public static ContractPrestige ExplorePrestige(ContractWorldInfo world, string? body)
    {
        if (body is null || world.Home is not { } home || string.Equals(body, home.Name, StringComparison.Ordinal))
            return ContractPrestige.Trivial;
        return world.Find(body)?.ParentName == home.Name ? ContractPrestige.Significant : ContractPrestige.Exceptional;
    }

    /// <summary>
    /// The next step of the progress chain (plan 588, the install's "World First" line: <c>DisableTutorialContracts</c> and <c>DisableProgressionContracts</c> name the tutorial three and the line after it): launch, reach space,
    /// orbit the home body, then for the bodies in order the first of fly-by, orbit, landing not done yet (<c>[H]</c>: the data names the line, not its order). Null when every step is done.
    /// </summary>
    public static string? NextProgressStep(ContractBook book, ContractWorldInfo world)
    {
        if (world.Home is not { } home)
            return null;
        if (!book.Has(Milestone.Launch))
            return Milestone.Launch;
        if (!book.Has(Milestone.Space))
            return Milestone.Space;
        if (!book.Has(Milestone.Orbit(home.Name)))
            return Milestone.Orbit(home.Name);
        foreach (var body in ExploreOrder(world))
        {
            // Plan 609: a body with no surface to stand on (a gas giant) has no landing step; the chain goes on to the next body once its fly-by and orbit are done.
            var steps = body.HasSurface
                ? new[] { Milestone.Flyby(body.Name), Milestone.Orbit(body.Name), Milestone.Land(body.Name) }
                : new[] { Milestone.Flyby(body.Name), Milestone.Orbit(body.Name) };
            foreach (var key in steps)
            {
                if (!book.Has(key))
                    return key;
            }
        }
        return null;
    }

    /// <summary>
    /// Makes the offer for the next progress step when none is out for it (plan 588). The offer never expires and has no deadline, is not counted against the generator's per-type caps and is made whatever the
    /// generated offers hold, so a fresh career opens with "launch our first vessel" and the next step appears the moment the last one is done. Returns true when an offer was made.
    /// </summary>
    public bool EnsureProgressOffers(double ut)
    {
        var world = World();
        var def = _tuning.Catalogue.Find(ContractTypes.Progression);
        if (!OfferProgressChain || world?.Home is null || def is null || NextProgressStep(_book, world) is not { } key)
            return false;
        // Plan 640: an unaccepted offer for a step the chain is not at (a save made under the older order, e.g. Moho before the home moons) is withdrawn; accepted ones stay.
        var removed = _book.Contracts.RemoveAll(c => c.TypeName == ContractTypes.Explore && c.State == ContractState.Offered && c.Milestone != key) > 0;
        if (_book.Contracts.Any(c => c.TypeName == ContractTypes.Explore && c.IsAlive && c.Milestone == key))
            return removed;
        var colon = key.IndexOf(':');
        var kind = colon < 0 ? key : key.Substring(0, colon);
        var body = colon < 0 ? null : key.Substring(colon + 1);
        var (titleKey, parameterKey, synopsisKey, completeKey, goal) = TextsOf(kind);
        var info = body is null ? world.Home : world.Find(body);
        var isHome = body is null || string.Equals(body, world.Home.Name, StringComparison.Ordinal);
        // The contract pays what the passive reward does not: the node's total is the base times the body's factor, the passive share of it is paid when the step is reached.
        var kindOfStep = kind;
        var pricing = new ContractPricing(_tuning);
        var factor = isHome ? 1.0 : info is null ? 1.0 : MilestonePlace(pricing, kindOfStep, info);
        var share = 1.0 - _tuning.MilestoneFraction(isHome);
        var fundsPay = pricing.MilestonePay(kind, body is null ? null : info) * share;
        var args = body is null ? new List<string>() : new List<string> { body };
        var agent = _tuning.Catalogue.Agents.FirstOrDefault(a => a.Has("Record"))?.Name ?? _tuning.Catalogue.Agents.FirstOrDefault()?.Name ?? "";
        var c = new Contract
        {
            TypeName = ContractTypes.Explore,
            State = ContractState.Offered,
            Prestige = ExplorePrestige(world, body),
            Agent = agent,
            Body = body,
            Milestone = key,
            TitleKey = titleKey,
            TitleArgs = args,
            SynopsisKey = synopsisKey,
            SynopsisArgs = new List<string>(args),
            CompleteKey = completeKey,
            CompleteArgs = new List<string>(args),
            OfferedUt = ut,
            Rewards = new ContractRewards
            {
                RewardFunds = System.Math.Round(fundsPay),
                RewardScience = System.Math.Round(def.Block("Science", "BaseReward") * factor * share, 1),
                RewardReputation = System.Math.Round(def.Block("Reputation", "BaseReward") * factor * share),
            },
        };
        c.Parameters.Add(new ContractParameter { Id = 1, Kind = ParameterKind.ReachSituation, Body = body, Goal = goal, TitleKey = parameterKey, TitleArgs = new List<string>(args) });
        Add(c);
        return true;
    }
}

