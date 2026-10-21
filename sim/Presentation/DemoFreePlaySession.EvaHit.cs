// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 454: a vessel that runs into a person outside throws them (stumble speed) or kills them (the fatal speed); see <see cref="EvaVesselHit"/>.</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>Persons other than the controlled one that a vessel has thrown and that are still in the air (drawn limp). Cleared when they come down.</summary>
    private readonly HashSet<int> _struckPersons = new();

    /// <summary>A person's strike found by a collision pass, applied after it (a death removes a vessel and shifts the indices).</summary>
    private readonly record struct PersonStrike(int Index, EvaVesselHit.Outcome Outcome, double Closing, PhysicsState State);

    /// <summary>Plan 454: the held (standing) person <paramref name="index"/> was thrown by a vessel and is still in the air, so the figure is drawn limp.</summary>
    public bool IsPersonThrown(int index) => _struckPersons.Contains(index);

    private void PrunePersonsThrown()
    {
        if (_struckPersons.Count == 0)
            return;
        _struckPersons.RemoveWhere(i => i <= PrimaryVesselIndex || i >= World.Vessels.Count || !_unpacked.ContainsKey(i));
    }

    /// <summary>
    /// A held (standing) person is touched by the controlled vessel: judge the contact. Above the stumble speed the vessel's reaction is the two-body impulse with the real masses
    /// (instead of the static piece's full bounce) and the person is queued to be thrown or killed; below it nothing changes (the person stays a static solid).
    /// <paramref name="velocityA"/> is the primary's velocity change, which points away from the person.
    /// </summary>
    private bool TryStrikeHeldPerson(int index, in WorldVessel entry, in PhysicsState vessel, in PhysicsState held, ref Vec3 positionA, ref Vec3 velocityA, List<PersonStrike> strikes)
    {
        if (entry.Kind != VesselKind.Eva || velocityA.SqrMagnitude < 1e-18)
            return false;
        var n = (velocityA * -1.0).Normalized;
        var outcome = EvaVesselHit.Classify(vessel.Velocity, held.Velocity, n, held.Position.Normalized, EvaRagdollSettings);
        if (outcome == EvaVesselHit.Outcome.None)
            return false;
        var closing = EvaVesselHit.ClosingSpeed(vessel.Velocity, held.Velocity, n);
        var tank = entry.Inventory?.IndexOf(EvaPropellantName) ?? -1;
        var personMass = EvaMotion.MassKg(tank >= 0 ? entry.Inventory!.Tanks[tank].Amount : 0.0);
        var vesselMass = vessel.Mass > 0 ? vessel.Mass : 1.0;
        var (dvVessel, dvPerson) = EvaVesselHit.Impulse(vesselMass, personMass, n, closing);
        // The person leaves the vessel's box by the push the static piece's collision would have given the vessel.
        var pushOut = n * positionA.Magnitude;
        positionA *= personMass / (vesselMass + personMass);
        velocityA = dvVessel;
        strikes.Add(new PersonStrike(index, outcome, closing,
            new PhysicsState(held.DominantBodyId, held.Position + pushOut, held.Velocity + dvPerson, held.UniversalTime, personMass)));
        return true;
    }

    /// <summary>Applies the strikes a pass found: a person above the fatal speed is lost, one above the stumble speed is let go of the ground and thrown. Highest index first.</summary>
    private void ApplyPersonStrikes(List<PersonStrike> strikes, BodyRecord body, HashSet<int> skip)
    {
        strikes.Sort((a, b) => b.Index.CompareTo(a.Index));
        var anyKilled = false;
        foreach (var strike in strikes)
        {
            if (strike.Index >= World.Vessels.Count)
                continue;
            var entry = World.Vessels[strike.Index];
            if (strike.Outcome == EvaVesselHit.Outcome.Fatal)
            {
                var name = entry.Vessel.Name ?? "";
                RecordCrewLoss(World.LoseAllCrew(strike.Index), name);
                RemoveVesselCore(strike.Index);
                PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, MessageTexts.LostTitle(name), $"{name} was run down at {strike.Closing:F1} m/s.");
                PersonsKilledByVessels++;
                anyKilled = true;
                continue;
            }
            World.SetLandedBodyFixed(strike.Index, null);
            World.ReplaceVessel(strike.Index, strike.State.ToRails(body.Mu, entry.Vessel.Name));
            _unpacked[strike.Index] = strike.State;
            _struckPersons.Add(strike.Index);
            skip.Add(strike.Index);
            PersonsThrownByVessels++;
        }

        if (anyKilled)
        {
            // A removal shifts the indices after it: the skip set is rebuilt from what is still unpacked.
            skip.Clear();
            foreach (var key in _unpacked.Keys)
                skip.Add(key);
        }
    }

    /// <summary>Plan 454: how many other persons a vessel has thrown, and killed, since the session started (for the harness and tests).</summary>
    public int PersonsThrownByVessels { get; private set; }

    /// <summary>See <see cref="PersonsThrownByVessels"/>.</summary>
    public int PersonsKilledByVessels { get; private set; }

    /// <summary>
    /// The controlled person was struck by unpacked vessel <paramref name="vessel"/> (<paramref name="velocityA"/> is the person's velocity change, pointing away from it): above the
    /// stumble speed they go limp, above the fatal speed they are killed. A person on a ladder never gets here (no contact is computed for them).
    /// </summary>
    private void StrikeControlledPerson(in PhysicsState person, in PhysicsState vessel, Vec3 velocityA, BodyRecord body)
    {
        if (PrimaryKind != VesselKind.Eva || EvaHeld || _evaRagdoll.Limp || velocityA.SqrMagnitude < 1e-18)
            return;
        var n = velocityA.Normalized; // from the vessel to the person
        var outcome = EvaVesselHit.Classify(vessel.Velocity, person.Velocity, n, person.Position.Normalized, EvaRagdollSettings);
        if (outcome == EvaVesselHit.Outcome.None)
            return;
        var closing = EvaVesselHit.ClosingSpeed(vessel.Velocity, person.Velocity, n);
        if (outcome == EvaVesselHit.Outcome.Fatal)
        {
            _lastImpact = (UniversalTime, closing, Array.Empty<ImpactDestroyedEntry>(), "run down");
            IsCrashed = true;
            IsLanded = false;
            _evaOnGround = false;
            return;
        }
        var theta = body.RotationAngleAt(person.UniversalTime);
        var after = BodyFixedFrame.FromInertial(person.Velocity + velocityA - BodyFixedFrame.SurfaceVelocity(person.Position, body.RotationPeriod), theta);
        var posBf = BodyFixedFrame.FromInertial(person.Position, theta);
        EvaStruck(closing, after, posBf, EffectiveAttitude.Rotate(Vec3.UnitZ), EvaRagdollSettings.StumbleSpeed);
    }
}
