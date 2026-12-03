// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Periapsis.Data.Content;
using Periapsis.Data.Settings;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Diagnostics;
using Periapsis.Sim.Docs;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead.Ui;

/// <summary>What a bug report made.</summary>
/// <param name="Folder">The folder the screenshot and the log were saved to (opened for the player).</param>
/// <param name="Screenshot">The saved screenshot, or null when there was none.</param>
/// <param name="LogFile">The saved log.</param>
/// <param name="Url">The new-issue address that was opened, or null when the repository setting is not a GitHub address (nothing was opened for the browser).</param>
public sealed record BugReportResult(string Folder, string? Screenshot, string LogFile, string? Url);

/// <summary>
/// The pause menu's "Report bug" (plan 641): saves the scene as it was before the menu opened and the last 200 log lines to a folder beside the saves root, opens the folder, and
/// opens the browser on the repository's new-issue page with the version, scene, system and a short log tail already in the body. There is no token and no login in the game: the
/// player sends the issue from the browser, signed in as themselves. User folders, the user name and the machine name are scrubbed from every line that leaves the log.
/// </summary>
public static class BugReporter
{
    /// <summary>The per-OS folder reports are kept in: a "BugReports" folder beside the saves root (so next to the Saves folder in the game's own data folder).</summary>
    public static string ReportsRoot(string savesRoot)
    {
        var trimmed = savesRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(trimmed);
        return Path.Combine(string.IsNullOrEmpty(parent) ? trimmed : parent, "BugReports");
    }

    /// <summary>The strings that must not leave the machine: the home folder, the user name, the machine name.</summary>
    public static IReadOnlyList<string> PersonalStrings() => new[]
    {
        System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile),
        System.Environment.UserName,
        System.Environment.MachineName,
    };

    /// <summary>The graphics quality preset's name ("Auto" when the player never chose one).</summary>
    public static string QualityName(GodotGraphicsSettings graphics) =>
        graphics.Quality >= 0 && graphics.Quality < GraphicsQualityRules.Names.Count ? GraphicsQualityRules.Names[graphics.Quality] : "Auto";

    /// <summary>What the report says about this machine and this moment.</summary>
    public static BugReportInfo Describe(string scene, GodotGraphicsSettings graphics) =>
        new(BuildInfo.DisplayWithChannel, scene, OS.GetName() + " " + OS.GetVersion(), RenderingServer.GetVideoAdapterName(), QualityName(graphics));

    /// <summary>
    /// Plan 2019: the mods of this process for the report. The native host counts as on when it has a provider (the host is on by default, but with no
    /// mod enabled there is nothing for it to run). The load order is the one the game used (<see cref="ModSelection.LoadOrder"/>); each mod's name
    /// is its <c>.version</c> NAME (else its folder), its version the <c>.version</c> VERSION (else the host's assembly version). Skipped: the DLLs the host
    /// refused (with the reason) and the enabled mods that are not installed. Reads only what the host already holds; it loads nothing.
    /// </summary>
    public static BugReportModFacts ModFacts(string? gameData)
    {
        var host = ExternalModules.Provider as NativeModuleProvider;
        var assemblyVersions = host?.AssemblyVersionByFolder() ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var loaded = new List<BugReportMod>();
        foreach (var folder in ModSelection.LoadOrder)
        {
            var version = gameData is null ? "-" : ModCompatibilityDoc.VersionOf(Path.Combine(gameData, folder));
            if (version == "-" && assemblyVersions.TryGetValue(folder, out var assemblyVersion))
                version = assemblyVersion;
            loaded.Add(new BugReportMod(folder, gameData is null ? folder : ModOrigin.Label(gameData, folder), version));
        }
        var skipped = new List<BugReportSkip>();
        if (host is not null)
        {
            foreach (var failure in host.ReportedFailures)
            {
                // A DLL that sits straight in GameData is its own "folder": the file name then says it all.
                var folder = failure.Folder == failure.Assembly ? "" : failure.Folder;
                skipped.Add(new BugReportSkip(folder, failure.Assembly + (failure.Type.Length > 0 ? " " + failure.Type : "") + ": " + failure.Reason));
            }
        }
        if (gameData is not null && ModSelection.Loaded is { } enabled)
        {
            // Installed: a folder of GameData, or a DLL that sits straight in it (ModuleManager, a patch loader).
            foreach (var folder in enabled.Folders.Where(f => !Directory.Exists(Path.Combine(gameData, f)) && !File.Exists(Path.Combine(gameData, f))))
                skipped.Add(new BugReportSkip(folder, "not installed"));
        }
        return new BugReportModFacts(host is not null, gameData ?? "", loaded, skipped);
    }

    /// <summary>
    /// Makes the report: the folder, the screenshot and the log in it, the folder opened, then the browser on the issue address. Plan 2019: the mods
    /// (<see cref="ModFacts"/>) and the grouped warnings and errors of the whole log are in the body and at the top of log.txt.
    /// </summary>
    /// <param name="shot">The scene as it was before the menu opened, or null.</param>
    /// <param name="savesRoot">The saves root; the folder goes beside it.</param>
    /// <param name="repository">The repository address (the "bugReportRepository" setting).</param>
    /// <param name="info">The facts for the body.</param>
    /// <param name="gameData">The install's GameData folder (for the mods' names and versions); null leaves them to the folder names.</param>
    public static BugReportResult Report(Image? shot, string savesRoot, string repository, BugReportInfo info, string? gameData = null)
    {
        var folder = Path.Combine(ReportsRoot(savesRoot), DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture));
        Directory.CreateDirectory(folder);
        string? shotPath = null;
        if (shot is not null)
        {
            shotPath = Path.Combine(folder, "screenshot.png");
            if (shot.SavePng(shotPath) != Error.Ok)
                shotPath = null;
        }
        var personal = PersonalStrings();
        var saved = BugReport.ScrubbedTail(LogRing.Tail(BugReport.SavedLogLines), BugReport.SavedLogLines, personal);
        var logPath = Path.Combine(folder, "log.txt");
        var mods = ModFacts(gameData);
        var (problemTotal, problemKinds) = LogRing.ProblemLog();
        var problems = BugReportMods.Group(problemKinds, personal);
        var header = new List<string>
        {
            "Version: " + info.Version, "Scene: " + info.Scene, "OS: " + info.OperatingSystem, "GPU: " + info.Gpu, "Quality preset: " + info.Quality,
            "Saved: " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture), "",
        };
        header.AddRange(BugReportMods.HeaderLines(mods, personal));
        header.Add("");
        header.AddRange(BugReportMods.ProblemHeaderLines(problemTotal, problems));
        header.Add("");
        // The first lines of the run (the version line, the start of the load): a failure at the start is in the report whatever the tail holds.
        var head = BugReport.ScrubbedTail(LogRing.HeadLines(), LogRing.HeadCapacity, personal);
        header.Add("Start of the log (first " + head.Count + " lines):");
        header.AddRange(head);
        header.Add("");
        header.Add("Paths and the user name are scrubbed. Last " + saved.Count + " log lines follow.");
        header.Add("");
        header.AddRange(saved);
        File.WriteAllLines(logPath, header);

        // The body: the mods and the whole-log tally sit before "What happened"; both lists are trimmed to their budget (log.txt keeps them whole).
        var sections = BugReportMods.BodySection(mods, personal) + BugReportMods.ProblemsBodySection(problemTotal, problems);
        var title = "[Bug] " + info.Scene + ": ";
        var url = BugReport.BuildUrl(repository, title, BugReport.BuildBodyHead(info, sections), saved);
        GD.Print($"[Periapsis.Godot] bug report saved to {folder} ({saved.Count} log lines, screenshot {(shotPath is null ? "none" : "saved")}; "
            + $"native mod host {(mods.HostOn ? "on" : "off")}, {mods.Loaded.Count} mods loaded, {mods.Skipped.Count} skipped, {problemTotal} warning and error lines)");
        ExternalOpen.Open(folder);
        if (url is null)
            GD.PushWarning($"[Periapsis.Godot] the bug report repository '{repository}' is not a github.com address: no issue page was opened (set bugReportRepository in the settings file)");
        else
        {
            GD.Print("[Periapsis.Godot] bug report address: " + url);
            ExternalOpen.Open(url);
        }
        return new BugReportResult(folder, shotPath, logPath, url);
    }
}
