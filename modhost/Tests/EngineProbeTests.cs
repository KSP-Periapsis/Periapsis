// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1856: the engine probe's host rules that need no game run: which DLL modules it reads (Firespitter's FSengine and its subclasses), the probe
/// window from its environment value (off unless a positive number), the reflection read of a field the class or a base class declares, and the value
/// text of the probe lines.
/// </summary>
[Collection("NativeWorld")]
public sealed class EngineProbeTests
{
    private class FSengine { }

    private sealed class FSengineBladed : FSengine { }

    private sealed class FSswitchEngine { }

    private class FSengineBase
    {
        protected double currentSupply = 0.25;
    }

    private sealed class FSengineWithBase : FSengineBase
    {
    }

    [Fact]
    public void FirespitterEnginesAreProbedIncludingSubclasses()
    {
        Assert.True(NativeModuleProvider.IsDllFirespitterEngine(new FSengine()));
        Assert.True(NativeModuleProvider.IsDllFirespitterEngine(new FSengineBladed()));
        Assert.False(NativeModuleProvider.IsDllFirespitterEngine(new FSswitchEngine()));
        Assert.False(NativeModuleProvider.IsDllFirespitterEngine(new object()));
    }

    [Theory]
    [InlineData(null, 0.0)]
    [InlineData("", 0.0)]
    [InlineData("0", 0.0)]
    [InlineData("-3", 0.0)]
    [InlineData("abc", 0.0)]
    [InlineData("Infinity", 0.0)]
    [InlineData("5", 5.0)]
    [InlineData("2.5", 2.5)]
    public void ProbeWindowIsOffUnlessAPositiveNumber(string? text, double seconds)
    {
        Assert.Equal(seconds, NativeModuleProvider.ParseEngineProbeSeconds(text));
    }

    [Fact]
    public void ProbeFieldReadsTheClassAndItsBaseClasses()
    {
        var engine = new FSengineWithBase();
        Assert.Equal(0.25, NativeModuleProvider.ProbeField(engine, "currentSupply"));
        Assert.Null(NativeModuleProvider.ProbeField(engine, "noSuchField"));
    }

    [Fact]
    public void ProbeTextWritesNumbersInvariantlyAndNullAsNull()
    {
        var comma = CultureInfo.GetCultureInfo("nb-NO");
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = comma;
        try
        {
            Assert.Equal("0.5", NativeModuleProvider.ProbeText(0.5));
            Assert.Equal("1.25", NativeModuleProvider.ProbeText(1.25f));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }

        Assert.Equal("null", NativeModuleProvider.ProbeText(null));
        Assert.Equal("True", NativeModuleProvider.ProbeText(true));
    }
}
