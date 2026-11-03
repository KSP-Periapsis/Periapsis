// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Localization;
using Periapsis.Data.Strategies;

namespace Periapsis.Sim.Career;

/// <summary>One number of the strategy rules the install does not state, with where it comes from (plan 424): <c>[P]</c> probable from the data, <c>[H]</c> a hypothesis awaiting an owner observation.</summary>
public sealed record StrategyTuningRow(string Id, double Value, string Source, string Note);

/// <summary>The strategy rules' readings that the install's files leave open, in one table (plan 424, career README rule 1), so an owner observation corrects a row and not the rule.</summary>
public static class StrategyTuning
{
    /// <summary>Seconds in the day a strategy's durations are counted in (a home-body day of six hours, <c>[H]</c>: the file gives the durations as bare numbers).</summary>
    public const double DaySeconds = 21600.0;

    public static readonly IReadOnlyList<StrategyTuningRow> Rows = new[]
    {
        new StrategyTuningRow("durationUnit", DaySeconds, "[H]", "Seconds in the unit the least and longest duration are counted in. The file gives 60 to 100 and 1200 to 1600 with no unit. Owner observation: the days a strategy cannot be cancelled."),
        new StrategyTuningRow("leastDuration", 1, "[P]", "A strategy cannot be cancelled before its least duration has passed (the file's minLeastDuration/maxLeastDuration, read at the commitment); 0 means at any time. Owner observation."),
        new StrategyTuningRow("longestDuration", 1, "[H]", "A strategy ends by itself at its longest duration (read at the commitment); 0 means it never ends. Owner observation."),
        new StrategyTuningRow("commitmentCurve", 1, "[P]", "Every Min/Max pair is read linearly at the commitment (0 = Min, 1 = Max): the cost, the share, the rate and the multiplier. Owner observation: a strategy's effect at the lowest and highest commitment."),
        new StrategyTuningRow("requiredReputation", 1, "[H]", "A strategy is offered when reputation is at least the file's requiredReputationMin; the Max is not used. Owner observation: the reputation at which each unlocks."),
        new StrategyTuningRow("sameGroupExclusive", 1, "[P]", "Two strategies with the same groupTag (both words) cannot be in force together; the data pairs them (A with A, B with B, C with C, D with D)."),
        new StrategyTuningRow("operationsBeforeConverters", 1, "[H]", "A transaction meets the multipliers first, then the converters, each in the order the strategies were activated. Owner observation."),
        new StrategyTuningRow("exchangersAreInstant", 1, "[H]", "A strategy with only CurrencyExchanger effects does its exchange once, when activated, and is not held (the file gives it no duration). The exchange takes the share of the input stock above its floor (reputation from -1000, science and funds from 0). Owner observation."),
        new StrategyTuningRow("commitmentFixedWhileActive", 1, "[H]", "The commitment is chosen at activation and cannot be moved while the strategy is in force (cancel and activate again). Owner observation."),
        new StrategyTuningRow("costNeedsBalance", 1, "[H]", "Activation needs the funds, science and reputation cost in hand (reputation as a balance, not down to the floor). Owner observation."),
        new StrategyTuningRow("convertedGainsScaled", 1, "[H]", "A converted amount is added before the difficulty's multipliers, so they apply to it as to any reward. Owner observation."),
    };
}

/// <summary>
/// The words of strategies (plan 424): the title, description, department and effect phrases are the install's own localisation strings, read by the key the strategy files give. A key the dictionary lacks
/// shows as the key and is listed in <see cref="Missing"/>.
/// </summary>
public sealed class StrategyTexts
{
    private static string Language => LocalizationDictionary.ActiveLanguage;

    private readonly LocalizationDictionary? _dictionary;
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    public StrategyTexts(LocalizationDictionary? dictionary) => _dictionary = dictionary;

    /// <summary>Texts that show their keys (no dictionary): tests and games with an unreadable dictionary.</summary>
    public static StrategyTexts Plain { get; } = new(null);

    public IReadOnlyCollection<string> Missing => _missing;

    public bool HasDictionary => _dictionary is not null;

    /// <summary>The text of a key as the strategy files write it (<c>#autoLOC_...</c>); other text is returned as it is.</summary>
    public string Resolve(string key)
    {
        if (string.IsNullOrEmpty(key) || _dictionary is null || !key.StartsWith("#", StringComparison.Ordinal))
            return key;
        if (_dictionary.Lookup(Language, key) is { } text)
            return text;
        _missing.Add(key);
        return key;
    }

    public string Title(StrategyDef def) => Resolve(def.TitleKey) is { Length: > 0 } t ? t : def.Name;

    public string Description(StrategyDef def) => Resolve(def.DescriptionKey);

    public string DepartmentTitle(StrategyDepartmentDef department) => Resolve(department.TitleKey) is { Length: > 0 } t ? t : department.Name;

    public string DepartmentHead(StrategyDepartmentDef department) => Resolve(department.HeadNameKey);

    public string DepartmentDescription(StrategyDepartmentDef department) => Resolve(department.DescriptionKey);
}

/// <summary>The effect lines of a strategy at a commitment (plan 424): what the Administration window shows beside the slider.</summary>
public static class StrategyDescriber
{
    public static IReadOnlyList<string> Lines(StrategyDef def, double commitment, StrategyTexts texts)
    {
        var inv = CultureInfo.InvariantCulture;
        var lines = new List<string>();
        foreach (var e in def.Effects)
        {
            var phrase = Capital(texts.Resolve(e.DescriptionKey));
            var prefix = phrase.Length > 0 ? phrase + ": " : "";
            switch (e.Kind)
            {
                case StrategyEffectKind.CurrencyConverter when e.Input is { } input && e.Output is { } output:
                    lines.Add(prefix + Percent(e.Share.At(commitment)) + " of the " + Name(input) + " becomes " + Name(output) + ", " + Rate(e.Rate.At(commitment)) + " " + Name(output) + " per " + Name(input));
                    break;
                case StrategyEffectKind.CurrencyExchanger when e.Input is { } input && e.Output is { } output:
                    lines.Add("Once, on activation: " + Percent(e.Share.At(commitment)) + " of the " + Name(input) + " in hand becomes " + Name(output) + ", " + Rate(e.Rate.At(commitment)) + " " + Name(output) + " per " + Name(input));
                    break;
                case StrategyEffectKind.CurrencyOperation when e.Currency is { } currency:
                    var value = e.Value.At(commitment);
                    lines.Add(prefix + Name(currency) + " " + (string.Equals(e.Operation, "Multiply", StringComparison.OrdinalIgnoreCase) ? Signed((value - 1.0) * 100.0) + " %" : Signed(value)));
                    break;
                case StrategyEffectKind.ValueModifier:
                    lines.Add(prefix + "x" + e.Value.At(commitment).ToString("0.###", inv));
                    break;
            }
        }
        return lines;
    }

    private static string Name(StrategyCurrency c) => c switch
    {
        StrategyCurrency.Funds => "funds",
        StrategyCurrency.Science => "science",
        _ => "reputation",
    };

    private static string Percent(double share) => (share * 100.0).ToString("0.#", CultureInfo.InvariantCulture) + " %";

    private static string Rate(double rate) => rate.ToString(rate >= 10.0 ? "N0" : rate >= 0.1 ? "0.###" : "0.#####", CultureInfo.InvariantCulture);

    private static string Signed(double value) => (value >= 0.0 ? "+" : "") + value.ToString("0.##", CultureInfo.InvariantCulture);

    private static string Capital(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text.Substring(1);
}
