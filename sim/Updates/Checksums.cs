// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Security.Cryptography;

namespace Periapsis.Sim.Updates;

/// <summary>The release's <c>SHA256SUMS</c> file (<c>sha256sum</c> format) and the check of a downloaded archive against it (plan 718).</summary>
public static class Checksums
{
    /// <summary>The hash listed for a file name (lower case hex), or null. Accepts "hash  name" and "hash *name"; a path in front of the name is ignored.</summary>
    public static string? Find(string? sums, string fileName)
    {
        if (string.IsNullOrEmpty(sums))
            return null;
        foreach (var raw in sums!.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length < 66)
                continue;
            var hash = line.Substring(0, 64);
            if (!IsHex(hash))
                continue;
            var name = line.Substring(64).Trim().TrimStart('*').Replace('\\', '/');
            var slash = name.LastIndexOf('/');
            if (slash >= 0)
                name = name.Substring(slash + 1);
            if (string.Equals(name, fileName, StringComparison.Ordinal))
                return hash.ToLowerInvariant();
        }
        return null;
    }

    /// <summary>The SHA-256 of a file, lower case hex.</summary>
    public static string Sha256Hex(string path)
    {
        using var stream = File.OpenRead(path);
        using var sha = SHA256.Create();
        return ToHex(sha.ComputeHash(stream));
    }

    /// <summary>True when the file's SHA-256 equals <paramref name="expectedHex"/> (case-insensitive).</summary>
    public static bool Matches(string path, string expectedHex) =>
        string.Equals(Sha256Hex(path), expectedHex.Trim(), StringComparison.OrdinalIgnoreCase);

    private static bool IsHex(string s) => s.All(c => (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'));

    private static string ToHex(byte[] bytes)
    {
        var sb = new System.Text.StringBuilder(bytes.Length * 2);
        foreach (var b in bytes)
            sb.Append(b.ToString("x2", System.Globalization.CultureInfo.InvariantCulture));
        return sb.ToString();
    }
}
