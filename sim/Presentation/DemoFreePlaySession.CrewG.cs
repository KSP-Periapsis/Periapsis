// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Data.Physics;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Time;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 668: g blackout. With the difficulty's <c>GKerbalLimits</c> on, each person aboard the controlled vessel accumulates a g load from <see cref="CrewGLoad"/> (<see cref="CrewGLoadRules"/>),
/// warns, passes out and comes round. The load and the passed-out flag are the save's own <c>gExperienced</c> and <c>outDueToG</c>. While every person aboard is out the craft has no pilot: a probe
/// core with charge still flies it, otherwise control is lost (<see cref="HasControlAuthority"/>).
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The save's key of the accumulated load.</summary>
    public const string GExperiencedKey = "gExperienced";

    /// <summary>The save's key of the passed-out flag.</summary>
    public const string OutDueToGKey = "outDueToG";

    /// <summary>The HUD text while the crew are out and nothing else can fly the craft.</summary>
    public static string CrewUnconsciousNoControlMessage => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_crew_out_no_control");

    private readonly Dictionary<string, CrewGState> _crewG = new(StringComparer.Ordinal);
    private readonly Dictionary<string, double> _crewGWritten = new(StringComparer.Ordinal);
    private double _crewGLastWriteUt = double.NaN;

    /// <summary>A test or harness hook: when set, the g the crew feel instead of <see cref="CrewGLoad"/> (null reads the flight).</summary>
    public double? CrewGLoadOverride { get; set; }

    /// <summary>True when this game lets g affect crew (the difficulty option).</summary>
    public bool CrewGLimitsEnabled => _difficulty.GKerbalLimits;

    private KerbalGSettings KerbalG => _physicsConfig?.KerbalG ?? new KerbalGSettings();

    /// <summary>The state of a person: from this session, else from the save's pairs, else clear.</summary>
    public CrewGState CrewGStateOf(string name)
    {
        if (_crewG.TryGetValue(name, out var known))
            return known;
        if (Roster.Find(name) is { } member)
        {
            var load = member.PairNumber(GExperiencedKey) ?? 0.0;
            var out_ = member.PairFlag(OutDueToGKey) == true;
            return new CrewGState(load, out_, out_ ? KerbalG.LossBaseSeconds : 0.0);
        }
        return default;
    }

    /// <summary>True while <paramref name="name"/> is passed out from g.</summary>
    public bool IsCrewUnconscious(string name) => CrewGLimitsEnabled && CrewGStateOf(name).Unconscious;

    /// <summary>The endurance of a person (trait modifier, difficulty multiplier, courage, badass): <c>1</c> is the base tolerance.</summary>
    public double CrewEndurance(CrewMember member)
    {
        var level = ExperienceOf(member).Level;
        if (member.Role == CrewRole.Tourist)
            level = System.Math.Max(level, 1); // [H] a tourist has no levels; the file's five equal values apply from the first
        var modifier = CrewTraits.Modifier(CrewTraitCatalogue, member.Role, CrewTraits.GeeForceTolerance, level);
        return CrewGLoadRules.Endurance(KerbalG, modifier, _difficulty.KerbalGToleranceMultiplier, member.Courage ?? 0.0, member.IsBadass);
    }

    /// <summary>The g a person can sustain for ever (the part window's "Max Sustainable G" of the original, here per person).</summary>
    public double CrewMaxSustainableG(CrewMember member) => CrewGLoadRules.MaxSustainableG(KerbalG, CrewEndurance(member));

    private IEnumerable<string> AboardPrimary()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].Kind == VesselKind.Eva || World.Vessels[PrimaryVesselIndex].Crew is not { Count: > 0 } crew)
            return Array.Empty<string>();
        return crew.Values.SelectMany(n => n).Distinct(StringComparer.Ordinal);
    }

    /// <summary>The vision cue of the controlled vessel's crew: 0 clear to 1 out, the worst of the people aboard (0 with the option off).</summary>
    public double CrewDimming
    {
        get
        {
            if (!CrewGLimitsEnabled)
                return 0.0;
            var worst = 0.0;
            foreach (var name in AboardPrimary())
                worst = System.Math.Max(worst, CrewGLoadRules.Dimming(KerbalG, CrewGStateOf(name)));
            return worst;
        }
    }

    /// <summary>Plan 671: the lowest sustainable g among the people aboard the controlled vessel; 0 with the option off or nobody aboard.</summary>
    public double CrewLowestSustainableG
    {
        get
        {
            if (!CrewGLimitsEnabled)
                return 0.0;
            var lowest = 0.0;
            foreach (var name in AboardPrimary())
            {
                if (Roster.Find(name) is not { } member)
                    continue;
                var g = CrewMaxSustainableG(member);
                if (lowest <= 0.0 || g < lowest)
                    lowest = g;
            }
            return lowest;
        }
    }

    /// <summary>True when the option is on and every person aboard the controlled vessel is out (and somebody is aboard).</summary>
    public bool CrewAllUnconscious
    {
        get
        {
            if (!CrewGLimitsEnabled)
                return false;
            var any = false;
            foreach (var name in AboardPrimary())
            {
                any = true;
                if (!CrewGStateOf(name).Unconscious)
                    return false;
            }
            return any;
        }
    }

    private void TickCrewG(double deltaTime, double warpRate)
    {
        if (!CrewGLimitsEnabled)
        {
            if (_crewG.Count > 0)
            {
                // The option was switched off: everybody comes round.
                _crewG.Clear();
                _crewGWritten.Clear();
            }
            return;
        }
        var g = warpRate > TimeWarp.PhysicsMaxRate ? 0.0 : CrewGLoadOverride ?? CrewGLoad;
        var settings = KerbalG;
        foreach (var name in AboardPrimary().ToList())
        {
            if (Roster.Find(name) is not { } member)
                continue;
            var before = CrewGStateOf(name);
            var (after, ev) = CrewGLoadRules.Step(settings, before, g, CrewEndurance(member), deltaTime);
            _crewG[name] = after;
            switch (ev)
            {
                case CrewGEvent.Warned:
                    PostMessage(MessageCategory.Crew, MessageSeverity.Warning, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_grey", name), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_grey_text", name));
                    break;
                case CrewGEvent.Lost:
                    PostMessage(MessageCategory.Crew, MessageSeverity.Critical, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_lost", name), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_lost_text", name), toast: true);
                    break;
                case CrewGEvent.Woke:
                    PostMessage(MessageCategory.Crew, MessageSeverity.Good, Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_woke", name), Periapsis.Data.Localization.OwnText.Get("#PERI_msg_g_woke_text", name), toast: true);
                    break;
            }
            var flagChanged = before.Unconscious != after.Unconscious;
            var ut = World.UniversalTime;
            if (flagChanged || double.IsNaN(_crewGLastWriteUt) || System.Math.Abs(ut - _crewGLastWriteUt) >= 1.0)
                WriteCrewG(name, after, force: flagChanged);
        }
        if (double.IsNaN(_crewGLastWriteUt) || System.Math.Abs(World.UniversalTime - _crewGLastWriteUt) >= 1.0)
            _crewGLastWriteUt = World.UniversalTime;
    }

    /// <summary>Writes the person's load and flag into the roster's pairs (what a save carries) when they differ from what is there.</summary>
    private void WriteCrewG(string name, CrewGState state, bool force)
    {
        var rounded = System.Math.Round(state.GExperienced, 1);
        if (!force && !_crewGWritten.ContainsKey(name) && rounded < 1.0)
            return; // nothing worth saving yet: keep the person's entry as it was
        if (!force && _crewGWritten.TryGetValue(name, out var last) && System.Math.Abs(last - rounded) < 1.0)
            return;
        _crewGWritten[name] = rounded;
        World.Roster.Update(name, m => m
            .WithPair(GExperiencedKey, rounded.ToString("0.#", CultureInfo.InvariantCulture))
            .WithPair(OutDueToGKey, state.Unconscious ? "True" : "False"));
    }

    private bool HasConsciousCrew(WorldVessel entry)
    {
        if (entry.Crew is not { Count: > 0 } crew)
            return false;
        foreach (var seated in crew.Values)
        {
            foreach (var name in seated)
            {
                if (!IsCrewUnconscious(name))
                    return true;
            }
        }
        return false;
    }

    /// <summary>Whether the primary has a probe core (a <c>ModuleCommand</c> that needs no crew) that is not hibernating; true when no part data tells.</summary>
    private bool PrimaryHasProbeCore(WorldVessel entry)
    {
        if (entry.AssemblyParts is not { } parts || _partCatalogueByName is null)
            return true;
        foreach (var part in parts)
        {
            if (part.PartName is { } name && _partCatalogueByName.TryGetValue(name, out var def)
                && CommandModuleData.MinimumCrew(def) == 0 && !IsHibernating(entry, part))
                return true;
        }
        return false;
    }
}
