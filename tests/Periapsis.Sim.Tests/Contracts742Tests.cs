// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Contracts;
using Periapsis.Sim.Presentation;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 742 (owner design decision, 2026-10-29): a rescue's stranded person floats alone outside, or sits in a crewed part that is not a cockpit and has a usable EVA hatch; never in a cockpit or capsule.
/// </summary>
public class Contracts742Tests
{
    private readonly ITestOutputHelper _output;

    public Contracts742Tests(ITestOutputHelper output) => _output = output;

    private static readonly string[] Orbited = { "Launch", "Space", "Orbit:Home" };

    private sealed class Host : IContractHost
    {
        public List<string> Outside { get; } = new();

        public List<(string Part, string Person)> Cabins { get; } = new();

        public bool SpawnStranded(string person, string body, double altitudeMetres)
        {
            Outside.Add(person);
            return true;
        }

        public void RemoveStranded(string person)
        {
        }

        public string? SpawnStrandedCabin(string vesselName, string partName, string person, string body, double altitudeMetres)
        {
            Cabins.Add((partName, person));
            return partName + "_" + Cabins.Count;
        }
    }

    private static readonly ContractPartOption[] Pool = { new("crewCabin", "Crew Cabin"), new("passengerCabin", "Passenger Cabin") };

    private static (int Outside, int Cabin) Sweep(bool withCabins, Action<Contract, Host>? each = null)
    {
        int outside = 0, cabin = 0;
        for (var seed = 1; seed <= 400; seed++)
        {
            var fx = new ContractFixture(seed, tune: t => t.OfferTarget = 40);
            var host = new Host();
            fx.Engine.Host = host;
            fx.Engine.World = () => fx.BuildWorld() with { RescueCabins = withCabins ? Pool : null };
            fx.WithProgress(Orbited);
            fx.Engine.RefreshOffers(fx.Ut, true);
            foreach (var offer in fx.Engine.Offered.Where(c => c.TypeName == ContractTypes.Recovery && c.Parameters.Count == 1 && c.Parameters[0].Kind == ParameterKind.RescuePerson).ToList())
            {
                var p = offer.Parameters[0];
                if (string.IsNullOrEmpty(p.PartName))
                    outside++;
                else
                {
                    cabin++;
                    Assert.Contains(Pool, o => o.PartName == p.PartName);
                }
                Assert.Null(fx.Engine.Accept(offer.Id, fx.Ut));
                each?.Invoke(offer, host);
            }
        }
        return (outside, cabin);
    }

    [Fact]
    public void Without_a_cabin_pool_every_rescue_puts_the_person_outside()
    {
        var (outside, cabin) = Sweep(false, (_, _) => { });
        Assert.True(outside > 20, $"outside {outside}");
        Assert.Equal(0, cabin);
    }

    [Fact]
    public void With_a_cabin_pool_a_rescue_is_outside_or_in_a_listed_part_and_is_placed_that_way()
    {
        var (outside, cabin) = Sweep(true);
        _output.WriteLine($"seeds 1..400: {outside} outside, {cabin} in a cabin");
        Assert.True(outside > 10 && cabin > 10, $"outside {outside}, cabin {cabin}");
    }

    [Fact]
    public void The_cabin_pool_of_the_install_never_holds_a_cockpit_or_pod_and_every_part_has_an_eva_hatch()
    {
        if (Periapsis.Data.Tests.KspCorpus.InstallRoot is not { } root)
            return;
        var (catalogue, _) = PartCatalogue.FromDirectory(System.IO.Path.Combine(root, "GameData"));
        var hatches = AirlockData.BuildByPartName(catalogue.Parts, root);
        var pool = catalogue.Parts.Where(p => DemoFreePlaySession.IsRescueCabin(p, hatches)).ToList();
        _output.WriteLine($"{pool.Count} of {catalogue.Parts.Count} parts: {string.Join(", ", pool.Select(p => p.Name))}");
        Assert.NotEmpty(pool);
        foreach (var part in pool)
        {
            Assert.True(PartCrewCapacity.Read(part) > 0, part.Name);
            Assert.True(hatches.ContainsKey(part.JoinKey), part.Name);
            Assert.False(ContractModules.Has(part, "ModuleCommand"), part.Name);
            Assert.DoesNotContain("cockpit", part.Name, StringComparison.OrdinalIgnoreCase);
        }
    }
}
