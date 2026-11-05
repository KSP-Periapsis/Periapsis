// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using Xunit;
using Periapsis.Data.Settings;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1485: the physics tick rate setting.</summary>
public class PhysicsSettingsTests
{
    [Theory]
    [InlineData(0.0, 50.0)]
    [InlineData(-5.0, 50.0)]
    [InlineData(double.NaN, 50.0)]
    [InlineData(double.PositiveInfinity, 50.0)]
    [InlineData(1000.0, 200.0)]
    [InlineData(5.0, 20.0)]
    [InlineData(60.0, 60.0)]
    public void TickHz_is_clamped_and_never_throws(double given, double expected)
    {
        Assert.Equal(expected, new PhysicsSettings { TickHz = given }.TickHz, 1e-9);
    }

    [Fact]
    public void Default_is_50_and_options_are_inside_the_range()
    {
        Assert.Equal(50.0, new PhysicsSettings().TickHz, 1e-9);
        foreach (var option in PhysicsSettings.TickHzOptions)
            Assert.InRange(option, PhysicsSettings.MinTickHz, PhysicsSettings.MaxTickHz);
        Assert.Contains(50.0, PhysicsSettings.TickHzOptions);
    }

    [Fact]
    public void Round_trip_carries_the_rate_and_other_categories()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-physics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            var file = GameSettingsFile.Default.WithUi(new UiSettings { UiScale = 1.25 }).WithPhysics(new PhysicsSettings { TickHz = 100.0 });
            GameSettingsStore.Save(file, path);
            var back = GameSettingsStore.Load(path);
            Assert.Equal(100.0, back.Physics!.TickHz, 1e-9);
            Assert.Equal(1.25, back.Ui!.UiScale, 1e-9);
            // Another category's write carries the rate across.
            GameSettingsStore.Save(back.WithUi(new UiSettings { UiScale = 1.5 }), path);
            Assert.Equal(100.0, GameSettingsStore.Load(path).Physics!.TickHz, 1e-9);
            // The default is not written, so a file nobody changed keeps its shape, and reads back as the default.
            GameSettingsStore.Save(back.WithPhysics(new PhysicsSettings()), path);
            Assert.DoesNotContain("TickHz", File.ReadAllText(path), StringComparison.OrdinalIgnoreCase);
            Assert.Equal(50.0, GameSettingsStore.Load(path).Physics!.TickHz, 1e-9);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void A_bad_value_in_the_file_reads_as_the_default_or_a_clamp()
    {
        var dir = Path.Combine(Path.GetTempPath(), "periapsis-physics-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "settings.json");
            File.WriteAllText(path, "{\"Physics\":{\"TickHz\":-3}}");
            Assert.Equal(50.0, GameSettingsStore.Load(path).Physics!.TickHz, 1e-9);
            File.WriteAllText(path, "{\"Physics\":{\"TickHz\":5000}}");
            Assert.Equal(200.0, GameSettingsStore.Load(path).Physics!.TickHz, 1e-9);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }
}
