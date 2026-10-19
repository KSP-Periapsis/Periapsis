// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;

namespace Periapsis.Sim.Save;

/// <summary>
/// Where the player left each movable window (plan 363), kept per game (<c>windows.cfg</c> in the game's folder). A position is stored as a relative screen anchor, not pixels:
/// the window's top-left corner as a fraction (0 to 1) of the room it can move in (the screen minus its own size), so 0 is flush with the left or top edge and 1 flush with
/// the right or bottom, whatever the resolution and the UI scale. Resolving an anchor against any screen therefore lands on that screen.
/// </summary>
public sealed class WindowLayout
{
    private readonly Dictionary<string, (double X, double Y)> _anchors = new(StringComparer.Ordinal);
    private readonly List<string> _order = new();

    /// <summary>The most entries kept; the oldest go first (part windows add one each).</summary>
    public const int MaxEntries = 64;

    /// <summary>How many windows have a stored place.</summary>
    public int Count => _anchors.Count;

    /// <summary>The keys, oldest first.</summary>
    public IReadOnlyList<string> Keys => _order;

    /// <summary>The anchor of a window, or null when it was never moved.</summary>
    public (double X, double Y)? Get(string key) => _anchors.TryGetValue(key, out var anchor) ? anchor : null;

    /// <summary>Stores an anchor (each component clamped to 0..1).</summary>
    public void Set(string key, double x, double y)
    {
        if (_anchors.ContainsKey(key))
            _order.Remove(key);
        _order.Add(key);
        _anchors[key] = (System.Math.Clamp(x, 0.0, 1.0), System.Math.Clamp(y, 0.0, 1.0));
        while (_order.Count > MaxEntries)
        {
            _anchors.Remove(_order[0]);
            _order.RemoveAt(0);
        }
    }

    /// <summary>Forgets one window's place.</summary>
    public void Remove(string key)
    {
        if (_anchors.Remove(key))
            _order.Remove(key);
    }

    /// <summary>Forgets every place ("Reset window positions").</summary>
    public void Clear()
    {
        _anchors.Clear();
        _order.Clear();
    }

    /// <summary>The anchor of a window whose top-left corner is at (<paramref name="x"/>, <paramref name="y"/>) on a screen of the given size.</summary>
    public static (double X, double Y) AnchorOf(double x, double y, double windowWidth, double windowHeight, double screenWidth, double screenHeight) =>
        (Fraction(x, screenWidth - windowWidth), Fraction(y, screenHeight - windowHeight));

    /// <summary>The top-left corner an anchor resolves to on a screen of the given size: always inside the screen (a window larger than the screen sits at 0).</summary>
    public static (double X, double Y) Resolve((double X, double Y) anchor, double windowWidth, double windowHeight, double screenWidth, double screenHeight) =>
        (System.Math.Clamp(anchor.X, 0.0, 1.0) * System.Math.Max(0.0, screenWidth - windowWidth), System.Math.Clamp(anchor.Y, 0.0, 1.0) * System.Math.Max(0.0, screenHeight - windowHeight));

    private static double Fraction(double value, double room) => room <= 1e-9 ? 0.0 : System.Math.Clamp(value / room, 0.0, 1.0);

    /// <summary>The file text: one <c>key = x, y</c> line per window (round-trip format, invariant culture).</summary>
    public string ToCfg()
    {
        var inv = CultureInfo.InvariantCulture;
        var text = new System.Text.StringBuilder();
        foreach (var key in _order)
        {
            var (x, y) = _anchors[key];
            text.Append(key).Append(" = ").Append(x.ToString("R", inv)).Append(", ").Append(y.ToString("R", inv)).Append('\n');
        }
        return text.ToString();
    }

    /// <summary>Parses the text of a windows.cfg. Lines that do not parse are skipped; null or empty text gives an empty layout.</summary>
    public static WindowLayout Parse(string? text)
    {
        var layout = new WindowLayout();
        if (string.IsNullOrEmpty(text))
            return layout;
        var inv = CultureInfo.InvariantCulture;
        foreach (var line in text.Split('\n'))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;
            var parts = line.Substring(eq + 1).Split(',');
            if (parts.Length == 2
                && double.TryParse(parts[0].Trim(), NumberStyles.Float, inv, out var x) && double.TryParse(parts[1].Trim(), NumberStyles.Float, inv, out var y)
                && double.IsFinite(x) && double.IsFinite(y))
                layout.Set(line.Substring(0, eq).Trim(), x, y);
        }
        return layout;
    }
}
