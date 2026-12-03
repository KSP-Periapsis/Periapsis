// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2019: what the "Report bug" needs of the mod host, read without loading anything. The loader is made on first use (the flight's first
/// part or addon), so before that these are empty; a report made after the mods were used names what they did.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>The DLL-level failures the loader has recorded so far (none until the mods have loaded).</summary>
    public IReadOnlyList<NativeTypeFailure> ReportedFailures =>
        _loader is null ? Array.Empty<NativeTypeFailure>() : _loader.Failures.ToArray();

    /// <summary>
    /// The first loaded assembly's version of each GameData folder, as text ("1.2.3.4"), for the folders whose DLLs loaded. Used when a folder has no
    /// <c>.version</c> file to name its version.
    /// </summary>
    public IReadOnlyDictionary<string, string> AssemblyVersionByFolder()
    {
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (_loader is null)
            return versions;
        foreach (var asm in _loader.Assemblies)
        {
            if (_loader.FolderOf(asm) is not { Length: > 0 } folder || versions.ContainsKey(folder))
                continue;
            var version = asm.GetName().Version;
            if (version is not null && version.Major + version.Minor + version.Build + version.Revision > 0)
                versions[folder] = version.ToString();
        }
        return versions;
    }
}
