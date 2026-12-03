// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2119 (slice 4): the stand-in's seams KIS's drop, move and pick-up go through: <c>Vessel.SetPosition</c> and <c>SetRotation</c> move a vessel and tell
/// the host it was placed, <c>Vessel.Initialize</c> gives a vessel made on a part's own object that part, <c>Part.Die</c> tells the host a part was destroyed,
/// and a person's part has a collider a reach test and a ray meet. The provider's use of them (the intents) is checked with the real KIS in the harness.
/// </summary>
[Collection("NativeWorld")]
public sealed class WorldChangeHooksTests
{
    [Fact]
    public void Putting_a_vessel_somewhere_moves_its_transform_and_tells_the_host_once_when_the_turn_is_set()
    {
        var vessel = new GameObject("vessel").AddComponent<Vessel>();
        var seen = new List<Vessel>();
        var previous = Vessel.PeriapsisPlaced;
        Vessel.PeriapsisPlaced = seen.Add;
        try
        {
            vessel.SetPosition(new Vector3d(1.0, 2.0, 3.0), true);
            Assert.Empty(seen); // a position alone is not a placing: KIS sets the turn after it
            vessel.SetRotation(Quaternion.Euler(0f, 90f, 0f));
        }
        finally
        {
            Vessel.PeriapsisPlaced = previous;
        }
        Assert.Equal(1f, vessel.transform.position.x, 4);
        Assert.Equal(2f, vessel.transform.position.y, 4);
        Assert.Equal(3f, vessel.transform.position.z, 4);
        Assert.Equal(1f, (vessel.transform.rotation * Vector3.forward).x, 4);
        Assert.Same(vessel, Assert.Single(seen));
    }

    [Fact]
    public void Putting_a_vessel_somewhere_puts_its_root_part_there_even_when_the_part_is_not_at_the_frames_origin()
    {
        // A piece cut off a craft keeps its part at the pose it had in the craft: its vessel frame is not the part's. KIS sets the vessel to the pose it means the part to
        // have (the pointer's), so the part, not the frame, must land on it (the part hung 0.5 m off its pointer, turned 73 degrees, before this).
        var vessel = new GameObject("vessel").AddComponent<Vessel>();
        var part = new GameObject("part").AddComponent<Part>();
        part.transform.parent = vessel.transform;
        part.transform.localPosition = new Vector3(0.1f, 0.4f, -0.3f);
        part.transform.localRotation = Quaternion.Euler(-74f, 0f, 0f);
        part.vessel = vessel;
        vessel.parts.Add(part);
        vessel.PeriapsisRefreshRoot();
        var previous = Vessel.PeriapsisPlaced;
        Vessel.PeriapsisPlaced = _ => { };
        try
        {
            var turn = Quaternion.Euler(10f, 223f, 189f);
            vessel.SetPosition(new Vector3d(1.0, -5.4, 0.03), true);
            vessel.SetRotation(turn);

            var p = part.transform.position;
            Assert.True(System.Math.Abs(p.x - 1.0f) < 1e-4 && System.Math.Abs(p.y + 5.4f) < 1e-4 && System.Math.Abs(p.z - 0.03f) < 1e-4, "the root part stands at the given position, was " + p);
            Assert.True(Quaternion.Angle(part.transform.rotation, turn) < 0.01f, "the root part has the given turn");
        }
        finally
        {
            Vessel.PeriapsisPlaced = previous;
        }
    }

    [Fact]
    public void A_vessel_made_on_a_parts_own_object_takes_that_part_and_the_part_leaves_the_vessel_it_was_on()
    {
        var old = new GameObject("old").AddComponent<Vessel>();
        var go = new GameObject("part");
        var part = go.AddComponent<Part>();
        part.vessel = old;
        old.parts.Add(part);

        var lone = go.AddComponent<Vessel>();
        Assert.True(lone.Initialize(false));

        Assert.Same(lone, part.vessel);
        Assert.Same(lone.transform, lone.vesselTransform); // KIS reads the position and turn of a new vessel from it
        Assert.Same(part, Assert.Single(lone.parts));
        Assert.DoesNotContain(part, old.parts);
    }

    [Fact]
    public void A_part_that_dies_is_reported_to_the_host_before_it_goes()
    {
        var part = new GameObject("part").AddComponent<Part>();
        var seen = new List<Part>();
        var previous = Part.PeriapsisDied;
        Part.PeriapsisDied = seen.Add;
        try
        {
            part.Die();
        }
        finally
        {
            Part.PeriapsisDied = previous;
        }
        Assert.Same(part, Assert.Single(seen));
    }

    [Fact]
    public void A_persons_part_has_a_capsule_on_the_eva_layer_that_a_ray_meets_and_that_is_given_once()
    {
        var go = new GameObject("kerbalEVA");
        var part = go.AddComponent<Part>();
        NativeModuleProvider.GiveKerbalCollider(part);
        NativeModuleProvider.GiveKerbalCollider(part);

        var capsule = Assert.Single(go.GetComponents<CapsuleCollider>());
        Assert.Equal(NativeModuleProvider.KerbalLayer, go.layer);
        Assert.True(capsule.Raycast(new Ray(new Vector3(2f, 0f, 0f), Vector3.left), out var hit, 10f));
        Assert.InRange(hit.distance, 1.6f, 1.8f); // the capsule's radius is 0.3 m
    }

    private static Part PartOn(Vessel vessel, string name)
    {
        var part = new GameObject(name).AddComponent<Part>();
        part.vessel = vessel;
        vessel.parts.Add(part);
        return part;
    }

    [Fact]
    public void A_part_coupled_to_another_becomes_its_child_with_everything_below_it_on_the_targets_vessel_and_the_events_fire_in_the_originals_order()
    {
        var craft = new GameObject("craft").AddComponent<Vessel>();
        var target = PartOn(craft, "target");
        var lone = new GameObject("lone").AddComponent<Vessel>();
        var item = PartOn(lone, "item");
        var below = PartOn(lone, "below");
        item.children.Add(below);
        below.parent = item;

        var order = new List<string>();
        EventData<GameEvents.FromToAction<Part, Part>>.OnEvent coupled = _ => order.Add("onPartCouple");
        EventData<GameEvents.FromToAction<Part, Part>>.OnEvent complete = _ => order.Add("onPartCoupleComplete");
        EventData<Vessel>.OnEvent count = _ => order.Add("onVesselPartCountChanged");
        EventData<Vessel>.OnEvent modified = _ => order.Add("onVesselWasModified");
        GameEvents.onPartCouple.Add(coupled);
        GameEvents.onPartCoupleComplete.Add(complete);
        GameEvents.onVesselPartCountChanged.Add(count);
        GameEvents.onVesselWasModified.Add(modified);
        try
        {
            item.Couple(target);
        }
        finally
        {
            GameEvents.onPartCouple.Remove(coupled);
            GameEvents.onPartCoupleComplete.Remove(complete);
            GameEvents.onVesselPartCountChanged.Remove(count);
            GameEvents.onVesselWasModified.Remove(modified);
        }

        Assert.Same(target, item.parent);
        Assert.Contains(item, target.children);
        Assert.Same(craft, item.vessel);
        Assert.Same(craft, below.vessel);
        Assert.Contains(item, craft.parts);
        Assert.Contains(below, craft.parts);
        Assert.Empty(lone.parts);
        Assert.Equal(new[] { "onPartCouple", "onPartCoupleComplete", "onVesselPartCountChanged", "onVesselWasModified" }, order);
    }

    [Fact]
    public void A_part_made_on_the_targets_vessel_and_coupled_stays_one_child_and_the_vessel_is_not_changed()
    {
        var craft = new GameObject("craft").AddComponent<Vessel>();
        var target = PartOn(craft, "target");
        var made = PartOn(craft, "made");

        made.Couple(target);
        made.Couple(target);

        Assert.Same(target, made.parent);
        Assert.Single(target.children);
        Assert.Equal(2, craft.parts.Count);
    }
}
