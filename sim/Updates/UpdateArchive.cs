// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO.Compression;

namespace Periapsis.Sim.Updates;

/// <summary>
/// Unpacks a release archive (plan 718): a zip on Windows, a gzipped tar on Linux (the mode bits, so the executable stays executable), a <c>ditto</c> zip on macOS (extracted by
/// <c>ditto</c> itself, which keeps the bundle's links and attributes). Entries that would land outside the target folder are refused by the framework's own extractors.
/// </summary>
public static class UpdateArchive
{
    public static void Extract(string archivePath, string destination, UpdatePlatform platform)
    {
        Directory.CreateDirectory(destination);
        if (platform == UpdatePlatform.MacOS)
        {
            UpdateInstaller.RunTool("ditto", new[] { "-x", "-k", archivePath, destination });
            return;
        }
        if (archivePath.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase) || archivePath.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase))
        {
#if NET8_0_OR_GREATER
            using var file = File.OpenRead(archivePath);
            using var gzip = new GZipStream(file, CompressionMode.Decompress);
            System.Formats.Tar.TarFile.ExtractToDirectory(gzip, destination, overwriteFiles: true);
            return;
#else
            throw new NotSupportedException("Tar archives are read by the game's own runtime only.");
#endif
        }
        ZipFile.ExtractToDirectory(archivePath, destination);
#if NET8_0_OR_GREATER
        // A zip made on Linux keeps the executable bit in its entries; the framework does not apply it. (Windows has no such bit.)
        if (!OperatingSystem.IsWindows())
        {
            using var zip = ZipFile.OpenRead(archivePath);
            foreach (var entry in zip.Entries)
            {
                var mode = (entry.ExternalAttributes >> 16) & 0x1FF;
                if (mode != 0 && !string.IsNullOrEmpty(entry.Name))
                    File.SetUnixFileMode(Path.Combine(destination, entry.FullName), (UnixFileMode)mode);
            }
        }
#endif
    }
}
