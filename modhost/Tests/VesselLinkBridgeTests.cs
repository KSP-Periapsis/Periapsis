// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1760: a mod's joint whose connected body sits on another craft's part becomes a vessel link of the flight. Native layer only: the parts are
/// stand-ins registered by vessel key, and the flight's link service is a recording fake (the session's own links are in the sim tests).
/// </summary>
[Collection("NativeWorld")]
public sealed class VesselLinkBridgeTests : IDisposable
{
    public void Dispose() => Joint.PeriapsisChanged = null;

    /// <summary>The flight's link service as a test sees it: every call, in order, and the handles held.</summary>
    private sealed class RecordingLinks : IExternalVesselLinks
    {
        private readonly HashSet<int> _held = new();
        private int _next = 1;

        public List<string> Calls { get; } = new();

        public int? Link(string vesselKeyA, string vesselKeyB, TetherKind kind, double restLength)
        {
            var handle = _next++;
            _held.Add(handle);
            Calls.Add($"link {vesselKeyA}-{vesselKeyB} {kind} {restLength.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)}");
            return handle;
        }

        public bool Unlink(int handle)
        {
            Calls.Add($"unlink {handle}");
            return _held.Remove(handle);
        }
    }

    /// <summary>A stand-in part of a vessel: its object, its part, and its body (the part's own Rigidbody).</summary>
    private static (GameObject Go, Part Part, Rigidbody Body) Piece(NativeModuleProvider provider, string vesselKey, string partId)
    {
        var go = new GameObject(vesselKey + "-" + partId);
        var part = go.AddComponent<Part>();
        var body = go.AddComponent<Rigidbody>();
        provider.RegisterLinkPart(part, vesselKey, partId);
        return (go, part, body);
    }

    private static NativeModuleProvider NewProvider(RecordingLinks links)
    {
        var provider = new NativeModuleProvider(Path.Combine(CorpusCopy.RunRoot, "periapsis-1760-" + Guid.NewGuid().ToString("N")), Array.Empty<string>());
        provider.SupplyVesselLinks(links);
        return provider;
    }

    [Fact]
    public void A_fixed_joint_to_another_craft_is_a_rigid_link_until_its_connection_is_cleared()
    {
        var links = new RecordingLinks();
        var provider = NewProvider(links);
        var (goA, _, _) = Piece(provider, "craftA", "1");
        var (_, _, bodyB) = Piece(provider, "craftB", "7");

        var joint = goA.AddComponent<FixedJoint>();
        joint.connectedBody = bodyB;
        provider.SyncVesselLinks();
        Assert.Equal(new[] { "link craftA-craftB Rigid 0.0" }, links.Calls);

        provider.SyncVesselLinks(); // nothing changed: no call
        Assert.Single(links.Calls);

        joint.connectedBody = null;
        provider.SyncVesselLinks();
        Assert.Equal(new[] { "link craftA-craftB Rigid 0.0", "unlink 1" }, links.Calls);
    }

    [Fact]
    public void A_configurable_joint_links_at_its_linear_limit_and_relinks_when_the_limit_changes()
    {
        var links = new RecordingLinks();
        var provider = NewProvider(links);
        var (goA, _, _) = Piece(provider, "craftA", "1");
        var (_, _, bodyB) = Piece(provider, "craftB", "7");

        var winch = goA.AddComponent<ConfigurableJoint>();
        winch.connectedBody = bodyB;
        provider.SyncVesselLinks();
        Assert.Empty(links.Calls); // no linear limit: the joint joins nothing as a vessel link

        winch.linearLimit = new SoftJointLimit { limit = 3f };
        provider.SyncVesselLinks();
        winch.linearLimit = new SoftJointLimit { limit = 7f };
        provider.SyncVesselLinks();
        Assert.Equal(new[] { "link craftA-craftB Rope 3.0", "unlink 1", "link craftA-craftB Rope 7.0" }, links.Calls);
    }

    [Fact]
    public void A_spring_joint_is_a_rope_at_its_max_distance_and_its_link_goes_when_the_joint_is_destroyed()
    {
        var links = new RecordingLinks();
        var provider = NewProvider(links);
        var (goA, _, _) = Piece(provider, "craftA", "1");
        var (_, _, bodyB) = Piece(provider, "craftB", "7");

        var spring = goA.AddComponent<SpringJoint>();
        spring.maxDistance = 5f;
        spring.connectedBody = bodyB;
        provider.SyncVesselLinks();
        Assert.Equal(new[] { "link craftA-craftB Rope 5.0" }, links.Calls);

        UnityEngine.Object.DestroyImmediate(spring);
        provider.SyncVesselLinks();
        Assert.Equal(new[] { "link craftA-craftB Rope 5.0", "unlink 1" }, links.Calls);
    }

    [Fact]
    public void Two_parts_of_one_craft_make_no_vessel_link_and_an_unknown_part_makes_none_either()
    {
        var links = new RecordingLinks();
        var provider = NewProvider(links);
        var (goA, _, _) = Piece(provider, "craftA", "1");
        var (_, _, sameCraft) = Piece(provider, "craftA", "2");
        var stranger = new GameObject("not-a-flight-part").AddComponent<Rigidbody>();

        var strut = goA.AddComponent<FixedJoint>();
        strut.connectedBody = sameCraft;
        var unknown = goA.AddComponent<FixedJoint>();
        unknown.connectedBody = stranger;
        provider.SyncVesselLinks();
        Assert.Empty(links.Calls);
    }

    [Fact]
    public void Without_a_link_service_a_joint_is_ignored()
    {
        var provider = new NativeModuleProvider(Path.Combine(CorpusCopy.RunRoot, "periapsis-1760-" + Guid.NewGuid().ToString("N")), Array.Empty<string>());
        var (goA, _, _) = Piece(provider, "craftA", "1");
        var (_, _, bodyB) = Piece(provider, "craftB", "7");
        goA.AddComponent<FixedJoint>().connectedBody = bodyB;
        provider.SyncVesselLinks(); // no service: nothing to call, no exception
    }
}
