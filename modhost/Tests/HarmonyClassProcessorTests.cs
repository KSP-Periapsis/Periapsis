// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>The target a fixture patch class names: a plain method, which the stand-in never runs.</summary>
public sealed class P2016Target
{
    public void Run()
    {
    }
}

/// <summary>A fixture patch class in the library's attribute form (a prefix on <see cref="P2016Target.Run"/>).</summary>
[HarmonyPatch(typeof(P2016Target), "Run")]
public static class P2016Patches
{
    [HarmonyPrefix]
    public static bool Prefix() => true;
}

/// <summary>
/// Plan 2016: <c>Harmony.CreateClassProcessor(Type)</c> and <c>PatchClassProcessor.Patch()</c> are the 2.x library's names a newer mod binds to
/// (Kopernicus's injector: <c>MissingMethodException: Method not found ... CreateClassProcessor(System.Type)</c> before the stand-in had them). The
/// stand-in records the class's patches under the patcher's id and applies none, like <c>PatchAll</c>.
/// </summary>
public sealed class HarmonyClassProcessorTests
{
    [Fact]
    public void CreateClassProcessor_has_the_library_signature_and_Patch_returns_a_list_of_methods()
    {
        var create = typeof(HarmonyLib.Harmony).GetMethod("CreateClassProcessor", new[] { typeof(Type) });
        Assert.NotNull(create);
        Assert.Equal(typeof(PatchClassProcessor), create!.ReturnType);
        var patch = typeof(PatchClassProcessor).GetMethod("Patch", Type.EmptyTypes);
        Assert.NotNull(patch);
        Assert.Equal(typeof(List<MethodInfo>), patch!.ReturnType);
    }

    [Fact]
    public void Patch_records_the_class_patches_under_the_patcher_id_and_applies_none()
    {
        const string id = "p2016-class-processor";
        var harmony = new HarmonyLib.Harmony(id);
        try
        {
            var replaced = harmony.CreateClassProcessor(typeof(P2016Patches)).Patch();

            Assert.Empty(replaced);
            var records = HarmonyLib.Harmony.PeriapsisPatches.Where(r => r.Id == id).ToList();
            var record = Assert.Single(records);
            Assert.Equal("prefix", record.Kind);
            Assert.True(record.TargetFound);
            Assert.Equal(typeof(P2016Target).FullName + "::Run", record.Target);
        }
        finally
        {
            harmony.UnpatchAll(id);
        }
        Assert.DoesNotContain(HarmonyLib.Harmony.PeriapsisPatches, r => r.Id == id);
    }

    [Fact]
    public void Patch_of_no_class_records_nothing_and_does_not_throw()
    {
        const string id = "p2016-null-class";
        var harmony = new HarmonyLib.Harmony(id);
        try
        {
            Assert.Empty(harmony.CreateClassProcessor(null!).Patch());
            Assert.DoesNotContain(HarmonyLib.Harmony.PeriapsisPatches, r => r.Id == id);
        }
        finally
        {
            harmony.UnpatchAll(id);
        }
    }
}
