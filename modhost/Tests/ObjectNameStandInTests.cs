// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1870: the engine's <c>ToString</c> is the object's name and type, <c>name (Type)</c>, read through the virtual name. A component's name is its
/// game object's, so a part prints its part name; the stand-in read the private field and printed <c>" (Part)"</c> for every part, which MechJeb's
/// fuel-flow simulation looks parts up by (a <c>KeyNotFoundException</c> every frame in the ascent).
/// </summary>
[Collection("NativeWorld")]
public sealed class ObjectNameStandInTests
{
    [Fact]
    public void ComponentToStringUsesItsGameObjectsName()
    {
        var go = new GameObject("mk1-3pod");
        var component = go.AddComponent<Part>();

        Assert.Equal("mk1-3pod (Part)", component.ToString());
    }

    [Fact]
    public void ObjectToStringUsesItsOwnName()
    {
        var go = new GameObject("fuelTank");

        Assert.Equal("fuelTank (GameObject)", go.ToString());
    }
}
