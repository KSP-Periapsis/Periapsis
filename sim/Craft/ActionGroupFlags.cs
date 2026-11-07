// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The seventeen action groups of the original's craft files (plan 375): a part action carries a set of them. The names and their
/// order are the loader's byte-match literals (<c>actionGroup = Brakes, Abort, Custom06</c>); a value is a flag list joined by
/// <c>", "</c> in this order, or <c>None</c>.
/// </summary>
[Flags]
public enum ActionGroupFlags : uint
{
    None = 0,
    Stage = 1u << 0,
    Gear = 1u << 1,
    Light = 1u << 2,
    RCS = 1u << 3,
    SAS = 1u << 4,
    Brakes = 1u << 5,
    Abort = 1u << 6,
    Custom01 = 1u << 7,
    Custom02 = 1u << 8,
    Custom03 = 1u << 9,
    Custom04 = 1u << 10,
    Custom05 = 1u << 11,
    Custom06 = 1u << 12,
    Custom07 = 1u << 13,
    Custom08 = 1u << 14,
    Custom09 = 1u << 15,
    Custom10 = 1u << 16,
}

/// <summary>The group list, the text form of a flag set and the labels the heads show.</summary>
public static class ActionGroups
{
    /// <summary>The seventeen groups in the original's order (index = position in the save's <c>ACTIONGROUPS</c> node).</summary>
    public static readonly ActionGroupFlags[] All =
    {
        ActionGroupFlags.Stage, ActionGroupFlags.Gear, ActionGroupFlags.Light, ActionGroupFlags.RCS, ActionGroupFlags.SAS,
        ActionGroupFlags.Brakes, ActionGroupFlags.Abort,
        ActionGroupFlags.Custom01, ActionGroupFlags.Custom02, ActionGroupFlags.Custom03, ActionGroupFlags.Custom04, ActionGroupFlags.Custom05,
        ActionGroupFlags.Custom06, ActionGroupFlags.Custom07, ActionGroupFlags.Custom08, ActionGroupFlags.Custom09, ActionGroupFlags.Custom10,
    };

    /// <summary>
    /// The groups the editor lists (owner, plan 375: <c>Stage</c> is left out, staging stays on its own column; the corpus never assigns it).
    /// </summary>
    public static readonly ActionGroupFlags[] Listed =
    {
        ActionGroupFlags.Brakes, ActionGroupFlags.Gear, ActionGroupFlags.Light, ActionGroupFlags.RCS, ActionGroupFlags.SAS, ActionGroupFlags.Abort,
        ActionGroupFlags.Custom01, ActionGroupFlags.Custom02, ActionGroupFlags.Custom03, ActionGroupFlags.Custom04, ActionGroupFlags.Custom05,
        ActionGroupFlags.Custom06, ActionGroupFlags.Custom07, ActionGroupFlags.Custom08, ActionGroupFlags.Custom09, ActionGroupFlags.Custom10,
    };

    /// <summary>The group of custom number 1 to 10, or None.</summary>
    public static ActionGroupFlags Custom(int number) =>
        number is >= 1 and <= 10 ? All[6 + number] : ActionGroupFlags.None;

    /// <summary>The position of a single group in <see cref="All"/>, or -1.</summary>
    public static int IndexOf(ActionGroupFlags group)
    {
        for (var i = 0; i < All.Length; i++)
            if (All[i] == group)
                return i;
        return -1;
    }

    /// <summary>The label a head shows for a single group ("Custom 03").</summary>
    public static string Label(ActionGroupFlags group) =>
        group >= ActionGroupFlags.Custom01 && group <= ActionGroupFlags.Custom10
            ? Periapsis.Data.Localization.OwnText.Get("#PERI_ag_custom", group.ToString().Substring(6))
            : group switch
            {
                ActionGroupFlags.Stage => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_stage"),
                ActionGroupFlags.Gear => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_gear"),
                ActionGroupFlags.Light => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_light"),
                ActionGroupFlags.RCS => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_rcs"),
                ActionGroupFlags.SAS => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_sas"),
                ActionGroupFlags.Brakes => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_brakes"),
                ActionGroupFlags.Abort => Periapsis.Data.Localization.OwnText.Get("#PERI_ag_abort"),
                _ => group.ToString(),
            };

    /// <summary>The label list of a flag set ("Light, Custom 02"), or "None".</summary>
    public static string Labels(ActionGroupFlags flags)
    {
        if (flags == ActionGroupFlags.None)
            return Periapsis.Data.Localization.OwnText.Get("#PERI_ag_none");
        var sb = new StringBuilder();
        foreach (var g in All)
            if ((flags & g) != 0)
                sb.Append(sb.Length == 0 ? "" : ", ").Append(Label(g));
        return sb.ToString();
    }

    /// <summary>The original's text form: names joined by <c>", "</c> in enum order, or <c>None</c>.</summary>
    public static string Format(ActionGroupFlags flags)
    {
        if (flags == ActionGroupFlags.None)
            return "None";
        var sb = new StringBuilder();
        foreach (var g in All)
            if ((flags & g) != 0)
                sb.Append(sb.Length == 0 ? "" : ", ").Append(g.ToString());
        return sb.ToString();
    }

    /// <summary>
    /// Tolerant parse: tokens are order-free and separated by commas; an unknown token is counted in <paramref name="unknown"/> and
    /// dropped (the craft still loads). Returns true when every token was known.
    /// </summary>
    public static bool TryParse(string? text, out ActionGroupFlags flags, out int unknown)
    {
        flags = ActionGroupFlags.None;
        unknown = 0;
        if (string.IsNullOrWhiteSpace(text))
            return true;
        foreach (var raw in text.Split(','))
        {
            var token = raw.Trim();
            if (token.Length == 0 || string.Equals(token, "None", StringComparison.OrdinalIgnoreCase))
                continue;
            var found = false;
            foreach (var g in All)
            {
                if (string.Equals(g.ToString(), token, StringComparison.OrdinalIgnoreCase))
                {
                    flags |= g;
                    found = true;
                    break;
                }
            }
            if (!found)
                unknown++;
        }
        return unknown == 0;
    }

    /// <summary>Parse ignoring unknown tokens.</summary>
    public static ActionGroupFlags Parse(string? text)
    {
        TryParse(text, out var flags, out _);
        return flags;
    }
}
