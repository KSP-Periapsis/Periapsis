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
    public readonly record struct Centres(Vec3 CentreOfMass, Vec3? CentreOfThrust);

    /// <summary>The centres of the draft as it stands (every entry, connected to the root or not, as the snapshot has it).</summary>
    public static Centres Compute(EditorAssemblyDraft draft, PartCatalogue catalogue)
    {
        var snapshot = draft.Snapshot(catalogue.ByName);
        var thrusts = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var part in snapshot.Parts)
        {
            if (thrusts.ContainsKey(part.PartName) || !catalogue.TryGet(part.PartName, out var def) || def is null)
                continue;
            var thrust = DemoEngineModule.TryReadStockEngineThrust(def);
            if (thrust > 0)
                thrusts[part.PartName] = thrust;
        }
        return new Centres(snapshot.CentreOfMass, thrusts.Count > 0 ? CraftAssembly.ThrustCentre(snapshot.Parts, thrusts) : null);
    }
}
