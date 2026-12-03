// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

public sealed class StagedWorkTests
{
    /// <summary>An enumerator that yields the unit about to run and "runs" it (advances a fake clock by its cost) on the next advance.</summary>
    private static IEnumerator<int> Units(double[] costs, double[] clock, List<int> ran)
    {
        for (var i = 0; i < costs.Length; i++)
        {
            yield return i;
            ran.Add(i);
            clock[0] += costs[i];
        }
    }

    [Fact]
    public void A_slice_runs_units_until_the_budget_is_spent_and_names_the_one_that_runs_next()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        using var steps = Units(new[] { 30.0, 30, 30, 30, 30, 30 }, clock, ran);
        Assert.True(StagedWork.RunSlice(steps, 100, () => clock[0], out var next));
        // First advance only announces unit 0; each later advance runs the one announced before it. Four runs (120 ms) pass the 100 ms budget.
        Assert.Equal(new[] { 0, 1, 2, 3 }, ran);
        Assert.Equal(4, next);
    }

    [Fact]
    public void A_long_unit_ends_its_slice_and_the_next_slice_starts_with_the_following_unit()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        using var steps = Units(new[] { 10.0, 500, 10, 10 }, clock, ran);
        Assert.True(StagedWork.RunSlice(steps, 50, () => clock[0], out var next));
        Assert.Equal(new[] { 0, 1 }, ran);
        Assert.Equal(2, next);
        Assert.False(StagedWork.RunSlice(steps, 50, () => clock[0], out next)); // the two short units fit one slice, which then runs the enumerator out
        Assert.Equal(new[] { 0, 1, 2, 3 }, ran);
    }

    [Fact]
    public void Every_unit_runs_once_in_order_and_the_slice_reports_the_end()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        using var steps = Units(new[] { 40.0, 40, 40, 40, 40 }, clock, ran);
        var slices = 0;
        while (StagedWork.RunSlice(steps, 60, () => clock[0], out _))
            slices++;
        Assert.Equal(new[] { 0, 1, 2, 3, 4 }, ran);
        Assert.InRange(slices, 2, 5);
    }

    [Fact]
    public void Each_unit_reports_its_own_cost()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        var costs = new List<(int Unit, double Ms)>();
        using var steps = Units(new[] { 5.0, 70, 5 }, clock, ran);
        while (StagedWork.RunSlice(steps, 1000, () => clock[0], out _, (u, ms) => costs.Add((u, ms))))
        {
        }
        Assert.Equal(new[] { 0, 1, 2 }, costs.Select(c => c.Unit));
        Assert.Equal(new[] { 5.0, 70, 5 }, costs.Select(c => c.Ms));
    }

    [Fact]
    public void An_empty_enumerator_ends_at_once()
    {
        using var steps = ((IEnumerable<int>)Array.Empty<int>()).GetEnumerator();
        Assert.False(StagedWork.RunSlice(steps, 10, () => 0, out _));
    }

    [Fact]
    public void Progress_never_goes_back_through_a_start()
    {
        var steps = new List<ExternalStartStep> { new(ExternalStartPhase.Starting, "", 0, 0) };
        for (var i = 1; i <= 17; i++)
            steps.Add(new(ExternalStartPhase.Bodies, "b" + i, i, 17));
        for (var i = 1; i <= 5; i++)
            steps.Add(new(ExternalStartPhase.Starting, "m" + i, i, 5));
        for (var i = 1; i <= 5; i++)
            steps.Add(new(ExternalStartPhase.Finishing, "m" + i, i, 5));
        steps.Add(new(ExternalStartPhase.PlanetarySystem, "", 0, 0));
        for (var i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Progress >= steps[i - 1].Progress, $"step {i}");
        Assert.InRange(steps[^1].Progress, 0.7, 1.0);
    }

    [Fact]
    public void Progress_never_goes_back_through_the_whole_staged_start_in_its_order()
    {
        // Plan 2099: the order the provider announces: host, bodies (a stock body reads its map), prefabs, each mod's start and settle, each mod's finish
        // and settle, the system's three pieces and its wait, the menu, the terrain per body, the biomes.
        var steps = new List<ExternalStartStep> { new(ExternalStartPhase.Starting, "", 0, 0) };
        for (var i = 1; i <= 32; i++)
            steps.Add(new(i <= 17 ? ExternalStartPhase.BodyMap : ExternalStartPhase.Bodies, "b" + i, i, 32));
        steps.Add(new(ExternalStartPhase.PartPrefabs, "", 0, 0));
        for (var i = 1; i <= 44; i++)
        {
            steps.Add(new(ExternalStartPhase.Starting, "m" + i, i, 44));
            steps.Add(new(ExternalStartPhase.Settling, "m" + i, i, 44));
            steps.Add(new(ExternalStartPhase.Settling, "m" + i, i, 44, Continues: true));
        }
        for (var i = 1; i <= 44; i++)
        {
            steps.Add(new(ExternalStartPhase.Finishing, "m" + i, i, 44));
            steps.Add(new(ExternalStartPhase.FinishSettling, "m" + i, i, 44));
        }
        steps.Add(new(ExternalStartPhase.PlanetarySystem, "", 1, 3));
        steps.Add(new(ExternalStartPhase.PlanetarySystem, "", 2, 3));
        steps.Add(new(ExternalStartPhase.SystemSettling, "", 3, 3));
        steps.Add(new(ExternalStartPhase.MenuAddons, "", 0, 0));
        for (var i = 1; i <= 32; i++)
            steps.Add(new(ExternalStartPhase.Terrain, "b" + i, i, 32));
        steps.Add(new(ExternalStartPhase.Biomes, "", 1, 1));
        for (var i = 1; i < steps.Count; i++)
            Assert.True(steps[i].Progress >= steps[i - 1].Progress, $"step {i} ({steps[i].Phase} {steps[i].Mod})");
        Assert.InRange(steps[^1].Progress, 0.95, 1.0);
    }

    /// <summary>An enumerator of labelled units, "run" on the next advance like <see cref="Units"/>; a unit whose label equals the one before it is a continuation.</summary>
    private static IEnumerator<(string Label, bool Continues)> Labelled(string[] labels, double[] costs, double[] clock, List<int> ran)
    {
        for (var i = 0; i < labels.Length; i++)
        {
            yield return (labels[i], i > 0 && labels[i] == labels[i - 1]);
            ran.Add(i);
            clock[0] += costs[i];
        }
    }

    [Fact]
    public void A_unit_with_a_text_of_its_own_always_starts_a_slice_even_with_budget_left()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        using var steps = Labelled(new[] { "a", "b", "c" }, new[] { 1.0, 1, 1 }, clock, ran);
        // Budget 1,000 ms: without the rule all three would run in one slice. Each announced unit breaks before it runs, so the frame names it.
        Assert.True(StagedWork.RunSlice(steps, 1000, () => clock[0], out var next, breaksBefore: s => !s.Continues));
        Assert.Empty(ran);
        Assert.Equal("a", next.Label);
        Assert.True(StagedWork.RunSlice(steps, 1000, () => clock[0], out next, resumed: true, previous: next, breaksBefore: s => !s.Continues));
        Assert.Equal(new[] { 0 }, ran);
        Assert.Equal("b", next.Label);
        Assert.True(StagedWork.RunSlice(steps, 1000, () => clock[0], out next, resumed: true, previous: next, breaksBefore: s => !s.Continues));
        Assert.Equal("c", next.Label);
        Assert.False(StagedWork.RunSlice(steps, 1000, () => clock[0], out _, resumed: true, previous: next, breaksBefore: s => !s.Continues));
        Assert.Equal(new[] { 0, 1, 2 }, ran);
    }

    [Fact]
    public void The_turns_of_one_wait_share_a_slice_up_to_its_budget_and_no_further()
    {
        var clock = new[] { 0.0 };
        var ran = new List<int>();
        var labels = new[] { "wait", "wait", "wait", "wait", "wait", "wait", "next" };
        using var steps = Labelled(labels, new[] { 10.0, 10, 10, 10, 10, 10, 10 }, clock, ran);
        Assert.True(StagedWork.RunSlice(steps, 25, () => clock[0], out var next, breaksBefore: s => !s.Continues)); // announces "wait" (turn 0)
        Assert.True(StagedWork.RunSlice(steps, 25, () => clock[0], out next, resumed: true, previous: next, breaksBefore: s => !s.Continues));
        // Runs turn 0 (10 ms), announces turn 1 (a continuation: no break), runs it (20 ms), announces turn 2, runs it (30 ms: over 25), announces turn 3.
        Assert.Equal(new[] { 0, 1, 2 }, ran);
        Assert.Equal("wait", next.Label);
        Assert.True(next.Continues);
        // The last turn runs and then the unit with another text starts the next slice.
        Assert.True(StagedWork.RunSlice(steps, 1000, () => clock[0], out next, resumed: true, previous: next, breaksBefore: s => !s.Continues));
        Assert.Equal(new[] { 0, 1, 2, 3, 4, 5 }, ran);
        Assert.Equal("next", next.Label);
    }
}
