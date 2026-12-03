// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using Periapsis.Sim.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 2053: the rail shows every mod toolbar button except the owners the data lists as hidden (MechJeb's menu button).</summary>
public class ExternalToolbarRailTests
{
    [Fact]
    public void The_rail_skips_a_listed_owner_and_keeps_the_others_in_order()
    {
        var buttons = new[]
        {
            new ExternalToolbarButton("toolbar/0/KerbalEngineer.Editor.BuildAppLauncher", "KerbalEngineer.Editor.BuildAppLauncher", "ke", false),
            new ExternalToolbarButton("toolbar/7/MuMech.MechJebModuleMenu", "MuMech.MechJebModuleMenu", "mj", false),
            new ExternalToolbarButton("toolbar/8/KerbalChangelog.Addon", "KerbalChangelog.Addon", "cl", true),
        };

        var shown = ExternalToolbarRail.Shown(buttons);

        Assert.Equal(new[] { "toolbar/0/KerbalEngineer.Editor.BuildAppLauncher", "toolbar/8/KerbalChangelog.Addon" }, shown.Select(b => b.Key));
        Assert.True(shown[1].On);
    }

    [Fact]
    public void The_hidden_list_names_MechJeb_with_a_reason()
    {
        Assert.True(ExternalToolbarRail.IsHidden("MuMech.MechJebModuleMenu"));
        Assert.False(ExternalToolbarRail.IsHidden("MuMech.MechJebModuleMenuX"));
        Assert.All(ExternalToolbarRail.Hidden, h => Assert.False(string.IsNullOrWhiteSpace(h.Reason)));
    }

    [Fact]
    public void A_list_with_nothing_hidden_passes_every_button()
    {
        var buttons = new[] { new ExternalToolbarButton("toolbar/0/A.B", "A.B", "t", false) };

        Assert.Same(buttons[0], ExternalToolbarRail.Shown(buttons).Single());
    }
}
