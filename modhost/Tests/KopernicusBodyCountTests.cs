// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1903: the host counts the bodies Kopernicus's injector finishes (<see cref="KopernicusBodyCount"/>). Without the mod there is nothing to
/// subscribe to: the attach reports false, subscribes to nothing and counts no body (the injector's own run is in the harness, not here).
/// </summary>
[Collection("NativeWorld")]
public sealed class KopernicusBodyCountTests
{
    [Fact]
    public void Attach_without_the_mods_event_reports_false_and_counts_nothing()
    {
        Assert.False(KopernicusBodyCount.Attach(Array.Empty<Assembly>()));
        Assert.Empty(KopernicusBodyCount.Loaded);
    }

    [Fact]
    public void Attach_can_be_tried_again_after_a_miss()
    {
        // A miss leaves the counter free to attach later (the mod sets its events up after its own start).
        Assert.False(KopernicusBodyCount.Attach(Array.Empty<Assembly>()));
        Assert.False(KopernicusBodyCount.Attach(new[] { typeof(KopernicusBodyCountTests).Assembly }));
    }
}
