// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Data.Inventory;

/// <summary>
/// One <c>STOREDPART</c> node of a part's <c>ModuleInventoryPart</c> (inventory roadmap step 3, <c>[C]</c> from the install's saves and crafts): the slot an item
/// sits in, the part it is, how many are stacked, the stack's capacity, the variant, and a full <c>PART</c> snapshot of the item. The node is kept
/// verbatim (<see cref="Source"/>): keys this reader does not know and the snapshot's modules round-trip untouched, and a field is only rewritten when its
/// typed value was changed.
/// </summary>
public sealed class StoredPart
{
    public const string NodeName = "STOREDPART";
    public const string SnapshotNodeName = "PART";

    /// <summary>The pair keys this reader consumes (byte-matched data literals).</summary>
    public static readonly string[] ReadKeys = { "slotIndex", "partName", "quantity", "stackCapacity", "variantName" };

    private readonly ConfigNode _source;
    private readonly int _slotIndex0;
    private readonly int _quantity0;
    private readonly int _stackCapacity0;
    private readonly string _partName0;
    private readonly string? _variantName0;

    private StoredPart(ConfigNode source, bool wellFormed, int slotIndex, string partName, int quantity, int stackCapacity, string? variantName)
    {
        _source = source;
        IsWellFormed = wellFormed;
        SlotIndex = _slotIndex0 = slotIndex;
        PartName = _partName0 = partName;
        Quantity = _quantity0 = quantity;
        StackCapacity = _stackCapacity0 = stackCapacity;
        VariantName = _variantName0 = variantName;
    }

    /// <summary>Builds an item that is not from a file: the pairs in the order the original writes them, and an optional snapshot.</summary>
    public StoredPart(int slotIndex, string partName, int quantity, int stackCapacity, string? variantName = null, ConfigNode? snapshot = null)
    {
        Guard.ThrowIfNull(partName);
        var kids = new List<ConfigElement>
        {
            new ConfigPair("slotIndex", ConfigWriter.FormatInt(slotIndex)),
            new ConfigPair("partName", partName),
            new ConfigPair("quantity", ConfigWriter.FormatInt(quantity)),
            new ConfigPair("stackCapacity", ConfigWriter.FormatInt(stackCapacity)),
            new ConfigPair("variantName", variantName ?? string.Empty),
        };
        if (snapshot != null)
            kids.Add(snapshot);
        _source = new ConfigNode(NodeName, kids);
        IsWellFormed = true;
        SlotIndex = _slotIndex0 = slotIndex;
        PartName = _partName0 = partName;
        Quantity = _quantity0 = quantity;
        StackCapacity = _stackCapacity0 = stackCapacity;
        VariantName = _variantName0 = variantName;
    }

    /// <summary>False when <c>slotIndex</c>, <c>partName</c>, <c>quantity</c> or <c>stackCapacity</c> is missing or unparsable (the node is still kept verbatim).</summary>
    public bool IsWellFormed { get; }

    public int SlotIndex { get; set; }
    public string PartName { get; set; }
    public int Quantity { get; set; }
    public int StackCapacity { get; set; }

    /// <summary><c>variantName</c>, or null when empty or absent.</summary>
    public string? VariantName { get; set; }

    /// <summary>The <c>PART</c> snapshot child (name, <c>cid</c>, <c>persistentId</c>, mass, modules ...), or null when the node has none.</summary>
    public ConfigNode? Snapshot => _source.Nodes.FirstOrDefault(n => string.Equals(n.Name, SnapshotNodeName, StringComparison.Ordinal));

    /// <summary>The node as read, kept verbatim.</summary>
    public ConfigNode Source => _source;

    /// <summary>Every pair key and child node name that is neither a read key nor the <c>PART</c> snapshot; the census requires none.</summary>
    public IEnumerable<string> UnknownKeys => _source.Children
        .Select(e => e switch { ConfigPair p => p.Key, ConfigNode n => n.Name, _ => string.Empty })
        .Where(k => Array.IndexOf(ReadKeys, k) < 0 && !string.Equals(k, SnapshotNodeName, StringComparison.Ordinal));

    /// <summary>Reads one <c>STOREDPART</c> node. A malformed node is returned with <see cref="IsWellFormed"/> false, never dropped.</summary>
    public static StoredPart Read(ConfigNode node)
    {
        Guard.ThrowIfNull(node);
        var okSlot = TryInt(node, "slotIndex", out var slot);
        var names = node.GetValues("partName");
        var okName = names.Count > 0 && !string.IsNullOrWhiteSpace(names[0]);
        var okQuantity = TryInt(node, "quantity", out var quantity);
        var okCapacity = TryInt(node, "stackCapacity", out var capacity);
        var variant = node.GetValues("variantName") is { Count: > 0 } v && !string.IsNullOrWhiteSpace(v[0]) ? v[0].Trim() : null;
        return new StoredPart(node, okSlot && okName && okQuantity && okCapacity, slot, okName ? names[0].Trim() : string.Empty, quantity, capacity, variant);
    }

    /// <summary>
    /// The node to write: the source with each changed typed value written back in place, so an unchanged item is node-for-node what was read. Returns a
    /// new tree (the snapshot and unknown elements are the same objects, not copies, because the writer never edits them).
    /// </summary>
    public ConfigNode ToNode()
    {
        var kids = new List<ConfigElement>(_source.Children.Count + 5);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var element in _source.Children)
        {
            if (element is ConfigPair p && Array.IndexOf(ReadKeys, p.Key) >= 0 && seen.Add(p.Key))
                kids.Add(new ConfigPair(p.Key, Current(p.Key, p.Value)));
            else
                kids.Add(element);
        }
        // A key the source lacked but the typed value now needs is appended before the snapshot.
        var at = kids.FindIndex(e => e is ConfigNode);
        if (at < 0) at = kids.Count;
        foreach (var key in ReadKeys)
        {
            if (seen.Contains(key)) continue;
            if (Changed(key))
                kids.Insert(at++, new ConfigPair(key, Current(key, string.Empty)));
        }
        return new ConfigNode(NodeName, kids);
    }

    private bool Changed(string key) => key switch
    {
        "slotIndex" => SlotIndex != _slotIndex0,
        "partName" => !string.Equals(PartName, _partName0, StringComparison.Ordinal),
        "quantity" => Quantity != _quantity0,
        "stackCapacity" => StackCapacity != _stackCapacity0,
        "variantName" => !string.Equals(VariantName, _variantName0, StringComparison.Ordinal),
        _ => false,
    };

    private string Current(string key, string original)
    {
        if (!Changed(key))
            return original;
        return key switch
        {
            "slotIndex" => ConfigWriter.FormatInt(SlotIndex),
            "partName" => PartName,
            "quantity" => ConfigWriter.FormatInt(Quantity),
            "stackCapacity" => ConfigWriter.FormatInt(StackCapacity),
            _ => VariantName ?? string.Empty,
        };
    }

    private static bool TryInt(ConfigNode node, string key, out int value)
    {
        value = 0;
        var values = node.GetValues(key);
        return values.Count > 0 && int.TryParse(values[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }
}
