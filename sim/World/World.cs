using Periapsis.Data.Config;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Save;
using Periapsis.Sim.Vessel;

namespace Periapsis.Sim.World;

/// <summary>
/// Multi-vessel rails scene: shared mission clock, fixed body map, dock/undock bookkeeping,
/// partial FLIGHTSTATE write-back. Not a full career save or soft-dock physics.
/// </summary>
public sealed class World
{
    private readonly List<WorldVessel> _vessels = new();
    private readonly Dictionary<int, Vec3> _bodyPositions;
    private readonly Dictionary<int, Vec3>? _bodyVelocities;
    private readonly bool _hasBodyEphemerides;

    public World(
        IReadOnlyList<BodyRecord> bodies,
        IReadOnlyDictionary<int, Vec3> bodyPositionsInertial,
        double universalTime = 0,
        IReadOnlyDictionary<int, Vec3>? bodyVelocitiesInertial = null)
    {
        Bodies = bodies ?? throw new ArgumentNullException(nameof(bodies));
        _bodyPositions = new Dictionary<int, Vec3>(bodyPositionsInertial ?? throw new ArgumentNullException(nameof(bodyPositionsInertial)));
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Ephemeris is not null)
            {
                _hasBodyEphemerides = true;
                break;
            }
        }

        _bodyVelocities = bodyVelocitiesInertial is not null
            ? new Dictionary<int, Vec3>(bodyVelocitiesInertial)
            : _hasBodyEphemerides
                ? new Dictionary<int, Vec3>()
                : null;
        UniversalTime = universalTime;
        SkippedUnknownRef = Array.Empty<string>();
    }

    public IReadOnlyList<BodyRecord> Bodies { get; }
    public IReadOnlyDictionary<int, Vec3> BodyPositions => _bodyPositions;
    public IReadOnlyDictionary<int, Vec3>? BodyVelocities => _bodyVelocities;

    /// <summary>Shared mission clock. After <see cref="AdvanceRails"/>, all vessel UTs equal this.</summary>
    public double UniversalTime { get; private set; }

    public IReadOnlyList<WorldVessel> Vessels => _vessels;

    /// <summary>Vessel names skipped by <see cref="FromFlightSave"/> due to unknown ORBIT REF.</summary>
    public IReadOnlyList<string> SkippedUnknownRef { get; private set; }

    public void AddVessel(
        RailsVessel vessel,
        ResourceInventory? inventory = null,
        IReadOnlyList<string>? partNames = null,
        string? sit = null,
        IReadOnlyList<CraftAssemblyPart>? assemblyParts = null)
    {
        Guard.ThrowIfNull(vessel);
        _vessels.Add(new WorldVessel(vessel, inventory, partNames, sit, assemblyParts));
    }

    /// <summary>Replace the rails vessel at <paramref name="index"/> (inventory / metadata retained).</summary>
    public void ReplaceVessel(int index, RailsVessel vessel)
    {
        Guard.ThrowIfNull(vessel);
        if (index < 0 || index >= _vessels.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var entry = _vessels[index];
        _vessels[index] = entry with { Vessel = vessel };
    }

    /// <summary>Replace the inventory at <paramref name="index"/> (vessel / metadata retained).</summary>
    public void ReplaceInventory(int index, ResourceInventory inventory)
    {
        Guard.ThrowIfNull(inventory);
        if (index < 0 || index >= _vessels.Count)
            throw new ArgumentOutOfRangeException(nameof(index));
        var entry = _vessels[index];
        _vessels[index] = entry with { Inventory = inventory };
    }

    /// <summary>
    /// Set shared mission clock (e.g. after multi-burn rails execute that advances vessel UT).
    /// Does not re-propagate vessels.
    /// </summary>
    public void SetUniversalTime(double universalTime)
    {
        if (universalTime < 0)
            throw new ArgumentOutOfRangeException(nameof(universalTime), "UT must be ≥ 0.");
        UniversalTime = universalTime;
    }

    /// <summary>
    /// Advance every rails vessel to <c>UniversalTime + deltaTime</c> (shared clock).
    /// When bodies have ephemerides, their positions (and velocities) are recomputed from
    /// Keplerian propagation each tick. Each vessel UT is set to the shared UT.
    /// </summary>
    public void AdvanceRails(double deltaTime, double maxStep) =>
        AdvanceRailsCore(deltaTime, maxStep, skipVesselIndex: null);

    /// <summary>
    /// Same as <see cref="AdvanceRails"/> but leaves vessel <paramref name="skipVesselIndex"/>
    /// unchanged (caller is integrating that vessel in physics). Still advances the shared clock
    /// and body ephemerides.
    /// </summary>
    public void AdvanceRailsExcept(int skipVesselIndex, double deltaTime, double maxStep)
    {
        if (skipVesselIndex < 0 || skipVesselIndex >= _vessels.Count)
            throw new ArgumentOutOfRangeException(nameof(skipVesselIndex));
        AdvanceRailsCore(deltaTime, maxStep, skipVesselIndex);
    }

    private void AdvanceRailsCore(double deltaTime, double maxStep, int? skipVesselIndex)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (maxStep <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxStep));
        if (deltaTime == 0)
            return;

        var targetUt = UniversalTime + deltaTime;

        if (_hasBodyEphemerides)
            UpdateBodyPositions(targetUt);

        for (var i = 0; i < _vessels.Count; i++)
        {
            if (skipVesselIndex is int skip && i == skip)
                continue;

            var entry = _vessels[i];
            // Physics-integrated vessels can sit ahead of the shared world clock.
            // Propagate throws if timeEnd < vessel UT; skip rather than abort the step
            // (which left the Unity host without a CaptureFrame and a blank planet).
            if (entry.Vessel.UniversalTime > targetUt)
                continue;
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

    private void UpdateBodyPositions(double universalTime)
    {
        var (positions, velocities) = BodyPropagator.ComputeAll(Bodies, universalTime);
        foreach (var kv in positions)
            _bodyPositions[kv.Key] = kv.Value;
        if (_bodyVelocities is not null)
        {
            foreach (var kv in velocities)
                _bodyVelocities[kv.Key] = kv.Value;
        }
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
        Guard.ThrowIfNull(configText);
        Guard.ThrowIfNull(bodies);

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
            loaded.Add(new WorldVessel(vessel, Inventory: null, PartNames: snap.PartNames, Sit: snap.Sit));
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
    /// Partial FLIGHTSTATE tree: UT pair + VESSEL nodes with name, optional sit, ORBIT, PART names.
    /// Not a full career GAME document.
    /// </summary>
    public ConfigNode ToFlightStateTree()
    {
        var children = new List<ConfigElement>
        {
            new ConfigPair("UT", ConfigWriter.FormatFloat(UniversalTime)),
        };

        foreach (var entry in _vessels)
            children.Add(BuildVesselNode(entry));

        return new ConfigNode("FLIGHTSTATE", children);
    }

    /// <summary>Serialize <see cref="ToFlightStateTree"/> via <see cref="ConfigWriter"/>.</summary>
    public string ToFlightSaveText()
    {
        var file = new ConfigFile(new ConfigElement[] { ToFlightStateTree() });
        return ConfigWriter.WriteToString(file);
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
        var partNames = MergePartNames(a.PartNames, b.PartNames);
        var asmParts = MergeAssemblyParts(a.AssemblyParts, b.AssemblyParts);
        var survivor = new WorldVessel(aAligned, merged, partNames, a.Sit ?? b.Sit, asmParts);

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

    /// <summary>
    /// Remove a vessel by index. Skips the index if out of range. Updates world UT only
    /// when the removed vessel was the last one (clears vessels, UT stays). Does not touch
    /// ephemeris or other bookkeeping — intended for session teardown, not physics transitions.
    /// </summary>
    public void RemoveVessel(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= _vessels.Count)
            return;
        _vessels.RemoveAt(vesselIndex);
    }

    /// <summary>
    /// Synthetic undock: split inventory (fractionMass to B), clone orbit, offset B along radial
    /// by <paramref name="separationDistance"/>, re-elementise B. A keeps original state.
    /// Works without inventory (both stay null; B still spawned). No prior dock required.
    /// Bookkeeping only — not joint physics or decoupler Δv.
    /// </summary>
    public UndockResult Undock(
        int vesselIndex,
        double fractionMass = 0.5,
        double separationDistance = 10.0) =>
        SplitVessel(vesselIndex, fractionMass, separationDistance, nameSuffix: "-undock");

    /// <summary>
    /// Free-play decouple: same bookkeeping split as <see cref="Undock"/> without requiring a prior dock.
    /// New vessel name suffix is <c>-debris</c> (operator free-flight debris/stage, not a mission undock).
    /// </summary>
    public UndockResult Decouple(
        int vesselIndex,
        double fractionMass = 0.5,
        double separationDistance = 10.0) =>
        SplitVessel(vesselIndex, fractionMass, separationDistance, nameSuffix: "-debris");

    /// <summary>Shared mass/orbit split used by undock and free-play decouple.</summary>
    private UndockResult SplitVessel(
        int vesselIndex,
        double fractionMass,
        double separationDistance,
        string nameSuffix)
    {
        if (vesselIndex < 0 || vesselIndex >= _vessels.Count)
            return UndockResult.Fail("vesselIndex out of range");
        if (fractionMass <= 0 || fractionMass >= 1)
            return UndockResult.Fail("fractionMass must be in (0, 1)");
        if (separationDistance < 0)
            return UndockResult.Fail("separationDistance must be ≥ 0");

        var parent = _vessels[vesselIndex];
        var vesselA = AlignToUt(parent.Vessel, UniversalTime);
        var mu = FindMu(vesselA.DominantBodyId);
        var stateA = vesselA.RelativeState(mu);

        ResourceInventory? invA = parent.Inventory;
        ResourceInventory? invB = null;
        if (parent.Inventory is ResourceInventory inv)
        {
            var split = SplitInventory(inv, fractionMass);
            if (split is null)
                return UndockResult.Fail("cannot split inventory while keeping both dry masses > 0");
            invA = split.Value.A;
            invB = split.Value.B;
        }

        // Offset B radially outward (or along +X if r≈0)
        var radial = stateA.Position.Magnitude > 1e-9
            ? stateA.Position.Normalized
            : Vec3.UnitX;
        var posB = stateA.Position + radial * separationDistance;
        var stateB = new StateVector(posB, stateA.Velocity);
        var elB = TwoBody.ElementsFromState(mu, stateB, epoch: UniversalTime, bodyRefId: vesselA.DominantBodyId);
        var nameB = (vesselA.Name ?? "Vessel") + nameSuffix;
        var railsB = new RailsVessel(vesselA.DominantBodyId, elB, UniversalTime, nameB);

        // Split part name lists roughly in half if present
        var (partsA, partsB) = SplitPartNames(parent.PartNames, fractionMass);

        // Split and rebase assembly parts the same way
        var (asmA, asmB) = SplitAssemblyParts(parent.AssemblyParts, fractionMass);

        _vessels[vesselIndex] = new WorldVessel(vesselA, invA, partsA, parent.Sit, asmA);
        _vessels.Add(new WorldVessel(railsB, invB, partsB, parent.Sit, asmB));
        return UndockResult.Ok(_vessels.Count - 1);
    }

    /// <summary>
    /// FreePlay staging tail-split: move the last <paramref name="tailCount"/> parts
    /// off vessel <paramref name="vesselIndex"/> as a new debris vessel.
    /// Must leave at least 1 part on the primary. Poses rebased so each vessel's
    /// first remaining part sits at local origin.
    /// </summary>
    public UndockResult TailSplit(int vesselIndex, int tailCount = 1, double separationDistance = 5.0)
    {
        if (vesselIndex < 0 || vesselIndex >= _vessels.Count)
            return UndockResult.Fail("vesselIndex out of range");
        if (tailCount < 1)
            return UndockResult.Fail("tailCount must be ≥ 1");

        var parent = _vessels[vesselIndex];
        var partCount = parent.AssemblyParts?.Count ?? parent.PartNames?.Count ?? 0;
        if (partCount - tailCount < 1)
            return UndockResult.Fail("must leave at least 1 part on primary");

        var vesselA = AlignToUt(parent.Vessel, UniversalTime);
        var mu = FindMu(vesselA.DominantBodyId);
        var stateA = vesselA.RelativeState(mu);

        // Offset debris radially
        var radial = stateA.Position.Magnitude > 1e-9
            ? stateA.Position.Normalized
            : Vec3.UnitX;
        var posB = stateA.Position + radial * separationDistance;
        var stateB = new StateVector(posB, stateA.Velocity);
        var elB = TwoBody.ElementsFromState(mu, stateB, epoch: UniversalTime, bodyRefId: vesselA.DominantBodyId);
        var nameB = (vesselA.Name ?? "Vessel") + "-debris";
        var railsB = new RailsVessel(vesselA.DominantBodyId, elB, UniversalTime, nameB);

        // Split names
        var allNames = parent.PartNames;
        IReadOnlyList<string>? namesA = null;
        IReadOnlyList<string>? namesB = null;
        if (allNames is { Count: > 0 })
        {
            var countA = allNames.Count - tailCount;
            namesA = allNames.Take(countA).ToList();
            namesB = allNames.Skip(countA).ToList();
        }

        // Split and rebase assembly parts
        var (asmA, asmB) = SplitTailAssemblyParts(parent.AssemblyParts, tailCount);

        // Split inventory: debris gets no inventory (stage jettison, not mass-fraction)
        _vessels[vesselIndex] = new WorldVessel(vesselA, parent.Inventory, namesA, parent.Sit, asmA);
        _vessels.Add(new WorldVessel(railsB, Inventory: null, namesB, parent.Sit, asmB));
        return UndockResult.Ok(_vessels.Count - 1);
    }

    private static (IReadOnlyList<CraftAssemblyPart>? A, IReadOnlyList<CraftAssemblyPart>? B) SplitTailAssemblyParts(
        IReadOnlyList<CraftAssemblyPart>? parts, int tailCount)
    {
        if (parts is null || parts.Count == 0)
            return (null, null);

        var countA = parts.Count - tailCount;
        var listA = RebaseParts(parts.Take(countA).ToList());
        var listB = RebaseParts(parts.Skip(countA).ToList());
        return (listA, listB);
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

    private ConfigNode BuildVesselNode(WorldVessel entry)
    {
        var kids = new List<ConfigElement>();
        if (!string.IsNullOrEmpty(entry.Vessel.Name))
            kids.Add(new ConfigPair("name", entry.Vessel.Name));
        if (!string.IsNullOrEmpty(entry.Sit))
            kids.Add(new ConfigPair("sit", entry.Sit));

        // ORBIT at current UT: re-elementise so EPH matches world clock
        var mu = FindMu(entry.Vessel.DominantBodyId);
        var aligned = AlignToUt(entry.Vessel, UniversalTime);
        var state = aligned.RelativeState(mu);
        var el = TwoBody.ElementsFromState(mu, state, epoch: UniversalTime, bodyRefId: aligned.DominantBodyId);
        kids.Add(OrbitConfigMap.ToNode(el));

        var parts = entry.PartNames;
        if (parts is null || parts.Count == 0)
        {
            kids.Add(new ConfigNode("PART", new ConfigElement[]
            {
                new ConfigPair("name", "placeholder"),
            }));
        }
        else
        {
            foreach (var pn in parts)
            {
                kids.Add(new ConfigNode("PART", new ConfigElement[]
                {
                    new ConfigPair("name", pn),
                }));
            }
        }

        return new ConfigNode("VESSEL", kids);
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

    /// <summary>
    /// Split inventory: B gets fractionMass of dry and of each tank amount; A keeps the rest.
    /// Both dry masses must remain &gt; 0.
    /// </summary>
    public static (ResourceInventory A, ResourceInventory B)? SplitInventory(
        ResourceInventory inv,
        double fractionToB)
    {
        var dryB = inv.DryMass * fractionToB;
        var dryA = inv.DryMass - dryB;
        if (dryA <= 0 || dryB <= 0)
            return null;

        var tanksA = new List<ResourceTank>(inv.Tanks.Count);
        var tanksB = new List<ResourceTank>(inv.Tanks.Count);
        foreach (var t in inv.Tanks)
        {
            var amountB = t.Amount * fractionToB;
            var amountA = t.Amount - amountB;
            // Keep full max on both copies for simplicity
            tanksA.Add(new ResourceTank(t.Definition, amountA, t.MaxAmount, t.Stage, t.FlowMode));
            tanksB.Add(new ResourceTank(t.Definition, amountB, t.MaxAmount, t.Stage, t.FlowMode));
        }

        return (
            new ResourceInventory(dryA, tanksA, inv.CurrentStage),
            new ResourceInventory(dryB, tanksB, inv.CurrentStage));
    }

    private static IReadOnlyList<string>? MergePartNames(
        IReadOnlyList<string>? a,
        IReadOnlyList<string>? b)
    {
        if (a is null || a.Count == 0)
            return b;
        if (b is null || b.Count == 0)
            return a;
        var list = new List<string>(a.Count + b.Count);
        list.AddRange(a);
        list.AddRange(b);
        return list;
    }

    /// <summary>
    /// Merge assembly parts: A then B appended (no frame alignment — dock concat is dumb).
    /// </summary>
    private static IReadOnlyList<CraftAssemblyPart>? MergeAssemblyParts(
        IReadOnlyList<CraftAssemblyPart>? a,
        IReadOnlyList<CraftAssemblyPart>? b)
    {
        if (a is null || a.Count == 0)
            return b;
        if (b is null || b.Count == 0)
            return a;
        var list = new List<CraftAssemblyPart>(a.Count + b.Count);
        list.AddRange(a);
        list.AddRange(b);
        return list;
    }

    private static (IReadOnlyList<string>? A, IReadOnlyList<string>? B) SplitPartNames(
        IReadOnlyList<string>? names,
        double fractionToB)
    {
        if (names is null || names.Count == 0)
            return (null, null);
        if (names.Count == 1)
            return (names, names); // both keep same type label

        var nB = System.Math.Max(1, (int)System.Math.Round(names.Count * fractionToB));
        nB = System.Math.Min(nB, names.Count - 1);
        var a = names.Take(names.Count - nB).ToList();
        var b = names.Skip(names.Count - nB).ToList();
        return (a, b);
    }

    /// <summary>
    /// Split assembly parts the same way as <see cref="SplitPartNames"/>, then rebase
    /// each subset so its first remaining part sits at local origin in vessel-body frame.
    /// </summary>
    private static (IReadOnlyList<CraftAssemblyPart>? A, IReadOnlyList<CraftAssemblyPart>? B) SplitAssemblyParts(
        IReadOnlyList<CraftAssemblyPart>? parts,
        double fractionToB)
    {
        if (parts is null || parts.Count == 0)
            return (null, null);
        if (parts.Count == 1)
            return (parts, parts);

        var nB = System.Math.Max(1, (int)System.Math.Round(parts.Count * fractionToB));
        nB = System.Math.Min(nB, parts.Count - 1);
        var countA = parts.Count - nB;

        var listA = RebaseParts(parts.Take(countA).ToList());
        var listB = RebaseParts(parts.Skip(countA).ToList());
        return (listA, listB);
    }

    /// <summary>
    /// Rebase a part list so its first part sits at local origin in vessel-body frame.
    /// Subtracts the first part's assembly-frame pose (mapped to body frame) from all parts.
    /// </summary>
    private static IReadOnlyList<CraftAssemblyPart> RebaseParts(List<CraftAssemblyPart> parts)
    {
        if (parts.Count == 0)
            return parts;

        var origin = CraftAssembly.AssemblyToBodyPose(parts[0].LocalPose);
        var originInverse = new Pose(
            origin.Rotation.Inverse.Rotate(-origin.Position),
            origin.Rotation.Inverse);

        var rebased = new List<CraftAssemblyPart>(parts.Count);
        for (var i = 0; i < parts.Count; i++)
        {
            var bodyPose = CraftAssembly.AssemblyToBodyPose(parts[i].LocalPose);
            // Subtract origin: local = originInverse * bodyPose
            var localPos = originInverse.Rotation.Rotate(bodyPose.Position) + originInverse.Position;
            var localRot = (originInverse.Rotation * bodyPose.Rotation).Normalized;
            rebased.Add(new CraftAssemblyPart(
                parts[i].PartInstanceId,
                parts[i].PartName,
                new Pose(localPos, localRot),
                parts[i].Mass,
                parts[i].Stage,
                parts[i].AftExtentBelowOrigin));
        }
        return rebased;
    }

    private static Dictionary<int, Vec3> BuildDefaultPositions(IReadOnlyList<BodyRecord> bodies)
    {
        var map = new Dictionary<int, Vec3>();
        foreach (var b in bodies)
            map[b.Id] = Vec3.Zero;
        return map;
    }
}

/// <summary>Rails vessel plus optional inventory and export metadata in a <see cref="World"/>.</summary>
public readonly record struct WorldVessel(
    RailsVessel Vessel,
    ResourceInventory? Inventory,
    IReadOnlyList<string>? PartNames = null,
    string? Sit = null,
    IReadOnlyList<CraftAssemblyPart>? AssemblyParts = null);

/// <summary>Result of <see cref="World.TryDock"/>.</summary>
public readonly record struct DockResult(bool Success, string? Reason)
{
    public static DockResult Ok() => new(true, null);
    public static DockResult Fail(string reason) => new(false, reason);
}

/// <summary>Result of <see cref="World.Undock"/>.</summary>
public readonly record struct UndockResult(bool Success, string? Reason, int NewVesselIndex)
{
    public static UndockResult Ok(int newIndex) => new(true, null, newIndex);
    public static UndockResult Fail(string reason) => new(false, reason, -1);
}
