using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.Tests;

public class ForwardOrbitPathTests
{
    private const int ParentId = 1;
    private const int ChildId = 2;
    private const double MuParent = 1e14;
    private const double MuChild = 1e12;
    private const double SoiParent = 5e9;
    private const double SoiChild = 5e6;

    private static readonly BodyRecord Parent = new(ParentId, MuParent, SoiParent, ParentId: null);
    private static readonly BodyRecord Child = new(ChildId, MuChild, SoiChild, ParentId: ParentId);
    private static readonly BodyRecord[] Catalogue = [Parent, Child];
    private static readonly Vec3 ChildCentre = new(1e8, 0, 0);
    private static readonly Dictionary<int, Vec3> Positions = new()
    {
        [ParentId] = Vec3.Zero,
        [ChildId] = ChildCentre,
    };

    [Fact]
    public void Closed_leo_never_hits_child_loops()
    {
        var el = new OrbitalElements(
            SemiMajorAxis: 7e6,
            Eccentricity: 0,
            Inclination: 0,
            ArgumentOfPeriapsis: 0,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: 0,
            Epoch: 0,
            BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var path = ForwardOrbitPath.Sample(vessel, Catalogue, Positions, null, startUt: 0, maxSamples: 64);

        Assert.True(path.Loop);
        Assert.Null(path.NextBodyId);
        Assert.Empty(path.Next);
        Assert.True(path.Current.Count >= 3);
        Assert.All(path.Current, p => Assert.Equal(ParentId, p.AttractorId));
    }

    [Fact]
    public void Transfer_through_child_soi_splits_and_recolors()
    {
        // Periapsis 2e7 on −X, apoapsis 1.03e8 on +X (ω=π) — through the child SOI at +1e8.
        const double rp = 2e7;
        const double ra = 1.03e8;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        var el = new OrbitalElements(
            SemiMajorAxis: a,
            Eccentricity: e,
            Inclination: 0,
            ArgumentOfPeriapsis: System.Math.PI,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: 0,
            Epoch: 0,
            BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var path = ForwardOrbitPath.Sample(vessel, Catalogue, Positions, null, startUt: 0, maxSamples: 96);

        Assert.False(path.Loop);
        Assert.Equal(ChildId, path.NextBodyId);
        Assert.True(path.Current.Count >= 2);
        Assert.All(path.Current, p => Assert.Equal(ParentId, p.AttractorId));
        Assert.True(path.Next.Count >= 2, "expected a drawable patched segment in the child SOI");
        Assert.All(path.Next, p => Assert.Equal(ChildId, p.AttractorId));
        // Crossing is before apoapsis, so we did not walk a full period about the parent.
        Assert.True(path.Current.Count < 96);
    }

    [Fact]
    public void Grazing_flyby_does_not_chain_a_second_exit()
    {
        // Fast clip of the child's SOI: apoapsis just inside the sphere so the
        // relative state at entry is hyperbolic and would leave again.
        const double rp = 3e7;
        const double ra = 1e8 + SoiChild * 0.4;
        var a = 0.5 * (rp + ra);
        var e = (ra - rp) / (ra + rp);
        var el = new OrbitalElements(
            SemiMajorAxis: a,
            Eccentricity: e,
            Inclination: 0,
            ArgumentOfPeriapsis: System.Math.PI,
            LongitudeOfAscendingNode: 0,
            MeanAnomaly: 0,
            Epoch: 0,
            BodyRefId: ParentId);
        var vessel = new RailsVessel(ParentId, el, 0);

        var path = ForwardOrbitPath.Sample(vessel, Catalogue, Positions, null, startUt: 0, maxSamples: 96);

        Assert.False(path.Loop);
        Assert.Equal(ChildId, path.NextBodyId);
        // Either no patch (immediate re-exit) or a short patch that stays inside.
        foreach (var p in path.Next)
            Assert.Equal(ChildId, p.AttractorId);
    }
}
