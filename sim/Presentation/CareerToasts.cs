// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Messages;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>One short on-screen line for a career event (plan 427): the head shows <see cref="Text"/> as a toast in the colour of <see cref="Severity"/> (good, warning or critical).</summary>
public readonly record struct CareerToast(MessageSeverity Severity, string Text);

/// <summary>
/// Which messages of the log (plan 364) are also shown as a toast, and how (plan 427, career step 13). A reward or a penalty reaches the player twice: in the message window and, for a moment, on the
/// screen wherever they are (the space centre, the editor, the flight), so a contract paid in the flight or funds charged at launch are not missed. The toast is the message's title and the first line
/// of its body; the severity gives the colour.
/// </summary>
public static class CareerToasts
{
    /// <summary>Longest a toast line is before it is cut, characters.</summary>
    public const int MaxLength = 110;

    /// <summary>
    /// True when a message is shown as a toast. Contract messages always are; a science message is when it is good news (points gained, a technology researched, a part bought) in a game with science;
    /// anything else only when the post asked for it (<paramref name="requested"/>: funds recovered, the launch charge, a reputation penalty).
    /// </summary>
    public static bool Qualifies(string? mode, MessageCategory category, MessageSeverity severity, bool requested)
    {
        // Plan 648: an experiment's "recorded" notice is the only sign of a run (no dialog), so a science post that asks for a toast gets one in sandbox too.
        if (!GameModeRules.HasFunds(mode) && !GameModeRules.HasScience(mode) && !GameModeRules.HasReputation(mode))
            return requested && category == MessageCategory.Science;
        return requested || category == MessageCategory.Contract || (category == MessageCategory.Science && severity == MessageSeverity.Good);
    }

    /// <summary>The toast for a message: the title, then the body's first line after a dash, cut to <see cref="MaxLength"/>.</summary>
    public static CareerToast Make(MessageSeverity severity, string title, string body)
    {
        var line = body;
        var cut = line.IndexOf('\n');
        if (cut >= 0)
            line = line.Substring(0, cut);
        line = line.Trim();
        var text = string.IsNullOrEmpty(line) ? title : title + " - " + line;
        if (text.Length > MaxLength)
            text = text.Substring(0, MaxLength - 3).TrimEnd() + "...";
        return new CareerToast(severity, text);
    }
}
