// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Career;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 2100: the launch checks that run before a launch loads, as one list of failed checks with the craft's value and the limit.</summary>
public class LaunchChecksTests
{
    private static FacilityViolation Over(string building, string key, double actual, double limit) => new(building, 1, key, actual, limit);

    [Fact]
    public void A_craft_that_passes_every_check_has_no_failures()
    {
        Assert.Empty(LaunchChecks.Build(System.Array.Empty<FacilityViolation>(), System.Array.Empty<(string, string)>(), null, 0.0));
        // Funds are only a failure when the charge is more than what is in hand.
        Assert.Empty(LaunchChecks.Build(System.Array.Empty<FacilityViolation>(), System.Array.Empty<(string, string)>(), 500.0, 500.0));
    }

    [Fact]
    public void Every_failed_check_is_listed_with_the_craft_value_and_the_limit_in_a_fixed_order()
    {
        var violations = new[]
        {
            Over(FacilityBuildings.Runway, FacilityLimitKeys.MaxMassTonnes, 52.3, 18.0),
            Over(FacilityBuildings.Vab, FacilityLimitKeys.MaxParts, 41, 30),
        };
        var locked = new[] { ("Mk1 Pod", "Start"), ("Big Tank", "Heavy Rocketry") };
        var failures = LaunchChecks.Build(violations, locked, 12000.0, 8000.0);

        // Parts, mass, locked parts (in the order met), then funds.
        Assert.Equal(
            new[] { LaunchCheckKind.Parts, LaunchCheckKind.Mass, LaunchCheckKind.LockedPart, LaunchCheckKind.LockedPart, LaunchCheckKind.Funds },
            failures.Select(f => f.Kind).ToArray());
        Assert.Equal(("41", "30"), (failures[0].CraftValue, failures[0].Limit));
        Assert.Equal(("52.3 t", "18 t"), (failures[1].CraftValue, failures[1].Limit));
        Assert.Contains("Runway", failures[1].Source);
        Assert.Contains("Big Tank", failures[3].Label);
        Assert.Contains("Heavy Rocketry", failures[3].Limit);
        Assert.Equal("12,000", failures[4].CraftValue);
        Assert.Contains("8,000", failures[4].Limit);
    }

    [Fact]
    public void A_size_failure_carries_metres_and_the_summary_names_every_failure()
    {
        var failures = LaunchChecks.Build(
            new[] { Over(FacilityBuildings.LaunchPad, FacilityLimitKeys.MaxHeightMetres, 24.5, 20.0), Over(FacilityBuildings.LaunchPad, FacilityLimitKeys.MaxWidthMetres, 30.0, 21.2) },
            System.Array.Empty<(string, string)>(), null, 0.0);
        Assert.Equal(new[] { LaunchCheckKind.Height, LaunchCheckKind.Width }, failures.Select(f => f.Kind).ToArray());
        Assert.Equal(("24.5 m", "20 m"), (failures[0].CraftValue, failures[0].Limit));
        var summary = LaunchChecks.Summary(failures);
        Assert.StartsWith("2 launch checks failed.", summary);
        Assert.Contains("24.5 m", summary);
        Assert.Contains("30 m", summary);
    }
}
