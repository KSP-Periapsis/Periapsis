using Periapsis.Data.Scene;

namespace Periapsis.Data.Tests;

public class BodyElevationSamplerAllocationTests
{
    // Regression (plan 058): the terrain workers call this ~9 M times for one pre-bake. It used to
    // allocate 416 bytes per call (four tap arrays per bicubic lookup plus a boxed decal
    // enumerator), 3.6 GB of garbage per bake, which froze the game in collections.
    [Fact]
    public void RenderElevation_AllocatesNothingPerSample()
    {
        var map = new SceneMapAssetData("kerbin_height_new", "kerbin_height_new", 256, 128, 1, new byte[256 * 128]);
        var decalMap = new SceneMapAssetData("decal", "decal", 64, 64, 2, new byte[64 * 64 * 2]);
        var decal = new LaunchSiteDecalBinding(5, decalMap, 3000, 0.1f, 0.97f, 0.2f, 48f, 64, 84, new DecalCombine(330, true, 64.785));
        var sampler = BodyElevationSampler.BuildFromBindings(new[] { new HeightBinding(map, 1000, 0) }, new[] { decal });
        sampler.AddSiteFlatten(new BodyElevationSampler.SiteFlatten(5, 0.1, 0.2, 600000, 2500, 5000, 1.0));

        for (int i = 0; i < 100; i++)
            sampler.TryGetRenderElevationMetres(5, 0.1, 0.2, out _);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10_000; i++)
            sampler.TryGetRenderElevationMetres(5, 0.1 + i * 1e-7, 0.2 + i * 1e-7, out _); // inside site + decal
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }
}
