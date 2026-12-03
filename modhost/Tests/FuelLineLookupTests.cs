// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1827: a flight's fuel lines link as the editor's do. The line looks up the part it feeds, and the fed part looks up the line's parent; a line whose
/// parent is linked after the pair was first seen still links on a later pass, and a second pass adds nothing.
/// </summary>
[Collection("NativeWorld")]
public sealed class FuelLineLookupTests
{
    private static Part MakePart(string name) => new UnityEngine.GameObject(name).AddComponent<Part>();

    [Fact]
    public void The_fed_part_looks_up_the_line_parent_and_the_line_lists_nothing()
    {
        var tank = MakePart("tank");
        var line = MakePart("line");
        var fed = MakePart("fed");
        line.parent = tank;

        NativeModuleProvider.LinkFuelLineLookups(new[] { (line, (Part?)fed) });

        Assert.Empty(line.fuelLookupTargets);
        Assert.Contains(tank, fed.fuelLookupTargets);
    }

    [Fact]
    public void A_parent_linked_after_the_first_pass_is_picked_up_by_the_next_pass()
    {
        var tank = MakePart("tank");
        var line = MakePart("line");
        var fed = MakePart("fed");

        NativeModuleProvider.LinkFuelLineLookups(new[] { (line, (Part?)fed) }); // the line has no parent yet
        Assert.Empty(fed.fuelLookupTargets);

        line.parent = tank;
        NativeModuleProvider.LinkFuelLineLookups(new[] { (line, (Part?)fed) });
        Assert.Contains(tank, fed.fuelLookupTargets);
    }

    [Fact]
    public void A_second_pass_adds_nothing_and_a_missing_fed_part_is_skipped()
    {
        var tank = MakePart("tank");
        var line = MakePart("line");
        var fed = MakePart("fed");
        line.parent = tank;
        var lines = new[] { (line, (Part?)fed), (line, (Part?)null) };

        NativeModuleProvider.LinkFuelLineLookups(lines);
        NativeModuleProvider.LinkFuelLineLookups(lines);

        Assert.Empty(line.fuelLookupTargets);
        Assert.Single(fed.fuelLookupTargets);
    }
}
