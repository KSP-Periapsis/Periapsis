// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Localization;
using Periapsis.Data.Scene;
using Periapsis.Sim.Bodies;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 210: the sim-side biome lookup over a hand-built map (the corpus numbers are in the Data tests).</summary>
public class BiomeLookup210Tests
{
    private static BiomeLookup Build(bool withDictionary)
    {
        var attrs = new[]
        {
            new BiomeAttribute("Ice Caps", "#key_ice", 255, 255, 255, 0),
            new BiomeAttribute("Water", "#key_water", 0, 0, 255, 0),
        };
        // 4 x 2 map: bottom (south) row ice, top (north) row water.
        var payload = new byte[4 * 2 * 3];
        for (int x = 0; x < 4; x++)
        {
            payload[(0 * 4 + x) * 3 + 0] = 255; payload[(0 * 4 + x) * 3 + 1] = 255; payload[(0 * 4 + x) * 3 + 2] = 255;
            payload[(1 * 4 + x) * 3 + 2] = 255;
        }
        var map = new BiomeMapData("m", "m", 1, 4, 2, payload, attrs);
        var catalogue = BiomeCatalogue.FromMaps(new[] { (5, "Body", map) });
        LocalizationDictionary? dictionary = null;
        if (withDictionary)
        {
            var language = new Dictionary<string, string> { ["#key_ice"] = "Ice Caps (shown)", ["#key_water"] = "Water (shown)" };
            dictionary = new LocalizationDictionary(
                new Dictionary<string, IReadOnlyDictionary<string, string>> { ["en-us"] = language });
        }
        return new BiomeLookup(catalogue, dictionary);
    }

    [Fact]
    public void Result_carries_name_key_and_localized_display_text()
    {
        var lookup = Build(withDictionary: true);
        var south = lookup.At(5, -1.2, 0.4);
        Assert.NotNull(south);
        Assert.Equal("Ice Caps", south!.Value.Name);
        Assert.Equal("IceCaps", south.Value.Key);
        Assert.Equal("Ice Caps (shown)", south.Value.DisplayName);
        Assert.Equal("Water", lookup.At(5, 1.2, 0.4)!.Value.Name);
    }

    [Fact]
    public void Display_text_falls_back_to_the_key_without_a_dictionary()
    {
        Assert.Equal("#key_ice", Build(withDictionary: false).At(5, -1.2, 0.4)!.Value.DisplayName);
    }

    [Fact]
    public void A_body_without_a_map_has_no_biome()
    {
        var lookup = Build(withDictionary: true);
        Assert.Null(lookup.At(11, 0, 0));
        Assert.False(lookup.HasMap(11));
        Assert.Null(lookup.AtGeodeticDegrees(11, 10, 10));
    }

    [Fact]
    public void Geodetic_degrees_pick_the_hemisphere()
    {
        var lookup = Build(withDictionary: true);
        Assert.Equal("Ice Caps", lookup.AtGeodeticDegrees(5, -60, 20)!.Value.Name);
        Assert.Equal("Water", lookup.AtGeodeticDegrees(5, 60, 20)!.Value.Name);
    }
}
