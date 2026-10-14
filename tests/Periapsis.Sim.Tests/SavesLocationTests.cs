// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Periapsis.Sim.Save;
using Xunit;

namespace Periapsis.Sim.Tests;

public class SavesLocationTests
{
    private static string P(params string[] parts) => Path.Combine(parts);

    [Fact]
    public void Windows_UsesLocalAppData()
    {
        var path = SavesLocation.Resolve(SavesPlatform.Windows, "ignored-home", P("c", "Users", "u", "AppData", "Local"), "ignored-xdg");
        Assert.Equal(P("c", "Users", "u", "AppData", "Local", "Periapsis", "Saves"), path);
    }

    [Fact]
    public void MacOS_UsesApplicationSupport()
    {
        var path = SavesLocation.Resolve(SavesPlatform.MacOS, P("Users", "u"), "ignored", "ignored-xdg");
        Assert.Equal(P("Users", "u", "Library", "Application Support", "Periapsis", "Saves"), path);
    }

    [Fact]
    public void Linux_PrefersXdgDataHome()
    {
        var path = SavesLocation.Resolve(SavesPlatform.Linux, P("home", "u"), "ignored", P("data", "xdg"));
        Assert.Equal(P("data", "xdg", "Periapsis", "Saves"), path);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Linux_WithoutXdgDataHome_UsesDotLocalShare(string? xdg)
    {
        var path = SavesLocation.Resolve(SavesPlatform.Linux, P("home", "u"), "ignored", xdg);
        Assert.Equal(P("home", "u", ".local", "share", "Periapsis", "Saves"), path);
    }
}
