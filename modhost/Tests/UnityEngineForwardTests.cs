// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1750: the monolithic "UnityEngine" names the IMGUI, text and input types (<see cref="ModAssemblyRewriter.UnityEngineForwards"/>) resolve through
/// the game stand-in's type forwards, so a mod's reference to <c>UnityEngine.GUIStyle</c> reaches the module that defines it.
/// </summary>
[Collection("NativeWorld")]
public sealed class UnityEngineForwardTests
{
    [Fact]
    public void Every_listed_name_is_forwarded_by_the_game_stand_in()
    {
        foreach (var (name, type) in ModAssemblyRewriter.UnityEngineForwards)
        {
            // A forwarded name is not defined by Assembly-CSharp itself, so GetType on that assembly is null; the default context follows the forward.
            var resolved = Type.GetType(name + ", Assembly-CSharp", throwOnError: false);
            Assert.True(resolved == type, $"{name} resolves to {resolved?.AssemblyQualifiedName ?? "nothing"}, expected {type.Assembly.GetName().Name}");
        }
    }

    /// <summary>
    /// Plan 1753: a DLL built against the single engine assembly names "UnityEngine". The loader answers that name with an assembly of the same simple name
    /// (the runtime rejects another: InvalidOperationException 0x80131509), and its forwards reach the module stand-ins' types.
    /// </summary>
    [Fact]
    public void The_monolithic_engine_name_is_answered_by_an_assembly_of_that_name_that_forwards_to_the_modules()
    {
        Assert.Equal(typeof(UnityEngine.Vector3), Type.GetType("UnityEngine.Vector3, UnityEngine", throwOnError: false));
        Assert.Equal(typeof(UnityEngine.GUI), Type.GetType("UnityEngine.GUI, UnityEngine", throwOnError: false));
        Assert.Equal("UnityEngine", typeof(Forwards.EngineForwards).Assembly.GetName().Name);
    }

    [Fact]
    public void A_nested_name_resolves_through_its_forwarded_outer_type()
    {
        var nested = ModAssemblyRewriter.ForwardedType("UnityEngine.GUI+WindowFunction");
        Assert.NotNull(nested);
        Assert.Equal("UnityEngine.GUI+WindowFunction", nested!.FullName);
        Assert.Null(ModAssemblyRewriter.ForwardedType("UnityEngine.Vector3"));
    }
}
