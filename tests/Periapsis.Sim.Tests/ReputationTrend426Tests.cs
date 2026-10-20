// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Contracts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 426: the reputation arrow and tooltip of the top bar, and the agency logo Mission Control shows beside a contract.</summary>
public class ReputationTrend426Tests
{
    private static ReputationLogEntry Entry(double delta, string reason, string label = "") => new() { Delta = delta, Reason = reason, Label = label };

    [Fact]
    public void The_arrow_follows_the_last_change_and_is_absent_before_any()
    {
        Assert.Equal(0, ReputationTrend.Direction(new List<ReputationLogEntry>()));
        Assert.Equal(1, ReputationTrend.Direction(new[] { Entry(5, "ContractReward") }));
        Assert.Equal(-1, ReputationTrend.Direction(new[] { Entry(5, "ContractReward"), Entry(-3, "ContractFailure") }));
        Assert.Equal(1, ReputationTrend.Direction(new[] { Entry(-3, "ContractFailure"), Entry(0.5, "Progression") }));
        Assert.Equal(0, ReputationTrend.Direction(new[] { Entry(5, "ContractReward"), Entry(0.0, "Cheat") }));
    }

    [Fact]
    public void The_tooltip_lists_the_last_changes_newest_first_in_words()
    {
        var log = new List<ReputationLogEntry>
        {
            Entry(14, "ContractReward", "#autoLOC_274001"), // a dictionary key is not shown
            Entry(3, "Progression", "Orbit"),
            Entry(-9, "ContractCancel"),
            Entry(-15, "CrewLoss", "Jeb, Bob"),
        };
        var lines = ReputationTrend.Tooltip(-7, log).Split('\n');
        Assert.Equal("Reputation -7", lines[0]);
        Assert.Equal("-15  Crew lost  Jeb, Bob", lines[1]);
        Assert.Equal("-9  Contract cancelled", lines[2]);
        Assert.Equal("+3  Milestone  Orbit", lines[3]);
        Assert.Equal("+14  Contract completed", lines[4]);
        Assert.Equal(5, lines.Length);
        Assert.Equal("Reputation 0\nNo changes yet", ReputationTrend.Tooltip(0, new List<ReputationLogEntry>()));
    }

    [Fact]
    public void The_tooltip_keeps_to_the_last_few_lines()
    {
        var log = Enumerable.Range(1, 20).Select(i => Entry(i, "Progression")).ToList();
        var lines = ReputationTrend.Tooltip(210, log).Split('\n');
        Assert.Equal(ReputationTrend.TooltipLines + 1, lines.Length);
        Assert.Equal("+20  Milestone", lines[1]);
    }

    [Fact]
    public void A_real_account_drives_the_arrow_and_the_tooltip()
    {
        var difficulty = DifficultyPresets.ForMode("Career");
        var state = new CareerState();
        var account = new ReputationAccount(state, () => difficulty);
        Assert.Equal(0, ReputationTrend.Direction(state.ReputationLog));
        account.Add(10, ReputationReason.ContractReward, "Plant flag");
        Assert.Equal(1, ReputationTrend.Direction(state.ReputationLog));
        account.Add(-4, ReputationReason.ContractFailure, "Rescue");
        Assert.Equal(-1, ReputationTrend.Direction(state.ReputationLog));
        var tooltip = ReputationTrend.Tooltip(state.Reputation, state.ReputationLog);
        Assert.Contains("Contract failed  Rescue", tooltip);
        Assert.Contains("Contract completed  Plant flag", tooltip);
    }

    [Fact]
    public void A_contract_row_and_its_detail_name_the_issuers_logo_and_a_milestone_has_none()
    {
        var (s, state) = ContractsSession421Tests.CareerSession();
        s.ContractCatalogue = ContractsCatalogue.FromText(
            ContractFixture426.CatalogueText,
            "AGENT\n{\n    name = Ace Agency\n    title = Ace Agency\n    logoURL = Squad/Agencies/Ace\n}\nAGENT\n{\n    name = Plain Agency\n    title = Plain Agency\n    logoURL = none\n}\n");
        Contract Add(string agent, string type = ContractTypes.Flag) => new()
        {
            Id = state.Contracts!.NextId++,
            TypeName = type,
            Body = "Home",
            Agent = agent,
            State = ContractState.Offered,
            TitleKey = ContractTextKeys.FlagTitle,
            TitleArgs = new List<string> { "Home" },
        };
        var ace = Add("Ace Agency");
        var plain = Add("Plain Agency");
        var milestone = Add("Ace Agency", ContractTypes.Progression);
        state.Contracts!.Contracts.AddRange(new[] { ace, plain, milestone });
        var model = s.MissionControl;
        model.Tab = MissionControlTab.Available;
        var rows = model.Rows();
        Assert.Equal("Squad/Agencies/Ace", rows.Single(r => r.Id == ace.Id).LogoUrl);
        Assert.Equal("", rows.Single(r => r.Id == plain.Id).LogoUrl);
        Assert.Equal("", rows.Single(r => r.Id == milestone.Id).LogoUrl);
        Assert.Equal("Squad/Agencies/Ace", model.DetailOf(ace.Id)!.LogoUrl);
        Assert.Equal("", model.DetailOf(plain.Id)!.LogoUrl);
    }
}
