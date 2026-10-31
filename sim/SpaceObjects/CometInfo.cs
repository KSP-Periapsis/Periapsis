// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Sim.SpaceObjects;

/// <summary>
/// Plan 799 (docs/41 section 11): what makes a comet one, kept in the <c>COMET</c> child node of its <c>VESSEL</c> node. The saved form is ours [H] (the install saves no comet): the type name
/// (<c>COMET_ORBIT_TYPE.name</c>), the class letter, the seed and the nucleus radius, which are the four things the one saved comet request names (docs/41 section 2.5).
/// The coma, the tails and the start distance of the effect are drawn from the seed, not saved.
/// </summary>
/// <param name="Type">An orbit type's name.</param>
/// <param name="SizeClass">Class index 4..8 for E..I (the same index <c>DISCOVERY.size</c> holds).</param>
/// <param name="Seed">A 31-bit integer the effect is drawn from.</param>
/// <param name="RadiusMetres">The nucleus radius.</param>
public readonly record struct CometInfo(string Type, int SizeClass, int Seed, double RadiusMetres)
{
    /// <summary>The class letter.</summary>
    public char ClassLetter => SpaceObjectRules.Letter(SizeClass);

    /// <summary>The <c>COMET</c> node.</summary>
    public ConfigNode ToNode()
    {
        var node = new ConfigNode(CometRules.NodeName);
        node.Add(new ConfigPair("type", Type));
        node.Add(new ConfigPair("class", ClassLetter.ToString()));
        node.Add(new ConfigPair("seed", Seed.ToString(CultureInfo.InvariantCulture)));
        node.Add(new ConfigPair("radius", ConfigWriter.FormatFloat(RadiusMetres)));
        return node;
    }

    /// <summary>Reads a <c>COMET</c> node; false when it is missing a key or names an unknown type or class.</summary>
    public static bool TryFromNode(ConfigNode? node, out CometInfo info)
    {
        info = default;
        if (node is null)
            return false;
        string? One(string key)
        {
            var values = node.GetValues(key);
            return values.Count > 0 ? values[0].Trim() : null;
        }
        var type = One("type");
        var letter = One("class");
        if (CometRules.TypeOf(type) is null || letter is not { Length: 1 } || letter[0] < 'E' || letter[0] > 'I'
            || !int.TryParse(One("seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed)
            || !double.TryParse(One("radius"), NumberStyles.Float, CultureInfo.InvariantCulture, out var radius) || radius <= 0.0)
            return false;
        info = new CometInfo(type!, letter[0] - 'A', seed, radius);
        return true;
    }
}
