// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Bundles;

namespace Periapsis.ModHost.Native.Bundles;

/// <summary>
/// Plan 2037: the other bundles a bundle's references may name. A reference with a file id above 0 names an external (<see cref="BundleExternal"/>) whose
/// path name is the other file's serialized node name; the file is the bundle beside it in the same folder. Built prefabs are kept per name, so a file
/// read once for a reference is not built again. <see cref="Loading"/> stops a cycle of references (a file naming a file that names it back).
/// </summary>
internal sealed class BundleLinks
{
    public BundleLinks(Func<string, BundleFile?>? find) => Find = find;

    /// <summary>The bundle with a serialized node name, or null when there is none.</summary>
    public Func<string, BundleFile?>? Find { get; }

    /// <summary>The prefabs built per serialized node name (null when the name has no file).</summary>
    public Dictionary<string, BundlePrefabs?> Built { get; } = new(StringComparer.Ordinal);

    /// <summary>The names whose files are being built now.</summary>
    public HashSet<string> Loading { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// Plan 2037: the bundle files beside a bundle, by serialized node name. A folder's bundles are read one at a time, only when a reference names a file
/// not read yet (a bundle without externals reads none), and each read file is kept for the rest of that load.
/// </summary>
internal static class BundleSiblings
{
    public static Func<string, BundleFile?> In(string bundlePath)
    {
        var self = Path.GetFullPath(bundlePath);
        var folder = Path.GetDirectoryName(self) ?? "";
        var pending = new Queue<string>(
            Directory.EnumerateFiles(folder).Where(f => !string.Equals(Path.GetFullPath(f), self, StringComparison.OrdinalIgnoreCase))
                .OrderBy(f => f, StringComparer.Ordinal));
        var read = new Dictionary<string, BundleFile>(StringComparer.Ordinal);
        return name =>
        {
            if (read.TryGetValue(name, out var known))
                return known;
            while (pending.Count > 0)
            {
                if (TryRead(pending.Dequeue()) is not { } bundle)
                    continue;
                read[bundle.SerializedName] = bundle;
                if (bundle.SerializedName == name)
                    return bundle;
            }
            return null;
        };
    }

    /// <summary>A UnityFS file read whole; null for any other file (a text file, a config) or one the reader does not handle.</summary>
    private static BundleFile? TryRead(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            var head = new byte[7];
            if (stream.Read(head, 0, head.Length) != head.Length || Encoding.ASCII.GetString(head) != "UnityFS")
                return null;
            return BundleFile.Read(file);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or IndexOutOfRangeException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
