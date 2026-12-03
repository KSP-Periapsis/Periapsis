// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Parts;
using Periapsis.Sim.Math;

namespace Periapsis.Sim.Craft;

/// <summary>
/// The centre of mass and the centre of thrust of an editor draft, in the assembly frame (plan 309): what a head draws as its two markers. The centre of mass is the
/// draft snapshot's (<see cref="EditorAssemblyDraft.Snapshot"/>, plan 303: each part's mass at its <c>CoMOffset</c>); the centre of thrust is
/// <see cref="CraftAssembly.ThrustCentre"/>, the rule flight's thrust arrow starts from (engine part origins weighted by max thrust).
/// </summary>
public static class EditorCentres
{
    /// <param name="CentreOfMass">The centre of mass (the origin for an empty draft).</param>
    /// <param name="CentreOfThrust">The thrust centre, or null when the draft has no engine.</param>
    /// <param name="ThrustDirection">Plan 573: the unit direction the engines push along (each engine's part +Y, weighted by max thrust), in the assembly frame; null when there is no engine or the pushes cancel.</param>
    public readonly record struct Centres(Vec3 CentreOfMass, Vec3? CentreOfThrust, Vec3? ThrustDirection = null);

    /// <summary>
    /// Plan 594: the perpendicular distance (metres) from the centre of mass to the thrust line (the line through the centre of thrust along the thrust direction); null when there is no
    /// engine or the pushes cancel. Zero means the engines push through the centre of mass. An owner choice; the original shows no such number.
    /// </summary>
    public static double? ThrustLineOffset(Centres centres)
    {
        if (centres.CentreOfThrust is not { } cot || centres.ThrustDirection is not { } dir)
            return null;
        return Vec3.Cross(centres.CentreOfMass - cot, dir.Normalized).Magnitude;
    }

    /// <summary>
    /// The centres of the draft as it stands. Plan 573: only the root and the parts connected to it count; a loose (ghost) part is editor scratch and is
    /// not in the craft, so it moves neither centre. The thrust centre is that of every engine on the craft (all of them, not only the next stage's, as the original's editor marker does).
    /// </summary>
    public static Centres Compute(
        EditorAssemblyDraft draft,
        PartCatalogue catalogue,
        IReadOnlyDictionary<string, double>? resourceDensities = null,
        IReadOnlyDictionary<string, double>? crewMassKgByEntryId = null)
    {
        var lap = Periapsis.Sim.Diagnostics.FrameProfiler.Mark(); // plan 2076: the centres' parts (a drag frame pays all of them)
        var connected = draft.CopyConnectedToRoot();
        var snapshot = connected.Snapshot(catalogue.ByName);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("cen.snapshot", ref lap);
        // Plan 654: the centre of mass is the launch mass distribution: each part's config mass (an entry placed without a mass takes the
        // catalogue's, as the stage readout does; before, such parts weighed nothing and the dot sat at the average of the positions) plus
        // the fuel amounts as set in the editor and the people seated, the same wet masses the stage readout and the flight spawn use.
        var launchSettings = new Dictionary<string, PartLaunchSettings>(StringComparer.Ordinal);
        foreach (var entry in connected.Entries)
        {
            if (entry.LaunchSettings is { } ls && !ls.IsEmpty)
                launchSettings[entry.EntryId] = ls;
        }
        var masses = EditorStageAnalysis.ComputePartMasses(connected, catalogue.ByName, resourceDensities, launchSettings, crewMassKgByEntryId);
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("cen.masses", ref lap);
        var weighted = new List<CraftAssemblyPart>(snapshot.Parts.Count);
        foreach (var part in snapshot.Parts)
            weighted.Add(masses.TryGetValue(part.PartInstanceId, out var kg) ? part with { MassKg = kg } : part);
        snapshot = snapshot with { Parts = weighted, CentreOfMass = CraftAssembly.ComputeCom(weighted) };
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("cen.com", ref lap);
        var thrusts = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var part in snapshot.Parts)
        {
            if (thrusts.ContainsKey(part.PartName) || !catalogue.TryGet(part.PartName, out var def) || def is null)
                continue;
            var thrust = DemoEngineModule.TryReadStockEngineThrust(def);
            if (thrust > 0)
                thrusts[part.PartName] = thrust;
        }
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("cen.thrusts", ref lap);
        var direction = Vec3.Zero;
        foreach (var part in snapshot.Parts)
        {
            if (part.PartName is not null && thrusts.TryGetValue(part.PartName, out var t))
                direction += part.LocalPose.Rotation.Rotate(Vec3.UnitY) * t;
        }
        Vec3? unit = direction.Magnitude > 1e-9 ? direction.Normalized : null;
        var thrustCentre = thrusts.Count > 0 ? CraftAssembly.ThrustCentre(snapshot.Parts, thrusts) : null;
        Periapsis.Sim.Diagnostics.FrameProfiler.Lap("cen.thrust-centre", ref lap);
        return new Centres(snapshot.CentreOfMass, thrustCentre, unit);
    }
}
