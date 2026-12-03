// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Physics;
using Periapsis.Sim.World;

namespace Periapsis.Sim.Presentation;

/// <summary>
/// Plan 1680: a loaded mod's autopilot flies the controlled vessel. After each step the provider runs the vessel's fly-by-wire callbacks on the player's
/// controls (<see cref="IExternalModuleProvider.AutopilotCommand"/>); a command that differs from them replaces the pilot axes and the throttle of the
/// next step, before control authority is applied (a craft without power or connection refuses an autopilot as it refuses the player).
/// </summary>
/// <remarks>
/// Convention: a positive axis in the original's control state turns the craft about the positive assembly axis it names (pitch about +X, roll about +Y,
/// the nose, yaw about +Z), which through the body-to-assembly map is our pitch negated, our yaw and our roll. Pitch and yaw are [C]: of the four sign
/// choices only this one let the autopilot's attitude hold close its error (plan 1680's harness, 88 to 67 degrees in 12 s; the other three held or grew
/// it); roll follows the same pattern [P: not measured, the hold did not use it]. Translation axes are passed one to one (X right, Y up, Z forward) [H].
/// </remarks>
public sealed partial class DemoFreePlaySession
{
    private ExternalAutopilotCommand? _externalAutopilot;

    /// <summary>Plan 1680: the player's controls of this step before an autopilot replaced them (what the next fly-by-wire pass starts from).</summary>
    private FlightControls? _pilotControls;

    /// <summary>Plan 1680: <c>_controls</c> holds the autopilot's command (set by <see cref="ApplyExternalAutopilot"/>, cleared by <see cref="SetControls"/>).</summary>
    private bool _controlsFromAutopilot;

    /// <summary>Plan 1680: the command a mod's autopilot gave for the next step, or null when none flies the vessel.</summary>
    public ExternalAutopilotCommand? ExternalAutopilot => _externalAutopilot;

    /// <summary>Plan 1680: how many steps a mod's autopilot has flown since the session started (for harness checks).</summary>
    public int ExternalAutopilotSteps { get; private set; }

    /// <summary>Plan 1872 (diagnostics): the throttle the controlled vessel's autopilot commanded at the last step (NaN when none flies it).</summary>
    public double MechJebThrottle { get; private set; } = double.NaN;

    /// <summary>
    /// Plan 1872 (diagnostics): the throttle the engines were given in the last powered step (after the autopilot's override and the engine gates); 0 when
    /// the step was not powered (coasting on rails).
    /// </summary>
    public double AppliedThrottle { get; private set; }

    /// <summary>Plan 1680: our controls in the original's convention.</summary>
    public static ExternalAutopilotCommand ToAutopilotConvention(FlightControls c) =>
        new(-c.PitchRate, c.YawRate, c.RollRate, c.Throttle, c.TranslateRight, c.TranslateUp, c.TranslateForward);

    /// <summary>Plan 1680: a command in the original's convention as our controls (attitude, brake, wheel steering and staging kept).</summary>
    public static FlightControls FromAutopilot(FlightControls c, ExternalAutopilotCommand a) => c with
    {
        PitchRate = Clamp(-a.Pitch),
        YawRate = Clamp(a.Yaw),
        RollRate = Clamp(a.Roll),
        Throttle = a.Throttle,
        TranslateRight = a.X,
        TranslateUp = a.Y,
        TranslateForward = a.Z,
    };

    private static double Clamp(double v) => double.IsFinite(v) ? System.Math.Clamp(v, -1.0, 1.0) : 0.0;

    /// <summary>Plan 1680: read the provider's command after its step (the controlled vessel only).</summary>
    private void TakeExternalAutopilot(IExternalModuleProvider provider, string? primaryKey)
    {
        _externalAutopilot = primaryKey is null ? null : provider.AutopilotCommand(primaryKey) is { } a && IsFinite(a) ? a : null;
        // Plan 1872 (diagnostics): the throttle the autopilot commanded, whether or not it differs from the player's (NaN: no callback).
        MechJebThrottle = primaryKey is not null && provider.AutopilotRequest(primaryKey) is { } req && double.IsFinite(req.Throttle) ? req.Throttle : double.NaN;
        // Plan 1683: a mod's stage request (an autopilot's autostage) is a stage press on the next step.
        if (provider.TakeStageRequest())
            _externalStageRequested = true;
    }

    /// <summary>Plan 1683: a mod asked for the next stage; fired on the next step (through control authority, as a press is).</summary>
    private bool _externalStageRequested;

    /// <summary>Plan 1683: how many stages a mod fired through our staging since the session started (for harness checks).</summary>
    public int ExternalStageRequests { get; private set; }

    private static bool IsFinite(ExternalAutopilotCommand a) =>
        double.IsFinite(a.Pitch) && double.IsFinite(a.Yaw) && double.IsFinite(a.Roll) && double.IsFinite(a.Throttle)
        && double.IsFinite(a.X) && double.IsFinite(a.Y) && double.IsFinite(a.Z);

    /// <summary>Plan 1680: the last step's autopilot command replaces the pilot's axes for this step.</summary>
    private void ApplyExternalAutopilot()
    {
        // A second tick in one frame (no SetControls between) starts from the pilot's controls, not from what the autopilot left in them.
        if (_controlsFromAutopilot && _pilotControls is { } pilot)
            _controls = pilot with { StageRequested = _controls.StageRequested, Attitude = _controls.Attitude };
        _pilotControls = _controls;
        _controlsFromAutopilot = false;
        if (_externalStageRequested)
        {
            _externalStageRequested = false;
            _controls = _controls with { StageRequested = true };
            ExternalStageRequests++;
        }
        if (_externalAutopilot is not { } a || ExternalModules.Provider is null)
            return;
        _controls = FromAutopilot(_controls, a);
        _controlsFromAutopilot = true;
        ExternalAutopilotSteps++;
    }
}
