// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Physics;

/// <summary>
/// Plan 454: a vessel that runs into a person outside. The person goes limp above the install's stumble speed (<see cref="EvaRagdoll.Settings.StumbleSpeed"/>,
/// plan 442) and is killed above <see cref="EvaMotion.CrashSpeedMetresPerSecond"/>, the same two numbers a fall or a landing is judged by. The speed is the
/// <b>relative</b> speed along the contact normal, so a person carried along by a vessel (no relative motion) or holding a ladder is never struck, and a person
/// standing on top of a vessel (it is below them) is not hit by it. Pure; the session owns who is who. The vessel's reaction is the ordinary two-body impulse with the
/// real masses, so a vessel of tonnes is barely slowed [H].
/// </summary>
public static class EvaVesselHit
{
    /// <summary>A contact whose normal points this far (cosine) up from the vessel to the person is the person standing or landing on the vessel, not being hit by it.</summary>
    public const double StandingOnCosine = 0.7;

    /// <summary>What a contact does to the person.</summary>
    public enum Outcome
    {
        /// <summary>Nothing: too slow, separating, or standing on the vessel.</summary>
        None,

        /// <summary>Thrown: limp, tumbling.</summary>
        Stumble,

        /// <summary>Killed.</summary>
        Fatal,
    }

    /// <summary>The relative speed (m/s) at which the vessel closes on the person along <paramref name="normalVesselToPerson"/> (unit); negative when they separate.</summary>
    public static double ClosingSpeed(Vec3 vesselVelocity, Vec3 personVelocity, Vec3 normalVesselToPerson) =>
        Vec3.Dot(vesselVelocity - personVelocity, normalVesselToPerson);

    /// <summary>Judges a contact. <paramref name="up"/> is the local outward direction (unit).</summary>
    public static Outcome Classify(Vec3 vesselVelocity, Vec3 personVelocity, Vec3 normalVesselToPerson, Vec3 up, EvaRagdoll.Settings settings)
    {
        if (Vec3.Dot(normalVesselToPerson, up) > StandingOnCosine)
            return Outcome.None;
        var closing = ClosingSpeed(vesselVelocity, personVelocity, normalVesselToPerson);
        if (closing > EvaMotion.CrashSpeedMetresPerSecond)
            return Outcome.Fatal;
        return EvaRagdoll.Triggers(closing, settings) ? Outcome.Stumble : Outcome.None;
    }

    /// <summary>
    /// The velocity changes of a vessel of <paramref name="vesselMassKg"/> and a person of <paramref name="personMassKg"/> that meet along
    /// <paramref name="normalVesselToPerson"/> (unit) closing at <paramref name="closing"/> m/s: an impulse with the restitution of a vessel-vessel contact.
    /// </summary>
    public static (Vec3 Vessel, Vec3 Person) Impulse(double vesselMassKg, double personMassKg, Vec3 normalVesselToPerson, double closing)
    {
        if (closing <= 0 || vesselMassKg <= 0 || personMassKg <= 0)
            return (Vec3.Zero, Vec3.Zero);
        var invSum = 1.0 / vesselMassKg + 1.0 / personMassKg;
        var impulse = (1.0 + VesselActivationRanges.Restitution) * closing / invSum;
        return (normalVesselToPerson * (-impulse / vesselMassKg), normalVesselToPerson * (impulse / personMassKg));
    }
}
