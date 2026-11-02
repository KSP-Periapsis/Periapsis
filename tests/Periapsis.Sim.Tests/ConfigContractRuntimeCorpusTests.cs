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

    private static ContractFixture Fixture(ConfigContractSet set, Action<ConfigWorld>? tweak = null, params string[] progress)
    {
        var fixture = new ContractFixture(tune: t => { t.OfferTarget = 40; t.MinimumOffers = 3; }).WithProgress("Space").WithProgress(progress);
        fixture.Engine.HomeBody = "Kerbin";
        fixture.Engine.World = () => new ContractWorldInfo(ConfigWorld.Fake().Bodies, Array.Empty<ContractTestPart>(), _ => true, n => n, null);
        fixture.Engine.ConfigContracts = new Lazy<ConfigContractSet?>(() => set);
        fixture.Engine.ConfigWorldProvider = () =>
        {
            var world = ConfigWorld.Fake(3);
            tweak?.Invoke(world);
            return world;
        };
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

    /// <summary>Plan 1405: a real Tourism contract: the tourists join the roster at the accept, fly in orbit with a pilot for an hour, come home, and go out of the roster.</summary>
    [InstallFact]
    public void A_tourism_contract_puts_tourists_in_the_roster_is_flown_and_completed()
    {
        if (Read() is not { } set || set.Find("Tourism_LowOrbit") is null)
            return;
        var f = Fixture(set);
        // the pack's gate: a tourism contract must have been done before (the stock one, or the pack's first)
        f.Engine.Book.Contracts.Add(new Contract { Id = f.Engine.Book.NextId++, TypeName = "Tourism_FirstTourist", State = ContractState.Completed, FinishedUt = 0.0 });
        var offer = f.Engine.OfferConfigured("Tourism_LowOrbit", f.Ut, out var skip);
        Assert.True(offer is not null, skip);
        Assert.Null(f.Engine.Accept(offer!.Id, f.Ut, Array.Empty<VesselObservation>()));
        var tourists = f.Host.People;
        Assert.InRange(tourists.Count, 1, 4);
        Assert.All(tourists, p => Assert.Equal("Tourist", p.Type));
        var crew = new[] { "Jebediah Kerman" }.Concat(tourists.Select(p => p.Name)).ToList();
        VesselObservation Flight(ContractSituation s, IReadOnlyList<string> aboard, string trait = "Pilot") =>
            new("tour", "Kerbin", s, s == ContractSituation.Orbiting ? 100000 : 70, 0, 0, s == ContractSituation.Orbiting ? 120000 : null, s == ContractSituation.Orbiting ? 100000 : null,
                s == ContractSituation.Orbiting ? 5.0 : null, false, aboard, Array.Empty<PartRef>(), Array.Empty<PartRef>(), "Ship", aboard.Count, aboard.Select(n => n == "Jebediah Kerman" ? trait : "Tourist").ToList(), null, null, null, null, Pid: "tour");
        var ut = f.Ut;
        f.Engine.Observe(ut += 1, new[] { Flight(ContractSituation.Orbiting, crew) });
        Assert.Equal(ContractState.Active, offer.State); // the hour in orbit has to pass first
        f.Engine.Observe(ut += 3700, new[] { Flight(ContractSituation.Orbiting, crew) });
        Assert.Equal(ContractState.Active, offer.State); // and they have to come home
        f.Engine.Observe(ut += 10, new[] { Flight(ContractSituation.Landed, Array.Empty<string>()) });
        Assert.Equal(ContractState.Completed, offer.State);
        Assert.Equal(tourists.Select(p => p.Name).OrderBy(n => n), f.Host.PeopleRemoved.OrderBy(n => n));
        Assert.Equal("Tourism_LowOrbit", f.Engine.Book.Contracts.Last(c => c.State == ContractState.Completed && c.TypeName == "Tourism_LowOrbit").TypeName);
    }

    /// <summary>Plan 1405: SCANsat's own contract is made and completed by coverage, and a pack contract that needs a body not scanned yet appears only while the coverage is under its limit.</summary>
    [InstallFact]
    public void A_scansat_contract_is_offered_when_coverage_allows_it_and_completed_when_it_reaches_the_target()
    {
        if (Read() is not { } set || set.Find("SCAN_Trivial") is null || set.Find("BaseScan") is null)
            return;
        var coverage = 10.0;
        void Tweak(ConfigWorld w)
        {
            w.PartUnlocked = _ => true;
            w.ScanCoverage = (body, bits) => coverage;
        }
        var f = Fixture(set, Tweak, "Orbit:Kerbin", "Orbit:Mun");
        var trivial = f.Engine.OfferConfigured("SCAN_Trivial", f.Ut, out var skip);
        Assert.True(trivial is not null, skip);
        Assert.Contains(trivial!.Parameters, p => p.TitleKey.Contains("% ", StringComparison.Ordinal) || p.TitleKey.EndsWith("75%", StringComparison.Ordinal));
        Assert.Null(f.Engine.Accept(trivial.Id, f.Ut, Array.Empty<VesselObservation>()));
        coverage = 80;
        f.Engine.Observe(f.Ut + 1, Array.Empty<VesselObservation>());
        Assert.Equal(ContractState.Completed, trivial.State);

        // BaseScan reads the coverage of the orbited bodies: at 90 percent no body is left to scan, at 10 one is
        coverage = 90;
        Assert.Null(f.Engine.OfferConfigured("BaseScan", f.Ut + 5, out _));
        coverage = 10;
        Assert.NotNull(f.Engine.OfferConfigured("BaseScan", f.Ut + 5, out skip));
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
