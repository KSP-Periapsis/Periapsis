// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Parachute state machine (plan 050, Block 2). Module values are the shipped Mk16-XL's keys.
/// </summary>
public class ParachuteStateTests
{
    private static readonly ParachuteEntry Main = new(
        PartName: "parachuteLarge",
        MinAirPressureToOpen: 0.04,
        DeployAltitude: 1000.0,
        SemiDeploymentSpeed: 0.5,
        DeploymentSpeed: 0.12,
        AutoCutSpeed: 0.5);

    private const double Dt = 0.02;

    private static ParachuteState Step(
        ParachuteState s, bool staged = true, double pressure = 1.0, double height = 5000,
        bool landed = false, double speed = 50, double dt = Dt)
        => ParachuteState.Step(s, Main, staged, pressure, height, landed, speed, dt);

    /// <summary>Step with fixed inputs until the phase changes; returns elapsed seconds.</summary>
    private static double TimeInPhase(ref ParachuteState s, double pressure, double height)
    {
        var phase = s.Phase;
        var t = 0.0;
        while (s.Phase == phase && t < 100)
        {
            s = Step(s, pressure: pressure, height: height);
            t += Dt;
        }
        return t;
    }

    [Fact]
    public void Unstaged_chute_stays_stowed_in_thick_air_near_the_ground()
    {
        var s = Step(default, staged: false, pressure: 1.0, height: 10);
        Assert.Equal(ParachutePhase.Stowed, s.Phase);
    }

    [Fact]
    public void Staging_in_thin_air_arms_and_does_not_open()
    {
        var s = default(ParachuteState);
        for (var i = 0; i < 500; i++)
            s = Step(s, pressure: 0.039, height: 20000);
        Assert.Equal(ParachutePhase.Armed, s.Phase);
        Assert.Equal(0.0, s.DeployFraction);
    }

    [Fact]
    public void Armed_chute_opens_once_pressure_reaches_the_threshold()
    {
        var s = Step(default, pressure: 0.01, height: 20000);
        Assert.Equal(ParachutePhase.Armed, s.Phase);
        s = Step(s, pressure: 0.041, height: 20000);
        Assert.Equal(ParachutePhase.SemiDeploying, s.Phase);
        Assert.True(s.DeployFraction > 0 && s.DeployFraction < 1);
    }

    [Fact]
    public void Semi_deployed_chute_waits_above_deploy_altitude()
    {
        var s = new ParachuteState(ParachutePhase.SemiDeployed, 1.0);
        for (var i = 0; i < 500; i++)
            s = Step(s, height: 1001);
        Assert.Equal(ParachutePhase.SemiDeployed, s.Phase);

        s = Step(s, height: 999);
        Assert.Equal(ParachutePhase.Deploying, s.Phase);
    }

    [Fact]
    public void Transition_times_follow_the_module_rates()
    {
        // 1/0.5 = 2 s semi, 1/0.12 = 8.33 s full.
        var s = Step(default, pressure: 0.01, height: 20000);    // Armed
        s = new ParachuteState(ParachutePhase.SemiDeploying, 0.0);
        var semi = TimeInPhase(ref s, pressure: 1.0, height: 5000);
        Assert.Equal(ParachutePhase.SemiDeployed, s.Phase);
        Assert.InRange(semi, 2.0 - Dt, 2.0 + Dt);

        s = new ParachuteState(ParachutePhase.Deploying, 0.0);
        var full = TimeInPhase(ref s, pressure: 1.0, height: 500);
        Assert.Equal(ParachutePhase.Deployed, s.Phase);
        Assert.InRange(full, 1 / 0.12 - Dt, 1 / 0.12 + Dt);
    }

    [Fact]
    public void Staged_low_passes_through_semi_then_full_not_instantly()
    {
        // Staged at 300 m in sea-level air: both conditions already hold.
        var s = default(ParachuteState);
        var sawSemi = false;
        var sawDeploying = false;
        var t = 0.0;
        while (s.Phase != ParachutePhase.Deployed && t < 100)
        {
            s = Step(s, pressure: 1.0, height: 300);
            sawSemi |= s.Phase == ParachutePhase.SemiDeploying;
            sawDeploying |= s.Phase == ParachutePhase.Deploying;
            t += Dt;
        }
        Assert.True(sawSemi);
        Assert.True(sawDeploying);
        Assert.InRange(t, 2.0 + 1 / 0.12 - 2 * Dt, 2.0 + 1 / 0.12 + 2 * Dt);
    }

    [Fact]
    public void One_long_step_carries_leftover_time_into_the_next_transition()
    {
        // 3 s at once: 2 s finishes semi, the remaining 1 s is 12% of the full transition.
        var s = ParachuteState.Step(default, Main, true, 1.0, 300, false, 50, 3.0);
        Assert.Equal(ParachutePhase.Deploying, s.Phase);
        Assert.InRange(s.DeployFraction, 0.12 - 1e-9, 0.12 + 1e-9);
    }

    [Fact]
    public void Landed_and_slow_cuts_an_open_chute()
    {
        var s = Step(new ParachuteState(ParachutePhase.Deployed, 1.0), height: 0, landed: true, speed: 0.49);
        Assert.Equal(ParachutePhase.Cut, s.Phase);

        // A chute that lands half-open is cut too.
        s = Step(new ParachuteState(ParachutePhase.Deploying, 0.4), height: 0, landed: true, speed: 0.1);
        Assert.Equal(ParachutePhase.Cut, s.Phase);
    }

    [Fact]
    public void Landed_but_still_fast_keeps_the_chute() // Plan 419: landed collapse speed is 2 m/s, not 0.5
    {
        var s = Step(new ParachuteState(ParachutePhase.Deployed, 1.0), height: 0, landed: true, speed: 2.5);
        Assert.Equal(ParachutePhase.Deployed, s.Phase);
    }

    [Fact]
    public void Cut_is_terminal()
    {
        var s = new ParachuteState(ParachutePhase.Cut, 0.0);
        for (var i = 0; i < 100; i++)
            s = Step(s, pressure: 1.0, height: 100);
        Assert.Equal(ParachutePhase.Cut, s.Phase);
        Assert.Equal(ParachutePhase.Cut, new ParachuteState(ParachutePhase.SemiDeployed, 1.0).ManualCut().Phase);
    }
}
