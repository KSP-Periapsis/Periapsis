// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 1429: generated orbits (<c>OrbitGenerator</c>, <c>ReachSpecificOrbit</c>), <c>SpawnKerbal</c> and <c>ChangeVesselOwnership</c>.</summary>
public class ConfigContractOrbitsTests
{
    private static string Text(string orbit, string window = "") => @"
CONTRACT_TYPE
{
    name = Sat
    title = Put a satellite up
    targetBody = Home
    rewardFunds = 1000
    PARAMETER
    {
        name = Group
        type = VesselParameterGroup
        define = Probe
        PARAMETER
        {
            name = Reach
            type = ReachSpecificOrbit
            " + window + @"
        }
    }
    BEHAVIOUR
    {
        name = Gen
        type = OrbitGenerator
        RANDOM_ORBIT
        {
" + orbit + @"
        }
    }
    BEHAVIOUR
    {
        type = ChangeVesselOwnership
        onState = CONTRACT_SUCCESS
        vessel = Probe
        owned = true
    }
    BEHAVIOUR
    {
        type = ChangeVesselOwnership
        onState = CONTRACT_ACCEPTED
        vessel = Probe
        owned = false
    }
    BEHAVIOUR
    {
        name = SpawnKerbal
        type = SpawnKerbal
        KERBAL
        {
            name = Tito Kerman
            gender = Female
            pqsCity = KSC
            owned = false
            addToRoster = false
        }
    }
}
";

    private sealed class Rig
    {
        public ContractFixture F { get; } = new(tune: t => { t.OfferTarget = 6; t.MinimumOffers = 3; });

        public ConfigContractSet Set { get; }

        public Rig(string config)
        {
            var file = ConfigParser.Parse(config).File!;
            Set = ConfigContractLoader.Load(file.Nodes.Select(n => (n, "ContractPacks/Test/Test.cfg", false)));
            F.Engine.ConfigContracts = new Lazy<ConfigContractSet?>(() => Set);
            F.Engine.ConfigWorldProvider = World;
        }

        public ConfigWorld World()
        {
            var world = ConfigWorld.From(F.BuildWorld());
            world.Bodies = new[] { ContractFixture.Home with { ParentName = "Sun" }, ContractFixture.Moon with { ParentName = "Home" }, ContractFixture.Sun };
            world.MassOf = _ => 5.29e22;
            world.RotationPeriodOf = _ => 21549.0;
            return world;
        }

        public Contract Offer()
        {
            F.Engine.RefreshOffers(F.Ut, replace: true);
            return F.Engine.Offered.First(c => c.TypeName == "Sat");
        }

        public List<OrbitValue> Orbits() => new ConfigContractEvaluator(Set.Find("Sat")!, Set, World()).AllOrbits();
    }

    private static VesselObservation Orbiter(double ap, double pe, double inc) =>
        new("Probe", "Home", ContractSituation.Orbiting, pe, 2000, 0, ap, pe, inc, false, Array.Empty<string>(), Array.Empty<PartRef>(), Array.Empty<PartRef>(), "Probe", 0, null, null, null, null, null, Pid: "p1");

    [Fact]
    public void Each_orbit_type_has_its_shape()
    {
        var home = ContractFixture.Home;
        var eq = new Rig(Text("            type = EQUATORIAL\n            altitudeFactor = 0")).Orbits().Single();
        Assert.Equal((80_000.0, 80_000.0, 0.0, "Home"), (eq.Apoapsis, eq.Periapsis, eq.Inclination, eq.Body));
        Assert.Equal(90.0, new Rig(Text("            type = POLAR")).Orbits().Single().Inclination);
        // stationary: circular over the equator with the rotation period (a = (GM T^2 / 4 pi^2)^(1/3))
        var st = new Rig(Text("            type = STATIONARY")).Orbits().Single();
        var expected = System.Math.Cbrt(6.6743e-11 * 5.29e22 * 21549.0 * 21549.0 / (4 * System.Math.PI * System.Math.PI)) - home.Radius;
        Assert.InRange(st.Apoapsis, expected * 0.999, expected * 1.001);
        Assert.Equal(st.Apoapsis, st.Periapsis, 3);
        Assert.Equal(0.0, st.Inclination);
        var kol = new Rig(Text("            type = KOLNIYA")).Orbits().Single();
        Assert.Equal(63.4, kol.Inclination);
        Assert.InRange(kol.Eccentricity, 0.73, 0.75);
        var random = new Rig(Text("            type = RANDOM\n            inclinationFactor = 0")).Orbits().Single();
        Assert.Equal(0.0, random.Inclination);
        Assert.Throws<ExprException>(() => new Rig(Text("            type = SIDEWAYS")).Orbits());
    }

    [Fact]
    public void The_orbit_is_made_once_survives_a_save_and_the_row_names_it()
    {
        var rig = new Rig(Text("            type = RANDOM"));
        var offer = rig.Offer();
        Assert.Contains(offer.Parameters, p => p.TitleKey.Contains("Reach the orbit around Home", StringComparison.Ordinal));
        var saved = ContractBook.FromJson(rig.F.Engine.Book.ToJson()).Contracts.First(c => c.Id == offer.Id);
        var evaluator = new ConfigContractEvaluator(rig.Set.Find("Sat")!, rig.Set, rig.World());
        evaluator.ImportMemo(saved.Config!.Values);
        var first = new ConfigContractEvaluator(rig.Set.Find("Sat")!, rig.Set, rig.World());
        first.ImportMemo(offer.Config!.Values);
        Assert.Equal(first.AllOrbits(), evaluator.AllOrbits());
        Assert.Single(evaluator.AllOrbits());
    }

    [Fact]
    public void A_vessel_in_the_orbit_within_the_window_completes_the_contract_and_the_other_behaviours_run()
    {
        var rig = new Rig(Text("            type = EQUATORIAL\n            altitudeFactor = 0"));
        var offer = rig.Offer();
        Assert.Null(rig.F.Engine.Accept(offer.Id, rig.F.Ut, new[] { Orbiter(80_000, 80_000, 0) }));
        Assert.Contains(rig.F.Host.People, p => p.Name == "Tito Kerman" && p.Female && p.Type == "Tourist");
        rig.F.Engine.Observe(rig.F.Ut + 1, new[] { Orbiter(120_000, 80_000, 0) });
        Assert.NotEqual(ContractState.Completed, offer.State);
        rig.F.Engine.Observe(rig.F.Ut + 2, new[] { Orbiter(81_000, 80_000, 1.0) });
        Assert.Equal(ContractState.Completed, offer.State);
        Assert.Contains(rig.F.Host.PeopleRemoved, n => n == "Tito Kerman");
        Assert.Contains(rig.F.Host.Ownership, o => o.Owned);
    }

    [Fact]
    public void A_wider_window_changes_the_answer()
    {
        var rig = new Rig(Text("            type = EQUATORIAL\n            altitudeFactor = 0", "deviationWindow = 20"));
        var offer = rig.Offer();
        Assert.Null(rig.F.Engine.Accept(offer.Id, rig.F.Ut, new[] { Orbiter(80_000, 80_000, 0) }));
        rig.F.Engine.Observe(rig.F.Ut + 1, new[] { Orbiter(120_000, 80_000, 0) });
        Assert.Equal(ContractState.Completed, offer.State);
    }
}
