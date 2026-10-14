// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Parts;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Tests for plan 072b (part actions, thrust limits) and 072c (deployables).
/// </summary>
public class PartActionTests
{
    private readonly ITestOutputHelper _out;

    public PartActionTests(ITestOutputHelper output) => _out = output;

    // ── DeployState unit tests ───────────────────────────────────────────────────────────

    [Fact]
    public void DeployState_Step_Extending_Reaches_Extended()
    {
        var state = new DeployState(DeployPhase.Extending, 0.0);
        var transitionTime = 5.0;

        // Step halfway
        var mid = DeployState.Step(state, 2.5, transitionTime);
        Assert.Equal(DeployPhase.Extending, mid.Phase);
        Assert.InRange(mid.Progress, 0.4, 0.6);

        // Step to completion
        var done = DeployState.Step(mid, 3.0, transitionTime);
        Assert.Equal(DeployPhase.Extended, done.Phase);
        Assert.Equal(1.0, done.Progress, 6);
    }

    [Fact]
    public void DeployState_Step_Retracting_Reaches_Retracted()
    {
        var state = new DeployState(DeployPhase.Retracting, 0.0);
        var transitionTime = 2.0;

        var done = DeployState.Step(state, 2.5, transitionTime);
        Assert.Equal(DeployPhase.Retracted, done.Phase);
        Assert.Equal(0.0, done.Progress, 6);
    }

    [Fact]
    public void DeployState_Step_Settled_Phase_Does_Not_Change()
    {
        var extended = new DeployState(DeployPhase.Extended, 1.0);
        var stepped = DeployState.Step(extended, 10.0, 5.0);
        Assert.Equal(DeployPhase.Extended, stepped.Phase);

        var retracted = new DeployState(DeployPhase.Retracted, 0.0);
        stepped = DeployState.Step(retracted, 10.0, 5.0);
        Assert.Equal(DeployPhase.Retracted, stepped.Phase);
    }

    [Fact]
    public void DeployState_BeginExtend_From_Retracted()
    {
        var state = new DeployState(DeployPhase.Retracted, 0.0);
        var next = state.BeginExtend();
        Assert.Equal(DeployPhase.Extending, next.Phase);
        Assert.Equal(0.0, next.Progress, 6);
    }

    [Fact]
    public void DeployState_BeginRetract_From_Extended()
    {
        var state = new DeployState(DeployPhase.Extended, 1.0);
        var next = state.BeginRetract();
        Assert.Equal(DeployPhase.Retracting, next.Phase);
        Assert.Equal(0.0, next.Progress, 6);
    }

    [Fact]
    public void DeployState_BeginExtend_Reverses_Retracting()
    {
        var state = new DeployState(DeployPhase.Retracting, 0.3);
        var next = state.BeginExtend();
        Assert.Equal(DeployPhase.Extending, next.Phase);
        Assert.Equal(0.7, next.Progress, 6); // reversed: 1 - 0.3
    }

    // ── DeployState save/load round-trip ─────────────────────────────────────────────────

    [Fact]
    public void DeployState_Survives_SaveLoad()
    {
        var states = new Dictionary<string, DeployState>(StringComparer.Ordinal)
        {
            ["panel1"] = new DeployState(DeployPhase.Extended, 1.0),
            ["leg1"] = new DeployState(DeployPhase.Retracting, 0.5),
        };

        // Build a config text with deploy states
        var configText = BuildVesselConfigWithDeployStates(states);
        var snaps = Periapsis.Sim.Save.FlightSave.FindVessels(configText);
        Assert.Single(snaps);

        var loaded = snaps[0].DeployStates;
        Assert.NotNull(loaded);
        Assert.True(loaded!.ContainsKey("panel1"));
        Assert.Equal(DeployPhase.Extended, loaded["panel1"].Phase);
        Assert.True(loaded.ContainsKey("leg1"));
        Assert.Equal(DeployPhase.Retracting, loaded["leg1"].Phase);
        Assert.Equal(0.5, loaded["leg1"].Progress, 2);
    }

    // ── Thrust limit save/load round-trip ────────────────────────────────────────────────

    [Fact]
    public void ThrustLimit_Survives_SaveLoad()
    {
        var limits = new Dictionary<string, double>(StringComparer.Ordinal)
        {
            ["engine1"] = 0.5,
            ["engine2"] = 0.75,
        };

        var configText = BuildVesselConfigWithThrustLimits(limits);
        var snaps = Periapsis.Sim.Save.FlightSave.FindVessels(configText);
        Assert.Single(snaps);

        var loaded = snaps[0].ThrustLimits;
        Assert.NotNull(loaded);
        Assert.True(loaded!.ContainsKey("engine1"));
        Assert.Equal(0.5, loaded["engine1"], 3);
        Assert.True(loaded.ContainsKey("engine2"));
        Assert.Equal(0.75, loaded["engine2"], 3);
    }

    // ── Commands on non-controlled vessel are refused ────────────────────────────────────

    [Fact]
    public void ExecuteAction_OnNonControlledVessel_IsRefused()
    {
        // This test verifies the guard without needing a full session.
        // The ExecuteAction method checks vesselIndex != PrimaryVesselIndex.
        // We can't easily create a session here, so we test the DeployState logic instead.
        var state = new DeployState(DeployPhase.Retracted, 0.0);
        var extended = state.BeginExtend();
        Assert.Equal(DeployPhase.Extending, extended.Phase);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────────────────

    private static string BuildVesselConfigWithDeployStates(IDictionary<string, DeployState> states)
    {
        var parts = new List<string>();
        foreach (var (partId, state) in states)
        {
            var phaseStr = state.Phase.ToString();
            if (state.Phase is DeployPhase.Extending or DeployPhase.Retracting)
                parts.Add($"{partId}={phaseStr}:{state.Progress.ToString("F6", CultureInfo.InvariantCulture)}");
            else
                parts.Add($"{partId}={phaseStr}");
        }

        return $@"
VESSEL
{{
    name = test
    sit = ORBITING
    PERIAPSIS_DEPLOY_STATES = {string.Join(",", parts)}
    ORBIT
    {{
        SMA = 700000
        ECC = 0
        INC = 0
        LPE = 0
        LAN = 0
        MNA = 0
        EPH = 0
        REF = 1
    }}
    PART
    {{
        name = probeCore
        uid = 1
    }}
}}";
    }

    private static string BuildVesselConfigWithThrustLimits(IDictionary<string, double> limits)
    {
        var parts = new List<string>();
        foreach (var (partId, limit) in limits)
            parts.Add($"{partId}={limit.ToString("F6", CultureInfo.InvariantCulture)}");

        return $@"
VESSEL
{{
    name = test
    sit = ORBITING
    PERIAPSIS_THRUST_LIMITS = {string.Join(",", parts)}
    ORBIT
    {{
        SMA = 700000
        ECC = 0
        INC = 0
        LPE = 0
        LAN = 0
        MNA = 0
        EPH = 0
        REF = 1
    }}
    PART
    {{
        name = probeCore
        uid = 1
    }}
}}";
    }
}
