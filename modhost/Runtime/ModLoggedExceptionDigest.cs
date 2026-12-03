// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1936: the exceptions a mod caught and then logged as text alone ("[MechJeb2] Exception in MechJebLib.FuelFlowSimulation.SimulateStage: ...",
/// "... threw an exception in DrawGUI: ..."). They carry no Exception object and no trace, so <see cref="ModLogDigest"/> does not see them; this digest
/// counts them by mod and message, beside the host's own count, so that "no mod exception" means no exception in the log.
/// </summary>
public sealed class ModLoggedExceptionDigest
{
    // "Exception in X" starts the line or follows the tag ("[MechJeb2] Exception in ..."); "threw an exception" is the other shape the mods use. A lower-case
    // "exception in" in prose ("no exception in the stage") is not one.
    private static readonly Regex ExceptionPhrase = new(@"(?:^|\]\s*)Exception in\b|\bthrew an exception\b", RegexOptions.CultureInvariant);
    private static readonly Regex ModTag = new(@"^\[([^\]]+)\]\s*(.*)$", RegexOptions.CultureInvariant);

    /// <summary>The longest message kept in a group's key (the rest of a long line is cut; the group is the same for a repeated line).</summary>
    public const int MaxMessageLength = 200;

    private readonly Dictionary<string, Group> _groups = new(StringComparer.Ordinal);

    /// <summary>One mod and message.</summary>
    public sealed class Group
    {
        public string Mod { get; init; } = "";
        public string Message { get; init; } = "";
        public int Count { get; set; }
        public string FirstText { get; init; } = "";
    }

    /// <summary>Every group, the largest first.</summary>
    public IReadOnlyList<Group> Groups => _groups.Values.OrderByDescending(g => g.Count).ToList();

    /// <summary>The lines counted.</summary>
    public int Total { get; private set; }

    /// <summary>Counts a logged line when it is a mod's report of a caught exception; true when it was counted.</summary>
    public bool Add(string text)
    {
        if (!TryClassify(text, out var mod, out var message))
            return false;
        Total++;
        var key = mod + "|" + message;
        if (_groups.TryGetValue(key, out var g))
            g.Count++;
        else
            _groups[key] = new Group { Mod = mod, Message = message, Count = 1, FirstText = text };
        return true;
    }

    /// <summary>
    /// Whether a logged line reports a caught exception, and its mod (the leading "[tag]", or "" when the line has none) and message (the first line
    /// without the tag, cut to <see cref="MaxMessageLength"/>). A line that only says "exceptions" (a count) is not one.
    /// </summary>
    public static bool TryClassify(string? text, out string mod, out string message)
    {
        mod = "";
        message = "";
        if (string.IsNullOrWhiteSpace(text))
            return false;
        var first = text!.Split('\n')[0].Trim();
        if (!ExceptionPhrase.IsMatch(first))
            return false;
        var tag = ModTag.Match(first);
        var rest = tag.Success ? tag.Groups[2].Value : first;
        mod = tag.Success ? tag.Groups[1].Value : "";
        message = rest.Length > MaxMessageLength ? rest.Substring(0, MaxMessageLength) : rest;
        return true;
    }
}
