// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Collision;
using Periapsis.Sim.Math;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 294: what the facility collision world holds up under the pad's spawn marker. The install's marker stands 0.1208 m above
/// the drawn deck; the collision set under it must be the ground collider alone (4.9 m down), because the one other box there,
/// <c>PadFXReceiver</c>, is a trigger volume and a craft passes through a trigger.
/// </summary>
[Trait("Tier", "Slow")]
public class PadDeck294Tests
{
    private readonly ITestOutputHelper _out;
    public PadDeck294Tests(ITestOutputHelper o) => _out = o;

    [Fact]
    public void UnderThePadMarker_OnlyTheGroundIsSolid_TheFxTriggerIsNot()
    {
        if (FacilityCollisionWorld263Tests.BuildRealWorld() is not { } built)
            return;
        var (world, counts, frame) = built;
        Assert.DoesNotContain(world.Shapes, s => s.Name == "col_box_PadFXReceiver");
        Assert.Equal(82, counts["LaunchPad"].Authored); // plan 2148: 77 plus the pad's own collider, the roost and the three water-tower colliders (mesh colliders with no MeshFilter)

        var up = frame.Up;
        var down = new Vec3(-up.X, -up.Y, -up.Z);
        var a = frame.AnchorSiteLocal;
        foreach (var (dx, dz) in new[] { (0.0, 0.0), (2.0, 0.0), (-2.0, 0.0), (0.0, 2.0), (0.0, -2.0), (5.0, 0.0), (0.0, 5.0) })
        {
            var o = frame.LocalToBodyFixed((a.X + dx, a.Y + 6, a.Z + dz));
            var origin = new Vec3(o.X, o.Y, o.Z);
            var hits = new List<(double Height, string Shape)>();
            var cur = origin;
            var travelled = 0.0;
            for (var k = 0; k < 12 && world.TryRaycast(cur, down, 40, out var h, 0.0); k++)
            {
                travelled += h.Distance;
                hits.Add((6 - travelled, world.Shapes[h.ShapeIndex].Name));
                cur = h.Point + down * 0.001;
                travelled += 0.001;
            }
            _out.WriteLine($"column ({dx}, {dz}): " + string.Join(", ", hits.Select(h => $"{h.Shape} at {h.Height:F4}")));
            // Plan 2148: the pad's own collider (the deck, trench and sides) is solid now, so the column meets it, then the apron.
            Assert.All(hits.Take(hits.Count - 1), h => Assert.Equal("col_Launch Pad", h.Shape));
            Assert.Contains("ground_collider", hits[^1].Shape);
            Assert.InRange(hits[^1].Height, -4.9001, -4.8999); // the apron: the marker is 4.9 m above it
        }
    }
}
