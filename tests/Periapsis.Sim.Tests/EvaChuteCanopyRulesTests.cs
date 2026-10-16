// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

public class EvaChuteCanopyRulesTests
{
    [Fact]
    public void Size_GrowsFromTheStreamerToTheFullDome()
    {
        var (r0, h0) = EvaChuteCanopyRules.Size(0.0);
        var (r1, h1) = EvaChuteCanopyRules.Size(1.0);
        Assert.Equal(0.35 * 2.0, r0, 1e-9);
        Assert.Equal(2.0, r1, 1e-9);
        Assert.Equal(1.4, h0, 1e-9);
        Assert.Equal(0.7, h1, 1e-9);
        Assert.Equal(r1, EvaChuteCanopyRules.Size(5.0).Radius, 1e-9);
    }

    [Fact]
    public void Faces_AreTheGoresAndFourRisers()
    {
        var faces = EvaChuteCanopyRules.Faces();
        Assert.Equal(12 * 6, faces.Count(f => f.Submesh < 2));
        Assert.Equal(36, faces.Count(f => f.Submesh == 0));
        Assert.Equal(4, faces.Count(f => f.Submesh == 2));
        // The dome stays on the unit sphere's upper half; the risers end at the harness below the rim plane.
        Assert.All(faces.Where(f => f.Submesh < 2), f => Assert.True(f.A.Y >= -1e-9 && f.C.Y <= 1.0 + 1e-9));
        Assert.Equal(-1.5, faces.Where(f => f.Submesh == 2).Min(f => f.C.Y), 1e-9);
    }
}
