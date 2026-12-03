// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1937: the snapshot fields KIS's <c>KIS_Shared.CreatePart</c> stores on a dropped item's snapshot exist with the stock types, and the snapshot's
/// <c>Load</c> answers with the host's part (the drop's stand-in) and nothing without a host. The drop itself needs the install (see
/// <c>KisInventoryFromDllTests</c>); this checks the stand-in the drop relies on, without one.
/// </summary>
[Collection("NativeWorld")]
public sealed class ProtoPartSnapshotLoadTests
{
    [Fact]
    public void Load_answers_with_the_hosts_part_and_null_without_one()
    {
        var snapshot = new ProtoPartSnapshot { flightID = 4242 };
        var vessel = new GameObject("vessel").AddComponent<Vessel>();
        var made = new GameObject("part").AddComponent<Part>();
        ProtoPartSnapshot? seen = null;
        try
        {
            ProtoPartSnapshot.LoadHook = (s, v) =>
            {
                seen = s;
                Assert.Same(vessel, v);
                return made;
            };
            Assert.Same(made, snapshot.Load(vessel, false));
            Assert.Same(snapshot, seen);
        }
        finally
        {
            ProtoPartSnapshot.LoadHook = null;
        }
        Assert.Null(snapshot.Load(vessel, false));
    }

    [Fact]
    public void A_new_snapshot_has_the_stock_defaults_the_drop_stores_over()
    {
        var snapshot = new ProtoPartSnapshot();
        Assert.Equal(0, snapshot.parentIdx);
        Assert.Equal(-1, snapshot.seqOverride);
        Assert.Equal(-1, snapshot.inStageIndex);
        Assert.False(snapshot.attached);
        Assert.Equal("", snapshot.flagURL);
        Assert.Equal(Quaternion.identity, snapshot.rotation);
    }
}
