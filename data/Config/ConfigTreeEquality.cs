// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Config;

/// <summary>
/// Structural equality for config trees: ordered multiset of pairs/nodes (docs/01 §12.7 W2).
/// </summary>
public static class ConfigTreeEquality
{
    public static bool Equals(ConfigFile? a, ConfigFile? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;
        return ElementsEqual(a.Elements, b.Elements);
    }

    public static bool Equals(ConfigElement? a, ConfigElement? b)
    {
        if (ReferenceEquals(a, b)) return true;
        if (a is null || b is null) return false;

        return (a, b) switch
        {
            (ConfigPair pa, ConfigPair pb) =>
                pa.Key == pb.Key && pa.Value == pb.Value,
            (ConfigNode na, ConfigNode nb) =>
                na.Name == nb.Name && ElementsEqual(na.Children, nb.Children),
            _ => false,
        };
    }

    private static bool ElementsEqual(IList<ConfigElement> a, IList<ConfigElement> b)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!Equals(a[i], b[i]))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Compare two trees with optional float tolerance on pair values that parse as doubles.
    /// Non-numeric values still require exact string equality.
    /// </summary>
    public static bool EqualsWithNumericTolerance(ConfigFile a, ConfigFile b, double relativeTolerance = 1e-9, double absoluteTolerance = 1e-6)
    {
        Guard.ThrowIfNull(a);
        Guard.ThrowIfNull(b);
        return ElementsEqualTolerant(a.Elements, b.Elements, relativeTolerance, absoluteTolerance);
    }

    private static bool ElementsEqualTolerant(
        IList<ConfigElement> a,
        IList<ConfigElement> b,
        double rel,
        double abs)
    {
        if (a.Count != b.Count) return false;
        for (var i = 0; i < a.Count; i++)
        {
            if (!ElementEqualTolerant(a[i], b[i], rel, abs))
                return false;
        }
        return true;
    }

    private static bool ElementEqualTolerant(ConfigElement a, ConfigElement b, double rel, double abs)
    {
        return (a, b) switch
        {
            (ConfigPair pa, ConfigPair pb) =>
                pa.Key == pb.Key && ValuesEqualTolerant(pa.Value, pb.Value, rel, abs),
            (ConfigNode na, ConfigNode nb) =>
                na.Name == nb.Name && ElementsEqualTolerant(na.Children, nb.Children, rel, abs),
            _ => false,
        };
    }

    private static bool ValuesEqualTolerant(string a, string b, double rel, double abs)
    {
        if (a == b) return true;
        if (double.TryParse(a, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var da)
            && double.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var db))
        {
            var diff = Math.Abs(da - db);
            if (diff <= abs) return true;
            var scale = Math.Max(Math.Abs(da), Math.Abs(db));
            return scale > 0 && diff / scale <= rel;
        }
        return false;
    }
}
