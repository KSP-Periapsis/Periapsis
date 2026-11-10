// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Txt = Periapsis.Data.Localization.OwnText;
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
    /// <summary>
    /// Plan 462: persons other than the controlled one that are limp (thrown by a vessel, or landed hard), each with its ragdoll state (plan 442's rest clock and spin).
    /// Only these cost a step of their own; a standing person is held and an airborne one is a plain piece. Left when they stand up.
    /// </summary>
    private readonly Dictionary<int, EvaRagdoll.State> _limpPersons = new();

    /// <summary>A person's strike found by a collision pass, applied after it (a death removes a vessel and shifts the indices).</summary>
    private readonly record struct PersonStrike(int Index, EvaVesselHit.Outcome Outcome, double Closing, PhysicsState State);

    /// <summary>Plan 454/462: person <paramref name="index"/> (not the controlled one) is limp: thrown or fallen hard, tumbling or lying until they stand up.</summary>
    public bool IsPersonThrown(int index) => _limpPersons.ContainsKey(index);

    private void PrunePersonsThrown()
    {
        if (_limpPersons.Count == 0)
            return;
        List<int>? gone = null;
        foreach (var i in _limpPersons.Keys)
            if (i <= PrimaryVesselIndex || i >= World.Vessels.Count || !_unpacked.ContainsKey(i))
                (gone ??= new List<int>()).Add(i);
        if (gone is not null)
            foreach (var i in gone)
                _limpPersons.Remove(i);
    }

    /// <summary>
    /// Plan 462: one bubble step for the limp person <paramref name="index"/>: plan 442's ragdoll (gravity, bounce and friction on the ground under them, the spin) in the
    /// body-fixed frame, in sub-steps. When they have lain at rest for the recover time they stand up and are held on the spot as an idle person is (<paramref name="recovered"/>).
    /// </summary>
    private PhysicsState StepLimpPerson(int index, PhysicsState phys, BodyRecord body, double deltaTime, out bool recovered)
    {
        recovered = false;
        var settings = EvaRagdollSettings;
        var probe = _evaGroundProbeOverride ?? EvaContactProbe(body);
        var probeReach = 2.0 + EvaMotion.RadiusMetres + 0.3;
        var state = _limpPersons[index];
        var attitude = World.Vessels[index].Attitude ?? Quat.Identity;
        var remaining = deltaTime;
        while (remaining > 1e-12)
        {
            var dt = remaining < PhysicsMaxStep ? remaining : PhysicsMaxStep;
            remaining -= dt;
            var theta0 = body.RotationAngleAt(phys.UniversalTime);
            var theta1 = body.RotationAngleAt(phys.UniversalTime + dt);
            var posBf = BodyFixedFrame.FromInertial(phys.Position, theta0);
            var up = posBf.Normalized;
            var velBf = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta0);
            var attBf = (Quat.FromAxisAngle(Vec3.UnitZ, -theta0) * attitude).Normalized;
            var grounded = probe.TryCast(posBf + up * 2.0, up * -1, probeReach, out var hit);
            var gravity = up * -(body.Mu / posBf.SqrMagnitude);
            var step = EvaRagdoll.Advance(state, posBf, velBf, attBf, gravity, grounded ? hit.Point : null, grounded ? hit.Normal : null, dt, settings);
            var position = BodyFixedFrame.ToInertial(step.Position, theta1);
            var velocity = BodyFixedFrame.ToInertial(step.Velocity, theta1) + BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
            phys = new PhysicsState(body.Id, position, velocity, phys.UniversalTime + dt, phys.Mass);
            attitude = (Quat.FromAxisAngle(Vec3.UnitZ, theta1) * step.Attitude).Normalized;
            state = step.State;
            if (step.Recovered)
            {
                // Stands where they lay, facing along their own facing, and is held like an idle person: the body-fixed point and the body-fixed standing attitude.
                var upEnd = step.Position.Normalized;
                var standingBf = FacingAttitude(upEnd, step.Attitude.Rotate(Vec3.UnitZ));
                World.SetLandedBodyFixed(index, step.Position);
                _heldAttitudeBodyFixed[index] = standingBf;
                World.SetAttitude(index, (Quat.FromAxisAngle(Vec3.UnitZ, theta1) * standingBf).Normalized);
                World.ReplaceVessel(index, phys.ToRails(body.Mu, World.Vessels[index].Vessel.Name));
                _unpacked.Remove(index);
                _limpPersons.Remove(index);
                recovered = true;
                return phys;
            }
        }
        _limpPersons[index] = state;
        World.SetAttitude(index, attitude);
        return phys;
    }

    /// <summary>
    /// Plan 462: an unpacked person (not the controlled one) came down on the ground at the state <paramref name="phys"/>: a landing above the stumble speed
    /// (times <see cref="EvaLandingStumbleFactor"/>) and under the fatal speed starts the ragdoll instead of holding them. Returns whether it did.
    /// </summary>
    private bool TryBeginLimpOnLanding(int index, in PhysicsState phys, BodyRecord body)
    {
        var entry = World.Vessels[index];
        if (entry.Kind != VesselKind.Eva || _limpPersons.ContainsKey(index))
            return false;
        var theta = body.RotationAngleAt(phys.UniversalTime);
        var posBf = BodyFixedFrame.FromInertial(phys.Position, theta);
        var up = posBf.Normalized;
        var velBf = BodyFixedFrame.FromInertial(phys.Velocity - BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod), theta);
        var closing = -Vec3.Dot(velBf, up);
        if (closing > EvaMotion.CrashSpeedMetresPerSecond || closing <= EvaRagdollSettings.StumbleSpeed * EvaLandingStumbleFactor)
            return false;
        var attBf = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * (entry.Attitude ?? Quat.Identity)).Normalized;
        _limpPersons[index] = EvaRagdoll.Begin(velBf, up, attBf.Rotate(Vec3.UnitZ));
        return true;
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
                PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, MessageTexts.LostTitle(name), Txt.Get("#PERI_eva_run_down_msg", name, strike.Closing.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)));
                PersonsKilledByVessels++;
                anyKilled = true;
                continue;
            }
            World.SetLandedBodyFixed(strike.Index, null);
            World.ReplaceVessel(strike.Index, strike.State.ToRails(body.Mu, entry.Vessel.Name));
            _unpacked[strike.Index] = strike.State;
            var theta = body.RotationAngleAt(strike.State.UniversalTime);
            var strikePos = BodyFixedFrame.FromInertial(strike.State.Position, theta);
            var strikeVel = BodyFixedFrame.FromInertial(strike.State.Velocity - BodyFixedFrame.SurfaceVelocity(strike.State.Position, body.RotationPeriod), theta);
            var facing = (Quat.FromAxisAngle(Vec3.UnitZ, -theta) * (entry.Attitude ?? Quat.Identity)).Rotate(Vec3.UnitZ);
            _limpPersons[strike.Index] = EvaRagdoll.Begin(strikeVel, strikePos.Normalized, facing);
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
            _lastImpact = (UniversalTime, closing, Array.Empty<ImpactDestroyedEntry>(), Txt.Get("#PERI_eva_run_down"));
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
