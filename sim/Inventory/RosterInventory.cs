// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Inventory;

namespace Periapsis.Sim.Inventory;

/// <summary>
/// The per-person inventory of the roster (inventory roadmap step 5): a <c>KERBAL</c>'s <c>INVENTORY</c> child, an <c>inventory</c> pair listing the part names and a
/// <c>STOREDPARTS</c> node (<c>[C]</c>, plan 446: 1,850 of 1,850 roster entries of the install's saves). It is read when a person goes outside and written back when
/// they board, so what they carry survives a trip outside and a save.
/// </summary>
public static class RosterInventory
{
    /// <summary>The roster node a person's items live in.</summary>
    public const string NodeName = InventoryModuleState.RosterNodeName;

    /// <summary>The key listing the carried part names.</summary>
    public const string ListKey = "inventory";

    /// <summary>True when <paramref name="node"/> is a roster <c>INVENTORY</c> node that holds a <c>STOREDPARTS</c> child (an empty one counts: the person carries nothing).</summary>
    public static bool IsPersonInventory(ConfigNode? node) => node is not null && InventoryModuleState.IsContainer(node)
        && string.Equals(node.Name, NodeName, StringComparison.Ordinal);

    /// <summary>
    /// The roster node for a container's items: the source node's other keys kept as read, the <c>inventory</c> pair rewritten to name the items (each repeated by its quantity,
    /// <c>[H]</c>: the files only show quantity 1), and a <c>STOREDPARTS</c> child always present, even when empty, so the node reads back as the person's own.
    /// </summary>
    public static ConfigNode ToRosterNode(InventoryHolder holder)
    {
        Guard.ThrowIfNull(holder);
        var module = holder.Items.ToModuleNode(holder.State);
        var names = new List<string>();
        foreach (var item in holder.Items.ToStored())
            for (var n = 0; n < System.Math.Max(1, item.Quantity); n++)
                names.Add(item.PartName);
        var kids = new List<ConfigElement> { new ConfigPair(ListKey, string.Join(",", names)) };
        var hasStored = false;
        var isModule = string.Equals(module.Name, InventoryModuleState.ModuleNodeName, StringComparison.Ordinal);
        foreach (var element in module.Children)
        {
            if (element is ConfigPair p && (string.Equals(p.Key, ListKey, StringComparison.Ordinal) || (isModule && string.Equals(p.Key, "name", StringComparison.Ordinal))))
                continue;
            if (element is ConfigNode n && string.Equals(n.Name, InventoryModuleState.StoredPartsNodeName, StringComparison.Ordinal))
                hasStored = true;
            kids.Add(element);
        }
        if (!hasStored)
            kids.Add(new ConfigNode(InventoryModuleState.StoredPartsNodeName, Array.Empty<ConfigElement>()));
        return new ConfigNode(NodeName, kids);
    }
}
