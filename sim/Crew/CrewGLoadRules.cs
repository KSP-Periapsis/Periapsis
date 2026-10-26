// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Physics;

namespace Periapsis.Sim.Crew;

/// <summary>One person's g-load state: what <c>gExperienced</c> and <c>outDueToG</c> of the save hold, plus the time left unconscious (session state, not saved).</summary>
/// <param name="GExperienced">The accumulated g load (0 to the loss threshold).</param>
/// <param name="Unconscious">True while the person is out (the save's <c>outDueToG</c>).</param>
/// <param name="UnconsciousSeconds">Seconds the person is still to stay out once the load has eased.</param>
public readonly record struct CrewGState(double GExperienced, bool Unconscious, double UnconsciousSeconds);

/// <summary>What happened to a person in one step of <see cref="CrewGLoadRules.Step"/>.</summary>
public enum CrewGEvent
{
    None,

    /// <summary>The load passed the warning threshold (vision greying).</summary>
    Warned,

    /// <summary>The load passed the loss threshold: the person passed out.</summary>
    Lost,

    /// <summary>The person came round.</summary>
    Woke,
}

/// <summary>
/// Plan 668: g blackout. The install gives the keys (<see cref="KerbalGSettings"/>, <c>Physics.cfg</c>) and the save's two fields, but not the formula that joins them, so the formula is
/// ours, <c>[H]</c>, built so that every key has the effect its own comment states and the numbers fall in a plausible range:
/// <list type="bullet">
/// <item>Each second the load changes by <c>min(g, Clamp)^Power - Offset</c> (with g divided by the person's endurance first). The break-even is <c>Offset^(1/Power)</c> = 5.5 g: below it the load drains, above it it builds. [H]</item>
/// <item>A negative change is shaped by the decay power: <c>-Offset * (|change| / Offset)^DecayPower</c>, so recovery is fast at rest (about 900 a second at 0 g) and slows as the load nears the break-even. [H]</item>
/// <item>The load is clamped to the loss threshold (the key says so). At the loss threshold the person passes out for the base time, plus a time that builds while the change stays positive
/// (<c>change * LossTimeMultiplier</c> a second, at most <c>LossMaxTimeIncrement</c>). They wake when that time has run out and the load is below the threshold again. [H]</item>
/// <item>Endurance (what the original's part window calls "Endurance") is the trait's <c>GeeForceTolerance</c> modifier times the difficulty's tolerance multiplier times the personal
/// factor: courage scales the thresholds' share up to <c>BraveMultiplier</c> and a badass takes <c>BadassMultiplier</c>. [H] for how the two multiply in.</item>
/// </list>
/// With the figures of the install: a person at 10 g passes out after about 7 s; at the clamp (20 g) in under half a second; at 6 g in about 2.5 minutes.
/// </summary>
public static class CrewGLoadRules
{
    /// <summary>The endurance of a person: the trait's modifier (1 with none), the difficulty's multiplier, courage and badass factors.</summary>
    public static double Endurance(KerbalGSettings s, double traitModifier, double toleranceMultiplier, double courage, bool badass)
    {
        var brave = 1.0 + (s.BraveMultiplier - 1.0) * System.Math.Clamp(courage, 0.0, 1.0);
        return System.Math.Max(1e-6, traitModifier * toleranceMultiplier * brave * (badass ? s.BadassMultiplier : 1.0));
    }

    /// <summary>The g a person can sustain for ever: the break-even of the formula times their endurance.</summary>
    public static double MaxSustainableG(KerbalGSettings s, double endurance) => System.Math.Pow(s.Offset, 1.0 / s.Power) * endurance;

    /// <summary>The change of the load per second at <paramref name="g"/> for a person of <paramref name="endurance"/>.</summary>
    public static double Increment(KerbalGSettings s, double g, double endurance)
    {
        var effective = System.Math.Min(System.Math.Max(g, 0.0), s.Clamp) / endurance;
        var change = System.Math.Pow(effective, s.Power) - s.Offset;
        if (change >= 0.0)
            return change;
        return -s.Offset * System.Math.Pow(-change / s.Offset, s.DecayPower);
    }

    /// <summary>One step of <paramref name="dt"/> seconds at <paramref name="g"/>.</summary>
    public static (CrewGState State, CrewGEvent Event) Step(KerbalGSettings s, CrewGState state, double g, double endurance, double dt)
    {
        if (dt <= 0.0)
            return (state, CrewGEvent.None);
        var inc = Increment(s, g, endurance);
        var load = System.Math.Max(0.0, state.GExperienced + inc * dt);
        if (s.ClampGExperienced)
            load = System.Math.Min(load, s.LossThreshold);
        if (!state.Unconscious)
        {
            if (load >= s.LossThreshold)
                return (new CrewGState(load, true, s.LossBaseSeconds), CrewGEvent.Lost);
            var warned = load >= s.WarnThreshold && state.GExperienced < s.WarnThreshold;
            return (new CrewGState(load, false, 0.0), warned ? CrewGEvent.Warned : CrewGEvent.None);
        }
        var seconds = state.UnconsciousSeconds + System.Math.Min(System.Math.Max(inc, 0.0) * s.LossTimeMultiplier, s.LossMaxTimeIncrement) * dt - dt;
        if (seconds <= 0.0 && load < s.LossThreshold)
            return (new CrewGState(load, false, 0.0), CrewGEvent.Woke);
        return (new CrewGState(load, true, System.Math.Max(0.0, seconds)), CrewGEvent.None);
    }

    /// <summary>The vision cue, 0 (clear) to 1 (out): the load's share between the warning and the loss threshold; 1 while unconscious.</summary>
    public static double Dimming(KerbalGSettings s, CrewGState state)
    {
        if (state.Unconscious)
            return 1.0;
        return System.Math.Clamp((state.GExperienced - s.WarnThreshold) / System.Math.Max(1e-9, s.LossThreshold - s.WarnThreshold), 0.0, 1.0);
    }
}
