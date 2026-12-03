// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1936: the classifier of the exceptions a mod logs as text alone (the digest that counts them beside the host's own).
/// </summary>
[Collection("NativeWorld")]
public sealed class ModLoggedExceptionDigestTests
{
    [Theory]
    [InlineData("[MechJeb2] Exception in MechJebLib.FuelFlowSimulation.SimulateStage: FuelFlowSimulation hit max steps of 100 steps", true, "MechJeb2",
        "Exception in MechJebLib.FuelFlowSimulation.SimulateStage: FuelFlowSimulation hit max steps of 100 steps")]
    [InlineData("[MechJeb2] MechJebModuleAutopilot threw an exception in DrawGUI: System.NullReferenceException", true, "MechJeb2",
        "MechJebModuleAutopilot threw an exception in DrawGUI: System.NullReferenceException")]
    [InlineData("TweakScale threw an exception in OnLoad", true, "", "TweakScale threw an exception in OnLoad")]
    [InlineData("[ModuleManager] The patching thread threw an exception: System.IO.FileNotFoundException", true, "ModuleManager",
        "The patching thread threw an exception: System.IO.FileNotFoundException")]
    [InlineData("[FAR] Exception in FARVesselAero.FixedUpdate\n   at FAR.Thing()", true, "FAR", "Exception in FARVesselAero.FixedUpdate")]
    [InlineData("[MechJeb2] Staging ok, 3 stages", false, "", "")]
    [InlineData("key: 20 identical exceptions logged; the rest are counted, not logged", false, "", "")]
    [InlineData("Exceptional case: no exception in the stage", false, "", "")]
    [InlineData("", false, "", "")]
    [InlineData(null, false, "", "")]
    public void ClassifiesTheLinesAMod_LogsAsText(string? text, bool expected, string mod, string message)
    {
        var found = ModLoggedExceptionDigest.TryClassify(text, out var m, out var msg);

        Assert.Equal(expected, found);
        if (expected)
        {
            Assert.Equal(mod, m);
            Assert.Equal(message, msg);
        }
    }

    [Fact]
    public void AMessageLongerThanTheLimit_IsCutInTheGroupKey()
    {
        var text = "[X] Exception in " + new string('a', ModLoggedExceptionDigest.MaxMessageLength * 2);

        Assert.True(ModLoggedExceptionDigest.TryClassify(text, out _, out var message));

        Assert.Equal(ModLoggedExceptionDigest.MaxMessageLength, message.Length);
    }

    [Fact]
    public void RepeatedLinesOfOneMessage_CountTogether_AndOtherModsAreSeparateGroups()
    {
        var digest = new ModLoggedExceptionDigest();

        for (var i = 0; i < 16; i++)
            Assert.True(digest.Add("[MechJeb2] Exception in MechJebLib.FuelFlowSimulation.SimulateStage: FuelFlowSimulation hit max steps of 100 steps"));
        Assert.True(digest.Add("[FAR] Exception in FARVesselAero.FixedUpdate: NullReferenceException"));
        Assert.False(digest.Add("[MechJeb2] Staging ok"));

        Assert.Equal(17, digest.Total);
        Assert.Equal(2, digest.Groups.Count);
        Assert.Equal(16, digest.Groups[0].Count);
        Assert.Equal("MechJeb2", digest.Groups[0].Mod);
        Assert.Equal("FAR", digest.Groups[1].Mod);
        Assert.Equal(1, digest.Groups[1].Count);
    }
}
