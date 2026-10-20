// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;

namespace Periapsis.Data.Inventory;

/// <summary>
/// The saved state of one part's <c>ModuleInventoryPart</c> (inventory roadmap step 3): its <c>STOREDPARTS</c> items, plus the whole module node kept
/// verbatim so every other key (<c>isEnabled</c>, <c>EVENTS</c>, <c>STACKAMOUNTS</c>, the EVA kerbals' <c>inventory</c> key, anything a mod adds) survives a
/// read and write. <see cref="ToNode"/> returns the module with only the item list rewritten.
/// </summary>
/// <remarks>
/// The EVA kerbals' <c>inventory = evaChute,evaJetpack</c> pair is derived data whose rules are not in the files (<c>[H]</c>): it is kept as read and not
/// updated when items change. A step that moves items outside decides what it should say.
/// </remarks>
public sealed class InventoryModuleState
{
    public const string ModuleNodeName = "MODULE";
    public const string StoredPartsNodeName = "STOREDPARTS";

    private readonly ConfigNode _module;

    private InventoryModuleState(ConfigNode module, List<StoredPart> stored)
    {
        _module = module;
        Stored = stored;
    }

    /// <summary>An empty state for a part that has the module and keeps nothing in it (writes <c>STOREDPARTS</c> empty).</summary>
    public InventoryModuleState()
        : this(new ConfigNode(ModuleNodeName, new ConfigElement[] { new ConfigPair("name", Parts.InventoryModuleData.ModuleName) }), new List<StoredPart>())
    {
    }

    /// <summary>The items in document order.</summary>
    public List<StoredPart> Stored { get; }

    /// <summary>The module node as read (or the minimal one); not edited.</summary>
    public ConfigNode Module => _module;

    /// <summary>The <c>inventory</c> pair of an EVA kerbal's module (a comma list of part names), or null.</summary>
    public string? InventoryKey => _module.GetValues("inventory") is { Count: > 0 } v ? v[0] : null;

    /// <summary>True when <paramref name="node"/> is a <c>MODULE</c> named <c>ModuleInventoryPart</c>.</summary>
    public static bool IsInventoryModule(ConfigNode node)
    {
        Guard.ThrowIfNull(node);
        if (!string.Equals(node.Name, ModuleNodeName, StringComparison.Ordinal))
            return false;
        var names = node.GetValues("name");
        return names.Count > 0 && string.Equals(names[0].Trim(), Parts.InventoryModuleData.ModuleName, StringComparison.Ordinal);
    }

    /// <summary>The roster's per-person container: a <c>KERBAL</c> child named <c>INVENTORY</c> that holds <c>STOREDPARTS</c> (no <c>MODULE</c> wrapper; <c>[C]</c>, the install's saves).</summary>
    public const string RosterNodeName = "INVENTORY";

    /// <summary>True for a <c>ModuleInventoryPart</c> module or a roster <c>INVENTORY</c> node that holds a <c>STOREDPARTS</c> child.</summary>
    public static bool IsContainer(ConfigNode node)
    {
        Guard.ThrowIfNull(node);
        return IsInventoryModule(node)
            || (string.Equals(node.Name, RosterNodeName, StringComparison.Ordinal)
                && node.Nodes.Any(n => string.Equals(n.Name, StoredPartsNodeName, StringComparison.Ordinal)));
    }

    /// <summary>Reads a <c>ModuleInventoryPart</c> module or a roster <c>INVENTORY</c> node; null when <paramref name="module"/> is neither.</summary>
    public static InventoryModuleState? TryRead(ConfigNode module)
    {
        if (!IsContainer(module))
            return null;
        var stored = new List<StoredPart>();
        foreach (var container in module.Nodes.Where(n => string.Equals(n.Name, StoredPartsNodeName, StringComparison.Ordinal)).Take(1))
            foreach (var item in container.Nodes.Where(n => string.Equals(n.Name, StoredPart.NodeName, StringComparison.Ordinal)))
                stored.Add(StoredPart.Read(item));
        return new InventoryModuleState(module, stored);
    }

    /// <summary>The module node to write: the source with the item list rewritten in place (first <c>STOREDPARTS</c> node), or appended when the source had none and items exist.</summary>
    public ConfigNode ToNode()
    {
        var kids = new List<ConfigElement>(_module.Children.Count + 1);
        var replaced = false;
        foreach (var element in _module.Children)
        {
            if (!replaced && element is ConfigNode n && string.Equals(n.Name, StoredPartsNodeName, StringComparison.Ordinal))
            {
                kids.Add(BuildContainer(n));
                replaced = true;
            }
            else
                kids.Add(element);
        }
        if (!replaced && Stored.Count > 0)
            kids.Add(BuildContainer(null));
        return new ConfigNode(_module.Name, kids);
    }

    private ConfigNode BuildContainer(ConfigNode? original)
    {
        var kids = new List<ConfigElement>();
        // Anything in the container that is not an item (none in the install) stays first, as read.
        if (original != null)
            foreach (var element in original.Children)
                if (!(element is ConfigNode n && string.Equals(n.Name, StoredPart.NodeName, StringComparison.Ordinal)))
                    kids.Add(element);
        foreach (var item in Stored)
            kids.Add(item.ToNode());
        return new ConfigNode(StoredPartsNodeName, kids);
    }
}
