// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 154: <c>useInternalDragModel</c> splits the stock surfaces into wing-like (True) and body (False).</summary>
[Trait("Tier", "Install")]
public class InternalDragModel154Tests
{
    private readonly ITestOutputHelper _out;
    public InternalDragModel154Tests(ITestOutputHelper o) => _out = o;

    [InstallFact]
    public void Corpus_census_of_use_internal_drag_model()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) { _out.WriteLine("no install"); return; }
        var partsPath = Path.Combine(root, "GameData", "Squad", "Parts");
        if (!Directory.Exists(partsPath)) { _out.WriteLine("no parts dir"); return; }

        var (catalogue, _) = InstallCache.PartCatalogueFrom(partsPath);
        var entries = LiftingSurfaceData.Build(catalogue.Parts).Entries;
        var control = entries.Where(e => e.ControlRangeDegrees != null).ToList();
        var wingLike = entries.Where(e => e.ControlRangeDegrees == null && e.NormalAxis == 'Z' && e.CurveSetName != "CapsuleBottom").ToList();
        var internalTrue = entries.Count(e => e.UseInternalDragModel);
        _out.WriteLine($"entries {entries.Count}: internal True {internalTrue}, False {entries.Count - internalTrue}");
        _out.WriteLine($"control/airbrake {control.Count}: True {control.Count(e => e.UseInternalDragModel)}");
        _out.WriteLine($"wing-like lifting {wingLike.Count}: True {wingLike.Count(e => e.UseInternalDragModel)}");
        _out.WriteLine("False parts: " + string.Join(", ", entries.Where(e => !e.UseInternalDragModel).Select(e => e.PartName).OrderBy(n => n, StringComparer.Ordinal)));

        Assert.All(control, e => Assert.True(e.UseInternalDragModel, e.PartName));
        Assert.Contains(control, e => e.IsAirbrake);
        // One entry per part (the first surface module wins), so these are part counts, not the plan's module counts
        // (45 True / 37 False): 36 True parts (16 control/airbrake + 20 lifting), 24 False body parts, 60 entries.
        Assert.Equal(60, entries.Count);
        Assert.Equal(36, internalTrue);
        Assert.Equal(24, entries.Count - internalTrue);
        Assert.All(entries.Where(e => !e.UseInternalDragModel), e => Assert.Null(e.ControlRangeDegrees));
    }
}
