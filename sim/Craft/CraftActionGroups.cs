// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Reading and writing a part's action-group assignments in a <c>.craft</c> (plan 375). Every <c>MODULE</c> that has assignable actions
/// holds an <c>ACTIONS</c> child; each action is a node named by the action with <c>actionGroup = &lt;flags&gt;</c> (docs plan 375, 1,407 of
/// 24,855 action nodes of the install's 220 crafts are assigned). Read by module name and its position among the part's modules of that name.
/// </summary>
public static class CraftActionGroups
{
    /// <summary>The module's child node that lists its actions.</summary>
    public const string ActionsNode = "ACTIONS";

    /// <summary>The key inside an action node.</summary>
    public const string GroupKey = "actionGroup";

    /// <summary>
    /// The assignments of one craft part as overrides over the defaults of <paramref name="def"/> (null: no catalogue, defaults taken as None).
    /// Unknown group tokens are dropped and counted in <paramref name="unknownTokens"/>; an action the catalogue does not offer is kept when assigned.
    /// </summary>
    public static ActionAssignments ReadPart(CraftPart part, PartDefinition? def, ref int unknownTokens)
    {
        Dictionary<ActionKey, ActionGroupFlags>? map = null;
        Dictionary<ActionKey, ActionGroupFlags>? defaults = null;
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var module in part.ChildNodes)
        {
            if (!string.Equals(module.Name, "MODULE", StringComparison.Ordinal) || module.GetValues("name") is not { Count: > 0 } names)
                continue;
            var name = names[0].Trim();
            seen.TryGetValue(name, out var ordinal);
            seen[name] = ordinal + 1;
            foreach (var actions in module.Nodes)
            {
                if (!string.Equals(actions.Name, ActionsNode, StringComparison.Ordinal))
                    continue;
                foreach (var action in actions.Nodes)
                {
                    if (action.GetValues(GroupKey) is not { Count: > 0 } values)
                        continue;
                    ActionGroups.TryParse(values[0], out var flags, out var unknown);
                    unknownTokens += unknown;
                    var key = new ActionKey(name, ordinal, action.Name);
                    if (defaults is null)
                    {
                        defaults = new Dictionary<ActionKey, ActionGroupFlags>();
                        if (def is not null)
                            foreach (var a in ActionCatalogue.For(def))
                                defaults[a.Key] = a.Default;
                    }
                    defaults.TryGetValue(key, out var dflt);
                    if (flags != dflt)
                        (map ??= new Dictionary<ActionKey, ActionGroupFlags>())[key] = flags;
                }
            }
        }
        return map is null ? ActionAssignments.Empty : ActionAssignments.From(map);
    }

    /// <summary>The assignments of every part of a craft by part instance id (the part value), parts with no override left out.</summary>
    public static IReadOnlyDictionary<string, ActionAssignments> Read(CraftDocument craft, IReadOnlyDictionary<string, PartDefinition> catalogue, out int unknownTokens)
    {
        unknownTokens = 0;
        var result = new Dictionary<string, ActionAssignments>(StringComparer.Ordinal);
        foreach (var part in craft.Parts)
        {
            catalogue.TryGetValue(part.GetPartName(), out var def);
            var a = ReadPart(part, def, ref unknownTokens);
            if (!a.IsEmpty)
                result[part.PartValue] = a;
        }
        return result;
    }

    /// <summary>
    /// Put the assignments of one part into the part's already built child nodes (plan 375): each module that has an assigned (or overridden)
    /// action gets an <c>ACTIONS</c> child, a module the writer did not emit is created holding its name and the child. Offered actions that are
    /// in some group are written (so a default shows in the file) and so is every override, including a stored <c>None</c>.
    /// </summary>
    public static void Append(PartDefinition? def, ActionAssignments? assignments, List<ConfigNode> nodes, List<ConfigElement> elements)
    {
        var wanted = new Dictionary<ActionKey, ActionGroupFlags>();
        if (def is not null)
            foreach (var a in ActionCatalogue.For(def))
            {
                var flags = ActionCatalogue.Effective(a, assignments);
                if (flags != ActionGroupFlags.None || (assignments is not null && assignments.Overrides.ContainsKey(a.Key)))
                    wanted[a.Key] = flags;
            }
        if (assignments is not null)
            foreach (var kv in assignments.Overrides)
                wanted[kv.Key] = kv.Value;
        if (wanted.Count == 0)
            return;

        foreach (var byModule in wanted.GroupBy(k => (k.Key.Module, k.Key.Ordinal)).OrderBy(g => g.Key.Module, StringComparer.Ordinal).ThenBy(g => g.Key.Ordinal))
        {
            var module = ModuleAt(nodes, elements, byModule.Key.Module, byModule.Key.Ordinal);
            var existingAt = module.Children.FindIndex(c => c is ConfigNode n && string.Equals(n.Name, ActionsNode, StringComparison.Ordinal));
            if (existingAt >= 0)
            {
                // Plan 2091: a module the writer kept verbatim (an unsupported module) already holds its ACTIONS; merge into a copy of it in place, so the
                // file keeps one ACTIONS node whose text is unchanged when the assignments are (the old code appended a second one on every save).
                module.Children[existingAt] = Merged((ConfigNode)module.Children[existingAt], byModule);
                continue;
            }
            var actions = new ConfigNode(ActionsNode);
            foreach (var kv in byModule.OrderBy(k => k.Key.Action, StringComparer.Ordinal))
                actions.Add(ActionNode(kv.Key.Action, kv.Value));
            module.Add(actions);
        }
    }

    private static ConfigNode ActionNode(string action, ActionGroupFlags flags) =>
        new(action, new ConfigElement[] { new ConfigPair(GroupKey, ActionGroups.Format(flags)) });

    /// <summary>A copy of <paramref name="existing"/> with each wanted action's group set: an action node already there gets its <c>actionGroup</c> value replaced (other values kept), a new one is added at the end.</summary>
    private static ConfigNode Merged(ConfigNode existing, IEnumerable<KeyValuePair<ActionKey, ActionGroupFlags>> wanted)
    {
        var copy = new ConfigNode(existing.Name, existing.Children) { SourceFile = existing.SourceFile };
        foreach (var kv in wanted.OrderBy(k => k.Key.Action, StringComparer.Ordinal))
        {
            var value = ActionGroups.Format(kv.Value);
            var at = copy.Children.FindIndex(c => c is ConfigNode n && string.Equals(n.Name, kv.Key.Action, StringComparison.Ordinal));
            if (at < 0)
            {
                copy.Add(ActionNode(kv.Key.Action, kv.Value));
                continue;
            }
            var action = (ConfigNode)copy.Children[at];
            var children = new List<ConfigElement>(action.Children);
            var pairAt = children.FindIndex(c => c is ConfigPair p && string.Equals(p.Key, GroupKey, StringComparison.Ordinal));
            if (pairAt >= 0)
            {
                if (string.Equals(((ConfigPair)children[pairAt]).Value.Trim(), value, StringComparison.Ordinal))
                    continue;
                children[pairAt] = new ConfigPair(GroupKey, value);
            }
            else
                children.Add(new ConfigPair(GroupKey, value));
            copy.Children[at] = new ConfigNode(action.Name, children) { SourceFile = action.SourceFile };
        }
        return copy;
    }

    private static ConfigNode ModuleAt(List<ConfigNode> nodes, List<ConfigElement> elements, string name, int ordinal)
    {
        var count = 0;
        foreach (var n in nodes)
        {
            if (!string.Equals(n.Name, "MODULE", StringComparison.Ordinal) || n.GetValues("name") is not { Count: > 0 } v
                || !string.Equals(v[0].Trim(), name, StringComparison.Ordinal))
                continue;
            if (count++ == ordinal)
                return n;
        }
        // Pad with name-only modules so the new one lands at the position the key names.
        ConfigNode created = null!;
        while (count <= ordinal)
        {
            created = new ConfigNode("MODULE", new ConfigElement[] { new ConfigPair("name", name) });
            nodes.Add(created);
            elements.Add(created);
            count++;
        }
        return created;
    }
}
