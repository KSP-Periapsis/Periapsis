// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Contracts;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 768: the collect-science contract never asks for data from the surface of the home body; its space scope and other bodies' surfaces stay.</summary>
public class ScienceHomeSurface768Tests
{
    [Fact]
    public void A_seed_sweep_offers_no_home_surface_science_but_keeps_the_others()
    {
        int homeSurface = 0, homeSpace = 0, moonSurface = 0, total = 0;
        for (var seed = 1; seed <= 300; seed++)
        {
            var f = new ContractFixture(seed).WithProgress("Launch", "Space", "Orbit:Home", "Land:Moon");
            f.Engine.RefreshOffers(f.Ut, false);
            foreach (var c in f.Engine.Offered.Where(o => o.TypeName == ContractTypes.Science))
            {
                total++;
                var scope = c.Parameters.First(p => p.Scope != null).Scope;
                if (c.Body == "Home" && scope == ScienceScope.Surface) homeSurface++;
                if (c.Body == "Home" && scope == ScienceScope.Space) homeSpace++;
                if (c.Body == "Moon" && scope == ScienceScope.Surface) moonSurface++;
            }
        }
        Assert.True(total > 0);
        Assert.Equal(0, homeSurface);
        Assert.True(homeSpace > 0, "home space science still offered");
        Assert.True(moonSurface > 0, "other-body surface science still offered");
    }
}
