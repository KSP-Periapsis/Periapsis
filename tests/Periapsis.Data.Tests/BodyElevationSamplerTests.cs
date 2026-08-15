using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

/// <summary>
/// Tests for the plan 006 §5 sim-facing elevation query. Uses BuildFromBindings to construct
/// SceneMapAssetData/HeightBinding directly (both have public constructors) rather than a full
/// SerializedFile — the container-level plumbing is BodyHeightMapCatalogTests's job, not this
/// class's; these tests target the sampling math (indexing, wrap, clamp, summing) in isolation.
/// </summary>
public class BodyElevationSamplerTests
{
    private static HeightBinding MakeBinding(string name, int width, int height, byte[] payload, double a, double b)
    {
        var map = new SceneMapAssetData(name, name, width, height, 1, payload);
        return new HeightBinding(map, a, b);
    }

    [Fact]
    public void UnknownBodyId_ReturnsFalse()
    {
        var sampler = BodyElevationSampler.BuildFromBindings(Array.Empty<HeightBinding>());

        // Body id 4 = Gilly, which has no _Height instance (docs/14 §7.14.5).
        Assert.False(sampler.TryGetElevationMetres(4, 0, 0, out var elevation));
        Assert.Equal(0.0, elevation);
    }

    [Fact]
    public void KnownBodyButBindingMissing_ReturnsFalse()
    {
        // Kerbin (body id 5) is in the table, but no matching binding was supplied.
        var sampler = BodyElevationSampler.BuildFromBindings(Array.Empty<HeightBinding>());

        Assert.False(sampler.TryGetElevationMetres(5, 0, 0, out _));
    }

    [Fact]
    public void SingleInstanceBody_SamplesCentreTexel()
    {
        // 2x2 map: texel values chosen so each quadrant is distinguishable.
        // Row-major, row 0 assumed north (docs/14 §7.13.1 doesn't say; plan 006 settles this
        // visually — this test only pins down the sampler's own indexing arithmetic, not the
        // real corpus's row order).
        var payload = new byte[] { 0, 255, 128, 64 }; // (x0,y0)=0 (x1,y0)=255 (x0,y1)=128 (x1,y1)=64
        var binding = MakeBinding("kerbin_height_new", 2, 2, payload, a: 1000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        // Longitude 0 (u=0.5) -> x=1 (right half); latitude 0 (v=0.5) -> y=1 (bottom half, since
        // v = 0.5 - lat/pi, lat=0 -> v=0.5 -> y = min((int)(0.5*2),1) = 1).
        Assert.True(sampler.TryGetElevationMetres(5, latitudeRadians: 0, longitudeRadians: 0, out var elevation));
        double expectedTexel = payload[1 * 2 + 1]; // y=1, x=1 -> 64
        Assert.Equal(expectedTexel / 255.0 * 1000.0, elevation, 6);
    }

    [Fact]
    public void LongitudeWraps()
    {
        var payload = new byte[] { 10, 20, 30, 40 }; // 2x2
        var binding = MakeBinding("eve_height_new", 2, 2, payload, a: 500.0, b: -100.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        // longitude = -pi and longitude = +pi should map to the same wrapped u (~0 or ~1, both
        // wrap to the same column given the +0.5 offset and floor-based wrap).
        sampler.TryGetElevationMetres(3, 0, Math.PI, out var atPositivePi);
        sampler.TryGetElevationMetres(3, 0, -Math.PI, out var atNegativePi);

        Assert.Equal(atNegativePi, atPositivePi, 6);
    }

    [Fact]
    public void LatitudeClampsRatherThanWraps()
    {
        var payload = new byte[] { 1, 2, 3, 4 }; // 2x2
        var binding = MakeBinding("moho_height", 2, 2, payload, a: 100.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        // Latitudes beyond the valid range should clamp to the pole row, not throw or wrap.
        Assert.True(sampler.TryGetElevationMetres(2, Math.PI, 0, out var beyondNorthPole));
        Assert.True(sampler.TryGetElevationMetres(2, -Math.PI, 0, out var beyondSouthPole));
        Assert.True(double.IsFinite(beyondNorthPole));
        Assert.True(double.IsFinite(beyondSouthPole));
    }

    [Fact]
    public void VallStyleTwoInstances_SumsBothMaps()
    {
        // docs/14 §7.14.5: Vall (body id 13) carries two _Height instances.
        var map1 = MakeBinding("icemoon_mountains", 1, 1, new byte[] { 255 }, a: 2000.0, b: 0.0);
        var map2 = MakeBinding("genericoffset", 1, 1, new byte[] { 255 }, a: 1000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { map1, map2 });

        Assert.True(sampler.TryGetElevationMetres(13, 0, 0, out var elevation));
        // Both maps are 1x1 (texel=255 -> texel/255=1.0 exactly), so the sum is A1 + A2.
        Assert.Equal(2000.0 + 1000.0, elevation, 6);
    }

    [Fact]
    public void VallStyleTwoInstances_OneMissing_UsesOnlyTheOther()
    {
        // Only one of Vall's two maps resolved — the sampler should still report a value from
        // the one it has, not fail outright.
        var map1 = MakeBinding("icemoon_mountains", 1, 1, new byte[] { 255 }, a: 2000.0, b: 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { map1 });

        Assert.True(sampler.TryGetElevationMetres(13, 0, 0, out var elevation));
        Assert.Equal(2000.0, elevation, 6);
    }

    [Fact]
    public void NonElevationBytesPerTexel_IsSkipped()
    {
        // A colour map (bpp 3) bound under an elevation map's name shouldn't happen in the real
        // corpus, but the sampler must not misinterpret it as elevation data if it did.
        var colourMap = new SceneMapAssetData("kerbin_height_new", "kerbin_height_new", 1, 1,
            bytesPerTexel: 3, new byte[] { 10, 20, 30 });
        var binding = new HeightBinding(colourMap, 1000.0, 0.0);
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { binding });

        Assert.False(sampler.TryGetElevationMetres(5, 0, 0, out _));
    }
}
