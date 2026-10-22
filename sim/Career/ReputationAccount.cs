// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Newtonsoft.Json;

namespace Periapsis.Sim.Career;

/// <summary>Why reputation changed (plan 421): the log line and the strategies of a later step read it.</summary>
public enum ReputationReason
{
    /// <summary>A contract was completed.</summary>
    ContractReward,

    /// <summary>A contract failed or its deadline passed.</summary>
    ContractFailure,

    /// <summary>An accepted contract was cancelled.</summary>
    ContractCancel,

    /// <summary>An offered contract was declined.</summary>
    ContractDecline,

    /// <summary>A first-time milestone was reached.</summary>
    Progression,

    /// <summary>A person was lost with their vessel.</summary>
    CrewLoss,

    /// <summary>The debug cheat.</summary>
    Cheat,

    /// <summary>A revert put an earlier value back.</summary>
    Revert,

    /// <summary>A strategy's activation cost, its discount penalty, or reputation it converted (plan 424).</summary>
    Strategy,
}

/// <summary>One line of the short reputation log kept in <c>career.json</c> (display only).</summary>
public sealed class ReputationLogEntry
{
    [JsonProperty("ut")]
    public double UniversalTime { get; set; }

    [JsonProperty("delta")]
    public double Delta { get; set; }

    [JsonProperty("reason")]
    public string Reason { get; set; } = "";

    [JsonProperty("label")]
    public string Label { get; set; } = "";
}

/// <summary>One change of reputation: <paramref name="Requested"/> before the difficulty's multiplier and the range, <paramref name="Applied"/> what actually moved the value.</summary>
public readonly record struct ReputationChange(ReputationReason Reason, string Label, double Requested, double Applied, double Balance, double UniversalTime);

/// <summary>
/// The reputation of a career game (plan 421, career step 08): one bounded number in <see cref="CareerState.Reputation"/>. <see cref="Add"/> applies the difficulty's reputation gain or loss multiplier,
/// clamps to <see cref="ReputationTuning.Minimum"/> and <see cref="ReputationTuning.Maximum"/>, keeps a short reason log and raises <see cref="Changed"/>. Like funds, the value at a flight's launch is marked and put
/// back by a revert.
/// </summary>
public sealed class ReputationAccount
{
    private readonly CareerState _state;
    private readonly Func<GameDifficulty> _difficulty;
    private readonly Action? _save;
    private readonly Func<double> _clock;

    /// <param name="state">The game's career state; its <see cref="CareerState.Reputation"/> is the value.</param>
    /// <param name="difficulty">The game's difficulty (read at each change).</param>
    /// <param name="save">Called after each change so the head writes <c>career.json</c>.</param>
    /// <param name="clock">The universal time stamped on the log; null stamps zero.</param>
    public ReputationAccount(CareerState state, Func<GameDifficulty> difficulty, Action? save = null, Func<double>? clock = null)
    {
        _state = state;
        _difficulty = difficulty;
        _save = save;
        _clock = clock ?? (() => 0.0);
    }

    /// <summary>Raised after every change that moved the value.</summary>
    public event Action<ReputationChange>? Changed;

    public double Value => _state.Reputation;

    /// <summary>The value as a share of the range, 0 at the minimum and 1 at the maximum (the generator's weighting).</summary>
    public double Fraction => (Value - ReputationTuning.Minimum) / (ReputationTuning.Maximum - ReputationTuning.Minimum);

    /// <summary>The log, oldest first.</summary>
    public IReadOnlyList<ReputationLogEntry> Log => _state.ReputationLog;

    /// <summary>The most recent log entry, or null.</summary>
    public ReputationLogEntry? Last => _state.ReputationLog.Count > 0 ? _state.ReputationLog[_state.ReputationLog.Count - 1] : null;

    /// <summary>What <see cref="Add"/> would move the value by (the multiplier, then the range), without changing anything.</summary>
    public double Preview(double delta, bool scale = true)
    {
        var scaled = scale ? delta * MultiplierFor(delta) : delta;
        var target = System.Math.Clamp(Value + scaled, ReputationTuning.Minimum, ReputationTuning.Maximum);
        return target - Value;
    }

    /// <summary>The difficulty's multiplier for a change of this sign.</summary>
    public double MultiplierFor(double delta) => delta >= 0.0 ? _difficulty().ReputationGainMultiplier : _difficulty().ReputationLossMultiplier;

    /// <summary>Changes the value by <paramref name="delta"/> (negative: a loss), scaled by the difficulty unless <paramref name="scale"/> is false. Returns what actually moved it.</summary>
    public double Add(double delta, ReputationReason reason, string label = "", bool scale = true)
    {
        var applied = Preview(delta, scale);
        if (System.Math.Abs(applied) < 1e-12)
            return 0.0;
        _state.Reputation += applied;
        var ut = _clock();
        _state.ReputationLog.Add(new ReputationLogEntry { UniversalTime = ut, Delta = applied, Reason = reason.ToString(), Label = label });
        while (_state.ReputationLog.Count > ReputationTuning.LogLength)
            _state.ReputationLog.RemoveAt(0);
        _save?.Invoke();
        Changed?.Invoke(new ReputationChange(reason, label, delta, applied, _state.Reputation, ut));
        return applied;
    }

    // ---- launch, revert ---------------------------------------------------------------------------------------------------------------

    /// <summary>Remembers the value as a flight begins.</summary>
    public void MarkLaunch(long? messageId = null)
    {
        _state.LaunchReputation = _state.Reputation;
        _state.LaunchReputationLog = new List<ReputationLogEntry>(_state.ReputationLog.Select(Copy));
        _state.LaunchMessageId = messageId;
        _save?.Invoke();
    }

    public bool HasLaunchMark => _state.LaunchReputation is not null;

    /// <summary>The id of the newest message at the launch, or null (plan 519).</summary>
    public long? LaunchMessageId => _state.LaunchMessageId;

    /// <summary>
    /// Puts the value and the log back as they were at the launch (a revert to launch); the mark stays for a further revert. Plan 519: the revert cancels the flight's changes
    /// outright, so it adds no line of its own and raises nothing.
    /// </summary>
    public void RestoreLaunch()
    {
        if (_state.LaunchReputation is not double mark)
            return;
        _state.Reputation = mark;
        if (_state.LaunchReputationLog is { } log)
            _state.ReputationLog = new List<ReputationLogEntry>(log.Select(Copy));
        _save?.Invoke();
    }

    /// <summary>Forgets the mark (the flight ended for the building).</summary>
    public void ClearLaunchMark()
    {
        _state.LaunchReputation = null;
        _state.LaunchReputationLog = null;
        _state.LaunchMessageId = null;
        _save?.Invoke();
    }

    private static ReputationLogEntry Copy(ReputationLogEntry e) => new() { UniversalTime = e.UniversalTime, Delta = e.Delta, Reason = e.Reason, Label = e.Label };
}
