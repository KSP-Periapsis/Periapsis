// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>Plan 480: the destructions the head shows as a fireball and a boom (<see cref="DestructionEvent"/>).</summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>The most destructions kept between two drains (a head that does not drain, such as a test, must not grow the list).</summary>
    private const int MaxQueuedDestructions = 64;

    private readonly List<DestructionEvent> _destructions = new();

    /// <summary>Where a piece of debris hit, for the call that removes it (see <c>RemoveDebrisVessel</c>).</summary>
    private Vec3? _debrisImpactPosition;

    /// <summary>The destructions since the last call (a whole piece of debris hitting the ground, parts torn off, the controlled craft crashing, an overheated part), oldest first; the list is cleared.</summary>
    public List<DestructionEvent> DrainDestructions()
    {
        if (_destructions.Count == 0)
            return new List<DestructionEvent>();
        var taken = new List<DestructionEvent>(_destructions);
        _destructions.Clear();
        return taken;
    }

    /// <summary>
    /// Notes the destruction of the parts <paramref name="partIds"/> (all of them when null) of vessel <paramref name="index"/>, at <paramref name="inertialPosition"/> relative to the body
    /// (null: where the vessel's rails state puts it). Mass is the parts' dry mass and their share of the propellant; the size is the vessel's reach, or the part's own for a few parts.
    /// </summary>
    private void RecordDestruction(int index, Vec3? inertialPosition, IReadOnlyCollection<string>? partIds, bool primary)
    {
        if (index < 0 || index >= World.Vessels.Count)
            return;
        var entry = World.Vessels[index];
        var vessel = entry.Vessel;
        var body = FindBody(World, vessel.DominantBodyId);
        var position = inertialPosition ?? vessel.RelativeState(body.Mu).Position;
        if (position.SqrMagnitude == 0.0)
            return;
        var parts = entry.AssemblyParts;
        var inventory = entry.Inventory;
        var fuelTotal = inventory is null ? 0.0 : System.Math.Max(0.0, inventory.TotalMassKg - inventory.DryMassKg);
        double mass, fuel, reach;
        if (parts is not { Count: > 0 })
        {
            mass = inventory?.TotalMassKg ?? 0.0;
            fuel = fuelTotal;
            reach = 0.0;
        }
        else
        {
            double dryAll = 0.0, dryHit = 0.0;
            var hitCount = 0;
            foreach (var part in parts)
            {
                var m = part.MassKg ?? 0.0;
                dryAll += m;
                if (partIds is null || (part.PartInstanceId is { } id && partIds.Contains(id)))
                {
                    dryHit += m;
                    hitCount++;
                }
            }
            if (hitCount == 0)
                return;
            var share = dryAll > 1e-9 ? dryHit / dryAll : (double)hitCount / parts.Count;
            mass = dryHit + fuelTotal * share;
            fuel = fuelTotal * share;
            // The whole craft reaches as far as its collision reach; a few parts reach about as far as their own bulk (a sphere of the mass at a tank's density).
            reach = partIds is null ? CollisionReach(parts) : System.Math.Min(CollisionReach(parts), System.Math.Cbrt(System.Math.Max(mass, 1.0) / 150.0));
        }
        var fixedPosition = BodyFixedFrame.FromInertial(position, body.RotationAngleAt(vessel.UniversalTime));
        if (_destructions.Count >= MaxQueuedDestructions)
            _destructions.RemoveAt(0);
        _destructions.Add(new DestructionEvent(body.Id, fixedPosition, mass, fuel, reach, primary));
    }

    /// <summary>Harness (plan 480): queues a destruction on the ground <paramref name="lateralMetres"/> to the side of the controlled vessel (along the local horizontal), through the same body-fixed conversion a real one takes.</summary>
    public void DebugQueueDestruction(double massKg, double fuelKg, double reachMetres, double lateralMetres)
    {
        if (!TryPrimaryPhys(out var phys, out var body) || phys.Position.SqrMagnitude == 0.0)
            return;
        var up = phys.Position.Normalized;
        var side = Vec3.Cross(Vec3.UnitZ, up);
        side = side.SqrMagnitude < 1e-9 ? Vec3.UnitX : side.Normalized;
        var position = phys.Position + side * lateralMetres;
        _destructions.Add(new DestructionEvent(body.Id, BodyFixedFrame.FromInertial(position, body.RotationAngleAt(phys.UniversalTime)), massKg, fuelKg, reachMetres, false));
    }

    /// <summary>The controlled craft is lost: one destruction of everything it was.</summary>
    private void RecordPrimaryDestruction()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex || World.Vessels[PrimaryVesselIndex].Kind != VesselKind.Craft)
            return;
        Vec3? position = TryPrimaryPhys(out var phys, out _) ? phys.Position : null;
        RecordDestruction(PrimaryVesselIndex, position, null, primary: true);
    }
}
