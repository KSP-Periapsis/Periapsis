// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Tests;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

[Trait("Tier", "Install")]
public sealed class BootModReport624Tests
{
    [InstallFact]
    public void Boot_lists_every_GameData_entry_of_the_real_install()
    {
        var real = KspCorpus.RealInstallRoot;
        if (real == null)
            return;
        var read = BootstrapData.Fresh(real, parallel: false).Parts;
        var lines = read.Infos.Where(i => i.StartsWith("[Periapsis] GameData folder ", StringComparison.Ordinal)).ToArray();
        var gameData = Path.Combine(real, "GameData");
        var expected = Directory.EnumerateDirectories(gameData).Count() + Directory.EnumerateFiles(gameData, "*.dll").Count();
        Assert.Equal(expected, lines.Length);
        Assert.Contains(lines, l => l.Contains("Squad (stock)", StringComparison.Ordinal));
        Assert.Equal(lines.Length, ModFolderReport.Last.Count);
    }
}
