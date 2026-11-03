// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Periapsis.Data.Config;
using Periapsis.Data.Localization;

namespace Periapsis.Data.Science;

/// <summary>
/// The situations an experiment can run in, as bits (plan 404, <c>docs/33-science-data.md</c> section 2). The values are the
/// install file's own header comment: landed 1, splashed 2, flying low 4, flying high 8, in space low 16, in space high 32.
/// The same bits index an experiment's <c>biomeMask</c> (which situations are biome-bound).
/// </summary>
[Flags]
public enum ScienceSituationMask
{
    None = 0,
    SurfaceLanded = 1,
    SurfaceSplashed = 2,
    FlyingLow = 4,
    FlyingHigh = 8,
    InSpaceLow = 16,
    InSpaceHigh = 32,
    All = 63,
}

/// <summary>
/// One <c>EXPERIMENT_DEFINITION</c> of <c>ScienceDefs.cfg</c> (plan 404, <c>docs/33</c> section 2). Every key the file carries
/// on a definition is read; anything else lands in <see cref="UnreadKeys"/> (empty over the install: 18 of 18).
/// </summary>
/// <param name="Id">The experiment's id (<c>id</c>), the first part of a subject id.</param>
/// <param name="TitleKey">The title as stored (a <c>#autoLOC_</c> key in the install).</param>
/// <param name="Title">The title resolved through the localization dictionary, or the stored text when none resolves it.</param>
/// <param name="BaseValue"><c>baseValue</c>: science points at a body multiplier of 1 and no earlier return.</param>
/// <param name="ScienceCap"><c>scienceCap</c>: the most one subject can ever yield.</param>
/// <param name="DataScale"><c>dataScale</c>: units of data per result (transmission cost, <c>docs/33</c> section 2.4).</param>
/// <param name="SituationMask"><c>situationMask</c>: the situations the experiment can run in.</param>
/// <param name="BiomeMask"><c>biomeMask</c>: the situations in which the biome is part of the subject.</param>
/// <param name="RequireAtmosphere"><c>requireAtmosphere</c>: only over a body with an atmosphere.</param>
/// <param name="RequireNoAtmosphere"><c>requireNoAtmosphere</c>: only over a body without one (absent on 12 of 18: false).</param>
/// <param name="RequiredExperimentLevel"><c>requiredExperimentLevel</c>, present on one definition; null elsewhere.</param>
/// <param name="ResultTexts">The <c>RESULTS</c> block: result key to the stored text keys, in file order (a key repeats for alternative texts).</param>
/// <param name="UnreadKeys">Keys on the definition this reader does not know (a census value, expected empty).</param>
public sealed record ExperimentDefinition(
    string Id,
    string TitleKey,
    string Title,
    double BaseValue,
    double ScienceCap,
    double DataScale,
    ScienceSituationMask SituationMask,
    ScienceSituationMask BiomeMask,
    bool RequireAtmosphere,
    bool RequireNoAtmosphere,
    double? RequiredExperimentLevel,
    IReadOnlyDictionary<string, IReadOnlyList<string>> ResultTexts,
    IReadOnlyList<string> UnreadKeys)
{
    /// <summary>True when the experiment can run in <paramref name="situation"/> (a single bit).</summary>
    public bool RunsIn(ScienceSituationMask situation) => (SituationMask & situation) == situation && situation != ScienceSituationMask.None;

    /// <summary>True when the biome is part of the subject in <paramref name="situation"/> (a single bit).</summary>
    public bool BiomeBoundIn(ScienceSituationMask situation) => (BiomeMask & situation) == situation && situation != ScienceSituationMask.None;
}

/// <summary>
/// The experiment definitions of the install's config database (plan 404, plan 625): the <c>EXPERIMENT_DEFINITION</c> nodes of <c>Squad/Resources/ScienceDefs.cfg</c> and of any mod folder's files.
/// Read from the install at run time, never baked in.
/// </summary>
public sealed class ExperimentCatalogue
{
    private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal)
    {
        "id", "title", "baseValue", "scienceCap", "dataScale", "situationMask", "biomeMask",
        "requireAtmosphere", "requireNoAtmosphere", "requiredExperimentLevel",
        // Plan 629: the expansion's deployed-science definitions carry it (false). Nothing offers those experiments yet, so it is known and not read.
        "applyScienceScale",
    };

    private readonly List<ExperimentDefinition> _all;
    private readonly Dictionary<string, ExperimentDefinition> _byId;

    private ExperimentCatalogue(List<ExperimentDefinition> all, IReadOnlyList<string> problems)
    {
        _all = all;
        _byId = new Dictionary<string, ExperimentDefinition>(StringComparer.Ordinal);
        foreach (var e in all)
            _byId[e.Id] = e;
        Problems = problems;
    }

    /// <summary>Every definition in file order.</summary>
    public IReadOnlyList<ExperimentDefinition> All => _all;

    /// <summary>Why a block was skipped or a value was unreadable (empty over the install).</summary>
    public IReadOnlyList<string> Problems { get; }

    /// <summary>The definition with this id, or null.</summary>
    public ExperimentDefinition? Find(string id) => id != null && _byId.TryGetValue(id, out var e) ? e : null;

    /// <summary>Reads the install's definitions (every <c>EXPERIMENT_DEFINITION</c> of the install's config database).</summary>
    public static ExperimentCatalogue FromInstall(string installRoot, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(installRoot);
        return FromDatabase(Periapsis.Data.Content.ConfigDatabase.ForInstall(installRoot), localization);
    }

    /// <summary>Plan 625: every top-level <c>EXPERIMENT_DEFINITION</c> of the database (a mod's too), in file then document order.</summary>
    public static ExperimentCatalogue FromDatabase(Periapsis.Data.Content.ConfigDatabase database, LocalizationDictionary? localization = null)
    {
        Guard.ThrowIfNull(database);
        var problems = new List<string>();
        var all = new List<ExperimentDefinition>();
        foreach (var entry in database.TopLevel("EXPERIMENT_DEFINITION"))
            if (TryRead(entry.Node, localization, problems) is { } def)
                all.Add(def);
        return new ExperimentCatalogue(all, problems);
    }

    /// <summary>Reads definitions from config text.</summary>
    public static ExperimentCatalogue FromText(string text, LocalizationDictionary? localization = null) =>
        FromFile(ConfigParser.Parse(text), localization);

    private static ExperimentCatalogue FromFile(ConfigParseResult parsed, LocalizationDictionary? localization)
    {
        var problems = new List<string>();
        var all = new List<ExperimentDefinition>();
        if (parsed.File is null)
        {
            problems.Add("config did not parse: " + string.Join("; ", parsed.Diagnostics.Select(d => d.Message)));
            return new ExperimentCatalogue(all, problems);
        }
        foreach (var d in parsed.Diagnostics.Where(d => d.Severity == ConfigDiagnosticSeverity.Error))
            problems.Add(d.ToString());
        foreach (var node in parsed.File.Nodes)
        {
            if (!string.Equals(node.Name, "EXPERIMENT_DEFINITION", StringComparison.Ordinal))
            {
                problems.Add("unexpected top-level node " + node.Name);
                continue;
            }
            if (TryRead(node, localization, problems) is { } def)
                all.Add(def);
        }
        return new ExperimentCatalogue(all, problems);
    }

    private static ExperimentDefinition? TryRead(ConfigNode node, LocalizationDictionary? localization, List<string> problems)
    {
        string? Str(string key) => node.GetValues(key) is { Count: > 0 } v ? v[v.Count - 1].Trim() : null;
        var id = Str("id");
        if (string.IsNullOrEmpty(id))
        {
            problems.Add("definition without an id");
            return null;
        }
        double Num(string key, double fallback = 0)
        {
            var text = Str(key);
            if (text is null)
                return fallback;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v))
                return v;
            problems.Add($"{id}: {key} = '{text}' is not a number");
            return fallback;
        }
        bool Flag(string key)
        {
            var text = Str(key);
            return text is not null && bool.TryParse(text, out var b) && b;
        }
        var titleKey = Str("title") ?? id!;
        var title = localization is null ? titleKey : localization.Resolve(DefaultLanguage, titleKey);
        double? required = Str("requiredExperimentLevel") is null ? null : Num("requiredExperimentLevel");

        var results = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        var unread = new List<string>();
        foreach (var pair in node.Pairs)
            if (!KnownKeys.Contains(pair.Key))
                unread.Add(pair.Key);
        foreach (var child in node.Nodes)
        {
            if (!string.Equals(child.Name, "RESULTS", StringComparison.Ordinal))
            {
                unread.Add(child.Name + "{}");
                continue;
            }
            var lists = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var p in child.Pairs)
            {
                if (!lists.TryGetValue(p.Key, out var list))
                    lists[p.Key] = list = new List<string>();
                list.Add(p.Value.Trim());
            }
            foreach (var kv in lists)
                results[kv.Key] = kv.Value;
        }

        return new ExperimentDefinition(
            id!, titleKey, title, Num("baseValue"), Num("scienceCap"), Num("dataScale", 1),
            (ScienceSituationMask)(int)Num("situationMask"), (ScienceSituationMask)(int)Num("biomeMask"),
            Flag("requireAtmosphere"), Flag("requireNoAtmosphere"), required, results, unread);
    }

    public static string DefaultLanguage => LocalizationDictionary.ActiveLanguage;
}
