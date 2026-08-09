using Periapsis.Data.Config;

namespace Periapsis.Data.Patch;

/// <summary>One EDIT block inside a <c>@PATCH</c> (Periapsis-owned syntax — not ModuleManager).</summary>
public sealed class PatchEdit
{
    public PatchEdit(
        string selectName,
        string? whereKey,
        string? whereValue,
        string op,
        string? key,
        string? value)
    {
        SelectName = selectName ?? throw new ArgumentNullException(nameof(selectName));
        WhereKey = whereKey;
        WhereValue = whereValue;
        Op = op ?? throw new ArgumentNullException(nameof(op));
        Key = key;
        Value = value;
    }

    public string SelectName { get; }
    public string? WhereKey { get; }
    public string? WhereValue { get; }
    public string Op { get; }
    public string? Key { get; }
    public string? Value { get; }
}

/// <summary>Parsed <c>@PATCH</c> document with ordered EDITs.</summary>
public sealed class PatchDocument
{
    public const string PatchNodeName = "@PATCH";
    public const string EditNodeName = "EDIT";

    public PatchDocument(string? id, IReadOnlyList<PatchEdit> edits)
    {
        Id = id;
        Edits = edits ?? throw new ArgumentNullException(nameof(edits));
    }

    public string? Id { get; }
    public IReadOnlyList<PatchEdit> Edits { get; }

    /// <summary>Parse one or more <c>@PATCH</c> nodes from config text (document order).</summary>
    public static IReadOnlyList<PatchDocument> ParseAll(string text)
    {
        var result = ConfigParser.Parse(text);
        if (!result.Success || result.File is null)
            throw new InvalidOperationException(
                "Patch parse failed: " + string.Join("; ", result.Diagnostics.Select(d => d.Message)));
        return ParseAll(result.File);
    }

    public static IReadOnlyList<PatchDocument> ParseAll(ConfigFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var list = new List<PatchDocument>();
        foreach (var n in file.Nodes)
        {
            if (string.Equals(n.Name, PatchNodeName, StringComparison.Ordinal))
                list.Add(FromNode(n));
        }

        return list;
    }

    public static PatchDocument FromNode(ConfigNode patchNode)
    {
        ArgumentNullException.ThrowIfNull(patchNode);
        if (!string.Equals(patchNode.Name, PatchNodeName, StringComparison.Ordinal))
            throw new ArgumentException($"Expected {PatchNodeName}, got {patchNode.Name}.", nameof(patchNode));

        var idVals = patchNode.GetValues("id");
        string? id = idVals.Count > 0 ? idVals[0] : null;

        var edits = new List<PatchEdit>();
        foreach (var child in patchNode.Nodes)
        {
            if (!string.Equals(child.Name, EditNodeName, StringComparison.Ordinal))
                continue;
            edits.Add(ParseEdit(child));
        }

        return new PatchDocument(id, edits);
    }

    private static PatchEdit ParseEdit(ConfigNode edit)
    {
        var selectName = Require(edit, "selectName");
        var op = Require(edit, "op");
        var whereKey = Optional(edit, "whereKey");
        var whereValue = Optional(edit, "whereValue");
        var key = Optional(edit, "key");
        var value = Optional(edit, "value");

        if (whereKey is not null && whereValue is null)
            throw new InvalidOperationException("EDIT whereKey requires whereValue.");

        return new PatchEdit(selectName, whereKey, whereValue, op, key, value);
    }

    private static string Require(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        if (v.Count == 0 || string.IsNullOrWhiteSpace(v[0]))
            throw new InvalidOperationException($"EDIT missing required '{key}'.");
        return v[0].Trim();
    }

    private static string? Optional(ConfigNode node, string key)
    {
        var v = node.GetValues(key);
        return v.Count > 0 ? v[0] : null;
    }
}
