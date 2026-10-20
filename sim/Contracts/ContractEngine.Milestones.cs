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

    private void ObserveMilestones(double ut, IReadOnlyList<VesselObservation> vessels)
    {
        var home = Home;
        foreach (var v in vessels)
        {
            var atHome = string.Equals(v.Body, home, StringComparison.Ordinal);
            var inFlight = v.Situation is ContractSituation.Flying or ContractSituation.SubOrbital or ContractSituation.Orbiting or ContractSituation.Escaping;
            var inSpace = v.Situation is ContractSituation.SubOrbital or ContractSituation.Orbiting or ContractSituation.Escaping;
            if (atHome && inFlight)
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
        var factor = isHome ? _tuning.HomeMilestoneFraction : info?.Find(body!)?.RewardFactor ?? 1.0;
        var kind = key.Contains(':') ? key.Substring(0, key.IndexOf(':')) : key;
        var args = body is null ? new List<string>() : new List<string> { body };
        var (titleKey, parameterKey, synopsisKey, completeKey, goal) = kind switch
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
                RewardFunds = System.Math.Round(def.Block("Funds", "BaseReward") * factor),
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
        Trim();
        _save?.Invoke();
        Raise(ContractNoticeKind.Milestone, c, reward: reward);
        return true;
    }
}
