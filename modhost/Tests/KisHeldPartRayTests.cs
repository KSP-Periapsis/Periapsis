// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2143: the part KIS holds in its hand takes no ray. KIS aims its pointer at what the ray hits, so a held part the ray can reach turns the pointer, and the part with it,
/// to its own face. The filter is <see cref="NativeModuleProvider.TakesRay"/>; the negative control is the same loaded part with nothing held, which does take the ray.
/// </summary>
public sealed class KisHeldPartRayTests
{
    private static Part LoadedPart()
    {
        var vessel = new Vessel { loaded = true };
        return new Part { vessel = vessel };
    }

    [Fact]
    public void HeldPartTakesNoRay()
    {
        var held = LoadedPart();
        Assert.False(NativeModuleProvider.TakesRay(held, held));
    }

    [Fact]
    public void NegativeControl_SamePartWithNothingHeldTakesRay()
    {
        var part = LoadedPart();
        Assert.True(NativeModuleProvider.TakesRay(part, null));
    }

    [Fact]
    public void OtherLoadedPartTakesRayWhileAnotherIsHeld()
    {
        var held = LoadedPart();
        var other = LoadedPart();
        Assert.True(NativeModuleProvider.TakesRay(other, held));
    }

    [Fact]
    public void UnloadedOrMissingPartTakesNoRay()
    {
        Assert.False(NativeModuleProvider.TakesRay(null, null));
        var unloaded = new Part { vessel = new Vessel { loaded = false } };
        Assert.False(NativeModuleProvider.TakesRay(unloaded, null));
    }
}
