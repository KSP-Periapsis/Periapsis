// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Resources;

/// <summary>
/// Per-instance tracking state for a solar panel that tracks the sun.
/// </summary>
public readonly record struct PanelTrackingEntry(
    /// <summary>Current tracking angle (radians) — rotation about the tracking axis toward the sun.</summary>
    double CurrentAngleRadians,
    /// <summary>Tracking axis in body frame (default: local Y of the panel, transformed by part pose).</summary>
    Vec3 TrackingAxisBodyFrame);

/// <summary>
/// Per-instance tracking angle state for tracking solar panels.
/// Dictionary keyed by part instance id.
/// </summary>
public sealed class PanelTrackingState
{
    /// <summary>The base tracking speed, degrees per second. Our choice: no panel carries this key in the config.</summary>
    public const double BaseTrackingDegreesPerSecond = 2.0;

    /// <summary>
    /// How much faster a panel tracks than <see cref="BaseTrackingDegreesPerSecond"/> (plan 332: the base speed took 45 s to turn a panel a quarter turn, which
    /// read as stuck). The one constant every head and rule uses; change it here and the sim's facing, the charge it computes and the drawn pivot all follow.
    /// </summary>
    public const double TrackingSpeedMultiplier = 3.5;

    /// <summary>
    /// Tracking speed (radians/sec): <see cref="BaseTrackingDegreesPerSecond"/> times <see cref="TrackingSpeedMultiplier"/>, 7 deg/s.
    /// </summary>
    public static double TrackingSpeedRadPerSec { get; } = BaseTrackingDegreesPerSecond * TrackingSpeedMultiplier * System.Math.PI / 180.0;

    private readonly Dictionary<string, PanelTrackingEntry> _entries;

    /// <summary>
    /// Wrap an angle to (−π, π] (plan 121). The tracking angle stepped past ±π and kept growing (it read
    /// 630° in plan 077); one turn is the same panel pose, so only the wrapped value is kept and saved.
    /// A non-finite angle becomes 0.
    /// </summary>
    public static double WrapAngle(double radians)
    {
        if (double.IsNaN(radians) || double.IsInfinity(radians))
            return 0.0;
        var twoPi = 2.0 * System.Math.PI;
        if (radians > -System.Math.PI && radians <= System.Math.PI)
            return radians;
        var wrapped = radians - twoPi * System.Math.Ceiling((radians - System.Math.PI) / twoPi);
        // Rounding at the seam can land a hair outside; fold once more.
        if (wrapped <= -System.Math.PI) wrapped += twoPi;
        else if (wrapped > System.Math.PI) wrapped -= twoPi;
        return wrapped;
    }

    /// <summary>Every tracked panel's current angle in radians, keyed by part instance id (for saving).</summary>
    public IReadOnlyDictionary<string, double> Angles()
    {
        var angles = new Dictionary<string, double>(_entries.Count, StringComparer.Ordinal);
        foreach (var (id, entry) in _entries)
            angles[id] = entry.CurrentAngleRadians;
        return angles;
    }

    /// <summary>
    /// Set the angle of an already-tracked panel, keeping its tracking axis (loading a save). Wrapped to (−π, π].
    /// Returns false when the panel has no entry.
    /// </summary>
    public bool SetAngle(string partInstanceId, double radians)
    {
        if (partInstanceId is null || !_entries.TryGetValue(partInstanceId, out var entry))
            return false;
        _entries[partInstanceId] = entry with { CurrentAngleRadians = WrapAngle(radians) };
        return true;
    }

    public PanelTrackingState()
    {
        _entries = new Dictionary<string, PanelTrackingEntry>(StringComparer.Ordinal);
    }

    public PanelTrackingState(Dictionary<string, PanelTrackingEntry> entries)
    {
        _entries = entries ?? throw new ArgumentNullException(nameof(entries));
    }

    /// <summary>
    /// Get the tracking entry for a part instance, or null if not tracked.
    /// </summary>
    public PanelTrackingEntry? Get(string partInstanceId)
    {
        if (partInstanceId is null)
            return null;
        return _entries.TryGetValue(partInstanceId, out var entry) ? entry : null;
    }

    /// <summary>
    /// Set or update the tracking entry for a part instance.
    /// </summary>
    public void Set(string partInstanceId, PanelTrackingEntry entry)
    {
        if (partInstanceId is null)
            throw new ArgumentNullException(nameof(partInstanceId));
        _entries[partInstanceId] = entry;
    }

    /// <summary>
    /// Remove tracking entry for a part instance (e.g. when panel is decoupled).
    /// </summary>
    public bool Remove(string partInstanceId)
    {
        if (partInstanceId is null)
            return false;
        return _entries.Remove(partInstanceId);
    }

    /// <summary>
    /// Step all tracking panels toward the sun angle at the tracking speed rate limit.
    /// </summary>
    /// <param name="sunAngleBodyFrame">Sun direction unit vector in vessel body frame.</param>
    /// <param name="panelNormalsBodyFrame">
    /// Dictionary of panel normal vectors in body frame, keyed by part instance id.
    /// These are the panel facing axes transformed by part pose (without tracking rotation).
    /// </param>
    /// <param name="deltaTime">Time step (seconds).</param>
    /// <returns>New PanelTrackingState with updated angles.</returns>
    public PanelTrackingState Step(
        Vec3 sunAngleBodyFrame,
        IReadOnlyDictionary<string, Vec3> panelNormalsBodyFrame,
        double deltaTime)
    {
        if (deltaTime < 0)
            throw new ArgumentOutOfRangeException(nameof(deltaTime), "Delta time must be non-negative.");

        if (deltaTime == 0 || _entries.Count == 0)
            return this;

        var newEntries = new Dictionary<string, PanelTrackingEntry>(_entries.Count, StringComparer.Ordinal);

        foreach (var (partInstanceId, entry) in _entries)
        {
            if (!panelNormalsBodyFrame.TryGetValue(partInstanceId, out var panelNormalBodyFrame))
            {
                // Panel no longer present or normal not computed — keep state unchanged.
                newEntries[partInstanceId] = entry;
                continue;
            }

            // Compute the target angle: angle between panel normal and sun direction,
            // projected onto the plane perpendicular to the tracking axis.
            var trackingAxis = entry.TrackingAxisBodyFrame;
            var axisSqrMag = trackingAxis.SqrMagnitude;
            if (axisSqrMag < 1e-12)
            {
                newEntries[partInstanceId] = entry;
                continue;
            }

            // Project panel normal and sun direction onto the plane perpendicular to tracking axis.
            var normalPerp = (panelNormalBodyFrame - trackingAxis * Vec3.Dot(panelNormalBodyFrame, trackingAxis) / axisSqrMag).Normalized;
            var sunPerp = (sunAngleBodyFrame - trackingAxis * Vec3.Dot(sunAngleBodyFrame, trackingAxis) / axisSqrMag).Normalized;

            // Compute signed angle from normalPerp to sunPerp about tracking axis.
            var cosAngle = Vec3.Dot(normalPerp, sunPerp);
            cosAngle = System.Math.Clamp(cosAngle, -1.0, 1.0);
            var cross = Vec3.Cross(normalPerp, sunPerp);
            var sinAngle = Vec3.Dot(cross, trackingAxis) / System.Math.Sqrt(axisSqrMag);
            var targetAngle = System.Math.Atan2(sinAngle, cosAngle);

            // Rate-limit toward target angle.
            var currentAngle = entry.CurrentAngleRadians;
            var delta = targetAngle - currentAngle;
            // Normalize delta to [-π, π].
            while (delta > System.Math.PI) delta -= 2.0 * System.Math.PI;
            while (delta < -System.Math.PI) delta += 2.0 * System.Math.PI;

            var maxStep = TrackingSpeedRadPerSec * deltaTime;
            var step = System.Math.Clamp(delta, -maxStep, maxStep);
            var newAngle = WrapAngle(currentAngle + step);

            newEntries[partInstanceId] = new PanelTrackingEntry(newAngle, trackingAxis);
        }

        return new PanelTrackingState(newEntries);
    }

    /// <summary>
    /// Step one panel's tracking angle toward the sun, in place (no allocation once the entry exists),
    /// and return the new angle. A panel without an entry starts at angle 0.
    /// </summary>
    /// <param name="partInstanceId">The panel's part instance id.</param>
    /// <param name="trackingAxisBodyFrame">Pivot axis in the vessel body frame (unit).</param>
    /// <param name="normalAtZeroBodyFrame">Panel normal in the body frame at tracking angle 0.</param>
    /// <param name="sunDirectionBodyFrame">Unit sun direction in the body frame.</param>
    /// <param name="deltaTime">Time step (seconds).</param>
    public double StepTowardSun(
        string partInstanceId,
        Vec3 trackingAxisBodyFrame,
        Vec3 normalAtZeroBodyFrame,
        Vec3 sunDirectionBodyFrame,
        double deltaTime)
    {
        var current = _entries.TryGetValue(partInstanceId, out var entry) ? entry.CurrentAngleRadians : 0.0;
        if (trackingAxisBodyFrame.SqrMagnitude < 1e-12 || deltaTime <= 0)
            return current;

        var axis = trackingAxisBodyFrame;
        var normalPerp = normalAtZeroBodyFrame - axis * Vec3.Dot(normalAtZeroBodyFrame, axis);
        var sunPerp = sunDirectionBodyFrame - axis * Vec3.Dot(sunDirectionBodyFrame, axis);
        if (normalPerp.SqrMagnitude < 1e-12 || sunPerp.SqrMagnitude < 1e-12)
            return current; // sun along the pivot axis: every angle is as good as any other

        // Angle from the zero-angle normal to the sun, about the axis.
        var target = System.Math.Atan2(Vec3.Dot(Vec3.Cross(normalPerp, sunPerp), axis), Vec3.Dot(normalPerp, sunPerp));
        var delta = target - current;
        while (delta > System.Math.PI) delta -= 2.0 * System.Math.PI;
        while (delta < -System.Math.PI) delta += 2.0 * System.Math.PI;
        var maxStep = TrackingSpeedRadPerSec * deltaTime;
        var next = WrapAngle(current + System.Math.Clamp(delta, -maxStep, maxStep));
        _entries[partInstanceId] = new PanelTrackingEntry(next, axis);
        return next;
    }

    /// <summary>
    /// Create initial tracking entries for all tracking panels in the snapshot.
    /// Called when building a new snapshot that has tracking panels.
    /// </summary>
    /// <param name="snapshot">EC pool snapshot with variable generators.</param>
    /// <param name="assemblyParts">Vessel assembly parts (for part poses).</param>
    /// <returns>New PanelTrackingState with initial entries for tracking panels.</returns>
    public static PanelTrackingState BuildInitial(
        EcPoolSnapshot snapshot,
        IReadOnlyList<Craft.CraftAssemblyPart> assemblyParts)
    {
        if (snapshot is null)
            throw new ArgumentNullException(nameof(snapshot));
        if (assemblyParts is null)
            throw new ArgumentNullException(nameof(assemblyParts));

        var state = new PanelTrackingState();

        // Build a lookup from part instance id to assembly part for pose access.
        var partById = new Dictionary<string, Craft.CraftAssemblyPart>(StringComparer.Ordinal);
        foreach (var part in assemblyParts)
        {
            if (part.PartInstanceId is not null)
                partById[part.PartInstanceId] = part;
        }

        foreach (var gen in snapshot.VariableGenerators)
        {
            if (!gen.IsTracking)
                continue;
            if (!partById.TryGetValue(gen.PartInstanceId, out var part))
                continue;

            // Tracking axis in body frame = part rotation applied to local Y (default tracking axis).
            var trackingAxisBodyFrame = part.LocalPose.Rotation.Rotate(Vec3.UnitY);

            state.Set(gen.PartInstanceId, new PanelTrackingEntry(0, trackingAxisBodyFrame));
        }

        return state;
    }
}
