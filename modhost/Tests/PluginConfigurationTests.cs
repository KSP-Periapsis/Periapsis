// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Xunit;
using KSP.IO;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2056: a mod's <c>PluginConfiguration</c> keeps its values across launches. Its <c>save</c> writes the values to the mod's file and its
/// <c>load</c> (run when the configuration is first created) reads them back, typed as they were set. Fixtures are folders of their own under the test
/// temp base; the file is reached through <c>PluginConfiguration.FileOverride</c>, so no test writes into an install.
/// </summary>
[Collection("NativeWorld")]
public sealed class PluginConfigurationTests : IDisposable
{
    private readonly string _root = Path.Combine(
        OperatingSystem.IsWindows() ? @"C:\tmp\periapsis-tests" : Path.Combine(Path.GetTempPath(), "periapsis-tests"),
        "plugincfg-" + Guid.NewGuid().ToString("N"));

    public PluginConfigurationTests()
    {
        PluginConfiguration.ResetForTests();
        PluginConfiguration.FileOverride = (type, flight) => Path.Combine(_root, type.Name + ".cfg");
    }

    public void Dispose()
    {
        PluginConfiguration.FileOverride = null;
        try
        {
            if (Directory.Exists(_root))
                Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // a file still open elsewhere: the next run's folder is its own
        }
    }

    /// <summary>A mod's type for the fixture (its name names the file).</summary>
    private sealed class FixtureMod
    {
    }

    [Fact]
    public void A_value_saved_by_one_configuration_is_read_back_by_the_next_launch_with_its_type()
    {
        var first = PluginConfiguration.CreateForType<FixtureMod>();
        first.SetValue("windowOpen", false);
        first.SetValue("count", 7);
        first.SetValue("scale", 1.5f);
        first.SetValue("ratio", 0.25d);
        first.SetValue("label", "two words | and a bar");
        first.save();

        // A new launch: the in-memory configurations are gone, so the next create reads the file.
        PluginConfiguration.ResetForTests();
        var next = PluginConfiguration.CreateForType<FixtureMod>();

        Assert.False(next.GetValue("windowOpen", true));
        Assert.Equal(7, next.GetValue("count", 0));
        Assert.Equal(1.5f, next.GetValue("scale", 0f));
        Assert.Equal(0.25d, next.GetValue("ratio", 0d));
        Assert.Equal("two words | and a bar", next.GetValue("label", ""));
    }

    [Fact]
    public void A_missing_file_leaves_the_defaults_and_a_save_creates_the_file()
    {
        var config = PluginConfiguration.CreateForType<FixtureMod>();
        Assert.False(System.IO.File.Exists(Path.Combine(_root, "FixtureMod.cfg")));
        Assert.Equal(3, config.GetValue("absent", 3));

        config.SetValue("absent", 4);
        config.save();
        Assert.True(System.IO.File.Exists(Path.Combine(_root, "FixtureMod.cfg")));
    }
}
