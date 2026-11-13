// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

/// <summary>
/// The one place tests make temporary files and folders (plan 1632). The base is
/// <c>C:\tmp\periapsis-tests</c> on Windows and <c>&lt;system temp&gt;/periapsis-tests</c> elsewhere, or
/// <c>PERIAPSIS_TEST_TEMP</c> when set. Each test process works in its own <c>run-&lt;pid&gt;-&lt;id&gt;</c>
/// folder under it, which is deleted when the process exits; a run folder whose process is gone (a run
/// killed before it could clean up) is deleted by the next run. Deleting is best effort: a locked file
/// never fails a test.
/// </summary>
public static class TestTemp
{
    private static readonly Lazy<string> RunFolder = new(CreateRunFolder, LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>The base folder every test run's folder sits in.</summary>
    public static string BaseFolder
    {
        get
        {
            string? env = Environment.GetEnvironmentVariable("PERIAPSIS_TEST_TEMP");
            if (!string.IsNullOrWhiteSpace(env)) return env;
            return RuntimeInformation.IsOSPlatform(OSPlatform.Windows)
                ? @"C:\tmp\periapsis-tests"
                : Path.Combine(Path.GetTempPath(), "periapsis-tests");
        }
    }

    /// <summary>This process's own temp folder (with a trailing separator, like <c>Path.GetTempPath()</c>).</summary>
    public static string Root => RunFolder.Value;

    /// <summary>Deletes a file or folder, ignoring anything that cannot be deleted.</summary>
    public static void TryDelete(string? path)
    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private static string CreateRunFolder()
    {
        string baseFolder = BaseFolder;
        Directory.CreateDirectory(baseFolder);
        SweepStaleRuns(baseFolder);
        string run = Path.Combine(baseFolder, "run-" + Environment.ProcessId + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(run);
        AppDomain.CurrentDomain.ProcessExit += (_, _) => TryDelete(run);
        return run + Path.DirectorySeparatorChar;
    }

    private static void SweepStaleRuns(string baseFolder)
    {
        string[] runs;
        try { runs = Directory.GetDirectories(baseFolder, "run-*"); }
        catch (IOException) { return; }
        catch (UnauthorizedAccessException) { return; }
        foreach (string dir in runs)
        {
            string[] bits = Path.GetFileName(dir).Split('-');
            if (bits.Length < 3 || !int.TryParse(bits[1], out int pid) || IsAlive(pid)) continue;
            TryDelete(dir);
        }
    }

    private static bool IsAlive(int pid)
    {
        try
        {
            using Process p = Process.GetProcessById(pid);
            return !p.HasExited;
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
    }
}
