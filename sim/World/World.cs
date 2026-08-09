using Periapsis.Sim.Bodies;
using Periapsis.Sim.Math;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.World;

/// <summary>
/// Multi-vessel rails scene: shared mission clock, fixed body map, dock capture bookkeeping.
/// Not a full career save or soft-dock physics.
/// </summary>
public sealed class World
{
    private readonly List<WorldVessel> _vessels = new();

    public World(
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double universalTime = 0,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Bodies = bodies ?? throw new ArgumentNullException(nameof(bodies));
        BodyPositions = bodyPositionsInertial ?? throw new ArgumentNullException(nameof(bodyPositionsInertial));
        BodyVelocities = bodyVelocitiesInertial;
        UniversalTime = universalTime;
        SkippedUnknownRef = Array.Empty<string>();
    }

    public IReadOnlyList<BodyRecord> Bodies { get; }
    public IReadOnlyDictionary<int, Vec3> BodyPositions { get; }
    public IReadOnlyDictionary<int, Vec3>? BodyVelocities { get; }

    /// <summary>Shared mission clock. After <see cref="AdvanceRails"/>, all vessel UTs equal this.</summary>
    public double UniversalTime { get; private set; }

    public IReadOnlyList<WorldVessel> Vessels => _vessels;

    /// <summary>Vessel names skipped by <see cref="FromFlightSave"/> due to unknown ORBIT REF.</summary>
    public IReadOnlyList<string> SkippedUnknownRef { get; private set; }

    public void AddVessel(RailsVessel vessel, ResourceInventory? inventory = null)
    {
        ArgumentNullException.ThrowIfNull(vessel);
        _vessels.Add(new WorldVessel(vessel, inventory));
    }

    /// <summary>
    /// Advance every rails vessel to <c>UniversalTime + deltaTime</c> (shared clock).
    /// Body positions fixed for the interval. Each vessel UT is set to the shared UT.
    /// </summary>
    public void AdvanceRails(double deltaTime, double maxStep)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));
        if (deltaTime == 0)
            return;

        var targetUt = UniversalTime + deltaTime;
        for (var i = 0; i < _vessels.Count; i++)
        {
            var entry = _vessels[i];
            var advanced = RailsPropagator.Propagate(
                entry.Vessel,
                Bodies,
                BodyPositions,
                timeEnd: targetUt,
                maxStep,
                BodyVelocities);
            _vessels[i] = entry with { Vessel = advanced };
        }

        UniversalTime = targetUt;
    }

    /// <summary>
    /// Load vessels from save-shaped text via <see cref="FlightSave.FindVessels"/>.
    /// Skips vessels whose ORBIT REF is not in the body catalogue (names listed on <see cref="SkippedUnknownRef"/>).
    /// World UT = max EPH among loaded vessels, or 0 if none.
    /// </summary>
    public static World FromFlightSave(
        string configText,
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3>? bodyPositionsInertial = null,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        ArgumentNullException.ThrowIfNull(configText);
        ArgumentNullException.ThrowIfNull(bodies);

        var positions = bodyPositionsInertial ?? BuildDefaultPositions(bodies);
        var snaps = FlightSave.FindVessels(configText);
        var byId = new HashSet<int>();
        foreach (var b in bodies)
            byId.Add(b.Id);

        var loaded = new List<WorldVessel>();
        var skipped = new List<string>();
        double maxEph = 0;
        var any = false;

        foreach (var snap in snaps)
        {
            if (!byId.Contains(snap.Orbit.BodyRefId))
            {
                skipped.Add(snap.Name ?? $"(unnamed REF={snap.Orbit.BodyRefId})");
                continue;
            }

            var vessel = snap.ToRailsVessel(bodies);
            loaded.Add(new WorldVessel(vessel, Inventory: null));
            if (!any || snap.Orbit.Epoch > maxEph)
                maxEph = snap.Orbit.Epoch;
            any = true;
        }

        var world = new World(bodies, positions, any ? maxEph : 0, bodyVelocitiesInertial)
        {
            SkippedUnknownRef = skipped,
        };
        foreach (var v in loaded)
            world._vessels.Add(v);
        return world;
    }

    /// <summary>
    /// Dock capture (bookkeeping): if proximity allows, merge inventories onto A, remove B,
    /// keep <b>A's</b> orbital state (aligned to world UT). No momentum-weighted re-elementise.
    /// </summary>
    public DockResult TryDock(
        int vesselIndexA,
        int vesselIndexB,
        double maxDistance,
        double maxRelSpeed)
    {
        if (vesselIndexA < 0 || vesselIndexA >= _vessels.Count)
            return DockResult.Fail("vesselIndexA out of range");
        if (vesselIndexB < 0 || vesselIndexB >= _vessels.Count)
            return DockResult.Fail("vesselIndexB out of range");
        if (vesselIndexA == vesselIndexB)
            return DockResult.Fail("cannot dock a vessel to itself");

        var a = _vessels[vesselIndexA];
        var b = _vessels[vesselIndexB];

        if (a.Vessel.DominantBodyId != b.Vessel.DominantBodyId)
            return DockResult.Fail("vessels must share the same dominant body");

        var mu = FindMu(a.Vessel.DominantBodyId);
        var aAligned = AlignToUt(a.Vessel, UniversalTime);
        var bAligned = AlignToUt(b.Vessel, UniversalTime);

        var prox = DockingProximity.Evaluate(aAligned, bAligned, mu, maxDistance, maxRelSpeed);
        if (!prox.CanDock)
        {
            if (!prox.WithinDistance)
                return DockResult.Fail($"too far (distance={prox.Distance}, max={maxDistance})");
            return DockResult.Fail($"relative speed too high (relSpeed={prox.RelSpeed}, max={maxRelSpeed})");
        }

        var merged = MergeInventories(a.Inventory, b.Inventory);
        var survivor = new WorldVessel(aAligned, merged);

        var next = new List<WorldVessel>(_vessels.Count - 1);
        for (var i = 0; i < _vessels.Count; i++)
        {
            if (i == vesselIndexB)
                continue;
            if (i == vesselIndexA)
                next.Add(survivor);
            else
                next.Add(_vessels[i]);
        }

        _vessels.Clear();
        _vessels.AddRange(next);
        return DockResult.Ok();
    }

    /// <summary>All unordered pairs (i,j) with i &lt; j that currently <c>CanDock</c>.</summary>
    public IReadOnlyList<(int A, int B)> FindDockablePairs(double maxDistance, double maxRelSpeed)
    {
        var pairs = new List<(int, int)>();
        for (var i = 0; i < _vessels.Count; i++)
        {
            for (var j = i + 1; j < _vessels.Count; j++)
            {
                var a = _vessels[i];
                var b = _vessels[j];
                if (a.Vessel.DominantBodyId != b.Vessel.DominantBodyId)
                    continue;

                var mu = FindMu(a.Vessel.DominantBodyId);
                var aAl = AlignToUt(a.Vessel, UniversalTime);
                var bAl = AlignToUt(b.Vessel, UniversalTime);
                var prox = DockingProximity.Evaluate(aAl, bAl, mu, maxDistance, maxRelSpeed);
                if (prox.CanDock)
                    pairs.Add((i, j));
            }
        }

        return pairs;
    }

    private RailsVessel AlignToUt(RailsVessel vessel, double ut)
    {
        if (vessel.UniversalTime >= ut)
            return vessel;

        var dt = ut - vessel.UniversalTime;
        return RailsPropagator.Propagate(
            vessel, Bodies, BodyPositions, ut, maxStep: System.Math.Max(dt, 1e-3), BodyVelocities);
    }

    private double FindMu(int bodyId)
    {
        foreach (var b in Bodies)
        {
            if (b.Id == bodyId)
                return b.Mu;
        }

        throw new InvalidOperationException($"Unknown body id {bodyId}.");
    }

    /// <summary>
    /// Merge inventories: dry masses sum; tanks concatenated (A then B).
    /// Null + X → X; both null → null.
    /// </summary>
    public static ResourceInventory? MergeInventories(ResourceInventory? a, ResourceInventory? b)
    {
        if (a is null)
            return b;
        if (b is null)
            return a;
        var dry = a.DryMass + b.DryMass;
        var tanks = new List<ResourceTank>(a.Tanks.Count + b.Tanks.Count);
        tanks.AddRange(a.Tanks);
        tanks.AddRange(b.Tanks);
        return new ResourceInventory(dry, tanks);
    }

    private static Dictionary<int, Vec3> BuildDefaultPositions(IReadOnlyList<BodyRecord> bodies)
    {
        var map = new Dictionary<int, Vec3>();
        foreach (var b in bodies)
            map[b.Id] = Vec3.Zero;
        return map;
    }
}

/// <summary>Rails vessel plus optional inventory in a <see cref="World"/>.</summary>
public readonly record struct WorldVessel(RailsVessel Vessel, ResourceInventory? Inventory);

/// <summary>Result of <see cref="World.TryDock"/>.</summary>
public readonly record struct DockResult(bool Success, string? Reason)
{
    public static DockResult Ok() => new(true, null);
    public static DockResult Fail(string reason) => new(false, reason);
}
