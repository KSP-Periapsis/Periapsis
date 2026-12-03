// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Engine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1815: a mod's Debug.Log lines (kind Info) carry the name of the assembly that logged them when the mod log option is on
/// (<c>PERIAPSIS_MOD_LOG=info</c> or <c>-mod-log info</c>); off, and for warnings and errors, the text is unchanged.
/// </summary>
[Collection("NativeWorld")]
public sealed class ModInfoLogTests
{
    private static string TestAssemblyName => typeof(ModInfoLogTests).Assembly.GetName().Name!;

    [Fact]
    public void Info_line_is_prefixed_with_the_logging_assembly_when_the_option_is_on()
    {
        var before = NativeModuleProvider.ModInfoLines;
        try
        {
            NativeModuleProvider.ModInfoLines = true;
            var rt = EngineRuntime.Current;
            var count = rt.Log.Count;
            UnityEngine.Debug.Log("hello from a mod");
            var line = Assert.Single(rt.Log.Skip(count));
            Assert.Equal(LogKind.Info, line.Kind);
            Assert.Equal("[" + TestAssemblyName + "] hello from a mod", line.Text);
        }
        finally
        {
            NativeModuleProvider.ModInfoLines = before;
        }
    }

    [Fact]
    public void Info_line_keeps_its_text_when_the_option_is_off()
    {
        var before = NativeModuleProvider.ModInfoLines;
        try
        {
            NativeModuleProvider.ModInfoLines = false;
            var rt = EngineRuntime.Current;
            var count = rt.Log.Count;
            UnityEngine.Debug.Log("quiet line");
            var line = Assert.Single(rt.Log.Skip(count));
            Assert.Equal(LogKind.Info, line.Kind);
            Assert.Equal("quiet line", line.Text);
        }
        finally
        {
            NativeModuleProvider.ModInfoLines = before;
        }
    }

    [Fact]
    public void Formatted_info_line_is_prefixed_too_and_warnings_are_not()
    {
        var before = NativeModuleProvider.ModInfoLines;
        try
        {
            NativeModuleProvider.ModInfoLines = true;
            var rt = EngineRuntime.Current;
            var count = rt.Log.Count;
            UnityEngine.Debug.LogFormat("{0}-x", 1);
            UnityEngine.Debug.LogWarning("a warning");
            UnityEngine.Debug.LogError("an error");
            var lines = rt.Log.Skip(count).ToList();
            Assert.Equal(3, lines.Count);
            Assert.Equal((LogKind.Info, "[" + TestAssemblyName + "] 1-x"), lines[0]);
            Assert.Equal((LogKind.Warning, "a warning"), lines[1]);
            Assert.Equal((LogKind.Error, "an error"), lines[2]);
        }
        finally
        {
            NativeModuleProvider.ModInfoLines = before;
        }
    }

    [Theory]
    [InlineData("info", true)]
    [InlineData(" INFO ", true)]
    [InlineData("", false)]
    [InlineData("debug", false)]
    [InlineData("on", false)]
    public void The_setting_is_info_in_any_case_and_nothing_else(string value, bool expected)
    {
        Assert.Equal(expected, EngineRuntime.IsInfoSetting(value));
    }

    [Fact]
    public void An_unset_variable_is_off()
    {
        // The environment variable is absent in the usual run: GetEnvironmentVariable returns null, which must read as off.
        Assert.False(EngineRuntime.IsInfoSetting(null!));
    }
}
