// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Tests;

namespace Periapsis.Testing;

/// <summary>
/// Plan 759: a test of the install tier. Reports as skipped (not passed) when no reference install is found,
/// so a run without an install says what it did not run. Use it with <c>[Trait("Tier", "Install")]</c> on the class;
/// the quick tier is <c>dotnet test Periapsis.sln --filter "Tier!=Install&amp;Tier!=Slow"</c>.
/// </summary>
/// <remarks>
/// xunit 2.9.3 has no <c>Assert.Skip</c> (that arrived with xunit v3), so the skip is decided at discovery: the attribute
/// sets <see cref="FactAttribute.Skip"/> when <see cref="KspCorpus.Present"/> is false.
/// </remarks>
public sealed class InstallFactAttribute : FactAttribute
{
    public InstallFactAttribute()
    {
        if (!KspCorpus.Present)
            Skip = InstallTier.SkipReason;
    }
}

/// <summary>The <c>[Theory]</c> counterpart of <see cref="InstallFactAttribute"/>.</summary>
public sealed class InstallTheoryAttribute : TheoryAttribute
{
    public InstallTheoryAttribute()
    {
        if (!KspCorpus.Present)
            Skip = InstallTier.SkipReason;
    }
}

internal static class InstallTier
{
    internal const string SkipReason =
        "no reference install found; set PERIAPSIS_KSP_INSTALL to the install root to run the install tier";
}

/// <summary>
/// Plan 2091: a test that reads one or more mods' own files (their <c>GameData</c> folders). Reports as skipped, naming the folders, when no mod root
/// holds them (<see cref="ModTier.Root"/>); a missing mod is not a failure and not a silent pass. Use it with <c>[Trait("Tier", "Install")]</c> on
/// the class, and read the files from <see cref="ModTier.RootRequired"/> with the same folders, so the test reads the root the attribute found.
/// </summary>
public sealed class ModFactAttribute : FactAttribute
{
    public ModFactAttribute(params string[] folders)
    {
        if (ModTier.Root(folders) is null)
            Skip = ModTier.SkipReason(folders);
    }
}

/// <summary>The <c>[Theory]</c> counterpart of <see cref="ModFactAttribute"/>.</summary>
public sealed class ModTheoryAttribute : TheoryAttribute
{
    public ModTheoryAttribute(params string[] folders)
    {
        if (ModTier.Root(folders) is null)
            Skip = ModTier.SkipReason(folders);
    }
}

/// <summary>
/// Plan 2091: where a mod test reads its mods. The modded copy named by <c>PERIAPSIS_MOD_CORPUS</c> when it holds every folder asked for, else the
/// reference install (<see cref="KspCorpus.RealInstallRoot"/>) when it does; null when neither does. With no folders named, only the modded copy
/// counts (a test of "whatever mods are there"), and it must hold a <c>GameData</c> folder.
/// </summary>
public static class ModTier
{
    public const string CorpusVariable = "PERIAPSIS_MOD_CORPUS";

    public static string? Root(params string[] folders)
    {
        var corpus = Environment.GetEnvironmentVariable(CorpusVariable);
        if (!string.IsNullOrEmpty(corpus) && Holds(corpus, folders))
            return corpus;
        if (folders.Length > 0 && KspCorpus.RealInstallRoot is { } install && Holds(install, folders))
            return install;
        return null;
    }

    /// <summary>The root <see cref="Root"/> finds; throws when there is none (the test then lacks <see cref="ModFactAttribute"/>).</summary>
    public static string RootRequired(params string[] folders) =>
        Root(folders) ?? throw new InvalidOperationException("no mod root holds " + Describe(folders) + ": this test needs [ModFact] or [ModTheory] naming them");

    internal static string SkipReason(string[] folders) =>
        "no mod root holds " + Describe(folders) + "; set " + CorpusVariable + " to a copy of a modded install that has them";

    private static bool Holds(string root, string[] folders)
    {
        var gameData = Path.Combine(root, "GameData");
        if (!Directory.Exists(gameData))
            return false;
        foreach (var f in folders)
            if (!Directory.Exists(Path.Combine(gameData, f)))
                return false;
        return true;
    }

    private static string Describe(string[] folders) =>
        folders.Length == 0 ? "a GameData folder" : "GameData/" + string.Join(", GameData/", folders);
}
