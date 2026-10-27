// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;

namespace Periapsis.Sim.Craft;

/// <summary>
/// Parachute deployment phases (plan 050).
/// </summary>
public enum ParachutePhase
{
    /// <summary>Packed and not yet staged.</summary>
    Stowed = 0,

    /// <summary>Staged, waiting for the air pressure to reach <see cref="ParachuteEntry.MinAirPressureToOpen"/>.</summary>
    Armed = 1,

    /// <summary>Opening from packed to semi-deployed at <see cref="ParachuteEntry.SemiDeploymentSpeed"/>.</summary>
    SemiDeploying = 2,

    /// <summary>Semi-deployed, waiting for the height above ground to fall to <see cref="ParachuteEntry.DeployAltitude"/>.</summary>
    SemiDeployed = 3,

    /// <summary>Opening from semi-deployed to fully deployed at <see cref="ParachuteEntry.DeploymentSpeed"/>.</summary>
    Deploying = 4,

    /// <summary>Fully deployed.</summary>
    Deployed = 5,

    /// <summary>Cut: the canopy is gone, the part stays on the vessel with its packed cube (<c>[H]</c>, plan 050).</summary>
    Cut = 6,
}

/// <summary>
/// Per-instance parachute state (plan 050): the phase, and the progress of the transition in
/// progress. <see cref="Forced"/> marks an Armed chute the player deployed by hand: it opens as soon as the pressure
/// allows, without the safe-open wait (plan 119 §6). <see cref="DeployFraction"/> is 0..1 through <see cref="ParachutePhase.SemiDeploying"/>
/// and <see cref="ParachutePhase.Deploying"/>, 1 in the two settled open phases, and 0 otherwise.
/// </summary>
/// <remarks>
/// The trigger keys are read from the shipped <c>ModuleParachute</c> blocks; what each key means
/// (units, which height) is a reading, labelled on <see cref="ParachuteEntry"/>. The transition
/// rates as "fraction per second" are <c>[H]</c>.
/// </remarks>
public readonly record struct ParachuteState(
    ParachutePhase Phase = ParachutePhase.Stowed,
    double DeployFraction = 0.0,
    bool Forced = false,
    ChuteDeployMode Mode = ChuteDeployMode.WhenSafe,
    ChuteSafety Safety = ChuteSafety.Safe)
{
    /// <summary>
    /// Plan 693: advance one step and keep the per-chute setting (<see cref="Mode"/>) and the last evaluated
    /// <see cref="Safety"/> across every phase change. See <see cref="StepCore"/> for the phase rules.
    /// </summary>
    public static ParachuteState Step(
        ParachuteState current,
        ParachuteEntry module,
        bool isStaged,
        double ambientPressureAtm,
        double heightAboveGroundMetres,
        bool isLanded,
        double surfaceSpeedMetresPerSecond,
        double dt,
        bool safeToOpen = true,
        bool isSplashed = false)
        => StepCore(current, module, isStaged, ambientPressureAtm, heightAboveGroundMetres, isLanded,
            surfaceSpeedMetresPerSecond, dt, safeToOpen, isSplashed) with { Mode = current.Mode, Safety = current.Safety };

    /// <summary>True in any phase where the canopy is out (semi-deploying through deployed).</summary>
    public bool IsOpen => Phase is ParachutePhase.SemiDeploying or ParachutePhase.SemiDeployed
        or ParachutePhase.Deploying or ParachutePhase.Deployed;

    /// <summary>
    /// Advance one step. Every transition whose condition holds is taken in the same step, and time
    /// left over when a transition completes carries into the next one, so a chute staged low in
    /// thick air goes Armed → semi → full in one pass over the right total time — never instantly.
    /// </summary>
    /// <param name="current">The state before the step.</param>
    /// <param name="module">The part's parachute keys.</param>
    /// <param name="isStaged">Whether the chute's instance id is in the vessel's activated parts.</param>
    /// <param name="ambientPressureAtm">Ambient static pressure, atm.</param>
    /// <param name="heightAboveGroundMetres">Height above the terrain under the vessel, metres.</param>
    /// <param name="isLanded">Whether the vessel is resting on the surface.</param>
    /// <param name="surfaceSpeedMetresPerSecond">Speed relative to the rotating surface, m/s.</param>
    /// <param name="dt">Step length, seconds.</param>
    /// <param name="safeToOpen">
    /// Plan 119 §6: whether the canopy's equilibrium temperature here is below its safe-open limit. An Armed chute that
    /// is not <see cref="Forced"/> waits, staying Armed, until this is true.
    /// </param>
    private static ParachuteState StepCore(
        ParachuteState current,
        ParachuteEntry module,
        bool isStaged,
        double ambientPressureAtm,
        double heightAboveGroundMetres,
        bool isLanded,
        double surfaceSpeedMetresPerSecond,
        double dt,
        bool safeToOpen,
        bool isSplashed)
    {
        var s = current;
        var remaining = System.Math.Max(0.0, dt);

        // Bounded: each pass either changes phase (at most six forward changes) or returns.
        for (var guard = 0; guard < 8; guard++)
        {
            switch (s.Phase)
            {
                case ParachutePhase.Stowed:
                    if (!isStaged)
                        return s;
                    s = new ParachuteState(ParachutePhase.Armed, 0.0);
                    continue;

                case ParachutePhase.Armed:
                    if (ambientPressureAtm < module.MinAirPressureToOpen)
                        return s;
                    if (!s.Forced && !safeToOpen)
                        return s;
                    s = new ParachuteState(ParachutePhase.SemiDeploying, 0.0);
                    continue;

                case ParachutePhase.SemiDeploying:
                case ParachutePhase.Deploying:
                {
                    if (ShouldCut(module, isLanded, surfaceSpeedMetresPerSecond, isSplashed))
                        return new ParachuteState(ParachutePhase.Cut, 0.0);
                    var rate = s.Phase == ParachutePhase.SemiDeploying
                        ? module.SemiDeploymentSpeed
                        : module.DeploymentSpeed;
                    if (rate <= 0)
                        return s;
                    var needed = (1.0 - s.DeployFraction) / rate;
                    if (remaining < needed)
                        return new ParachuteState(s.Phase, s.DeployFraction + rate * remaining);
                    remaining -= needed;
                    s = new ParachuteState(
                        s.Phase == ParachutePhase.SemiDeploying ? ParachutePhase.SemiDeployed : ParachutePhase.Deployed,
                        1.0);
                    continue;
                }

                case ParachutePhase.SemiDeployed:
                    if (ShouldCut(module, isLanded, surfaceSpeedMetresPerSecond, isSplashed))
                        return new ParachuteState(ParachutePhase.Cut, 0.0);
                    if (heightAboveGroundMetres > module.DeployAltitude)
                        return s;
                    s = new ParachuteState(ParachutePhase.Deploying, 0.0);
                    continue;

                case ParachutePhase.Deployed:
                    return ShouldCut(module, isLanded, surfaceSpeedMetresPerSecond, isSplashed)
                        ? new ParachuteState(ParachutePhase.Cut, 0.0)
                        : s;

                default:
                    return s;
            }
        }

        return s;
    }

    /// <summary>Cut by hand: any phase goes to <see cref="ParachutePhase.Cut"/>.</summary>
    public ParachuteState ManualCut() => this with { Phase = ParachutePhase.Cut, DeployFraction = 0.0, Forced = false };

    // An open chute is cut once the vessel is down and nearly still (autoCutSpeed, [P]). Any open
    // phase, not only Deployed: a chute staged just above the ground can land half-open.
    private static bool ShouldCut(ParachuteEntry module, bool isLanded, double surfaceSpeed, bool isSplashed)
        => (isLanded && surfaceSpeed < System.Math.Max(module.AutoCutSpeed, LandedCutSpeedMetresPerSecond)) || (isSplashed && surfaceSpeed < SplashedCutSpeedMetresPerSecond);

    /// <summary>Plan 411: a canopy collapses once its vessel floats in the sea and is slower than this (a float always drifts and rocks, so the landed limit is too strict).</summary>
    public const double SplashedCutSpeedMetresPerSecond = 2.0;

    /// <summary>Plan 419 (owner observation, labelled): a canopy on the ground collapses once its vessel is slower than this, so it stops dragging a pod across a slope.</summary>
    public const double LandedCutSpeedMetresPerSecond = 2.0;
}
