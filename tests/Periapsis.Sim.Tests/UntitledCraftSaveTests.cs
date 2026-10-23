// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Craft;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 563: a craft without a real name is not saved.</summary>
public class UntitledCraftSaveTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("Untitled Ship")]
    [InlineData("untitled space craft")]
    [InlineData("  Untitled Space Craft ")]
    public void Placeholder_names_are_refused(string? name) => Assert.True(EditorCraftFiles.IsUntitled(name));

    [Theory]
    [InlineData("Aeris 4A")]
    [InlineData("Untitled Ship 2")]
    public void Real_names_are_saved(string name) => Assert.False(EditorCraftFiles.IsUntitled(name));
}
