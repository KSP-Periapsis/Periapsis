// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Sim.Craft;

/// <summary>
/// Phases of a deployable part (solar panel or landing leg) (plan 072c).
/// </summary>
public enum DeployPhase
{
    /// <summary>Fully stowed / retracted.</summary>
    Retracted = 0,

    /// <summary>Moving from retracted to extended.</summary>
    Extending = 1,

    /// <summary>Fully deployed.</summary>
    Extended = 2,

    /// <summary>Moving from extended to retracted.</summary>
    Retracting = 3,
}

/// <summary>
/// Per-instance deployable state (plan 072c): the current phase and the progress of the
/// ongoing transition. <see cref="Progress"/> is 0→1 during <see cref="DeployPhase.Extending"/>
/// and <see cref="DeployPhase.Retracting"/>; 1 in settled states, 0 otherwise.
/// </summary>
public readonly record struct DeployState(
    DeployPhase Phase = DeployPhase.Retracted,
    double Progress = 0.0)
{
    /// <summary>True when fully extended (panel generating, leg providing contact).</summary>
    public bool IsExtended => Phase == DeployPhase.Extended;

    /// <summary>True when fully retracted (panel stowed, leg folded).</summary>
    public bool IsRetracted => Phase == DeployPhase.Retracted;

    /// <summary>
    /// Fraction toward the extended state (plan 074 Block C). 0 when fully retracted, 1 when fully
    /// extended, and the transition progress in between. For <see cref="DeployPhase.Retracting"/>
    /// the fraction is <c>1 − Progress</c> (the part is moving back toward retracted).
    /// </summary>
    public double FractionTowardExtended => Phase switch
    {
        DeployPhase.Extended => 1.0,
        DeployPhase.Retracted => 0.0,
        DeployPhase.Extending => Progress,
        DeployPhase.Retracting => 1.0 - Progress,
        _ => 0.0,
    };

    /// <summary>
    /// Advance one step. Progress goes 0→1 during Extending/Retracting. When Progress
    /// reaches 1, switch to the target phase.
    /// </summary>
    /// <param name="current">State before the step.</param>
    /// <param name="dt">Step length, seconds.</param>
    /// <param name="transitionTime">Total time for the full retract↔extend transition, seconds.</param>
    public static DeployState Step(DeployState current, double dt, double transitionTime)
    {
        if (transitionTime <= 0)
        {
            // Instant transition: snap to the target phase.
            return current.Phase switch
            {
                DeployPhase.Extending => new DeployState(DeployPhase.Extended, 1.0),
                DeployPhase.Retracting => new DeployState(DeployPhase.Retracted, 0.0),
                _ => current,
            };
        }

        var remaining = System.Math.Max(0.0, dt);
        var rate = 1.0 / transitionTime;

        switch (current.Phase)
        {
            case DeployPhase.Extending:
            {
                var newProgress = current.Progress + rate * remaining;
                if (newProgress >= 1.0 - 1e-12)
                    return new DeployState(DeployPhase.Extended, 1.0);
                return new DeployState(DeployPhase.Extending, newProgress);
            }

            case DeployPhase.Retracting:
            {
                var newProgress = current.Progress + rate * remaining;
                if (newProgress >= 1.0 - 1e-12)
                    return new DeployState(DeployPhase.Retracted, 0.0);
                return new DeployState(DeployPhase.Retracting, newProgress);
            }

            default:
                return current;
        }
    }

    /// <summary>Begin extending: from Retracted or Retracting → Extending.</summary>
    public DeployState BeginExtend()
    {
        if (Phase == DeployPhase.Extended)
            return this;
        // If currently retracting, reverse from current progress.
        var startProgress = Phase == DeployPhase.Retracting ? 1.0 - Progress : 0.0;
        return new DeployState(DeployPhase.Extending, startProgress);
    }

    /// <summary>Begin retracting: from Extended or Extending → Retracting.</summary>
    public DeployState BeginRetract()
    {
        if (Phase == DeployPhase.Retracted)
            return this;
        // If currently extending, reverse from current progress.
        var startProgress = Phase == DeployPhase.Extending ? 1.0 - Progress : 0.0;
        return new DeployState(DeployPhase.Retracting, startProgress);
    }
}
