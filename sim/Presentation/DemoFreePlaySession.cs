using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Orbit;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Time;
using Periapsis.Sim.Vessel;
using SimWorld = Periapsis.Sim.World.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Thin free-play session for presentation hosts (Unity U2, tests).
/// Default <see cref="Step"/> is rails-only; <see cref="SetControls"/> enables a powered path.
/// Demo content only — no reference-install load (U4). No UnityEngine types.
/// </summary>
public sealed class DemoFreePlaySession
{
    public const int DefaultBodyId = 2;
    public const double DefaultAltitudeMetres = 200_000;
    public const double RailsMaxStep = 60.0;
    public const double PhysicsMaxStep = 0.05;
    public const int PrimaryVesselIndex = 0;

    /// <summary>
    /// <c>LaunchPadLevel1</c> geodetic pad. docs/17-ksc-facility-data.md §7.3 [P]:
    /// longitude assumes the space-centre frame's +x axis points east.
    /// </summary>
    public const double StockPadLatitudeDegrees = -0.096910;

    /// <summary>docs/17-ksc-facility-data.md §7.3 [P].</summary>
    public const double StockPadLongitudeDegrees = -74.557674;

    /// <summary>Pad deck height above the paved plateau (docs/17 §7.2).</summary>
    public const double StockPadHeightAbovePlateauMetres = 24.835;

    /// <summary>
    /// Max surface-relative speed (m/s) that still counts as a landing.
    /// Above this, contact is a crash. ~80 m/s is a short hop or a braked
    /// deorbit; leftover orbital speed is far above.
    /// </summary>
    public const double LandSpeedThresholdMetresPerSecond = 80.0;

    private FlightControls _controls;
    private FlightSession? _flight;
    private readonly SimpleThruster _thruster;

    private DemoFreePlaySession(
        SimWorld world,
        string bodiesSource,
        string? craftSource,
        SimpleThruster thruster,
        FlightControls controls,
        FlightSession? flight,
        Vec3 padBodyFixedPosition,
        int padBodyId,
        bool spawnedOnPad,
        BodyElevationSampler? elevationSampler,
        double aftClearance)
    {
        World = world;
        BodiesSource = bodiesSource;
        CraftSource = craftSource;
        _thruster = thruster;
        _controls = controls;
        _flight = flight;
        PadBodyFixedPosition = padBodyFixedPosition;
        PadBodyId = padBodyId;
        SpawnedOnPad = spawnedOnPad;
        ElevationSampler = elevationSampler;
        IsLanded = spawnedOnPad;
        AftClearance = aftClearance;
    }

    public SimWorld World { get; }
    public string BodiesSource { get; }
    public string? CraftSource { get; }
    public double UniversalTime => World.UniversalTime;
    public int VesselCount => World.Vessels.Count;

    /// <summary>Last commanded / integrated controls (seeded at create, updated by <see cref="Step"/>).</summary>
    public FlightControls CurrentControls => _controls;

    /// <summary>Rails unless a live physics session is in progress.</summary>
    public FlightMode FlightMode =>
        _flight is { Mode: FlightMode.Physics } ? FlightMode.Physics : FlightMode.Rails;

    /// <summary>Primary vessel inventory, or null when the probe fallback has no tanks.</summary>
    public ResourceInventory? PrimaryInventory =>
        World.Vessels.Count > PrimaryVesselIndex
            ? World.Vessels[PrimaryVesselIndex].Inventory
            : null;

    /// <summary>
    /// When true, a powered step still burns for thrust but the pre-step inventory
    /// is written back (FreePlay debug). Default false so tests drain normally.
    /// </summary>
    public bool UnlimitedPropellant { get; set; }

    /// <summary>Resolved body-fixed pad point (stock coordinate or demo +X fallback).</summary>
    public Vec3 PadBodyFixedPosition { get; }

    /// <summary>
    /// Same aft-clearance offset (metres) <see cref="Vessel.CraftSpawn.ToSurface"/> already adds to
    /// <see cref="PadBodyFixedPosition"/>'s magnitude at spawn (Block 6:
    /// <c>CraftAssembly.AftClearance</c>) — captured once here, at the same place
    /// <see cref="PadBodyFixedPosition"/> itself is first resolved, so <see cref="PinToPad"/> can
    /// replicate that same correction instead of pinning to the raw, uncorrected pad point. Zero
    /// for the probe fallback (no craft) or a craft with no resolvable mass data — in both cases the
    /// pad-relative logic below degrades to exactly its pre-Block-12 behaviour.
    /// </summary>
    public double AftClearance { get; }

    /// <summary>
    /// Pad location in the body-centred inertial frame at the current UT
    /// (body-fixed point spun by <see cref="BodyRecord.RotationAngleAt"/>).
    /// </summary>
    public Vec3 CurrentPadInertialPosition
    {
        get
        {
            var body = FindBody(World, PadBodyId);
            return BodyFixedFrame.ToInertial(
                PadBodyFixedPosition, body.RotationAngleAt(UniversalTime));
        }
    }

    /// <summary>Body the pad is attached to (the Create <c>bodyId</c>).</summary>
    public int PadBodyId { get; }

    /// <summary>True when this session's primary vessel was spawned on the pad.</summary>
    public bool SpawnedOnPad { get; }

    /// <summary>Home-body elevation reader when a stock catalogue supplied one; otherwise null.</summary>
    public BodyElevationSampler? ElevationSampler { get; }

    /// <summary>Parked on contact (pad or any surface) with <c>v = ω × r</c>.</summary>
    public bool IsLanded { get; private set; }

    /// <summary>Hit the surface faster than <see cref="LandSpeedThresholdMetresPerSecond"/>.</summary>
    public bool IsCrashed { get; private set; }

    /// <summary>
    /// Player view / speed frame. Default <see cref="FlightViewMode.Auto"/> follows
    /// periapsis vs the body's space line; <see cref="CycleViewMode"/> locks Surface,
    /// Orbit, or Docking.
    /// </summary>
    public FlightViewMode ViewMode { get; private set; } = FlightViewMode.Auto;

    /// <summary>
    /// True while still on the launch pad (not a hop-land elsewhere).
    /// Inertial velocity is the ground's spin (<c>ω × r</c>), not zero.
    /// </summary>
    public bool IsRestingOnPad =>
        SpawnedOnPad
        && IsLanded
        && !IsCrashed
        && _controls.Throttle == 0
        && PrimaryPhysics is { } phys
        && IsOnPadDeck(phys);

    /// <summary>Configured vacuum thrust (N) at throttle 1. Independent of current throttle.</summary>
    public double ThrustForceNewtons => _thruster.ThrustForceNewtons;

    /// <summary>
    /// Thrust-to-weight ratio at full throttle on the primary body's surface.
    /// TWR = thrust / (mass * g). Returns 0 if mass or gravity is unknown.
    /// </summary>
    public double InitialTWR
    {
        get
        {
            if (World.Vessels.Count == 0)
                return 0;
            var vessel = World.Vessels[PrimaryVesselIndex].Vessel;
            var body = FindBody(World, vessel.DominantBodyId);
            var mass = PrimaryInventory?.TotalMass ?? 0;
            if (mass <= 0 || body.EquatorialRadius is not double R || R <= 0)
                return 0;
            var g = body.Mu / (R * R);
            return ThrustForceNewtons / (mass * g);
        }
    }

    /// <summary>Live physics state of the primary vessel, or null when on rails.</summary>
    public PhysicsState? PrimaryPhysics =>
        _flight is { Mode: FlightMode.Physics, ActivePhysics: { } phys } ? phys : null;

    /// <summary>
    /// Body-relative (r, v) of the primary vessel: physics state when a physics session
    /// is live (so a parked pad is v ≈ 0, not the fictional circular bookkeeping speed).
    /// </summary>
    public bool TryGetPrimaryRelativeState(out StateVector state, out BodyRecord body)
    {
        if (World.Vessels.Count > PrimaryVesselIndex)
        {
            if (PrimaryPhysics is { } phys)
            {
                body = FindBody(World, phys.DominantBodyId);
                state = phys.RelativeState;
                return true;
            }

            var vessel = World.Vessels[PrimaryVesselIndex].Vessel;
            body = FindBody(World, vessel.DominantBodyId);
            state = vessel.RelativeState(body.Mu);
            return true;
        }

        state = default;
        body = default;
        return false;
    }

    /// <summary>
    /// True while Auto would pick Surface: landed/crashed, or periapsis still at
    /// or below this body's <see cref="SpaceBoundary"/>.
    /// </summary>
    public bool PrimaryUsesRadialCameraUp()
    {
        if (!TryGetPrimaryRelativeState(out var state, out var body))
            return false;
        return SpaceBoundary.UseRadialCameraUp(body, state, IsLanded || IsCrashed);
    }

    /// <summary>
    /// Resolved view: Auto becomes Surface or Orbit; a locked mode is returned as-is.
    /// Camera and (later) the navball should read this, not <see cref="ViewMode"/> raw.
    /// </summary>
    public FlightViewMode EffectiveViewMode
    {
        get
        {
            if (ViewMode != FlightViewMode.Auto)
                return ViewMode;
            return PrimaryUsesRadialCameraUp() ? FlightViewMode.Surface : FlightViewMode.Orbit;
        }
    }

    /// <summary>Cycle Auto → Surface → Orbit → Docking (negative <paramref name="direction"/> reverses).</summary>
    public void CycleViewMode(int direction = 1)
    {
        var next = ((int)ViewMode + direction) % 4;
        if (next < 0)
            next += 4;
        ViewMode = (FlightViewMode)next;
    }

    /// <summary>Lock or return to Auto. Used by tests and a future UI control.</summary>
    public void SetViewMode(FlightViewMode mode) => ViewMode = mode;

    /// <summary>
    /// Speed in the current view frame: surface-relative, orbital (inertial about
    /// the attractor), or target-relative. Docking has no target yet, so it
    /// reports orbital speed and <paramref name="hasTarget"/> is false — the
    /// navball can swap this the moment a target exists.
    /// </summary>
    public bool TryGetPrimaryViewSpeed(out double speedMetresPerSecond, out bool hasTarget)
    {
        hasTarget = false;
        speedMetresPerSecond = 0;
        if (!TryGetPrimaryRelativeState(out var state, out var body))
            return false;

        switch (EffectiveViewMode)
        {
            case FlightViewMode.Surface:
                var surface = BodyFixedFrame.SurfaceVelocity(state.Position, body.RotationPeriod);
                speedMetresPerSecond = (state.Velocity - surface).Magnitude;
                return true;
            case FlightViewMode.Docking:
                // No target vessel yet. Orbital speed is the honest fallback.
                speedMetresPerSecond = state.Velocity.Magnitude;
                return true;
            default:
                speedMetresPerSecond = state.Velocity.Magnitude;
                return true;
        }
    }

    /// <summary>
    /// Sea-level altitude is <c>|r| − R</c> (the water plane / equatorial datum).
    /// Radar altitude is <c>|r| − contact</c>, where contact is dry ground or sea
    /// level, whichever is higher — so a pad on a coastal plateau does not read
    /// as "140 m above ground" just because the ocean is next door.
    /// </summary>
    public bool TryGetPrimaryAltitudes(out double radarMetres, out double seaLevelMetres)
    {
        radarMetres = 0;
        seaLevelMetres = 0;
        if (!TryGetPrimaryRelativeState(out var state, out var body))
            return false;
        if (body.EquatorialRadius is not double R || R <= 0)
        {
            seaLevelMetres = state.Position.Magnitude;
            radarMetres = seaLevelMetres;
            return true;
        }

        seaLevelMetres = state.Position.Magnitude - R;
        var bodyFixed = BodyFixedFrame.FromInertial(
            state.Position, body.RotationAngleAt(UniversalTime));
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bodyFixed);
        var contact = SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon);
        radarMetres = state.Position.Magnitude - contact;
        return true;
    }

    /// <summary>
    /// Body-fixed pad position at stock <c>LaunchPadLevel1</c> coordinate.
    /// </summary>
    public static Vec3 ResolvePadBodyFixedPosition(
        BodyRecord body,
        BodyElevationSampler? elevationSampler = null)
    {
        if (body.EquatorialRadius is not double R || R <= 0)
            throw new ArgumentException(
                "ResolvePadBodyFixedPosition requires BodyRecord.EquatorialRadius > 0.",
                nameof(body));

        var lat = StockPadLatitudeDegrees * System.Math.PI / 180.0;
        var lon = StockPadLongitudeDegrees * System.Math.PI / 180.0;
        // Place at stock geodetic (lat, lon). Sample height with the mesh/UV
        // longitude so the deck sits on the painted plateau, not a texel 90° away.
        var dir = BodyFixedFrame.ToCartesian(lat, lon, 1.0);
        var (elat, elon, _) = BodyFixedFrame.ToElevationSpherical(dir);
        var ground = elevationSampler is null
            ? R
            : SurfaceQuery.GroundRadius(body, elevationSampler, elat, elon);
        return BodyFixedFrame.ToCartesian(lat, lon, ground + StockPadHeightAbovePlateauMetres);
    }

    /// <summary>
    /// Create a free-play session: circular orbit on <paramref name="bodyId"/> at
    /// <paramref name="altitudeAboveSurface"/> using the provided craft, else a probe.
    /// Pass <paramref name="spawnOnPad"/> to start parked at the resolved pad instead.
    /// Bodies must come from <paramref name="bodiesConfigText"/> (stock extraction).
    /// </summary>
    public static DemoFreePlaySession Create(
        int bodyId = DefaultBodyId,
        double altitudeAboveSurface = DefaultAltitudeMetres,
        string? bodiesConfigText = null,
        bool spawnOnPad = false,
        BodyElevationSampler? elevationSampler = null,
        string? externalCraftPath = null,
        PartCatalogue? externalPartCatalogue = null,
        IReadOnlyDictionary<string, double>? externalResourceDensities = null)
    {
        if (string.IsNullOrEmpty(bodiesConfigText))
            throw new ArgumentException(
                "bodiesConfigText is required (generate from stock via StockBodyConfigGenerator).",
                nameof(bodiesConfigText));

        var cat = BodyCatalogueConfig.Parse(bodiesConfigText);
        var bodies = cat.ToList();
        string bodiesSource = "<generated>";

        if (!bodies.Any(b => b.Id == bodyId))
            throw new InvalidOperationException($"Body id {bodyId} not in catalogue.");

        var body = bodies.First(b => b.Id == bodyId);
        var padPosition = ResolvePadBodyFixedPosition(body, elevationSampler);
        var positions = HasAnyEphemeris(bodies)
            ? BodyPropagator.ComputePositions(bodies, universalTime: 0)
            : BodyLayout.DemoLayout(bodies);
        var velocities = HasAnyEphemeris(bodies)
            ? BodyPropagator.ComputeVelocities(bodies, universalTime: 0)
            : null;
        var world = new SimWorld(bodies, positions, universalTime: 0, velocities);

        string? craftSource = null;
        var thruster = DemoEngineModule.CreateFallbackThruster();
        var aftClearance = 0.0;

        // Try external craft path (player craft from install)
        if (!string.IsNullOrEmpty(externalCraftPath) && File.Exists(externalCraftPath))
        {
            var parts = externalPartCatalogue;
            if (parts != null)
            {
                var craft = CraftDocument.Parse(File.ReadAllText(externalCraftPath));

                // Stock KSP units → SI: part mass is tonnes (×1000 → kg),
                // maxThrust is kN (×1000 → N).
                var effectiveParts = ConvertStockPartMassesToSi(parts);

                var densities = externalResourceDensities;

                var assembly = CraftAssembly.Build(craft, effectiveParts, densities);
                var partNames = assembly.Parts.Select(p => p.PartName).ToList();
                var assemblyParts = assembly.Parts;
                // Block 12 (Bug B): same value CraftSpawn.ToSurface's bodyFixedPosition branch below
                // adds to padPosition's magnitude — captured here so PinToPad can replicate it later.
                aftClearance = assembly.AftClearance;

                var spawn = spawnOnPad
                    ? CraftSpawn.ToSurface(
                        craft,
                        effectiveParts,
                        body,
                        universalTime: 0,
                        allowMissingParts: true,
                        useAssemblyCom: true,
                        resourceDensities: densities,
                        currentStage: 1,
                        bodyFixedPosition: padPosition)
                    : CraftSpawn.ToCircularOrbit(
                        craft,
                        effectiveParts,
                        body,
                        altitudeAboveSurface,
                        universalTime: 0,
                        allowMissingParts: true,
                        useAssemblyCom: true,
                        resourceDensities: densities,
                        currentStage: 1);
                world.AddVessel(spawn.Vessel, spawn.Inventory, partNames, sit: null, assemblyParts: assemblyParts);
                craftSource = externalCraftPath;

                // Thruster cascade: demo.engine → stock ModuleEngines → fallback
                if (DemoEngineModule.TryFindFirst(craft, effectiveParts, out var spec))
                    thruster = DemoEngineModule.ToThruster(spec);
                else if (DemoEngineModule.TryCreateStockThruster(craft, effectiveParts, out var stockThruster))
                    thruster = stockThruster;

                // Diagnostic: log mass/thrust/TWR so unit issues are visible
                if (spawn.Inventory != null)
                {
                    var dbgMass = spawn.Inventory.TotalMass;
                    var dbgThrust = thruster.ThrustForceNewtons;
                    var dbgR = body.EquatorialRadius ?? 1.0;
                    var dbgG = body.Mu / (dbgR * dbgR);
                    var dbgTwr = dbgMass > 0 ? dbgThrust / (dbgMass * dbgG) : 0;
                    System.Diagnostics.Debug.WriteLine(
                        $"[Periapsis] Craft: mass={dbgMass:F1}kg thrust={dbgThrust:F1}N " +
                        $"g={dbgG:F3}m/s² TWR={dbgTwr:F3}");
                }
            }
        }

        // Probe fallback when no craft files available
        if (world.Vessels.Count == 0)
        {
            if (spawnOnPad)
            {
                var padRails = CraftSpawn.CircularBookkeepingAt(body, padPosition, 0, "DemoProbe");
                world.AddVessel(padRails);
            }
            else
            {
                var R = body.EquatorialRadius ?? 600_000;
                var radius = R + altitudeAboveSurface;
                var elements = new Periapsis.Sim.Orbit.OrbitalElements(radius, 0, 0, 0, 0, 0, 0, bodyId);
                world.AddVessel(new RailsVessel(bodyId, elements, universalTime: 0, name: "DemoProbe"));
            }
        }

        FlightSession? flight = null;
        if (spawnOnPad)
        {
            var mass = world.Vessels[PrimaryVesselIndex].Inventory?.TotalMass ?? 1.0;
            // Block 12 (Bug B): CraftSpawn.SurfacePhysicsState takes a bare bodyFixedPosition with
            // no knowledge of assembly CoM/AftClearance — mirror the exact same correction
            // CraftSpawn.ToSurface's own bodyFixedPosition branch applies to padPosition, so the
            // live physics state this session actually steps (not just the ToSurface RailsVessel
            // bookkeeping written to World.Vessels) starts at the same AftClearance-corrected pad
            // radius that IsOnPadDeck/PinToPad now compare against and pin to. Zero AftClearance
            // reproduces padPosition exactly (no craft / no resolvable mass data).
            var correctedPadPosition = aftClearance != 0.0
                ? padPosition.Normalized * (padPosition.Magnitude + aftClearance)
                : padPosition;
            var phys = CraftSpawn.SurfacePhysicsState(
                body, universalTime: 0, mass, bodyFixedPosition: correctedPadPosition);
            flight = FlightSession.FromPhysics(phys, name: world.Vessels[PrimaryVesselIndex].Vessel.Name);
        }

        var controls = new FlightControls(0, SeedAttitude(world, flight?.ActivePhysics, spawnOnPad));
        return new DemoFreePlaySession(
            world, bodiesSource, craftSource, thruster, controls,
            flight, padPosition, bodyId, spawnOnPad, elevationSampler, aftClearance);
    }

    /// <summary>Replace the commanded controls (consumed on the next <see cref="Step"/>).</summary>
    public void SetControls(FlightControls controls)
    {
        if (IsCrashed)
            _controls = controls with { Throttle = 0 };
        else
            _controls = controls;
    }

    /// <summary>Test/tool seam: replace the primary vessel's live physics state.</summary>
    public void SetPrimaryPhysics(PhysicsState phys)
    {
        IsLanded = false;
        IsCrashed = false;
        var name = World.Vessels.Count > PrimaryVesselIndex
            ? World.Vessels[PrimaryVesselIndex].Vessel.Name
            : _flight?.Name;
        _flight = FlightSession.FromPhysics(phys, _flight?.Policy, name);
        CommitFlightToWorld();
    }

    /// <summary>
    /// Advance by <paramref name="deltaTime"/> seconds (clamped ≥ 0).
    /// With default / idle controls this is today's <see cref="SimWorld.AdvanceRails"/> path.
    /// <paramref name="warpRate"/> above <see cref="TimeWarp.PhysicsMaxRate"/> is rails-only:
    /// physics is dropped to Kepler and the engine is not stepped, even under throttle.
    /// </summary>
    public void Step(double deltaTime, double warpRate = 1.0)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime));
        if (deltaTime == 0)
            return;
        TimeWarp.ValidateRate(warpRate);

        var railsOnly = !TimeWarp.AllowsPhysics(warpRate);

        // Don't integrate body rates by the warped sim Δt — at 1000× a held key
        // would spin the craft through many turns per frame.
        if (!railsOnly)
            _controls = FlightControls.Integrate(_controls, deltaTime);

        if (_controls.StageRequested)
        {
            if (PrimaryInventory is ResourceInventory staged)
                World.ReplaceInventory(PrimaryVesselIndex, Staging.ActivateStage(staged));

            // Tail-split: if the primary has more than one assembly part, drop the last
            // part as debris (FreePlay visual staging, not a decoupler graph).
            if (World.Vessels.Count > PrimaryVesselIndex)
            {
                var primary = World.Vessels[PrimaryVesselIndex];
                var asmCount = primary.AssemblyParts?.Count ?? 0;
                if (asmCount > 1)
                    World.TailSplit(PrimaryVesselIndex, tailCount: 1);
            }

            _controls = _controls with { StageRequested = false };
        }

        if (IsCrashed)
        {
            HoldOnSurface(deltaTime);
            return;
        }

        if (railsOnly)
        {
            if (IsLanded)
            {
                HoldOnSurface(deltaTime);
                return;
            }

            AdvanceRailsCheckingContact(deltaTime);
            return;
        }

        var inPhysics = _flight is { Mode: FlightMode.Physics };
        if (_controls.Throttle > 0 || inPhysics || IsLanded)
            StepPowered(deltaTime);
        else
            AdvanceRailsCheckingContact(deltaTime);
    }

    /// <summary>
    /// Re-elementise any live physics state and drop the flight session so the next
    /// advance is Kepler-only. Used when entering rails warp (10×+).
    /// </summary>
    private void DropPhysicsToRails()
    {
        if (_flight is not { Mode: FlightMode.Physics, ActivePhysics: { } phys })
        {
            _flight = null;
            return;
        }

        if (World.Vessels.Count > PrimaryVesselIndex)
        {
            var body = FindBody(World, phys.DominantBodyId);
            World.ReplaceVessel(PrimaryVesselIndex, RailsFromPhysics(phys, body, _flight.Name));
        }

        _flight = null;
    }

    /// <summary>Camera-local presentation frame (origin = primary vessel by default).</summary>
    public RenderFrameSnapshot CaptureFrame(Vec3? cameraOriginInertial = null, int primaryVesselIndex = 0) =>
        SimPresentationAdapter.Capture(World, cameraOriginInertial, primaryVesselIndex, _controls.Attitude);

    private void StepPowered(double deltaTime)
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
        {
            World.AdvanceRails(deltaTime, RailsMaxStep);
            return;
        }

        var entry = World.Vessels[PrimaryVesselIndex];
        var utBefore = _flight?.ActivePhysics?.UniversalTime;
        if (entry.Inventory is not ResourceInventory inventory)
        {
            if (_flight is { Mode: FlightMode.Physics })
            {
                var allowHandoff = CanHandoffFromSurface(_flight.ActivePhysics);
                _flight = _flight.Advance(
                    deltaTime,
                    PhysicsMaxStep,
                    World.Bodies,
                    World.BodyPositions,
                    extraAcceleration: Vec3.Zero,
                    World.BodyVelocities,
                    tryRailsHandoffWhenCoasting: allowHandoff);
                ApplySurfaceHold(utBefore);
                CommitFlightToWorld();
                return;
            }

            World.AdvanceRails(deltaTime, RailsMaxStep);
            return;
        }

        if (_flight is not { Mode: FlightMode.Physics })
            _flight = FlightSession.FromRails(entry.Vessel);

        var inventoryBefore = inventory;
        var tryHandoff = CanHandoffFromSurface(_flight.ActivePhysics);
        (_flight, inventory) = _flight.AdvancePowered(
            deltaTime,
            PhysicsMaxStep,
            World.Bodies,
            World.BodyPositions,
            inventory,
            _thruster,
            _controls.Throttle,
            World.BodyVelocities,
            tryRailsHandoffWhenCoasting: tryHandoff,
            atmosphere: null,
            thrustDirectionOverride: _controls.Forward);

        World.AdvanceRailsExcept(PrimaryVesselIndex, deltaTime, RailsMaxStep);

        ApplySurfaceHold(utBefore);
        CommitFlightToWorld();
        World.ReplaceInventory(PrimaryVesselIndex, UnlimitedPropellant ? inventoryBefore : inventory);
    }

    private void HoldOnSurface(double deltaTime)
    {
        World.AdvanceRailsExcept(PrimaryVesselIndex, deltaTime, RailsMaxStep);
        var utBefore = _flight?.ActivePhysics?.UniversalTime;
        if (_flight?.ActivePhysics is { } parked)
        {
            _flight = FlightSession.FromPhysics(
                parked with { UniversalTime = World.UniversalTime },
                _flight.Policy,
                _flight.Name);
        }

        ApplySurfaceHold(utBefore);
        CommitFlightToWorld();
    }

    private void AdvanceRailsCheckingContact(double deltaTime)
    {
        if (_flight is { Mode: FlightMode.Physics })
            DropPhysicsToRails();

        var remaining = deltaTime;
        while (remaining > 0 && !IsLanded && !IsCrashed)
        {
            var dt = remaining;
            if (PrimaryWouldIntersectSurface())
                dt = remaining < 1.0 ? remaining : 1.0;
            var maxStep = dt < RailsMaxStep ? dt : RailsMaxStep;
            if (maxStep <= 0)
                break;
            World.AdvanceRails(dt, maxStep);
            remaining -= dt;
            ApplySurfaceHold(previousUniversalTime: null);
        }
    }

    private bool PrimaryWouldIntersectSurface()
    {
        if (World.Vessels.Count <= PrimaryVesselIndex)
            return false;
        var vessel = World.Vessels[PrimaryVesselIndex].Vessel;
        var body = FindBody(World, vessel.DominantBodyId);
        if (body.EquatorialRadius is not double R || R <= 0)
            return false;
        var el = vessel.Elements;
        if (el.Eccentricity < 0)
            return false;
        var pe = TwoBody.PeriapsisRadius(el.SemiMajorAxis, el.Eccentricity);
        return pe < R + 1_000;
    }

    /// <summary>
    /// Clamp / land / crash against <see cref="SurfaceQuery.ContactRadius"/>.
    /// The launch pad is a raised deck: while still on it, hold there instead of
    /// the dirt 25 m below. Returns true if the vessel is now landed or crashed.
    /// </summary>
    private bool ApplySurfaceHold(double? previousUniversalTime)
    {
        if (IsCrashed)
        {
            if (TryPrimaryPhys(out var crashed, out var crashedBody) &&
                TryContactRadius(crashed, crashedBody, out var crashContact))
                PinToRadius(crashed, crashedBody, crashContact, previousUniversalTime);
            return true;
        }

        if (!TryPrimaryPhys(out var phys, out var body))
            return false;
        if (!TryContactRadius(phys, body, out var contact))
            return false;

        var radius = phys.Position.Magnitude;
        var onPadDeck = SpawnedOnPad && IsOnPadDeck(phys);

        // Throttle must be allowed to leave a deck, but a powered descent that
        // has already crossed contact is still a land / crash — otherwise the
        // vessel tunnels through the body while the engine is open.
        if (_controls.Throttle > 0 && radius >= contact)
        {
            var leaveRadius = onPadDeck ? PadBodyFixedPosition.Magnitude + AftClearance + 0.5 : contact + 0.5;
            if (radius > leaveRadius)
                IsLanded = false;
            return IsLanded;
        }

        if (IsLanded)
        {
            if (onPadDeck)
                PinToPad(phys, body, previousUniversalTime);
            else
                PinToRadius(phys, body, contact, previousUniversalTime);
            return true;
        }

        if (radius > contact)
            return false;

        var vRel = SurfaceRelativeSpeed(phys, body);
        if (vRel <= LandSpeedThresholdMetresPerSecond)
        {
            IsLanded = true;
            PinToRadius(phys, body, contact, previousUniversalTime);
        }
        else
        {
            IsCrashed = true;
            IsLanded = false;
            PinToRadius(phys, body, contact, previousUniversalTime);
        }

        return true;
    }

    private bool TryPrimaryPhys(out PhysicsState phys, out BodyRecord body)
    {
        if (_flight is { Mode: FlightMode.Physics, ActivePhysics: { } live })
        {
            phys = live;
            body = FindBody(World, live.DominantBodyId);
            return true;
        }

        if (World.Vessels.Count <= PrimaryVesselIndex)
        {
            phys = default;
            body = default;
            return false;
        }

        var vessel = World.Vessels[PrimaryVesselIndex].Vessel;
        body = FindBody(World, vessel.DominantBodyId);
        var rel = vessel.RelativeState(body.Mu);
        var mass = PrimaryInventory?.TotalMass ?? 1.0;
        phys = new PhysicsState(body.Id, rel.Position, rel.Velocity, vessel.UniversalTime, mass);
        return true;
    }

    private bool TryContactRadius(PhysicsState phys, BodyRecord body, out double contactMetres)
    {
        contactMetres = 0;
        if (body.EquatorialRadius is not double R || R <= 0)
            return false;
        var bodyFixed = BodyFixedFrame.FromInertial(
            phys.Position, body.RotationAngleAt(phys.UniversalTime));
        var (lat, lon, _) = BodyFixedFrame.ToElevationSpherical(bodyFixed);
        contactMetres = SurfaceQuery.ContactRadius(body, ElevationSampler, lat, lon);
        return true;
    }

    private static double SurfaceRelativeSpeed(PhysicsState phys, BodyRecord body)
    {
        var surface = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        return (phys.Velocity - surface).Magnitude;
    }

    private void PinToPad(PhysicsState phys, BodyRecord body, double? previousUniversalTime)
    {
        var thetaNow = body.RotationAngleAt(phys.UniversalTime);
        var padNow = BodyFixedFrame.ToInertial(PadBodyFixedPosition, thetaNow);
        if (padNow.SqrMagnitude == 0)
            return;
        CarryAttitude(body, thetaNow, previousUniversalTime);
        // Block 12 (Bug B): mirror CraftSpawn.ToSurface's bodyFixedPosition-branch correction (its
        // own comment: "push the tracked radius out by AftClearance, along the same direction") —
        // otherwise re-pinning to the pad silently undoes Block 6's CoM-anchored spawn placement
        // every time the vessel is judged resting. Zero AftClearance (no craft / no mass data)
        // reproduces the exact pre-Block-12 expression.
        var onPad = padNow.Normalized * (PadBodyFixedPosition.Magnitude + AftClearance);
        var resting = phys with
        {
            Position = onPad,
            Velocity = BodyFixedFrame.SurfaceVelocity(onPad, body.RotationPeriod),
            UniversalTime = phys.UniversalTime,
        };
        _flight = FlightSession.FromPhysics(resting, _flight?.Policy, _flight?.Name ?? phys.DominantBodyId.ToString());
    }

    private void PinToRadius(PhysicsState phys, BodyRecord body, double contact, double? previousUniversalTime)
    {
        if (phys.Position.SqrMagnitude == 0 || contact <= 0)
            return;
        var thetaNow = body.RotationAngleAt(phys.UniversalTime);
        CarryAttitude(body, thetaNow, previousUniversalTime);
        var pos = phys.Position.Normalized * contact;
        var name = _flight?.Name;
        if (name is null && World.Vessels.Count > PrimaryVesselIndex)
            name = World.Vessels[PrimaryVesselIndex].Vessel.Name;
        var pinned = phys with
        {
            Position = pos,
            Velocity = BodyFixedFrame.SurfaceVelocity(pos, body.RotationPeriod),
        };
        _flight = FlightSession.FromPhysics(pinned, _flight?.Policy, name);
    }

    private void CarryAttitude(BodyRecord body, double thetaNow, double? previousUniversalTime)
    {
        if (previousUniversalTime is not double ut0 || body.RotationPeriod is not > 0)
            return;
        var dTheta = thetaNow - body.RotationAngleAt(ut0);
        if (dTheta == 0)
            return;
        var spin = Quat.FromAxisAngle(Vec3.UnitZ, -dTheta);
        _controls = _controls with { Attitude = (spin * _controls.Attitude).Normalized };
    }

    private bool IsOnPadDeck(PhysicsState phys) =>
        phys.DominantBodyId == PadBodyId
        // Block 12 (Bug B): compare against the SAME AftClearance-corrected radius PinToPad now
        // pins to (and CraftSpawn.ToSurface spawned at), not the raw pad point — otherwise a
        // vessel resting at its correct, corrected position would fail this check.
        && System.Math.Abs(phys.Position.Magnitude - (PadBodyFixedPosition.Magnitude + AftClearance)) <= 0.5;

    private bool CanHandoffFromSurface(PhysicsState? phys)
    {
        if (IsLanded || IsCrashed)
            return false;
        if (!CanFormRails(phys) || phys is not { } state)
            return false;
        if (IsOnPadDeck(state))
            return false;
        if (TryContactRadius(state, FindBody(World, state.DominantBodyId), out var contact) &&
            state.Position.Magnitude <= contact + 0.5)
            return false;
        return true;
    }

    private void CommitFlightToWorld()
    {
        if (_flight is null || World.Vessels.Count <= PrimaryVesselIndex)
            return;

        RailsVessel rails;
        if (_flight.Mode == FlightMode.Rails)
        {
            rails = _flight.Rails!;
            _flight = null;
        }
        else
        {
            var body = FindBody(World, _flight.DominantBodyId);
            rails = RailsFromPhysics(_flight.ActivePhysics!.Value, body, _flight.Name);
        }

        World.ReplaceVessel(PrimaryVesselIndex, rails);
    }

    /// <summary>
    /// Re-elementise when (r, v) has angular momentum; otherwise write circular
    /// bookkeeping at the current position so a parked / radial-ascent state
    /// does not throw inside <see cref="TwoBody.ElementsFromState"/>.
    /// </summary>
    private static RailsVessel RailsFromPhysics(PhysicsState phys, BodyRecord body, string? name)
    {
        if (CanFormRails(phys))
        {
            try
            {
                return phys.ToRails(body.Mu, name);
            }
            catch (ArgumentException)
            {
                // Near-parabolic / inconsistent e from a nearly-radial loft.
            }
        }

        return CraftSpawn.CircularBookkeepingAt(body, phys.Position, phys.UniversalTime, name);
    }

    private static bool CanFormRails(PhysicsState? phys)
    {
        if (phys is not { } state)
            return false;
        if (state.Velocity.SqrMagnitude == 0)
            return false;
        return Vec3.Cross(state.Position, state.Velocity).SqrMagnitude > 0;
    }

    private static Quat SeedAttitude(
        SimWorld world, PhysicsState? physicsOverride = null, bool padSpawn = false)
    {
        if (world.Vessels.Count == 0)
            return Quat.Identity;

        Vec3 position;
        Vec3 velocity;
        if (physicsOverride is { } phys)
        {
            position = phys.Position;
            velocity = phys.Velocity;
        }
        else
        {
            var vessel = world.Vessels[0].Vessel;
            var body = FindBody(world, vessel.DominantBodyId);
            var rel = vessel.RelativeState(body.Mu);
            position = rel.Position;
            velocity = rel.Velocity;
        }

        // Pad rest has a real ω×r, but the nose still points radial-out — not along
        // the ground track that LookRotation(velocity) would pick.
        if (padSpawn || velocity.SqrMagnitude == 0)
        {
            if (position.SqrMagnitude == 0)
                return Quat.Identity;
            return FlightControls.LookRotation(position, Vec3.UnitZ);
        }

        var upHint = position.SqrMagnitude > 0 ? position : Vec3.UnitY;
        return FlightControls.LookRotation(velocity, upHint);
    }

    private static BodyRecord FindBody(SimWorld world, int id)
    {
        foreach (var b in world.Bodies)
        {
            if (b.Id == id)
                return b;
        }

        throw new InvalidOperationException($"Unknown body id {id}.");
    }

    private static bool HasAnyEphemeris(IReadOnlyList<BodyRecord> bodies)
    {
        for (var i = 0; i < bodies.Count; i++)
        {
            if (bodies[i].Ephemeris is not null)
                return true;
        }
        return false;
    }

    /// <summary>
    /// Stock KSP PART <c>mass</c> is in tonnes; the sim uses kg throughout.
    /// Returns a new catalogue with <c>mass × 1000</c> on every definition.
    /// SourceNode is preserved so MODULE / RESOURCE / attachment lookups still work.
    /// </summary>
    private static PartCatalogue ConvertStockPartMassesToSi(PartCatalogue stock)
    {
        var converted = new List<PartDefinition>(stock.Parts.Count);
        foreach (var p in stock.Parts)
        {
            var siMass = p.Mass.HasValue ? (double?)(p.Mass.Value * 1000.0) : null;
            converted.Add(new PartDefinition(p.Name, siMass, p.Title, p.Category, p.AttachRules, p.SourceNode));
        }
        return new PartCatalogue(converted);
    }
}
