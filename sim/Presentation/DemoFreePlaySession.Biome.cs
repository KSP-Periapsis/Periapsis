using System.Diagnostics;
using Periapsis.Sim.Bodies;

namespace Periapsis.Sim.Presentation;

public sealed partial class DemoFreePlaySession
{
    /// <summary>
    /// How often the controlled vessel's biome is looked up again, in milliseconds of wall time (plan 210). A few
    /// hertz is plenty for a HUD line; the lookup is never per-frame.
    /// </summary>
    public const long BiomeRefreshIntervalMilliseconds = 250;

    private BiomeLookup? _biomes;
    private long _biomeStamp;
    private bool _biomeStamped;
    private int _biomeVessel = -1;
    private BiomeResult? _currentBiome;

    /// <summary>
    /// The install's biome maps (plan 210), built once at load beside the elevation sampler. Null means no biome
    /// is ever reported (a test fixture, or a body-less world).
    /// </summary>
    public BiomeLookup? Biomes
    {
        get => _biomes;
        set
        {
            _biomes = value;
            _biomeStamped = false;
        }
    }

    /// <summary>
    /// The biome under the controlled vessel (sub-vessel point), or null over a body without a map. Refreshed at
    /// most every <see cref="BiomeRefreshIntervalMilliseconds"/>, and at once when control moves to another vessel.
    /// </summary>
    public BiomeResult? CurrentBiome
    {
        get
        {
            if (_biomes is null)
                return null;
            var now = Stopwatch.GetTimestamp();
            var elapsedMs = (now - _biomeStamp) * 1000 / Stopwatch.Frequency;
            if (!_biomeStamped || _biomeVessel != PrimaryVesselIndex || elapsedMs >= BiomeRefreshIntervalMilliseconds)
            {
                _biomeStamp = now;
                _biomeStamped = true;
                _biomeVessel = PrimaryVesselIndex;
                _currentBiome = World.Vessels.Count > PrimaryVesselIndex ? BiomeOfVessel(PrimaryVesselIndex) : null;
            }
            return _currentBiome;
        }
    }

    /// <summary>The biome under vessel <paramref name="index"/> right now (not throttled), or null.</summary>
    public BiomeResult? BiomeOfVessel(int index)
    {
        if (_biomes is null || index < 0 || index >= World.Vessels.Count)
            return null;
        var body = FindBody(World, World.Vessels[index].Vessel.DominantBodyId);
        if (PositionOf(index, body) is not { } state)
            return null;
        return _biomes.AtInertialPosition(body.Id, state.Position, body.RotationAngleAt(UniversalTime));
    }

    /// <summary>The controlled vessel's situation (landed, flying, sub-orbital, orbiting, escaping).</summary>
    public VesselSituation PrimarySituation()
    {
        var body = FindBody(World, World.Vessels[PrimaryVesselIndex].Vessel.DominantBodyId);
        return ClassifySituation(IsLanded || _evaOnGround, body, PositionOf(PrimaryVesselIndex, body));
    }
}
