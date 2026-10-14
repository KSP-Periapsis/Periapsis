// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Sim.Save;

/// <summary>
/// Text form of <c>WorldVessel.DockedNames</c> for flight saves (plan 094): <c>portId=name</c> pairs joined
/// by commas. Both halves are percent-escaped for <c>%</c>, <c>,</c>, <c>=</c> and line breaks, so a vessel
/// name containing a comma or an equals sign round-trips.
/// </summary>
public static class DockedNamesCodec
{
    public static string Format(IReadOnlyDictionary<string, string> map)
    {
        var parts = new List<string>(map.Count);
        foreach (var (portId, name) in map)
            parts.Add(Escape(portId) + "=" + Escape(name));
        return string.Join(",", parts);
    }

    public static IReadOnlyDictionary<string, string>? Parse(string? raw)
    {
        if (string.IsNullOrEmpty(raw))
            return null;
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in raw.Split(','))
        {
            var kv = entry.Split('=', 2);
            if (kv.Length != 2)
                continue;
            var portId = Unescape(kv[0]);
            if (portId.Length == 0)
                continue;
            result[portId] = Unescape(kv[1]);
        }
        return result.Count > 0 ? result : null;
    }

    private static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            switch (c)
            {
                case '%': sb.Append("%25"); break;
                case ',': sb.Append("%2C"); break;
                case '=': sb.Append("%3D"); break;
                case '\n': sb.Append("%0A"); break;
                case '\r': sb.Append("%0D"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    private static string Unescape(string s)
    {
        if (s.IndexOf('%') < 0)
            return s;
        var sb = new StringBuilder(s.Length);
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '%' && TryHex(s, i + 1, out var ch))
            {
                sb.Append(ch);
                i += 2;
            }
            else
            {
                sb.Append(s[i]);
            }
        }
        return sb.ToString();
    }

    private static bool TryHex(string s, int at, out char ch)
    {
        ch = '\0';
        if (at + 2 > s.Length)
            return false;
        if (!int.TryParse(s.AsSpan(at, 2), System.Globalization.NumberStyles.HexNumber,
                System.Globalization.CultureInfo.InvariantCulture, out var v))
            return false;
        ch = (char)v;
        return true;
    }
}
