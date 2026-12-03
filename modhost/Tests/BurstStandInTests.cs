// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Unity.Burst;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1835: the Unity.Burst stand-ins the KSPBurst and KSPTextureLoader mods bind to (modsigs of their DLLs): the nested
/// <c>BurstCompiler/StaticTypeReinitAttribute</c> the collections library names (a nested reference resolves only through its enclosing type), the
/// <c>SharedStatic</c> data reference, and the static <c>IsEnabled</c> that makes the caller take its managed path.
/// </summary>
[Collection("NativeWorld")]
public sealed class BurstStandInTests
{
    [Fact]
    public void The_static_reinit_attribute_is_nested_in_the_burst_compiler_and_takes_a_type()
    {
        var attribute = typeof(BurstCompiler).GetNestedType("StaticTypeReinitAttribute");
        Assert.NotNull(attribute);
        Assert.NotNull(attribute.GetConstructor(new[] { typeof(Type) }));
    }

    [Fact]
    public void Burst_is_not_enabled_so_nothing_is_compiled_and_a_shared_static_keeps_its_value()
    {
        Assert.False(BurstCompiler.IsEnabled);
        var shared = SharedStatic<int>.GetOrCreateUnsafe(4, 4, 4);
        ref var data = ref shared.Data;
        data = 7;
        Assert.Equal(7, shared.Value);
    }
}
