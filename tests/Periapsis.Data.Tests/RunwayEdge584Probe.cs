// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;
using Periapsis.Data.Scene;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>Plan 584 probe: the runway's nodes at each level, drawn meshes against collision meshes (extent across the strip and height range, node-local numbers composed down the tree).</summary>
[Trait("Tier", "Install")]
public class RunwayEdge584Probe
{
    private readonly ITestOutputHelper _out;

    public RunwayEdge584Probe(ITestOutputHelper output) => _out = output;

    [InstallFact]
    public void RunwayNodes_DrawnAndCollision()
    {
        var dataDir = KspCorpus.KspDataDirectory;
        if (dataDir == null)
            return;
        var source = FacilitySiteSource.Open(Path.GetDirectoryName(dataDir)!);
        if (source is null)
            return;
        var node = source.Catalogue.Nodes.First(n => n.Name == "Runway");
        for (var tier = 1; tier <= 3; tier++)
        {
            var result = source.Extract(FacilitySelection.ChosenTierRef(node, tier));
            _out.WriteLine($"--- tier {tier}");
            if (result.RootNode is { } root)
                Walk(root, 0, new[] { 0f, 0f, 0f }, new[] { 1f, 1f, 1f });
        }
    }

    private void Walk(ObjectNode n, int depth, float[] parentPos, float[] parentScale)
    {
        // Rotation is ignored (reported separately); position and scale compose for the extents.
        var pos = new[] { parentPos[0] + n.Position[0] * parentScale[0], parentPos[1] + n.Position[1] * parentScale[1], parentPos[2] + n.Position[2] * parentScale[2] };
        var scale = new[] { parentScale[0] * n.Scale[0], parentScale[1] * n.Scale[1], parentScale[2] * n.Scale[2] };
        _out.WriteLine($"{new string(' ', depth * 2)}[{n.Name}] meshCollider={n.HasMeshCollider} box={n.BoxCollider is not null} active={n.IsActive} tag={n.GameObjectTag} layer={n.GameObjectLayer} meshes={n.Meshes.Count} rawChunks={n.RawChunks.Count}");
        foreach (var m in n.Meshes)
        {
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue, minZ = float.MaxValue, maxZ = float.MinValue;
            for (var i = 0; i + 2 < m.Positions.Length; i += 3)
            {
                var x = pos[0] + m.Positions[i] * scale[0];
                var y = pos[1] + m.Positions[i + 1] * scale[1];
                var z = pos[2] + m.Positions[i + 2] * scale[2];
                minX = Math.Min(minX, x); maxX = Math.Max(maxX, x);
                minY = Math.Min(minY, y); maxY = Math.Max(maxY, y);
                minZ = Math.Min(minZ, z); maxZ = Math.Max(maxZ, z);
            }
            _out.WriteLine($"{new string(' ', depth * 2)}{n.Name} {(m.IsCollision ? "COLLISION" : "drawn")} verts {m.VertexCount} rot [{string.Join(",", n.Rotation.Select(v => v.ToString("F2")))}] x {minX:F1}..{maxX:F1} y {minY:F2}..{maxY:F2} z {minZ:F1}..{maxZ:F1}");
        }
        foreach (var c in n.Children)
            Walk(c, depth + 1, pos, scale);
    }
}
