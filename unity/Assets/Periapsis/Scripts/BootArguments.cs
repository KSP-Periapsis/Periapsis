// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
// csc warnings: CS8632 — Unity does not enable nullable ref types by default;
// pragma avoids annotating every file with #nullable for a project-wide setting.
#pragma warning disable CS8632
using UnityEngine;

namespace Periapsis.UnityIntegration
{
    /// <summary>
    /// Command-line entry into a specific flight (plan 043):
    /// <code>&lt;player&gt; -craft &lt;path&gt; [-site pad|runway]</code>
    /// where the player executable is <c>Periapsis.exe</c> (Windows), <c>Periapsis.app/Contents/MacOS/Periapsis</c>
    /// (macOS) or <c>./Periapsis.x86_64</c> (Linux).
    /// Skips the start menu and the assembly building and goes straight to the craft, standing on
    /// the pad or lying on the runway. <c>-site</c> defaults to <c>pad</c>.
    ///
    /// <para>The path may be absolute or relative to the content root, the same as
    /// <see cref="PeriapsisHarness.Launch"/>, which this defers to for both resolution and the
    /// actual launch — the command line is a front door onto the harness, not a second
    /// implementation of it.</para>
    ///
    /// <para><b>Editor note.</b> This reads the <i>process</i> command line, so in the Unity Editor
    /// it reads the Editor's own arguments, not anything about entering play mode. Inside the editor,
    /// call <see cref="PeriapsisHarness.Launch"/> directly instead; this is for built players.</para>
    /// </summary>
    public static class BootArguments
    {
        /// <summary>Argument naming the craft file to launch.</summary>
        public const string CraftArgument = "-craft";

        /// <summary>Argument naming the launch site: <c>pad</c> (default) or <c>runway</c>.</summary>
        public const string SiteArgument = "-site";

        private static bool _consumed;

        /// <summary>
        /// Launch the craft named on the command line, if one was. Returns true when a launch was
        /// started, in which case the caller should stop whatever boot flow it was going to run —
        /// the world scene is already loading.
        ///
        /// <para>Consumed once per process: a scene reload must not relaunch and trap the player in
        /// a loop they cannot leave by returning to the menu.</para>
        /// </summary>
        public static bool TryLaunchFromCommandLine()
        {
            if (_consumed)
                return false;

            var craft = ReadValue(CraftArgument);
            if (string.IsNullOrWhiteSpace(craft))
                return false;

            _consumed = true;
            var site = ReadValue(SiteArgument) ?? "pad";
            Debug.Log($"[Periapsis.Boot] {CraftArgument} '{craft}' {SiteArgument} '{site}'");

            if (PeriapsisHarness.Launch(craft, site))
            {
                ShadowBenchmark.TryStartFromCommandLine();
                return true;
            }

            // The harness has already logged why. Fall through to the normal boot flow rather than
            // leaving the player staring at a scene that never loads.
            Debug.LogWarning("[Periapsis.Boot] Command-line launch failed; continuing normal boot.");
            return false;
        }

        /// <summary>The value following <paramref name="name"/>, or null when absent or last.</summary>
        private static string ReadValue(string name) => ReadArgument(name);

        /// <summary>The value following <paramref name="name"/> on the process command line, or null.</summary>
        public static string ReadArgument(string name)
        {
            var args = System.Environment.GetCommandLineArgs();
            for (var i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, System.StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            }
            return null;
        }
    }
}
