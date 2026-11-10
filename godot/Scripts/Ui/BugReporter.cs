// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;
using Periapsis.Data.Settings;
using Periapsis.Sim.Diagnostics;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Hands a folder or an address to the operating system (the file manager, the browser). A scripted run (<see cref="Stub"/>) opens nothing: it records the target in
/// <see cref="Opened"/> and logs it, so a harness never starts a real browser.
/// </summary>
public static class ExternalOpen
{
    /// <summary>True in a scripted run: nothing is opened, the target is only recorded.</summary>
    public static bool Stub { get; set; }

    /// <summary>What was opened (or would have been, under <see cref="Stub"/>), oldest first.</summary>
    public static List<string> Opened { get; } = new();

    public static void Open(string target)
    {
        Opened.Add(target);
        if (Stub)
        {
            GD.Print("[Periapsis.Godot] would open (scripted run): " + target);
            return;
        }
        var error = OS.ShellOpen(target);
        if (error != Error.Ok)
            GD.PushWarning($"[Periapsis.Godot] could not open '{target}': {error}");
    }
}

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
    /// Makes the report: the folder, the screenshot and the log in it, the folder opened, then the browser on the issue address.
    /// </summary>
    /// <param name="shot">The scene as it was before the menu opened, or null.</param>
    /// <param name="savesRoot">The saves root; the folder goes beside it.</param>
    /// <param name="repository">The repository address (the "bugReportRepository" setting).</param>
    /// <param name="info">The facts for the body.</param>
    public static BugReportResult Report(Image? shot, string savesRoot, string repository, BugReportInfo info)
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
        var header = new List<string>
        {
            "Version: " + info.Version, "Scene: " + info.Scene, "OS: " + info.OperatingSystem, "GPU: " + info.Gpu, "Quality preset: " + info.Quality,
            "Saved: " + DateTime.Now.ToString("s", CultureInfo.InvariantCulture), "Paths and the user name are scrubbed. Last " + saved.Count + " log lines follow.", "",
        };
        header.AddRange(saved);
        File.WriteAllLines(logPath, header);

        var title = "[Bug] " + info.Scene + ": ";
        var url = BugReport.BuildUrl(repository, title, BugReport.BuildBodyHead(info), saved);
        GD.Print($"[Periapsis.Godot] bug report saved to {folder} ({saved.Count} log lines, screenshot {(shotPath is null ? "none" : "saved")})");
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
