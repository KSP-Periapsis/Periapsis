// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>What the crew tool shows.</summary>
public enum CrewPanelMode
{
    /// <summary>A craft with nobody aboard (or no controlled vessel).</summary>
    NoCrew = 0,

    /// <summary>A craft with people aboard: a row each, with an EVA button.</summary>
    Aboard = 1,

    /// <summary>A person outside is controlled: who, and how they move.</summary>
    Outside = 2,
}

/// <summary>One person aboard: their name and role ("" when the roster does not know them).</summary>
public readonly record struct CrewPanelRow(string Name, string Role, string Level = "");

/// <summary>
/// The crew tool's content (plan 285; the texts and the rule the Unity tool held inline, now shared): the header, the hint line, the rows, the rail badge and a
/// signature that changes when the rows must be rebuilt.
/// </summary>
/// <param name="Mode">Which of the three states.</param>
/// <param name="Header">The header line.</param>
/// <param name="Hint">Outside: how the person moves; empty otherwise.</param>
/// <param name="Rows">Aboard: one row per person, in seat order.</param>
/// <param name="Badge">The rail button's small text: the first name of the person outside, or "N crew" aboard.</param>
/// <param name="Signature">Equal for two states that draw the same.</param>
/// <param name="Details">Outside (plan 395): who the person is and what they wear, one line each; empty otherwise.</param>
public sealed record CrewPanelModel(CrewPanelMode Mode, string Header, string Hint, IReadOnlyList<CrewPanelRow> Rows, string Badge, string Signature, string Details = "")
{
    /// <summary>
    /// Plan 395: the lines that say who a person is, from what the roster stores: the trait, courage and stupidity as percentages, whether they are a veteran or
    /// badass. A save that stores none of them gives the trait alone.
    /// </summary>
    public static IReadOnlyList<string> TraitLines(Crew.CrewMember? member, string? levelText = null)
    {
        var lines = new List<string> { Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_trait", member is null ? Periapsis.Data.Localization.OwnText.Get("#PERI_ed_crew") : Crew.CrewTraits.RoleWord(member.Role)) };
        if (!string.IsNullOrEmpty(levelText))
            lines.Add(levelText!);
        if (member?.Courage is { } courage)
            lines.Add(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_courage", Percent(courage)));
        if (member?.Stupidity is { } stupidity)
            lines.Add(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_stupidity", Percent(stupidity)));
        if (member is { IsVeteran: true })
            lines.Add(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_veteran"));
        if (member is { IsBadass: true })
            lines.Add(Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_badass"));
        return lines;
    }

    private static string Percent(double fraction) =>
        System.Math.Round(fraction * 100.0, System.MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) + " %";

    /// <summary>Builds the model from the session.</summary>
    /// <param name="session">The session.</param>
    /// <param name="goOutsideKeyName">The display name of the go-outside key, for the header (the head knows its bindings).</param>
    public static CrewPanelModel Build(DemoFreePlaySession session, string goOutsideKeyName)
    {
        if (session.PrimaryKind == VesselKind.Eva)
        {
            var name = OutsideName(session);
            var space = name.IndexOf(' ');
            var first = space > 0 ? name.Substring(0, space) : name;
            return new CrewPanelModel(
                CrewPanelMode.Outside,
                Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_outside", name),
                Periapsis.Data.Localization.OwnText.Get(session.EvaOnGround ? "#PERI_l4_cr_ground" : "#PERI_l4_cr_jetpack"),
                new List<CrewPanelRow>(),
                first,
                "eva|" + name + "|" + session.EvaOnGround.ToString() + "|" + session.EvaHelmetOn + "|" + session.EvaLampOn,
                string.Join("\n", TraitLines(session.EvaPersonMember, session.EvaPersonMember is { } person ? session.LevelText(person) : null)) + "\n" + Periapsis.Data.Localization.OwnText.Get(session.EvaHelmetOn ? "#PERI_l4_cr_helmet_on" : "#PERI_l4_cr_helmet_off") + "\n" + Periapsis.Data.Localization.OwnText.Get(session.EvaLampOn ? "#PERI_l4_cr_lamp_on" : "#PERI_l4_cr_lamp_off"));
        }

        var rows = new List<CrewPanelRow>();
        var signature = new StringBuilder("aboard|");
        foreach (var names in session.PrimaryCrew.Values)
        {
            foreach (var crewName in names)
            {
                var member = session.Roster.Find(crewName);
                rows.Add(new CrewPanelRow(crewName, member is null ? "" : Crew.CrewTraits.RoleWord(member.Role), member is null ? "" : session.ExperienceOf(member).Stars));
                signature.Append(crewName).Append('|');
            }
        }
        if (rows.Count == 0)
            return new CrewPanelModel(CrewPanelMode.NoCrew, Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_no_crew"), "", rows, "", "none");
        return new CrewPanelModel(
            CrewPanelMode.Aboard,
            Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_first_out", goOutsideKeyName),
            "",
            rows,
            Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cr_n_crew", rows.Count.ToString(CultureInfo.InvariantCulture)),
            signature.ToString());
    }

    private static string OutsideName(DemoFreePlaySession session)
    {
        if (session.World.Vessels.Count == 0)
            return "?";
        if (session.World.Vessels[DemoFreePlaySession.PrimaryVesselIndex].Crew is { } crew)
        {
            foreach (var names in crew.Values)
            {
                if (names.Count > 0)
                    return names[0];
            }
        }
        return "?";
    }
}
