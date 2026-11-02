// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts.Config.Expressions;
using Periapsis.Sim.Science;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>How a science result reached the ledger.</summary>
public enum ConfigScienceWay
{
    /// <summary>An experiment ran (the result is on the vessel).</summary>
    Collected,

    /// <summary>The result was sent home.</summary>
    Transmitted,

    /// <summary>The result came home with a recovered vessel.</summary>
    Recovered,
}

/// <summary>One science result as the <c>CollectScience</c> parameter sees it: its subject, where it was taken and how it came home; <paramref name="TransmitFactor"/> is 1 for a transmission that loses nothing.</summary>
public sealed record ConfigScienceResult(ConfigScienceWay Way, string SubjectId, string ExperimentId, string Body, ScienceSituation Situation, double TransmitFactor = 1.0);

public sealed partial class ConfigRun
{
    private const string ScienceKey = "sci:";

    /// <summary>
    /// Plan 1420 (<c>CollectScience-Parameter</c> wiki, [P]): <c>subject</c> (a list; every one has to be done) or the filters <c>targetBody</c> (default: the contract's body), <c>biome</c>, <c>situation</c>, <c>location</c> (Surface or
    /// Space) and <c>experiment</c> (any of the listed), met by one result; <c>recoveryMethod</c> says how it has to come home: None (the experiment ran), Recover, Transmit, RecoverOrTransmit, Ideal (Recover, or a transmission that
    /// loses nothing; the wiki: Ideal becomes Recover or RecoverOrTransmit by whether transmission gives it all). The wiki gives no default, so [H] RecoverOrTransmit. A result counts from the contract's acceptance on.
    /// </summary>
    public bool RecordScience(ConfigScienceResult result)
    {
        var changed = false;
        void Visit(ConfigContractNode node)
        {
            foreach (var child in node.Of(ConfigNodeKind.Parameter))
            {
                if (child.Type == "CollectScience" && Data.Node(Eval.PathOf(child)) is { } st && ScienceCounts(child, result) && !st.IsDone(ScienceKey + result.SubjectId))
                {
                    st.MarkDone(ScienceKey + result.SubjectId);
                    changed = true;
                }
                Visit(child);
            }
        }
        try
        {
            Visit(Type.Root);
        }
        catch (ExprException)
        {
            return false; // a value that cannot be read counts nothing
        }
        return changed;
    }

    private bool ScienceCounts(ConfigContractNode n, ConfigScienceResult r)
    {
        var method = String(n, "recoveryMethod") ?? "RecoverOrTransmit";
        var wayOk = method switch
        {
            "None" => true,
            "Recover" => r.Way == ConfigScienceWay.Recovered,
            "Transmit" => r.Way == ConfigScienceWay.Transmitted,
            "RecoverOrTransmit" => r.Way != ConfigScienceWay.Collected,
            "Ideal" => r.Way == ConfigScienceWay.Recovered || (r.Way == ConfigScienceWay.Transmitted && r.TransmitFactor > 1.0 - 1e-9),
            _ => throw new ExprException($"unknown recoveryMethod '{method}'"),
        };
        if (!wayOk)
            return false;
        var subjects = ScienceSubjectIds(n);
        if (subjects.Count > 0)
            return subjects.Contains(r.SubjectId, StringComparer.Ordinal);
        var body = String(n, "targetBody") ?? ContractBody;
        if (body is not null && !string.Equals(body, r.Body, StringComparison.Ordinal))
            return false;
        if (n.Has("situation") && !Strings(n, "situation").Contains(r.Situation.Token(), StringComparer.Ordinal))
            return false;
        if (String(n, "location") is { } location)
        {
            var surface = r.Situation is ScienceSituation.Landed or ScienceSituation.Splashed;
            var space = r.Situation is ScienceSituation.InSpaceLow or ScienceSituation.InSpaceHigh;
            if (location == "Surface" ? !surface : location == "Space" ? !space : throw new ExprException($"unknown location '{location}'"))
                return false;
        }
        if (n.Has("experiment") && !Objects(n, "experiment").Select(o => o is ExperimentValue e ? e.Id : ExprValues.Text(o)).Contains(r.ExperimentId, StringComparer.Ordinal))
            return false;
        if (n.Has("biome"))
        {
            var prefix = r.ExperimentId + "@" + r.Body + r.Situation.Token();
            var biome = r.SubjectId.StartsWith(prefix, StringComparison.Ordinal) ? r.SubjectId[prefix.Length..] : "";
            if (!Objects(n, "biome").Select(o => o is BiomeValue b ? b.Name : ExprValues.Text(o)).Contains(biome, StringComparer.Ordinal))
                return false;
        }
        return true;
    }

    private List<string> ScienceSubjectIds(ConfigContractNode n) =>
        Objects(n, "subject").Select(o => o is ResearchSubjectOption s ? s.SubjectId : ExprValues.Text(o)).ToList();

    private ParameterState CollectScience(ConfigContractNode n, ConfigNodeState st)
    {
        var subjects = ScienceSubjectIds(n);
        if (subjects.Count > 0)
            return subjects.All(id => st.IsDone(ScienceKey + id)) ? ParameterState.Complete : ParameterState.Incomplete;
        return st.Done is { } done && done.Any(k => k.StartsWith(ScienceKey, StringComparison.Ordinal)) ? ParameterState.Complete : ParameterState.Incomplete;
    }
}
