// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.ModHost.Native.Game;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 2159: <c>Application.dataPath</c> is the engine's data folder under the root the mods see, not an empty text. A mod that makes a URI of a
/// path built from it (KSPBurst's path setup does, with <c>dataPath + "/.."</c>) threw <c>UriFormatException</c> on the empty one, and a path built
/// from it was relative to whatever the working folder was.
/// </summary>
[Collection("NativeWorld")]
public sealed class ApplicationDataPathTests
{
    [Fact]
    public void The_data_path_is_the_data_folder_of_the_install_with_forward_slashes()
    {
        using var _ = ModWriteOverlay.Restoring();
        var install = Path.Combine(CorpusCopy.RunRoot, "datapath-install") + Path.DirectorySeparatorChar;
        GameHooks.InstallRoot = install;

        var path = Application.dataPath;

        Assert.Equal(Path.GetFullPath(Path.Combine(install, "KSP_x64_Data")).Replace('\\', '/'), path);
        Assert.True(Path.IsPathRooted(path));
        Assert.DoesNotContain('\\', path);
        // What KSPBurst does with it: a URI of the data folder's parent.
        Assert.StartsWith("file:", new Uri(Path.GetFullPath(path + "/..") + Path.DirectorySeparatorChar).AbsoluteUri, StringComparison.Ordinal);
        Assert.False(Directory.Exists(path), "reading the path must not make the folder");
    }
}
