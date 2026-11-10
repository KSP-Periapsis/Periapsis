// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Sim.Career;
using Periapsis.Sim.Save;

namespace Periapsis.Sim.Presentation;

/// <summary>The three things a career game holds (plan 427).</summary>
public enum CareerCurrency
{
    Funds,
    Science,
    Reputation,
}

/// <summary>Whether a change is good, bad or nothing (plan 427): every screen colours a gain and a loss the same way.</summary>
public enum CareerTone
{
    Neutral,
    Gain,
    Loss,
}

/// <summary>Which way reputation last moved (plan 427).</summary>
public enum CareerTrend
{
    Flat,
    Up,
    Down,
}

/// <summary>
/// How the career numbers are written (plan 427, career step 13): the one place the top bar, the editor's strip, the toasts and the windows get their number format and the tone of a change from, so a
/// balance reads the same everywhere. Funds are whole numbers, science one decimal, reputation whole; a change keeps the sign. Invariant culture, thousands separated by a comma.
/// </summary>
public static class CareerFormat
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>The smallest change that counts as a change (below it a balance is taken to be unchanged).</summary>
    public const double Epsilon = 1e-9;

    /// <summary>A balance: "12,345" for funds, "7.5" for science, "50" for reputation.</summary>
    public static string Value(CareerCurrency currency, double value) => currency switch
    {
        CareerCurrency.Science => value.ToString("N1", Inv),
        _ => value.ToString("N0", Inv),
    };

    /// <summary>A change with its sign: "+1,200", "-300", "+2.5", "-4". A change that rounds to nothing is "0".</summary>
    public static string Delta(CareerCurrency currency, double delta)
    {
        var text = currency switch
        {
            CareerCurrency.Funds => System.Math.Abs(delta).ToString("N0", Inv),
            CareerCurrency.Science => System.Math.Abs(delta).ToString("N1", Inv),
            _ => System.Math.Abs(delta).ToString("0.#", Inv),
        };
        if (text == "0" || text == "0.0")
            return "0";
        return (delta < 0.0 ? "-" : "+") + text;
    }

    /// <summary>The sign of a change: gain, loss, or neutral for none.</summary>
    public static CareerTone ToneOf(double delta) => delta > Epsilon ? CareerTone.Gain : delta < -Epsilon ? CareerTone.Loss : CareerTone.Neutral;

    /// <summary>The caption of a currency, as the bar writes it.</summary>
    public static string Caption(CareerCurrency currency) => currency switch
    {
        CareerCurrency.Funds => Periapsis.Data.Localization.OwnText.Get("#PERI_rec_funds"),
        CareerCurrency.Science => Periapsis.Data.Localization.OwnText.Get("#PERI_rec_science"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cb_reputation"),
    };

    /// <summary>The unit word a sentence uses ("funds", "science", "reputation").</summary>
    public static string Noun(CareerCurrency currency) => currency switch
    {
        CareerCurrency.Funds => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cur_funds"),
        CareerCurrency.Science => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cur_science"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_l4_cur_reputation"),
    };

    /// <summary>"+1,200 funds" for a toast or a log line.</summary>
    public static string Amount(CareerCurrency currency, double delta) => Delta(currency, delta) + " " + Noun(currency);
}

/// <summary>
/// What the top bar shows (plan 427, career step 13): which of funds, science and reputation the game's mode has, their values, the way reputation last moved with the log behind it, and the strategies in
/// force for the "converting" marker. One view model for the hub, the editor and the flight, so the three bars agree. Sandbox shows nothing; Science shows science only; Career shows all three.
/// </summary>
public sealed record CareerSummary(
    bool ShowFunds,
    bool ShowScience,
    bool ShowReputation,
    double Funds,
    double Science,
    double Reputation,
    CareerTrend Trend,
    string ReputationTip,
    int StrategyCount,
    bool Converting,
    string StrategyTip)
{
    /// <summary>True when the bar has anything to show.</summary>
    public bool Any => ShowFunds || ShowScience || ShowReputation;

    /// <summary>True when the strategy marker is drawn (a strategy is in force in a mode that has them).</summary>
    public bool ShowStrategies => StrategyCount > 0;

    /// <summary>The marker's words: "CONVERTING" while a strategy converts one currency into another, else "STRATEGY"; with the count when more than one is in force.</summary>
    public string StrategyCaption => Periapsis.Data.Localization.OwnText.Get(Converting ? "#PERI_cs_converting" : "#PERI_cs_strategy") + (StrategyCount > 1 ? " x" + StrategyCount.ToString(CultureInfo.InvariantCulture) : "");

    /// <summary>The value of one currency.</summary>
    public double Of(CareerCurrency currency) => currency switch
    {
        CareerCurrency.Funds => Funds,
        CareerCurrency.Science => Science,
        _ => Reputation,
    };

    /// <summary>Whether the mode shows one currency.</summary>
    public bool Shows(CareerCurrency currency) => currency switch
    {
        CareerCurrency.Funds => ShowFunds,
        CareerCurrency.Science => ShowScience,
        _ => ShowReputation,
    };

    /// <summary>The summary of a game with nothing to show.</summary>
    public static CareerSummary None { get; } = new(false, false, false, 0, 0, 0, CareerTrend.Flat, "", 0, false, "");

    /// <summary>
    /// The summary for <paramref name="mode"/> from the game's career state and (for the marker) its strategy engine. A null state shows nothing. <paramref name="engine"/> is read only for the strategies
    /// in force, and only in a mode that has strategies.
    /// </summary>
    public static CareerSummary Build(string? mode, CareerState? state, StrategyEngine? engine) =>
        state is null ? None : Build(mode, state.Funds, state.Science, state.Reputation, state.ReputationLog, engine);

    /// <summary>The same from the three balances and the reputation log (a game's accounts, when the state is not at hand).</summary>
    public static CareerSummary Build(string? mode, double fundsBalance, double scienceBalance, double reputationValue, IReadOnlyList<ReputationLogEntry> reputationLog, StrategyEngine? engine)
    {
        var funds = GameModeRules.HasFunds(mode);
        var science = GameModeRules.HasScience(mode);
        var reputation = GameModeRules.HasReputation(mode);
        if (!funds && !science && !reputation)
            return None;
        var trend = CareerTrend.Flat;
        var tip = "";
        if (reputation)
        {
            // Plan 426's rules: the arrow follows the last log line, the tooltip lists the latest changes.
            trend = ReputationTrend.Direction(reputationLog) switch { > 0 => CareerTrend.Up, < 0 => CareerTrend.Down, _ => CareerTrend.Flat };
            tip = ReputationTrend.Tooltip(reputationValue, reputationLog);
        }
        var count = 0;
        var converting = false;
        var strategyTip = "";
        if (GameModeRules.HasStrategies(mode) && engine is not null)
        {
            var active = engine.Active;
            count = active.Count;
            converting = engine.IsConverting;
            if (count > 0)
                strategyTip = string.Join("\n", active.Select(a =>
                    engine.Texts.Title(a.Definition) + " (" + (a.Entry.Commitment * 100.0).ToString("0", CultureInfo.InvariantCulture) + " %)"
                    + string.Concat(engine.Describe(a.Definition, a.Entry.Commitment).Select(line => "\n  " + line))));
        }
        return new CareerSummary(funds, science, reputation, fundsBalance, scienceBalance, reputationValue, trend, tip, count, converting, strategyTip);
    }
}

/// <summary>
/// The change deltas beside the bar's values (plan 427): when a balance moves, the change shows beside it for <see cref="HoldSeconds"/> and then fades over <see cref="FadeSeconds"/>; a second change
/// while one is showing adds to it, so a recovery that pays funds in three lines reads as one "+12,000". Time is counted by <see cref="Update"/>, so a fixed-step harness and real frames agree.
/// </summary>
public sealed class CareerDeltaTracker
{
    /// <summary>Seconds a change is held at full strength.</summary>
    public const double HoldSeconds = 4.0;

    /// <summary>Seconds it then takes to fade away.</summary>
    public const double FadeSeconds = 0.6;

    private readonly double[] _last = { double.NaN, double.NaN, double.NaN };
    private readonly double[] _delta = new double[3];
    private readonly double[] _age = { double.PositiveInfinity, double.PositiveInfinity, double.PositiveInfinity };

    /// <summary>Counts <paramref name="deltaSeconds"/> of time and notes the values now. A currency the summary does not show is forgotten, so showing it later starts from its then value.</summary>
    public void Update(CareerSummary summary, double deltaSeconds)
    {
        foreach (CareerCurrency currency in Enum.GetValues(typeof(CareerCurrency)))
        {
            var i = (int)currency;
            if (!summary.Shows(currency))
            {
                _last[i] = double.NaN;
                _age[i] = double.PositiveInfinity;
                continue;
            }
            _age[i] += deltaSeconds;
            var value = summary.Of(currency);
            if (!double.IsNaN(_last[i]) && System.Math.Abs(value - _last[i]) > CareerFormat.Epsilon)
            {
                var carried = _age[i] < HoldSeconds ? _delta[i] : 0.0;
                _delta[i] = carried + (value - _last[i]);
                _age[i] = 0.0;
            }
            _last[i] = value;
        }
    }

    /// <summary>The change showing beside <paramref name="currency"/>, or null when none is.</summary>
    public double? Delta(CareerCurrency currency)
    {
        var i = (int)currency;
        return _age[i] < HoldSeconds + FadeSeconds && System.Math.Abs(_delta[i]) > CareerFormat.Epsilon ? _delta[i] : null;
    }

    /// <summary>How strongly the change is drawn, 1 while held and falling to 0 over the fade.</summary>
    public double Strength(CareerCurrency currency)
    {
        var age = _age[(int)currency];
        return age <= HoldSeconds ? 1.0 : System.Math.Clamp(1.0 - (age - HoldSeconds) / FadeSeconds, 0.0, 1.0);
    }
}
