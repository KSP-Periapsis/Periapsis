// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1405: the people behaviours of a configured contract: <c>SpawnPassengers</c> (people put in the roster when the contract is accepted; a <c>count</c> of made-up people or the named <c>kerbal</c> list, of
/// <c>kerbalType</c> Tourist by default; taken out again when the contract ends unless <c>removePassengers</c> is false, and always when it fails or is cancelled), <c>RemoveKerbal</c>, <c>ChangeKerbalType</c>,
/// <c>AwardExperience</c> (all four run on a trigger, <c>onState</c>, default the contract's success). Keys and defaults are from the behaviours' wiki pages
/// (https://github.com/jrossignol/ContractConfigurator/wiki, <c>SpawnPassengers-Behaviour</c>, <c>AwardExperience-Behaviour</c>, <c>HasPassengers-Parameter</c>, <c>RecoverKerbal-Parameter</c>) and the published
/// <c>Behaviour/SpawnPassengers.cs</c> and <c>Parameter/VesselParameter/HasPassengers.cs</c> (passengers are made when the contract is accepted, a vessel carries them when its crew holds every one) [P].
/// Differences, chosen here [H]: the original offers the passengers in a loading dialog on the launch pad; here they are in the roster as seat-able tourists and the player seats them in the editor (the way the stock
/// tour's tourists are seated); an <c>Applicant</c> or <c>Unowned</c> passenger is also a seat-able tourist, since there is no dialog to load one any other way.
/// </summary>
public static class ConfigKerbals
{
    /// <summary>The roster type given to a person of the <c>kerbalType</c> named: <c>Crew</c> stays one, every other is a tourist.</summary>
    public static string RosterType(string? kerbalType) => string.Equals(kerbalType?.Trim(), "Crew", StringComparison.OrdinalIgnoreCase) ? "Crew" : "Tourist";

    /// <summary>The behaviours of <paramref name="kind"/> of the contract and of its groups.</summary>
    public static IEnumerable<ConfigContractNode> Behaviours(ConfigRun run, string kind) =>
        new[] { run.Type }.Concat(run.Set.GroupChain(run.Type)).SelectMany(t => t.Root.Of(ConfigNodeKind.Behaviour)).Where(b => b.Type == kind);

    private static KerbalValue AsKerbal(ConfigRun run, object? item) => item switch
    {
        KerbalValue k => k,
        _ => run.World.Kerbals.FirstOrDefault(k => k.Name == ExprValues.Text(item)) ?? new KerbalValue(ExprValues.Text(item), "Tourist", 0, "Male", "Tourist"),
    };

    /// <summary>The names a <c>kerbal</c> key stands for (a name, a person or a list of them).</summary>
    public static List<string> Names(ConfigRun run, ConfigContractNode node) => run.Objects(node, "kerbal").Select(o => AsKerbal(run, o).Name).ToList();

    /// <summary>
    /// Makes the contract's people (at the accept): the roster takes them, the contract remembers them and the names it only refers to (<see cref="ConfigContractData.Watched"/>). Returns why it cannot, or null.
    /// </summary>
    public static string? Spawn(ConfigRun run, IContractHost? host)
    {
        var data = run.Data;
        if (data.People is not null)
            return null;
        var people = new List<ConfigPerson>();
        foreach (var behaviour in Behaviours(run, "SpawnPassengers"))
        {
            var type = RosterType(run.String(behaviour, "kerbalType"));
            var remove = run.Flag(behaviour, "removePassengers", true);
            var named = run.Objects(behaviour, "kerbal");
            var made = new List<KerbalValue>();
            foreach (var item in named)
                made.Add(AsKerbal(run, item));
            if (named.Count == 0)
            {
                for (var i = 0; i < (int)run.Number(behaviour, "count", 1.0); i++)
                    made.Add(ExprLibrary.NewPerson(run.World, "Pilot"));
            }
            foreach (var kerbal in made)
            {
                // a person who is already in the roster as someone of the player's (a real crew member named in the list) is reused and never taken away [P, source: existing roster kerbals named in the list are reused]
                var existing = run.World.Kerbals.Any(k => k.Name == kerbal.Name && k.Type != "Tourist");
                people.Add(new ConfigPerson
                {
                    Name = kerbal.Name,
                    Trait = type == "Crew" ? (kerbal.Trait is { Length: > 0 } t && t != "Tourist" ? t : "Pilot") : "Tourist",
                    Female = string.Equals(kerbal.Gender, "Female", StringComparison.OrdinalIgnoreCase),
                    Type = existing ? "Existing" : type,
                    By = run.Eval.PathOf(behaviour),
                    Behaviour = behaviour.Name,
                    Remove = remove,
                });
            }
        }
        var created = people.Where(p => p.Type != "Existing").Select(p => new ContractPerson(p.Name, p.Trait, p.Female, p.Type)).ToList();
        if (created.Count > 0 && (host is null || !host.AddPeople(created)))
            return "The passengers cannot join the roster.";
        data.People = people;
        // the names the contract refers to without making them stay in the roster until it is over
        var watched = new List<string>();
        foreach (var parameter in run.AllParameters().Where(p => p.Type == "RecoverKerbal"))
            watched.AddRange(Names(run, parameter));
        foreach (var behaviour in Behaviours(run, "RemoveKerbal"))
            watched.AddRange(Names(run, behaviour));
        data.Watched = watched.Distinct(StringComparer.Ordinal).Where(n => people.All(p => p.Name != n)).ToList();
        return null;
    }

    /// <summary>The contract is over: the people it made go out of the roster (on success only those whose behaviour says <c>removePassengers</c>, on failure or cancel all of them).</summary>
    public static void Finish(ConfigContractData data, IContractHost? host, bool success)
    {
        if (data.People is not { Count: > 0 } people || host is null)
            return;
        var names = people.Where(p => p.Type != "Existing" && (!success || p.Remove)).Select(p => p.Name).Distinct(StringComparer.Ordinal).ToList();
        if (names.Count > 0)
            host.RemovePeople(names);
    }

    private static bool Fires(ConfigRun run, ConfigContractNode behaviour, string trigger)
    {
        var on = run.String(behaviour, "onState") ?? "CONTRACT_COMPLETED_SUCCESS";
        return on == trigger || (on == "CONTRACT_COMPLETED" && trigger == "CONTRACT_COMPLETED_SUCCESS");
    }

    /// <summary><c>RemoveKerbal</c>, <c>ChangeKerbalType</c> and <c>AwardExperience</c> whose <c>onState</c> is <paramref name="trigger"/>.</summary>
    public static void Run(ConfigRun run, IContractHost? host, string trigger)
    {
        if (host is null)
            return;
        foreach (var behaviour in Behaviours(run, "RemoveKerbal").Where(b => Fires(run, b, trigger)))
            host.RemovePeople(Names(run, behaviour));
        foreach (var behaviour in Behaviours(run, "ChangeKerbalType").Where(b => Fires(run, b, trigger)))
        {
            var infos = behaviour.Children.Where(c => c.NodeName == "KERBAL_INFO").ToList();
            if (infos.Count == 0)
                infos.Add(behaviour);
            foreach (var info in infos)
            {
                var type = RosterType(run.String(info, "kerbalType") ?? run.String(behaviour, "kerbalType"));
                var trait = run.String(info, "trait");
                foreach (var name in Names(run, info))
                    host.ChangePerson(name, type, trait);
            }
        }
        foreach (var behaviour in Behaviours(run, "AwardExperience").Where(b => Fires(run, b, trigger)))
        {
            var points = run.Number(behaviour, "experience", 1.0);
            var names = Names(run, behaviour);
            foreach (var parameter in run.Strings(behaviour, "parameter"))
                names.AddRange(run.CrewOfParameter(parameter));
            foreach (var name in names.Distinct(StringComparer.Ordinal))
                host.AwardExperience(name, points);
        }
    }
}
