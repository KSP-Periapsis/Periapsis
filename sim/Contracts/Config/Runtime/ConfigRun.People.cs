// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts.Modules;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1405: the parameters of a configured contract that are about people (<c>HasPassengers</c>, <c>RecoverKerbal</c>) and about scanning (<c>SCANsatCoverage</c>), and the output of the behaviours a contract's
/// expressions can read. <c>RecoverKerbal</c> is met when each person it names has been away (seen aboard a vessel or outside since the accept) and is back in the roster, not aboard anything: "goes back in to the
/// available list at the astronaut complex" [P, <c>RecoverKerbal-Parameter</c>]; it fails when one of them is killed. <c>SCANsatCoverage</c> is met when the body's coverage for the scan type has reached
/// <c>coverage</c> percent (inclusive [H]: the wiki does not say) [P, <c>SCANsatCoverage-Parameter</c>].
/// </summary>
public sealed partial class ConfigRun
{
    /// <summary>Every parameter node of the contract's tree.</summary>
    public IEnumerable<ConfigContractNode> AllParameters()
    {
        IEnumerable<ConfigContractNode> Visit(ConfigContractNode node)
        {
            foreach (var child in node.Of(ConfigNodeKind.Parameter))
            {
                yield return child;
                foreach (var deeper in Visit(child))
                    yield return deeper;
            }
        }
        return Visit(Type.Root);
    }

    /// <summary>What <c>@/SpawnPassengers.Kerbals()</c> reads: the people the behaviour of that name made.</summary>
    private IReadOnlyList<object> PeopleOf(string behaviour) =>
        (Data.People ?? new List<ConfigPerson>()).Where(p => p.Behaviour == behaviour).Select(p => (object)new KerbalValue(p.Name, p.Trait, 0, p.Female ? "Female" : "Male", p.Type == "Crew" ? "Crew" : "Tourist")).ToList();

    private void HookPeople() => World.NodeOutputs = (node, kind) => kind == "Kerbals" ? PeopleOf(node) : System.Array.Empty<object>();

    private bool Aboard(string name) => Vessels.Any(v => v.Crew.Contains(name, StringComparer.Ordinal) || (v.IsPerson && v.Name == name));

    /// <summary>Notes who has been away (aboard a vessel or outside) so a <c>RecoverKerbal</c> can tell a person who came back from one who never left.</summary>
    public void TrackPeople()
    {
        foreach (var name in Data.HeldPeople().Distinct(StringComparer.Ordinal))
        {
            if (Aboard(name) && (Data.Away is null || !Data.Away.Contains(name, StringComparer.Ordinal)))
                (Data.Away ??= new List<string>()).Add(name);
        }
    }

    /// <summary>The people a <c>HasPassengers</c> asks for: the <c>kerbal</c> list, else the made people from <c>index</c> (all of them when <c>count</c> is 0).</summary>
    public List<string> PassengerNames(ConfigContractNode n)
    {
        var named = ConfigKerbals.Names(this, n);
        if (named.Count > 0)
            return named;
        var slice = (Data.People ?? new List<ConfigPerson>()).Skip((int)Number(n, "index", 0.0));
        var count = (int)Number(n, "count", 0.0);
        if (count > 0)
            slice = slice.Take(count);
        return slice.Select(p => p.Name).ToList();
    }

    /// <summary>The crew a <c>VesselParameterGroup</c> was met by (what <c>AwardExperience</c>'s <c>parameter</c> reads).</summary>
    public IEnumerable<string> CrewOfParameter(string name)
    {
        if (FindParameter(name) is not { } p || !Data.Nodes.TryGetValue(Eval.PathOf(p), out var st) || st.Tracked is null)
            return System.Array.Empty<string>();
        return Vessels.FirstOrDefault(v => v.Key == st.Tracked)?.Crew ?? (IReadOnlyList<string>)System.Array.Empty<string>();
    }

    private ParameterState RecoverKerbal(ConfigContractNode n, ConfigNodeState st)
    {
        if (st.IsDone("*"))
            return ParameterState.Complete;
        var names = ConfigKerbals.Names(this, n);
        if (names.Count == 0)
        {
            var slice = (Data.People ?? new List<ConfigPerson>()).Skip((int)Number(n, "index", 0.0));
            names = slice.Select(p => p.Name).ToList();
        }
        if (names.Count == 0)
            return ParameterState.Incomplete;
        var recovered = 0;
        foreach (var name in names)
        {
            var person = World.Kerbals.FirstOrDefault(k => k.Name == name);
            if (person is { Status: "Dead" })
                return ParameterState.Failed;
            var away = Data.Away is not null && Data.Away.Contains(name, StringComparer.Ordinal);
            // a tourist who is back is taken out of the roster by the game: gone and away counts as recovered
            if (away && !Aboard(name) && (person is null || person.Status == "Available"))
                recovered++;
        }
        if (recovered < names.Count)
            return ParameterState.Incomplete;
        st.MarkDone("*");
        return ParameterState.Complete;
    }

    private ParameterState ScanCoverageParameter(ConfigContractNode n)
    {
        var body = String(n, "targetBody") ?? ContractBody;
        if (body is null)
            return ParameterState.Incomplete;
        var bits = ExprLibrary.ScanBitsOf(String(n, "scanType") ?? "");
        var percent = World.ScanCoverage?.Invoke(body, bits) ?? 0.0;
        return percent >= Number(n, "coverage", 0.0) ? ParameterState.Complete : ParameterState.Incomplete;
    }
}
