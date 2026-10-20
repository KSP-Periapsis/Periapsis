// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Aero;
using Periapsis.Sim.Bodies;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 196: the parachute a person outside carries. The phase lives in the person's world record, in
/// <see cref="WorldVessel.ParachuteStates"/> keyed by their part instance id, so flight saves carry it with no new format.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    private readonly Data.Parts.EvaChuteSpec? _evaChuteSpec;

    /// <summary>True when the install's <c>ModuleEvaChute</c> keys were read (plan 196).</summary>
    public bool EvaChuteAvailable => _evaChuteSpec is not null;

    /// <summary>The keys read from the install; null when none.</summary>
    public Data.Parts.EvaChuteSpec? EvaChuteSpec => _evaChuteSpec;

    private static string? EvaChutePartId(WorldVessel entry)
        => entry.AssemblyParts is { Count: > 0 } parts ? parts[0].PartInstanceId : null;

    /// <summary>The primary person's chute state; stowed when never opened; null when the primary is not a person.</summary>
    public ParachuteState? EvaChuteState
    {
        get
        {
            if (PrimaryKind != VesselKind.Eva)
                return null;
            var entry = World.Vessels[PrimaryVesselIndex];
            return EvaChutePartId(entry) is { } id && entry.ParachuteStates is { } states && states.TryGetValue(id, out var s)
                ? s : new ParachuteState();
        }
    }

    private double EvaPressureAtm(BodyRecord body, double radius)
        => _atmospheresByBodyId is { } atms && atms.TryGetValue(body.Id, out var atm) ? AmbientPressureAtm(atm, radius) : 0.0;

    /// <summary>
    /// Open the primary person's chute by hand. Refused unless they are in the air at or above the chute's
    /// <c>minAirPressureToOpen</c>; a chute already open is refused; a cut one can be opened again (repacked). Returns null, or why not.
    /// </summary>
    public string? DeployEvaChute()
    {
        if (PrimaryKind != VesselKind.Eva || IsCrashed)
            return "only a person outside has a chute";
        if (_evaChuteSpec is not { } spec)
            return "no chute data";
        // Plan 447 (inventory step 5): the chute is an item; one the person does not carry cannot be opened.
        if (!EvaHasItem(EvaChuteItem))
            return "no parachute in the inventory";
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";
        var entry = World.Vessels[PrimaryVesselIndex];
        if (EvaChutePartId(entry) is not { } id)
            return "no chute";
        if (EvaChuteState is { } current && (current.IsOpen || current.Phase == ParachutePhase.Armed))
            return "chute already deployed";
        if (EvaChuteLevelRefusal() is { } levelWhy)
            return levelWhy;
        if (_evaOnGround)
            return "standing on the ground";
        var pressure = EvaPressureAtm(body, phys.Position.Magnitude);
        if (pressure < spec.MinAirPressureToOpen)
            return pressure <= 0
                ? "no air"
                : FormattableString.Invariant(
                    $"air too thin ({pressure:F3} atm, needs {spec.MinAirPressureToOpen:F2})");
        SetEvaChuteState(entry, id, new ParachuteState(ParachutePhase.Armed, 0.0, Forced: true));
        return null;
    }

    /// <summary>Cut the primary person's open (or armed) chute. Returns null, or why not.</summary>
    public string? CutEvaChute()
    {
        if (PrimaryKind != VesselKind.Eva)
            return "only a person outside has a chute";
        var entry = World.Vessels[PrimaryVesselIndex];
        if (EvaChutePartId(entry) is not { } id || EvaChuteState is not { } s || !(s.IsOpen || s.Phase == ParachutePhase.Armed))
            return "no open chute";
        SetEvaChuteState(entry, id, s.ManualCut());
        return null;
    }

    /// <summary>The chute key: opens a stowed or cut chute, cuts an open one. Returns null, or why not.</summary>
    public string? ToggleEvaChute()
        => EvaChuteState is { } s && (s.IsOpen || s.Phase == ParachutePhase.Armed) ? CutEvaChute() : DeployEvaChute();

    private void SetEvaChuteState(WorldVessel entry, string id, ParachuteState state)
    {
        var next = entry.ParachuteStates is { } existing
            ? new Dictionary<string, ParachuteState>(existing, StringComparer.Ordinal)
            : new Dictionary<string, ParachuteState>(StringComparer.Ordinal);
        next[id] = state;
        World.SetParachuteStates(PrimaryVesselIndex, next);
    }

    /// <summary>
    /// One step of the primary person's chute state machine (the stock chute's own, <see cref="ParachuteState.Step"/>): armed by
    /// <see cref="DeployEvaChute"/>, semi-deployed once the air allows, fully deployed below <c>deployAltitude</c>, cut on the ground.
    /// Returns the state after the step (stowed when never opened).
    /// </summary>
    private ParachuteState StepEvaChute(WorldVessel entry, PhysicsState phys, BodyRecord body, double groundSpeed, double deltaTime)
    {
        if (_evaChuteSpec is not { } spec || EvaChutePartId(entry) is not { } id
            || entry.ParachuteStates is not { } states || !states.TryGetValue(id, out var state)
            || state.Phase is ParachutePhase.Stowed or ParachutePhase.Cut)
            return EvaChuteState ?? new ParachuteState();
        TryGetPrimaryAltitudes(out var radar, out _);
        var next = ParachuteState.Step(state, spec.ToParachuteEntry(), isStaged: true,
            ambientPressureAtm: EvaPressureAtm(body, phys.Position.Magnitude),
            heightAboveGroundMetres: radar, isLanded: _evaOnGround, surfaceSpeedMetresPerSecond: groundSpeed, dt: deltaTime, isSplashed: _evaSwimming);
        if (next != state)
            SetEvaChuteState(entry, id, next);
        return next;
    }

    /// <summary>
    /// The canopy force function for this step, or null when there is no open canopy to fly (stowed, armed or cut adds
    /// nothing). The cube is the chute cube set blended through the phase (<see cref="DragCubeBlend.ForParachuteState"/>).
    /// </summary>
    private Func<Vec3, Vec3>? EvaCanopyForce(ParachuteState state, Quat attitude, BodyRecord body, double radius, double density)
    {
        if (!state.IsOpen || _physicsConfig is not { } physics || _dragCubesByPartName is null
            || !_dragCubesByPartName.TryGetValue(Data.Parts.EvaChuteSpec.CanopyCubePartName, out var cubes)
            || DragCubeBlend.ForParachuteState(state, cubes) is not { } cube
            || _atmospheresByBodyId is not { } atms || !atms.TryGetValue(body.Id, out var atm))
            return null;
        var up = attitude.Rotate(Vec3.UnitY);
        var altitude = atm.Altitude(radius);
        return vRel => EvaCanopy.Force(cube, vRel, up, density, PhysicsIntegrator.ComputeMach(atm, altitude, vRel.Magnitude), physics);
    }

    /// <summary>One line for the harness and HUD: phase, progress, pressure, radar altitude, vertical speed.</summary>
    public string DescribeEvaChute()
    {
        if (PrimaryKind != VesselKind.Eva)
            return "not a person outside";
        if (_evaChuteSpec is not { } spec)
            return "no chute data";
        if (!TryPrimaryPhys(out var phys, out var body))
            return "no primary";
        var s = EvaChuteState ?? new ParachuteState();
        TryGetPrimaryAltitudes(out var radar, out _);
        var up = phys.Position.Normalized;
        var air = BodyFixedFrame.SurfaceVelocity(phys.Position, body.RotationPeriod);
        var vertical = Vec3.Dot(phys.Velocity - air, up);
        var pressure = EvaPressureAtm(body, phys.Position.Magnitude);
        var grounded = _evaOnGround ? "yes" : "no";
        return FormattableString.Invariant(
            $"chute {s.Phase} {s.DeployFraction:F2}; pressure {pressure:F4} atm (opens at {spec.MinAirPressureToOpen:F2}); radar {radar:F1} m (full below {spec.DeployAltitude:F0}); vertical {vertical:F2} m/s; ground {grounded}");
    }
}
