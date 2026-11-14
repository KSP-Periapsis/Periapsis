// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json.Linq;
using Periapsis.Sim.Contracts.Config.Expressions;

namespace Periapsis.Sim.Contracts.Config;

/// <summary>
/// Plan 1399: makes an offer of a Contract Configurator contract type: checks that every type it uses has a runtime body, that its limits and requirements allow it, evaluates every value once (a random pick or a chosen vessel
/// is then fixed for the contract's life [H, plan 1394]), honours <c>requiredValue</c> and <c>uniquenessCheck</c> of the <c>DATA</c> nodes (https://github.com/jrossignol/ContractConfigurator/wiki/Data-Node [P]) and builds the
/// <see cref="Contract"/> with its rows. A contract that cannot be made says why in <c>skip</c>; nothing is half-made.
/// </summary>
public static class ConfigContractMaker
{
    private const int Attempts = 6;

    /// <summary>True when every parameter, requirement and behaviour type of the contract and its groups has a runtime body (the registry's <see cref="ConfigTypeInfo.Implemented"/>).</summary>
    public static bool IsPlayable(ConfigContractType type, ConfigContractSet set, out string? reason)
    {
        reason = null;
        foreach (var root in new[] { type }.Concat(set.GroupChain(type)))
        {
            foreach (var node in Walk(root.Root))
            {
                if (node.Kind is ConfigNodeKind.Parameter or ConfigNodeKind.Requirement or ConfigNodeKind.Behaviour)
                {
                    var info = ConfigTypeRegistry.Find(node.Kind, node.Type);
                    if (info is null || !info.Implemented)
                    {
                        reason = $"{node.Kind} {node.Type} has no runtime body";
                        return false;
                    }
                }
            }
        }
        return true;
    }

    private static IEnumerable<ConfigContractNode> Walk(ConfigContractNode node)
    {
        yield return node;
        foreach (var child in node.Children)
            foreach (var d in Walk(child))
                yield return d;
    }

    /// <summary>The value of a key of the contract or, failing that, of its groups (nearest first); null when none has it.</summary>
    public static object? Inherited(ConfigContractEvaluator evaluator, ConfigContractType type, ConfigContractSet set, string key)
    {
        if (ConfigScopeIndex.FindKey(type.Root, key) is { } own)
            return evaluator.Evaluate(own.Definer, own.Entry);
        foreach (var group in set.GroupChain(type))
        {
            if (ConfigScopeIndex.FindKey(group.Root, key) is { } found)
                return evaluator.Evaluate(found.Definer, found.Entry);
        }
        return null;
    }

    private static double Number(ConfigContractEvaluator evaluator, ConfigContractType type, ConfigContractSet set, string key, double fallback) =>
        Inherited(evaluator, type, set, key) is { } v ? ExprValues.ToDouble(v) : fallback;

    /// <summary>The names a contract goes by for <c>GROUP</c> scopes: its groups, nearest first.</summary>
    public static List<string> GroupNames(ConfigContractType type, ConfigContractSet set) => set.GroupChain(type).Select(g => g.Name).ToList();

    public static Contract? TryMake(ConfigContractType type, ConfigContractSet set, ConfigWorld world, ContractBook book, double ut, int seed, string home, double daySeconds, out string? skip)
    {
        skip = null;
        if (!IsPlayable(type, set, out var why))
        {
            skip = why;
            return null;
        }
        for (var attempt = 0; attempt < Attempts; attempt++)
        {
            world.Random = new Random(unchecked(seed * 31 + attempt));
            world.UniversalTime = ut;
            // plan 1572 [H]: the original makes one contract for every combination of the elements its DATA_EXPAND nodes list, and offers those that pass; the offer pool makes one per type, so the combinations are tried
            // from a random one on until one can be made (the first pick alone failed for SCANsat's types: one of 18 pairs of body and scan type fits a career, and a pick is not told which)
            var expands = new[] { type }.Concat(set.GroupChain(type)).Any(t => t.Root.Of(ConfigNodeKind.DataExpand).Any());
            // plan 1670: the combinations are tried in a random order, so each one that can be made is equally likely. Counting on from a random start chose the first that passes after it, so a combination behind a
            // long run of failing ones (SCANsat's next unreached planet, after the sun and the home system in the body list) took most of the picks; the original makes every combination a contract of its own
            var order = expands ? CombinationOrder(new ConfigContractEvaluator(type, set, world).ExpandCombinations(), world.Random) : new[] { 0 };
            var again = false;
            skip = null;
            foreach (var index in order)
            {
                try
                {
                    var made = Once(type, set, world, book, ut, seed, home, daySeconds, index, out skip, out var retry, out var ofElement);
                    if (made is not null)
                        return made;
                    again |= retry;
                    if (!retry && !ofElement)
                        return null;
                }
                catch (ExprException ex)
                {
                    skip = ex.Message;
                    if (!expands)
                        return null;
                }
            }
            if (!again)
                return null;
        }
        return null;
    }

    private const int MaxCombinations = 400;

    /// <summary>Plan 1670: the combination indices to try, in a random order: all of them shuffled, or <see cref="MaxCombinations"/> distinct random ones of a larger product.</summary>
    internal static int[] CombinationOrder(int total, Random random)
    {
        if (total <= MaxCombinations)
        {
            var all = new int[System.Math.Max(1, total)];
            for (var i = 0; i < all.Length; i++)
                all[i] = i;
            for (var i = all.Length - 1; i > 0; i--)
            {
                var j = random.Next(i + 1);
                (all[i], all[j]) = (all[j], all[i]);
            }
            return all;
        }
        var picked = new HashSet<int>();
        var order = new List<int>(MaxCombinations);
        while (order.Count < MaxCombinations)
        {
            var i = random.Next(total);
            if (picked.Add(i))
                order.Add(i);
        }
        return order.ToArray();
    }

    private static Contract? Once(ConfigContractType type, ConfigContractSet set, ConfigWorld world, ContractBook book, double ut, int seed, string home, double daySeconds, int index, out string? skip, out bool retry, out bool ofElement)
    {
        skip = null;
        retry = false;
        ofElement = false;
        var evaluator = new ConfigContractEvaluator(type, set, world, index);
        var alive = book.Contracts.Count(c => c.TypeName == type.Name && c.IsAlive);
        var maxSimultaneous = Number(evaluator, type, set, "maxSimultaneous", 0.0);
        if (maxSimultaneous > 0.0 && alive >= maxSimultaneous)
        {
            skip = "maxSimultaneous";
            return null;
        }
        var completed = book.Contracts.Count(c => c.TypeName == type.Name && c.State == ContractState.Completed);
        var maxCompletions = Number(evaluator, type, set, "maxCompletions", 0.0);
        if (maxCompletions > 0.0 && completed >= maxCompletions)
        {
            skip = "maxCompletions";
            return null;
        }
        world.Prestige = Inherited(evaluator, type, set, "prestige") is { } p ? ExprValues.Text(p) : "Trivial";
        var failures = evaluator.EvaluateAll().Where(r => r.Error is not null).ToList();
        if (failures.Count > 0)
        {
            skip = failures[0].Error;
            ofElement = true;
            return null;
        }
        // requiredValue and uniquenessCheck of the DATA nodes (the contract's, then its groups')
        foreach (var root in new[] { type }.Concat(set.GroupChain(type)))
        {
            foreach (var data in root.Root.Of(ConfigNodeKind.Data))
            {
                var required = !data.Has("requiredValue") || !string.Equals(data.Value("requiredValue"), "false", StringComparison.OrdinalIgnoreCase);
                var unique = data.Value("uniquenessCheck") ?? "NONE";
                foreach (var entry in data.DefinedValues)
                {
                    object? value;
                    try
                    {
                        value = evaluator.Evaluate(data, entry);
                    }
                    catch (ExprException)
                    {
                        continue;
                    }
                    if (required && value is null)
                    {
                        skip = $"required value {entry.Key} is empty";
                        ofElement = true;
                        return null;
                    }
                    if (value is not null && unique != "NONE" && Taken(book, type, set, entry.Key, ConfigValueCodec.Encode(value), unique))
                    {
                        skip = $"value {entry.Key} is already used ({unique})";
                        retry = true;
                        return null;
                    }
                }
            }
        }
        var contractBody = Inherited(evaluator, type, set, "targetBody") is { } bodyValue ? ExprValues.Text(bodyValue) : null;
        if (ConfigRequirements.FirstUnmet(type, set, evaluator, book, contractBody, home) is { } unmet)
        {
            skip = "requirement " + unmet;
            ofElement = true;
            return null;
        }
        return Build(type, set, evaluator, world, ut, seed, daySeconds, contractBody);
    }

    private static bool Taken(ContractBook book, ConfigContractType type, ConfigContractSet set, string key, JToken? value, string check)
    {
        var groups = GroupNames(type, set);
        var wantsActive = check.EndsWith("_ACTIVE", StringComparison.Ordinal);
        var byGroup = check.StartsWith("GROUP", StringComparison.Ordinal);
        foreach (var other in book.Contracts)
        {
            if (other.Config is not { } data || (wantsActive ? !other.IsAlive : other.State is ContractState.Declined or ContractState.Withdrawn or ContractState.Cancelled))
                continue;
            if (byGroup ? !data.Groups.Intersect(groups).Any() : other.TypeName != type.Name)
                continue;
            foreach (var (id, token) in data.Values)
            {
                var bar = id.LastIndexOf('|');
                if (bar >= 0 && id[(bar + 1)..] == key && JToken.DeepEquals(token, value))
                    return true;
            }
        }
        return false;
    }

    private static string Text(ConfigContractEvaluator evaluator, ConfigContractType type, ConfigContractSet set, string key) =>
        Inherited(evaluator, type, set, key) is { } v ? ExprValues.Text(v) : "";

    private static readonly System.Text.RegularExpressions.Regex Placeholder = new(@"@/?[A-Za-z_]", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>
    /// Plan 1579: a contract text (title, synopsis, completedMessage, a parameter's title) as shown. A <c>#autoLOC</c> key is replaced by the dictionary's text when the world has one, and the <c>@/name</c>,
    /// <c>@name</c> and <c>@/name.Method()</c> values in the text are filled from the contract (DATA, DATA_EXPAND, its own keys), the way a parameter's text always was. Text that still holds a placeholder
    /// is reported through <see cref="ConfigWorld.Warn"/> and shown with the <c>@/</c> marks taken off (plan 1586: it used to throw, so one text that could not be filled in removed the whole contract from every offer).
    /// A key the world cannot look up stays a key (<see cref="ContractTexts"/> resolves it).
    /// </summary>
    public static string ResolveText(ConfigContractEvaluator evaluator, ConfigContractNode scope, string text)
    {
        var original = text;
        if (text.StartsWith("#", StringComparison.Ordinal) && evaluator.World.Localize?.Invoke(text.Trim()) is { Length: > 0 } localized)
            text = localized;
        else if (text.StartsWith("#", StringComparison.Ordinal))
            return text;
        string? problem = null;
        if (text.IndexOf('@') >= 0)
        {
            try
            {
                text = ExprEvaluator.EvalTemplate(text, evaluator.ContextFor(scope));
            }
            catch (ExprException ex)
            {
                problem = ex.Message;
            }
        }
        if (problem is null && Placeholder.IsMatch(text))
            problem = "a placeholder is left after substitution";
        if (problem is not null)
        {
            evaluator.World.Warn?.Invoke($"contract text '{original}' is shown with an unresolved value ({problem}): {text}");
            text = Placeholder.Replace(text, m => m.Value[^1..]);
        }
        return "=" + text;
    }

    private static string ResolvedTitle(ConfigContractEvaluator evaluator, ConfigContractType type, ConfigContractSet set, string key)
    {
        var raw = Text(evaluator, type, set, key);
        var resolved = raw.Length == 0 ? raw : ResolveText(evaluator, type.Root, raw);
        return Mark(resolved.StartsWith("=", StringComparison.Ordinal) ? resolved[1..] : resolved);
    }

    /// <summary>A text that is a dictionary key stays one; any other text is shown as it is (the <c>=</c> prefix <see cref="ContractTexts.Render"/> reads).</summary>
    public static string Mark(string text) => text.StartsWith("#", StringComparison.Ordinal) ? text : "=" + text;

    private static Contract Build(ConfigContractType type, ConfigContractSet set, ConfigContractEvaluator evaluator, ConfigWorld world, double ut, int seed, double daySeconds, string? contractBody)
    {
        var prestige = Enum.TryParse<ContractPrestige>(world.Prestige, true, out var level) ? level : ContractPrestige.Trivial;
        double Reward(string key) => System.Math.Max(0.0, Number(evaluator, type, set, key, 0.0));
        var contract = new Contract
        {
            TypeName = type.Name,
            State = ContractState.Offered,
            Prestige = prestige,
            Agent = Text(evaluator, type, set, "agent"),
            Body = contractBody,
            TitleKey = ResolvedTitle(evaluator, type, set, "title"),
            SynopsisKey = ResolvedTitle(evaluator, type, set, "synopsis"),
            CompleteKey = ResolvedTitle(evaluator, type, set, "completedMessage"),
            Seed = seed,
            OfferedUt = ut,
            Rewards = new ContractRewards
            {
                AdvanceFunds = Reward("advanceFunds"),
                RewardFunds = Reward("rewardFunds"),
                RewardScience = Reward("rewardScience"),
                RewardReputation = Reward("rewardReputation"),
                FailureFunds = Reward("failureFunds"),
                FailureReputation = Reward("failureReputation"),
            },
        };
        var maxExpiry = Number(evaluator, type, set, "maxExpiry", 0.0);
        if (maxExpiry > 0.0)
        {
            var minExpiry = System.Math.Min(Number(evaluator, type, set, "minExpiry", maxExpiry), maxExpiry);
            contract.ExpireUt = ut + (minExpiry + (maxExpiry - minExpiry) * world.Random.NextDouble()) * daySeconds;
        }
        if (Inherited(evaluator, type, set, "deadline") is { } deadline && ExprValues.ToDurationSeconds(deadline, daySeconds) > 0.0)
            contract.DeadlineSeconds = ExprValues.ToDurationSeconds(deadline, daySeconds); // plan 1676: a plain number is days, not seconds
        _ = evaluator.AllWaypoints(); // plan 1415: the generated places are made now and kept with the other values
        _ = evaluator.AllOrbits(); // plan 1429: and the generated orbits
        var data = new ConfigContractData { TypeName = type.Name, Groups = GroupNames(type, set) };
        contract.Config = data;
        ConfigRows.Build(contract, data, type, evaluator, world);
        data.Values = evaluator.ExportMemo(); // after the rows: they read values too
        return contract;
    }
}
