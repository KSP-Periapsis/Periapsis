// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 729 phase 1: a ground crash breaks the craft apart. Every verdict of the impact cascade removes the destroyed parts (one explosion for each, capped), the joints
/// the stop overloads break (<see cref="ImpactJointLoad"/>), and every surviving piece leaves with the velocity it had (the craft's plus omega x r), rebounding a little if
/// it is on the ground, and comes down through the debris path of plan 067. A piece nobody can fly is removed again a while after it comes to rest, or after a hard limit.
/// Nothing here runs in normal flight, staging, docking or robotics: only an impact reaches it.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    // ---- constants: every value is [H], owner-delegated (plan 729, owner 2026-10-28): they only need to feel right ----------------------------------------

    /// <summary>[H] A piece on the ground at the crash rebounds with this share of its closing speed (the restitution of the plan: 0.2).</summary>
    public const double CrashRestitution = 0.2;

    /// <summary>[H] The fastest a piece is thrown up by the rebound (m/s), so a 150 m/s crash does not fire pieces into the sky.</summary>
    public const double CrashMaxReboundMetresPerSecond = 12.0;

    /// <summary>[H] Coulomb friction of a piece against the ground (the plan's 0.6): the sliding speed it loses in the crash is this times the impulse it takes along the normal.</summary>
    public const double CrashFriction = 0.6;

    /// <summary>[H] A piece whose lowest point is within this height (m) of the ground at the crash counts as touching it.</summary>
    public const double CrashTouchMarginMetres = 0.75;

    /// <summary>[H] A piece is lifted this far (m) above its resting height at the crash, so it does not land again in the same step.</summary>
    public const double CrashPieceLiftMetres = 0.05;

    /// <summary>[H] The most pieces one crash keeps (the largest by mass); the rest are removed with an effect.</summary>
    public const int MaxPiecesPerCrash = 24;

    /// <summary>[H] A piece lighter than this (kg) is removed at the crash with an effect instead of becoming a vessel.</summary>
    public const double MinPieceMassKg = 5.0;

    /// <summary>[H] A piece under this mass (kg) is removed as soon as it is at rest.</summary>
    public const double SmallPieceMassKg = 10.0;

    /// <summary>[H] A piece nobody can fly is removed this long (s) after it comes to rest.</summary>
    public const double CrashPieceRestSeconds = 20.0;

    /// <summary>[H] A piece nobody can fly is removed this long (s) after the crash at the latest.</summary>
    public const double CrashPieceHardLimitSeconds = 60.0;

    /// <summary>[H] The most crash pieces still flying (not at rest) at once; the oldest beyond this are put down where they are.</summary>
    public const int MaxAwakeCrashPieces = 32;

    /// <summary>[H] The most separate explosions one crash draws; the rest of its destroyed parts join the nearest.</summary>
    public const int MaxCrashExplosions = 8;

    /// <summary>Pieces the crash path has removed again (despawned at rest, past the hard limit, or deleted at the crash) since the session started.</summary>
    public int CrashPiecesDespawnedCount { get; private set; }

    private sealed class CrashPiece
    {
        public double Born;
        public double? RestSince;
    }

    /// <summary>The vessels made by a crash that nobody flies, by index (shifted with the vessels, see <see cref="RemapCrashPieces"/>).</summary>
    private readonly Dictionary<int, CrashPiece> _crashPieces = new();

    /// <summary>Plan 729 (harness): how long the last impact's whole breakup took (joint walk, split, pieces' launch), ms; 0 before any.</summary>
    public double LastBreakupMilliseconds { get; private set; }

    /// <summary>Plan 729 (harness and tests): how many impacts have gone through the breakup path.</summary>
    public int BreakupCount { get; private set; }

    /// <summary>How many crash pieces are tracked now (tests and the harness).</summary>
    public int CrashPieceCount => _crashPieces.Count;

    /// <summary>
    /// Records the speed of a touchdown that broke nothing, so a landing can be read back. A crash's own record (parts destroyed) is kept for a minute: the survivors
    /// settling on the ground afterwards are touchdowns too and used to wipe it.
    /// </summary>
    private void NoteTouchdownSpeed(double speed)
    {
        if (_lastImpact is { } last && last.Destroyed.Count > 0 && UniversalTime - last.Time < 60.0)
            return;
        _lastImpact = (UniversalTime, speed, Array.Empty<ImpactDestroyedEntry>(), FormatImpactMessage(Array.Empty<ImpactDestroyedEntry>()));
    }

    private Dictionary<string, double>? _breakingForceByPartName;

    private double? BreakingForceKilonewtons(string partName)
    {
        if (_breakingForceByPartName is null)
        {
            var map = new Dictionary<string, double>(StringComparer.Ordinal);
            if (_partCatalogueByName is not null)
                foreach (var kv in _partCatalogueByName)
                    if (PartJointLimits.ReadForce(kv.Value) is { } force)
                        map[kv.Key] = force;
            _breakingForceByPartName = map;
        }
        return _breakingForceByPartName.TryGetValue(partName, out var v) ? v : null;
    }

    private HashSet<string>? CommandPartIdsOf(IReadOnlyList<CraftAssemblyPart> parts)
    {
        if (_partCatalogueByName is null || !CatalogueModelsCommandParts())
            return null;
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var part in parts)
            if (part.PartName is { } name && _partCatalogueByName.TryGetValue(name, out var def) && CommandModuleData.HasCommandModule(def))
                ids.Add(part.PartInstanceId);
        return ids;
    }

    /// <summary>
    /// One explosion per destroyed part at the part's own place (the part's mass and the propellant its tanks hold), at most <see cref="MaxCrashExplosions"/>: the heaviest ones stand,
    /// the rest of the parts join the nearest of them, so a 600-part crash is a few big fireballs, not 600.
    /// </summary>
    private void RecordPartDestructions(
        int index, Vec3 centreOfMassInertial, Quat attitude, IReadOnlyList<CraftAssemblyPart> parts, HashSet<string> destroyed, ResourceInventoryView fuel, BodyRecord body, double universalTime)
    {
        if (destroyed.Count == 0 || centreOfMassInertial.SqrMagnitude == 0.0)
            return;
        var com = CraftAssembly.ComputeCom(parts);
        var theta = body.RotationAngleAt(universalTime);
        var items = new List<(Vec3 Position, double Mass, double Fuel)>(destroyed.Count);
        foreach (var part in parts)
        {
            if (!destroyed.Contains(part.PartInstanceId))
                continue;
            var offset = attitude.Rotate(CraftAssembly.AssemblyToBodyPosition(part.LocalPose.Position - com));
            var position = BodyFixedFrame.FromInertial(centreOfMassInertial + offset, theta);
            items.Add((position, part.MassKg ?? 0.0, fuel.KgOf(part.PartInstanceId)));
        }
        if (items.Count == 0)
            return;
        var keep = System.Math.Min(items.Count, MaxCrashExplosions);
        if (items.Count > keep)
        {
            items.Sort((a, b) => ExplosionRules.EnergyKg(b.Mass, b.Fuel).CompareTo(ExplosionRules.EnergyKg(a.Mass, a.Fuel)));
            for (var i = keep; i < items.Count; i++)
            {
                var nearest = 0;
                var best = double.MaxValue;
                for (var j = 0; j < keep; j++)
                {
                    var d = (items[i].Position - items[j].Position).SqrMagnitude;
                    if (d < best)
                    {
                        best = d;
                        nearest = j;
                    }
                }
                items[nearest] = (items[nearest].Position, items[nearest].Mass + items[i].Mass, items[nearest].Fuel + items[i].Fuel);
            }
        }
        for (var i = 0; i < keep; i++)
        {
            var (position, mass, fuelKg) = items[i];
            var reach = System.Math.Cbrt(System.Math.Max(mass, 1.0) / 150.0);
            if (_destructions.Count >= MaxQueuedDestructions)
                _destructions.RemoveAt(0);
            _destructions.Add(new DestructionEvent(body.Id, position, mass, fuelKg, reach, false));
        }
    }

    /// <summary>The propellant mass each part's tanks hold, by part instance id (read once per crash).</summary>
    private readonly struct ResourceInventoryView
    {
        private readonly Dictionary<string, double>? _byOwner;

        public ResourceInventoryView(Periapsis.Sim.Resources.ResourceInventory? inventory)
        {
            _byOwner = null;
            if (inventory is null)
                return;
            foreach (var tank in inventory.Tanks)
            {
                if (tank.OwnerPartInstanceId is not { } owner || tank.ContentsMassKg <= 0)
                    continue;
                _byOwner ??= new Dictionary<string, double>(StringComparer.Ordinal);
                _byOwner[owner] = (_byOwner.TryGetValue(owner, out var held) ? held : 0.0) + tank.ContentsMassKg;
            }
        }

        public double KgOf(string partInstanceId) => _byOwner is not null && _byOwner.TryGetValue(partInstanceId, out var kg) ? kg : 0.0;
    }

    /// <summary>
    /// Plan 729: the whole of an impact on the controlled vessel (see the class summary). Called by <see cref="ApplyImpactResult"/> for every verdict but None.
    /// Returns true when nothing of the controlled vessel is left (it is lost: the flight is over), false when a survivor carries on.
    /// </summary>
    private bool BreakUpOnImpact(
        ImpactResult impact, PhysicsState phys, BodyRecord body, double? previousUniversalTime, double maxClosingSpeed, double contactRadius, double pinRadius, string impactMessage,
        (PhysicsState Phys, AttitudeState Attitude)? arrival = null)
    {
        var entry = World.Vessels[PrimaryVesselIndex];
        var partsBefore = entry.AssemblyParts ?? (IReadOnlyList<CraftAssemblyPart>)Array.Empty<CraftAssemblyPart>();
        var destroyedIds = new List<string>(impact.Destroyed.Count);
        foreach (var d in impact.Destroyed)
            destroyedIds.Add(d.PartInstanceId);
        var destroyed = new HashSet<string>(destroyedIds, StringComparer.Ordinal);

        // The world's record of the controlled vessel is the state at the impact: the pieces start from it.
        var name = entry.Vessel.Name;
        var attitude = arrival?.Attitude.Orientation ?? EffectiveAttitude;
        var omega = arrival?.Attitude.AngularVelocity ?? AngularVelocity;
        World.ReplaceVessel(PrimaryVesselIndex, RailsFromPhysics(arrival?.Phys ?? phys, body, name));
        World.SetAttitude(PrimaryVesselIndex, attitude);
        entry = World.Vessels[PrimaryVesselIndex];

        var anySurvivor = false;
        foreach (var part in partsBefore)
            if (!destroyed.Contains(part.PartInstanceId))
            {
                anySurvivor = true;
                break;
            }

        // Which joints the stop breaks: only a part that survived, and only on a structure the ground holds (nothing to walk when nothing survived).
        var severed = new List<string>();
        if (anySurvivor)
        {
            var limitFactor = _physicsConfig?.JointBreakForceFactor ?? 50.0;
            foreach (var joint in ImpactJointLoad.Find(partsBefore, destroyed, impact.StoppingPartIds, maxClosingSpeed, BreakingForceKilonewtons, limitFactor))
                severed.Add(joint.ChildPartId);
        }

        // A destroyed part is an explosion at its own place.
        RecordPartDestructions(PrimaryVesselIndex, (arrival?.Phys ?? phys).Position, attitude, partsBefore, destroyed, new ResourceInventoryView(entry.Inventory), body, phys.UniversalTime);

        if (!anySurvivor)
        {
            // Nothing is left: the vessel is lost. Set first, so the loss is one fireball of the whole craft (its parts are still there to size it).
            IsCrashed = true;
            IsLanded = false;
            ClearPadDeckLatch("crash (impact result)");
            _restingSurfaceRadiusMetres = 0;
            PinToRadius(phys, body, pinRadius, previousUniversalTime);
            RemovePartsAfterImpact(destroyedIds, severed, omega);
            _lastImpact = (UniversalTime, maxClosingSpeed, impact.Destroyed, impactMessage);
            return true;
        }

        var pieces = RemovePartsAfterImpact(destroyedIds, severed, omega);
        var firstPiece = World.Vessels.Count - pieces;
        ClassifyNewPieces(firstPiece); // plan 626

        if (World.Vessels[PrimaryVesselIndex].AssemblyParts is not { Count: > 0 })
        {
            // Compound links went with the destroyed parts and left nothing: lost after all.
            IsCrashed = true;
            IsLanded = false;
            PinToRadius(phys, body, pinRadius, previousUniversalTime);
            _lastImpact = (UniversalTime, maxClosingSpeed, impact.Destroyed, impactMessage);
            return true;
        }

        // The pieces that fly: their own velocity, the ground's reply, then the debris path brings them down (plan 067).
        LaunchCrashPieces(firstPiece, pieces, body, contactRadius);

        // Rebuild flight state from the surviving vessel (same pattern as staging).
        if (_flight is { Mode: FlightMode.Physics } fs)
        {
            var newVessel = World.Vessels[PrimaryVesselIndex].Vessel;
            var mass = PrimaryInventory?.TotalMassKg ?? 1.0;
            var newPhys = PhysicsState.FromRails(newVessel, body.Mu, mass);
            _flight = FlightSession.FromPhysics(newPhys, fs.Policy, fs.Name)
                .WithAttitude(fs.Attitude ?? _attitude);
        }
        RecomputeThrusterFromActivated();
        IsLanded = true;
        // The lowest part may be gone: measure the survivor again on the next hold (plan 065).
        _groundClearanceMetres = null;
        var remain = World.Vessels.Count - firstPiece + 1;
        _lastImpact = (UniversalTime, maxClosingSpeed, impact.Destroyed,
            remain > 1 ? impactMessage + "; " + remain.ToString(System.Globalization.CultureInfo.InvariantCulture) + " pieces remain" : impactMessage);
        return false;
    }

    private int RemovePartsAfterImpact(List<string> destroyedIds, List<string> severed, Vec3 omega)
    {
        var partsBefore = World.Vessels[PrimaryVesselIndex].AssemblyParts;
        var commandIds = partsBefore is { Count: > 0 } ? CommandPartIdsOf(partsBefore) : null;
        SyncThrottleToWorld(PrimaryVesselIndex); // plan 677
        var pieces = World.RemoveParts(PrimaryVesselIndex, destroyedIds, BuildDryMassByInstanceId(), severed, omega, commandIds);
        if (pieces > 0 || destroyedIds.Count > 0)
            RecordCrewLoss(World.LastLostCrew);
        return pieces;
    }

    /// <summary>
    /// Gives each crash piece (vessels from <paramref name="firstPiece"/>) the motion it has after the crash and puts it in the bubble. It carries the velocity
    /// RemoveParts gave it (the craft's plus omega x r). A piece on the ground rebounds a little (<see cref="CrashRestitution"/>) and loses sliding speed to friction
    /// (<see cref="CrashFriction"/>); one that is up in the air flies on as it is. A piece under its resting height is lifted to it. Pieces beyond the cap or too small are removed.
    /// </summary>
    private void LaunchCrashPieces(int firstPiece, int count, BodyRecord body, double contactRadius)
    {
        if (count <= 0)
            return;
        var ut = UniversalTime;
        var born = new CrashPiece { Born = ut };
        // The cap and the mass floor: the largest survive, a piece with a person aboard is never deleted.
        var order = new List<int>(count);
        for (var k = firstPiece; k < World.Vessels.Count; k++)
            order.Add(k);
        order.Sort((a, b) => (World.Vessels[b].Inventory?.TotalMassKg ?? 0.0).CompareTo(World.Vessels[a].Inventory?.TotalMassKg ?? 0.0));
        var drop = new List<int>();
        for (var r = 0; r < order.Count; r++)
        {
            var k = order[r];
            var mass = World.Vessels[k].Inventory?.TotalMassKg ?? 0.0;
            var hasPerson = World.Vessels[k].Crew is { Count: > 0 };
            if (!hasPerson && (r >= MaxPiecesPerCrash || mass < MinPieceMassKg))
                drop.Add(k);
        }
        foreach (var k in drop)
            RecordDestruction(k, null, null, primary: false);

        for (var k = firstPiece; k < World.Vessels.Count; k++)
        {
            if (drop.Contains(k))
                continue;
            LaunchCrashPiece(k, body, contactRadius);
            _crashPieces[k] = new CrashPiece { Born = born.Born };
        }
        drop.Sort();
        for (var d = drop.Count - 1; d >= 0; d--)
        {
            RemoveVesselCore(drop[d]);
            CrashPiecesDespawnedCount++;
        }
    }

    private void LaunchCrashPiece(int k, BodyRecord body, double contactRadius)
    {
        var entry = World.Vessels[k];
        var rel = entry.Vessel.RelativeState(body.Mu);
        var position = rel.Position;
        if (position.SqrMagnitude <= 0)
            return;
        var ut = entry.Vessel.UniversalTime;
        var up = position.Normalized;
        var surfaceVelocity = BodyFixedFrame.SurfaceVelocity(position, body.RotationPeriod);
        var relative = rel.Velocity - surfaceVelocity;
        var vn = Vec3.Dot(relative, up);
        var surface = SurfaceRadiusUnder(position, body, ut) ?? (body.EquatorialRadius ?? 0.0);
        if (contactRadius > surface)
            surface = contactRadius;
        var parts = entry.AssemblyParts;
        var attitude = entry.Attitude ?? Quat.Identity;
        var clearance = PieceClearance(parts, attitude, position);
        var restRadius = surface + clearance + CrashPieceLiftMetres;
        var height = position.Magnitude - (surface + clearance);

        if (vn < 0 && height <= CrashTouchMarginMetres)
        {
            // On the ground: the normal speed turns round by the restitution (capped), friction takes sliding speed in proportion to the impulse.
            var closing = -vn;
            var tangential = relative - up * vn;
            var tangentialSpeed = tangential.Magnitude;
            var loss = CrashFriction * (1.0 + CrashRestitution) * closing;
            var kept = tangentialSpeed > loss && tangentialSpeed > 1e-9 ? tangential * (1.0 - loss / tangentialSpeed) : Vec3.Zero;
            relative = kept + up * System.Math.Min(CrashRestitution * closing, CrashMaxReboundMetresPerSecond);
        }
        if (position.Magnitude < restRadius)
            position = up * restRadius;

        var mass = entry.Inventory?.TotalMassKg ?? 1.0;
        var live = new PhysicsState(body.Id, position, relative + surfaceVelocity, ut, mass > 0 ? mass : 1.0);
        World.ReplaceVessel(k, RailsFromPhysics(live, body, entry.Vessel.Name));
        _unpacked[k] = live;
    }

    /// <summary>
    /// One step of the crash pieces' upkeep: a piece that has been put down starts its rest clock; a piece nobody can fly is removed when it has rested long enough or its
    /// hard limit has passed (never the controlled one, never one a person is aboard); more than <see cref="MaxAwakeCrashPieces"/> still flying are put down where they are.
    /// Costs nothing when no crash piece is tracked.
    /// </summary>
    private void StepCrashPieces(BodyRecord body)
    {
        if (_crashPieces.Count == 0)
            return;
        var ut = UniversalTime;
        List<int>? drop = null;
        List<int>? forget = null;
        List<int>? awake = null;
        foreach (var kv in _crashPieces)
        {
            var i = kv.Key;
            if (i <= PrimaryVesselIndex || i >= World.Vessels.Count)
            {
                (forget ??= new List<int>()).Add(i);
                continue;
            }
            var entry = World.Vessels[i];
            if (!IsUncontrollableEntry(entry))
            {
                (forget ??= new List<int>()).Add(i); // a piece somebody can fly is an ordinary vessel from now on
                continue;
            }
            var piece = kv.Value;
            if (entry.LandedBodyFixed is not null)
                piece.RestSince ??= ut;
            else
                (awake ??= new List<int>()).Add(i);
            var mass = entry.Inventory?.TotalMassKg ?? 0.0;
            var restLimit = mass < SmallPieceMassKg ? 0.0 : CrashPieceRestSeconds;
            if (ut - piece.Born >= CrashPieceHardLimitSeconds || (piece.RestSince is { } rest && ut - rest >= restLimit))
                (drop ??= new List<int>()).Add(i);
        }
        if (forget is not null)
            foreach (var i in forget)
                _crashPieces.Remove(i);
        if (awake is { Count: > MaxAwakeCrashPieces })
        {
            // The oldest beyond the cap are put down where they are.
            awake.Sort((a, b) => _crashPieces[a].Born.CompareTo(_crashPieces[b].Born));
            for (var n = 0; n < awake.Count - MaxAwakeCrashPieces; n++)
            {
                _unpacked.Remove(awake[n]);
                HoldPieceOnSurface(awake[n], body, 0);
            }
        }
        if (drop is null)
            return;
        drop.Sort();
        for (var d = drop.Count - 1; d >= 0; d--)
        {
            var i = drop[d];
            if (i >= World.Vessels.Count)
                continue;
            RemoveVesselCore(i); // quiet: it was rubble, and the rubble goes
            CrashPiecesDespawnedCount++;
        }
    }

    /// <summary>The pieces a broken-up piece landing makes are crash pieces too (same birth), so they go with the rest.</summary>
    private void AdoptCrashPieces(int parentIndex, int firstNew)
    {
        if (!_crashPieces.TryGetValue(parentIndex, out var parent))
            return;
        for (var k = firstNew; k < World.Vessels.Count; k++)
            _crashPieces[k] = new CrashPiece { Born = parent.Born };
    }

    /// <summary>Moves the crash pieces' indices by <paramref name="remap"/> (a vessel was removed or control moved); a piece the map drops is forgotten.</summary>
    private void RemapCrashPieces(Func<int, int> remap)
    {
        if (_crashPieces.Count == 0)
            return;
        var moved = new List<KeyValuePair<int, CrashPiece>>(_crashPieces);
        _crashPieces.Clear();
        foreach (var kv in moved)
        {
            var to = remap(kv.Key);
            if (to > PrimaryVesselIndex)
                _crashPieces[to] = kv.Value;
        }
    }
}
