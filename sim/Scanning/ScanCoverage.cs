// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Scanning;

/// <summary>
/// Plan 1402: which one-degree cells of a body one kind of scan has covered. 360 by 180 cells, index <c>floor(lon + 180)</c> and <c>floor(lat + 90)</c>: the grid of the SCANsat mod's published source
/// (<b>[P]</b>, SCAN_Data/SCANdata.cs, https://raw.githubusercontent.com/S-C-A-N/SCANsat/master/SCANsat/SCAN_Data/SCANdata.cs, read as text 2026-11-02). A cell is covered or not; the sim does not weight cells by area (the mod does not either).
/// </summary>
public sealed class ScanCoverage
{
    /// <summary>Cells across (longitude) and up (latitude).</summary>
    public const int Width = 360, Height = 180;

    private readonly uint[] _words = new uint[(Width * Height + 31) / 32];

    /// <summary>The number of covered cells.</summary>
    public int Count { get; private set; }

    /// <summary>Whether the cell (longitude index 0..359, latitude index 0..179) is covered.</summary>
    public bool IsCovered(int x, int y) => (_words[(y * Width + x) >> 5] & (1u << ((y * Width + x) & 31))) != 0;

    /// <summary>Covers a cell; true when it was not covered before.</summary>
    public bool Mark(int x, int y)
    {
        var i = y * Width + x;
        var bit = 1u << (i & 31);
        if ((_words[i >> 5] & bit) != 0)
            return false;
        _words[i >> 5] |= bit;
        Count++;
        return true;
    }

    /// <summary>A copy that no later <see cref="Mark"/> changes (plan 1404: the big map's worker thread reads a snapshot while the session keeps scanning).</summary>
    public ScanCoverage Clone()
    {
        var copy = new ScanCoverage { Count = Count };
        Array.Copy(_words, copy._words, _words.Length);
        return copy;
    }

    /// <summary>The cell index of a longitude in degrees (any range, wrapped).</summary>
    public static int XOf(double longitudeDegrees)
    {
        var x = (int)System.Math.Floor(longitudeDegrees + 180.0) % Width;
        return x < 0 ? x + Width : x;
    }

    /// <summary>The cell index of a latitude in degrees (clamped to the poles).</summary>
    public static int YOf(double latitudeDegrees) => System.Math.Clamp((int)System.Math.Floor(latitudeDegrees + 90.0), 0, Height - 1);

    /// <summary>Whether the cell under a point is covered.</summary>
    public bool IsScanned(double latitudeDegrees, double longitudeDegrees) => IsCovered(XOf(longitudeDegrees), YOf(latitudeDegrees));

    /// <summary>The covered share, 0 to 1.</summary>
    public double Fraction => Count / (double)(Width * Height);

    /// <summary>The cells as text for a save: deflate-compressed bits, base64.</summary>
    public string Encode()
    {
        var bytes = new byte[_words.Length * 4];
        Buffer.BlockCopy(_words, 0, bytes, 0, bytes.Length);
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
            deflate.Write(bytes, 0, bytes.Length);
        return Convert.ToBase64String(output.ToArray());
    }

    /// <summary>The cells of <see cref="Encode"/>'s text; null when the text is not one.</summary>
    public static ScanCoverage? Decode(string text)
    {
        try
        {
            var coverage = new ScanCoverage();
            using var input = new MemoryStream(Convert.FromBase64String(text.Trim()));
            using var deflate = new DeflateStream(input, CompressionMode.Decompress);
            var bytes = new byte[coverage._words.Length * 4];
            var read = 0;
            while (read < bytes.Length)
            {
                var n = deflate.Read(bytes, read, bytes.Length - read);
                if (n <= 0)
                    break;
                read += n;
            }
            if (read != bytes.Length)
                return null;
            Buffer.BlockCopy(bytes, 0, coverage._words, 0, bytes.Length);
            var count = 0;
            foreach (var w in coverage._words)
                count += System.Numerics.BitOperations.PopCount(w);
            coverage.Count = count;
            return coverage;
        }
        catch (FormatException)
        {
            return null;
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }
}

/// <summary>
/// Plan 1402: the coverage of every body for every scan type of a game (a type is one bit; the sim does not know what a bit means). The query API (<see cref="Percent"/>, <see cref="IsScanned"/>) is what a contract
/// condition, a map window or a science rule reads.
/// </summary>
public sealed class ScanCoverageStore
{
    private readonly Dictionary<(string Body, int Bit), ScanCoverage> _maps = new();

    /// <summary>True after any cell was marked since the last <see cref="ClearChanged"/>.</summary>
    public bool Changed { get; private set; }

    /// <summary>Clears <see cref="Changed"/>.</summary>
    public void ClearChanged() => Changed = false;

    /// <summary>The map of one body and one single bit, made empty on first use.</summary>
    public ScanCoverage Map(string body, int bit)
    {
        if (!_maps.TryGetValue((body, bit), out var map))
            _maps[(body, bit)] = map = new ScanCoverage();
        return map;
    }

    /// <summary>The map when it exists (a query never makes one).</summary>
    public ScanCoverage? Find(string body, int bit) => _maps.TryGetValue((body, bit), out var map) ? map : null;

    /// <summary>Covers a cell of a body for every bit of <paramref name="bits"/>.</summary>
    public void Mark(string body, int bits, int x, int y)
    {
        for (var b = 0; b < 31; b++)
            if ((bits & (1 << b)) != 0 && Map(body, 1 << b).Mark(x, y))
                Changed = true;
    }

    /// <summary>Whether a cell of a body is covered for every bit of <paramref name="bits"/> (false for 0 bits).</summary>
    public bool IsScanned(string body, int bits, double latitudeDegrees, double longitudeDegrees)
    {
        if (bits == 0)
            return false;
        for (var b = 0; b < 31; b++)
            if ((bits & (1 << b)) != 0 && (Find(body, 1 << b) is not { } map || !map.IsScanned(latitudeDegrees, longitudeDegrees)))
                return false;
        return true;
    }

    /// <summary>
    /// The coverage of a body for a set of bits as a percent, 0 to 100: the mean of the bits' covered shares (the mod's rule, <b>[P]</b>, SCANutil.getCoveragePercentage; it also holds a cap of 99.9 below full,
    /// not kept here). 0 for no bits.
    /// </summary>
    public double Percent(string body, int bits)
    {
        var n = 0;
        var sum = 0.0;
        for (var b = 0; b < 31; b++)
            if ((bits & (1 << b)) != 0)
            {
                n++;
                sum += Find(body, 1 << b)?.Fraction ?? 0.0;
            }
        return n == 0 ? 0.0 : sum / n * 100.0;
    }

    /// <summary>Every (body, bit) that holds a map with a covered cell.</summary>
    public IEnumerable<(string Body, int Bit, ScanCoverage Map)> All()
    {
        foreach (var kvp in _maps)
            if (kvp.Value.Count > 0)
                yield return (kvp.Key.Body, kvp.Key.Bit, kvp.Value);
    }

    /// <summary>The node name of a saved map.</summary>
    public const string NodeName = "SCANCOVERAGE";

    /// <summary>Writes the maps into <paramref name="scenario"/> (replacing earlier <c>SCANCOVERAGE</c> children): one node per body and bit with <c>body</c>, <c>type</c> (the bit) and <c>cells</c>. Our own format [H].</summary>
    public void WriteTo(ConfigNode scenario)
    {
        scenario.Children.RemoveAll(e => e is ConfigNode n && string.Equals(n.Name, NodeName, StringComparison.Ordinal));
        foreach (var (body, bit, map) in All())
        {
            var node = new ConfigNode(NodeName);
            node.Add(new ConfigPair("body", body));
            node.Add(new ConfigPair("type", bit.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            node.Add(new ConfigPair("cells", map.Encode()));
            scenario.Add(node);
        }
    }

    /// <summary>The store a scenario node holds (empty when it holds none or is null); a malformed node is skipped.</summary>
    public static ScanCoverageStore ReadFrom(ConfigNode? scenario)
    {
        var store = new ScanCoverageStore();
        if (scenario is null)
            return store;
        foreach (var node in scenario.Nodes)
        {
            if (!string.Equals(node.Name, NodeName, StringComparison.Ordinal))
                continue;
            var body = node.GetValues("body");
            var type = node.GetValues("type");
            var cells = node.GetValues("cells");
            if (body.Count == 0 || type.Count == 0 || cells.Count == 0
                || !int.TryParse(type[0].Trim(), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var bit) || bit <= 0 || (bit & (bit - 1)) != 0)
                continue;
            if (ScanCoverage.Decode(cells[0]) is { } map)
                store._maps[(body[0].Trim(), bit)] = map;
        }
        return store;
    }
}
