// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Periapsis.Data.Content;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Contracts.Config;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1399: real Contract Configurator contracts (GrandTours, CommNetRelays) accepted and completed by meeting their parameters, on a stand-in solar system (<see cref="ConfigWorld.Fake"/>). Needs the modded copy of plan 1394
/// (<c>PERIAPSIS_KSP_INSTALL</c>); a stock install has nothing to read and the tests pass.
/// </summary>
[Trait("Tier", "Install")]
public class ConfigContractRuntimeCorpusTests
{
    private static ConfigContractSet? Read() => ConfigContractCorpusTests.Read();

    private static ContractFixture Fixture(ConfigContractSet set)
    {
        var fixture = new ContractFixture(tune: t => { t.OfferTarget = 40; t.MinimumOffers = 3; }).WithProgress("Space");
        fixture.Engine.HomeBody = "Kerbin";
        fixture.Engine.World = () => new ContractWorldInfo(ConfigWorld.Fake().Bodies, Array.Empty<ContractTestPart>(), _ => true, n => n, null);
        fixture.Engine.ConfigContracts = new Lazy<ConfigContractSet?>(() => set);
        fixture.Engine.ConfigWorldProvider = () => ConfigWorld.Fake(3);
        return fixture;
    }

    private static VesselObservation Ship(string key, string body, ContractSituation situation, int crew, double altitude = 100.0, double? ap = null, double? pe = null) =>
        new(key, body, situation, altitude, 0, 0, ap, pe, situation == ContractSituation.Orbiting ? 5.0 : null, false,
            Enumerable.Range(0, crew).Select(i => "Kerbal" + i).ToList(), Array.Empty<PartRef>(), Array.Empty<PartRef>(), "Ship", crew, Enumerable.Repeat("Pilot", crew).ToList(), null, Array.Empty<string>(), null, null, Pid: key);

    private static Contract OfferOf(ContractFixture f, ConfigContractSet set, string name)
    {
        var type = set.Find(name)!;
        var made = ConfigContractMaker.TryMake(type, set, ConfigWorld.Fake(3), f.Engine.Book, f.Ut, 11, "Kerbin", 100.0, out var skip);
        Assert.True(made is not null, name + ": " + skip);
        f.Engine.Book.Contracts.Add(made!);
        made!.Id = f.Engine.Book.NextId++;
        return made;
    }

    [InstallFact]
    public void A_grand_tour_is_accepted_and_completed_by_flying_it()
    {
        if (Read() is not { } set || set.Find("inner_planets") is null)
            return;
        var f = Fixture(set);
        var offer = OfferOf(f, set, "inner_planets");
        Assert.Equal(ContractState.Offered, offer.State);
        Assert.Null(f.Engine.Accept(offer.Id, f.Ut, Array.Empty<VesselObservation>()));
        var targets = new List<string>();
        void Walk(ConfigContractNode n)
        {
            foreach (var c in n.Of(ConfigNodeKind.Parameter))
            {
                if (c.Type == "ReachState" && c.Value("targetBody") is { } b)
                    targets.Add(b);
                Walk(c);
            }
        }
        Walk(set.Find("inner_planets")!.Root);
        Assert.NotEmpty(targets);
        var ut = f.Ut;
        f.Engine.Observe(ut += 1, new[] { Ship("tour", "Kerbin", ContractSituation.Flying, 1, 5000) });
        foreach (var body in targets.Where(b => b != "Kerbin").Distinct())
        {
            Assert.Equal(ContractState.Active, offer.State);
            f.Engine.Observe(ut += 1, new[] { Ship("tour", body, ContractSituation.Orbiting, 1, 100000, 120000, 90000) });
        }
        Assert.Equal(ContractState.Active, offer.State); // not home yet
        f.Engine.Observe(ut += 1, new[] { Ship("tour", "Kerbin", ContractSituation.Landed, 1, 70) });
        Assert.Equal(ContractState.Completed, offer.State);
        Assert.All(offer.Parameters, p => Assert.Equal(ParameterState.Complete, p.State));
    }

    [InstallFact]
    public void A_commnet_relay_contract_is_accepted_and_completed_by_a_new_relay_in_orbit()
    {
        if (Read() is not { } set || set.Find("CommNetRelayMoon") is null)
            return;
        var f = Fixture(set);
        var offer = OfferOf(f, set, "CommNetRelayMoon");
        Assert.NotNull(offer.Body);
        Assert.Contains("Orbit", string.Join("|", offer.Parameters.Select(p => p.TitleKey)));
        Assert.Null(f.Engine.Accept(offer.Id, f.Ut, new[] { Ship("old", "Kerbin", ContractSituation.Orbiting, 0, 100000, 120000, 90000) }));
        f.Engine.Observe(f.Ut + 1, new[] { Ship("old", offer.Body!, ContractSituation.Orbiting, 0, 100000, 120000, 90000) });
        Assert.Equal(ContractState.Active, offer.State); // the vessel that was there before is no new vessel
        f.Engine.Observe(f.Ut + 2, new[] { Ship("relay", offer.Body!, ContractSituation.Orbiting, 0, 100000, 120000, 90000) });
        Assert.Equal(ContractState.Completed, offer.State);
    }
}
