// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Sim.Science;

/// <summary>
/// Whether a game earns science points (plan 406, career step 06). Science and career games do, sandbox does not. A small gate of its own, so this step does not touch the mode table:
/// career step 01 (plan 402) owns <c>GameModeRules</c> and its <c>HasScience</c>; when that has landed this method is the one place to call it from.
/// </summary>
public static class ScienceModeGate
{
    /// <summary>True for a science or career game (case ignored); sandbox, a missing mode and a mode this build does not know earn nothing.</summary>
    public static bool Enabled(string? mode) => Periapsis.Sim.Save.GameModeRules.HasScience(mode);
}

/// <summary>
/// Where the science point balance lives (plan 406). The ledger keeps one itself; career step 01's <c>CareerState.Science</c> can stand in for it through this one-member
/// interface without the ledger knowing about <c>CareerState</c>.
/// </summary>
public interface IScienceBalance
{
    /// <summary>The science points in hand.</summary>
    double Points { get; set; }
}

/// <summary>What the ledger needs to know about an experiment at a body and situation (plan 406): the numbers the data states, and the body's slots.</summary>
/// <param name="Title">The experiment's title for the archive.</param>
/// <param name="BaseValue"><c>baseValue</c>.</param>
/// <param name="ScienceCap"><c>scienceCap</c>, before the situation multiplier.</param>
/// <param name="DataScale"><c>dataScale</c>.</param>
/// <param name="Multiplier">The body's multiplier for the situation (<see cref="BodyScienceTable.Multiplier"/>).</param>
/// <param name="Recovery">The body's recovery slot (1 for a body with no block).</param>
public sealed record ScienceSubjectValue(string Title, double BaseValue, double ScienceCap, double DataScale, double Multiplier, double Recovery)
{
    /// <summary>The most one subject can yield here: <c>scienceCap x multiplier</c> (<c>[P]</c>, <see cref="ScienceTuning.Sources"/>).</summary>
    public double Cap => System.Math.Max(0.0, ScienceCap * Multiplier);
}

/// <summary>Looks up the values of a subject's experiment (plan 406); null when the experiment is unknown.</summary>
public delegate ScienceSubjectValue? ScienceSubjectResolver(string experimentId, string bodyName, ScienceSituation situation);

/// <summary>One subject the game has met (plan 406): what it is and the science earned from it so far.</summary>
public sealed class ScienceSubjectRecord
{
    public ScienceSubjectRecord(string id, string experimentId, string bodyName, ScienceSituation situation, string biome, double earned, double transmitted = 0.0)
    {
        Transmitted = transmitted;
        Id = id;
        ExperimentId = experimentId;
        BodyName = bodyName;
        Situation = situation;
        Biome = biome;
        Earned = earned;
    }

    /// <summary>The subject id (<see cref="ScienceSubject.Id"/>).</summary>
    public string Id { get; }

    public string ExperimentId { get; }

    public string BodyName { get; }

    public ScienceSituation Situation { get; }

    /// <summary>The biome key, or empty when the subject carries none.</summary>
    public string Biome { get; }

    /// <summary>Science earned from this subject so far, in subject units (before the difficulty's reward multiplier).</summary>
    public double Earned { get; internal set; }

    /// <summary>Plan 770: the part of <see cref="Earned"/> that transmissions paid. A subject's transmissions together pay at most its value times the transmit scalar.</summary>
    public double Transmitted { get; internal set; }

    internal ScienceSubjectRecord Clone() => new(Id, ExperimentId, BodyName, Situation, Biome, Earned, Transmitted);
}

/// <summary>Science points just banked (plan 406).</summary>
/// <param name="Kind">What produced them: transmitted, recovered or lab-recovered.</param>
/// <param name="SubjectId">The subject (empty for lab science).</param>
/// <param name="Title">The experiment's title (empty for lab science).</param>
/// <param name="Points">The points added to the balance (after the reward multiplier).</param>
/// <param name="Balance">The balance afterwards.</param>
/// <param name="UniversalTime">When.</param>
public sealed record ScienceGain(ScienceEventKind Kind, string SubjectId, string Title, double Points, double Balance, double UniversalTime);

/// <summary>
/// The science ledger (plan 406, career step 06): the real <see cref="IScienceLedger"/>. It banks the points of every transmitted or recovered result, keeps the progress of each subject
/// and the balance, and in sandbox keeps the event log and banks nothing.
/// <para>
/// <b>The rule</b> (<see cref="ScienceTuning.Sources"/>, <c>[P]</c>: the step doc's own wording; the install states the inputs only). A subject's cap is <c>scienceCap x multiplier</c>. A datum of <c>m</c> Mits
/// is worth <c>multiplier x m / dataScale</c> (so a full result is <c>baseValue x multiplier</c>, the install's own amount being <c>baseValue x dataScale</c>), times the way home: the body's recovery slot when
/// recovered, the transmit scalar plus the lab boost (to at most 1) when transmitted. That is scaled by what is left of the subject, <c>1 - earned / cap</c>, and never more than <c>cap - earned</c>. The
/// subject's <c>earned</c> grows by what was banked, so a repeat is worth less each time and a subject at its cap is worth nothing. The reward multiplier (difficulty) applies to the points, not to <c>earned</c>.
/// </para>
/// </summary>
public sealed class ScienceLedger : IScienceLedger
{
    private readonly Dictionary<string, ScienceSubjectRecord> _subjects = new(StringComparer.Ordinal);
    private double _ownBalance;
    private IScienceBalance? _balance;
    private Snapshot? _launch;

    /// <summary>Every event in order (the event log the 405 stub kept; tests and the harness read it).</summary>
    public StubScienceLedger Log { get; } = new();

    /// <summary>True in a science or career game. Off (sandbox): events are logged, nothing is banked or archived, the balance reads 0.</summary>
    public bool Enabled { get; set; }

    /// <summary>Multiplies the points banked (the difficulty's science reward, <c>1</c> by default).</summary>
    public double RewardMultiplier { get; set; } = 1.0;

    /// <summary>How the ledger finds the values of an experiment; null banks nothing.</summary>
    public ScienceSubjectResolver? Resolver { get; set; }

    /// <summary>Plan 424: called with the kind of event and the points about to be banked (reward multiplier included); returns the points to bank. Null banks them as they are.</summary>
    public Func<ScienceEventKind, double, double>? PointsFilter { get; set; }

    /// <summary>Raised after points are banked.</summary>
    public event Action<ScienceGain>? Gained;

    /// <summary>Raised after any change to the balance or the subjects (a save is due).</summary>
    public event Action? Changed;

    /// <summary>Uses <paramref name="balance"/> as the place the points live (career step 01's state); null goes back to the ledger's own.</summary>
    public void UseBalance(IScienceBalance? balance)
    {
        var current = _balance?.Points ?? _ownBalance;
        _balance = balance;
        if (balance is null)
            _ownBalance = current;
    }

    /// <summary>The science points in hand (0 while <see cref="Enabled"/> is off).</summary>
    public double Balance => Enabled ? (_balance?.Points ?? _ownBalance) : 0.0;

    private double RawBalance => _balance?.Points ?? _ownBalance;

    private void SetBalance(double value)
    {
        value = System.Math.Max(0.0, value);
        if (_balance is not null)
            _balance.Points = value;
        else
            _ownBalance = value;
    }

    /// <summary>The subjects met so far, in no particular order.</summary>
    public IReadOnlyCollection<ScienceSubjectRecord> Subjects => _subjects.Values;

    /// <summary>The record of a subject, or null.</summary>
    public ScienceSubjectRecord? Find(string subjectId) => subjectId != null && _subjects.TryGetValue(subjectId, out var r) ? r : null;

    /// <summary>Science earned from a subject so far (0 when it was never met).</summary>
    public double EarnedOf(string subjectId) => Find(subjectId)?.Earned ?? 0.0;

    // ---- the rule ----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// What a datum of <paramref name="mits"/> would add to a subject that has earned <paramref name="earned"/>, in subject units (before the reward multiplier). <paramref name="factor"/> is the way
    /// home (see <see cref="WayFactor"/>). Pure: the hand-computed table of the tests is this function.
    /// </summary>
    public static double Yield(ScienceSubjectValue value, double mits, double factor, double earned, double transmitRoom = double.PositiveInfinity)
    {
        var cap = value.Cap;
        if (cap <= 0.0 || mits <= 0.0 || factor <= 0.0)
            return 0.0;
        var remaining = System.Math.Max(0.0, cap - System.Math.Max(0.0, earned));
        var left = remaining / cap;
        var raw = value.Multiplier * mits / (value.DataScale > 0.0 ? value.DataScale : 1.0);
        return System.Math.Max(0.0, System.Math.Min(System.Math.Min(remaining, raw * factor * left), transmitRoom));
    }

    /// <summary>
    /// Plan 770 (our own rule; the original may creep toward the full value): what a subject's transmissions may still pay, in subject units: its value (one full result, <c>baseValue x multiplier</c>,
    /// never above the cap) times the transmit factor, less what transmissions already paid. 0 once reached; only recovering the data earns the rest.
    /// </summary>
    public static double TransmitRoom(ScienceSubjectValue value, double factor, double transmittedSoFar)
    {
        var full = System.Math.Min(value.Cap, System.Math.Max(0.0, value.BaseValue * value.Multiplier));
        return System.Math.Max(0.0, full * System.Math.Min(1.0, System.Math.Max(0.0, factor)) - System.Math.Max(0.0, transmittedSoFar));
    }

    /// <summary>The factor of the way home: the recovery slot for a recovered datum, the transmit factor (clamped to 0 to 1) for a transmitted one.</summary>
    public static double WayFactor(ScienceSubjectValue value, ScienceEventKind kind, double transmitFactor) =>
        kind == ScienceEventKind.Transmitted ? System.Math.Min(1.0, System.Math.Max(0.0, transmitFactor)) : value.Recovery;

    /// <summary>The points a datum would bank now (reward multiplier included), or 0 in sandbox or for an unknown experiment. Nothing changes.</summary>
    public double Preview(ScienceEventKind kind, string experimentId, string bodyName, ScienceSituation situation, string subjectId, double mits, double transmitFactor = 1.0)
    {
        if (!Enabled || Resolver?.Invoke(experimentId, bodyName, situation) is not { } value)
            return 0.0;
        var room = kind == ScienceEventKind.Transmitted ? TransmitRoom(value, transmitFactor, Find(subjectId)?.Transmitted ?? 0.0) : double.PositiveInfinity;
        return Yield(value, mits, WayFactor(value, kind, transmitFactor), EarnedOf(subjectId), room) * RewardMultiplier;
    }

    /// <summary>Plan 770: what the same transmission would pay a subject nothing has been banked from (reward multiplier included): the figure a transmission warning compares <see cref="Preview"/> with. 0 in sandbox.</summary>
    public double PreviewFirst(string experimentId, string bodyName, ScienceSituation situation, double mits, double transmitFactor)
    {
        if (!Enabled || Resolver?.Invoke(experimentId, bodyName, situation) is not { } value)
            return 0.0;
        return Yield(value, mits, WayFactor(value, ScienceEventKind.Transmitted, transmitFactor), 0.0, TransmitRoom(value, transmitFactor, 0.0)) * RewardMultiplier;
    }

    // ---- recording ---------------------------------------------------------------------------------------------------------------

    public void Record(ScienceEvent scienceEvent)
    {
        Log.Record(scienceEvent);
        if (!Enabled)
            return;
        switch (scienceEvent.Kind)
        {
            case ScienceEventKind.Collected:
                // The subject is discovered when its first result is produced: the archive lists it with everything still to earn.
                if (Resolver?.Invoke(scienceEvent.ExperimentId, scienceEvent.BodyName, scienceEvent.Situation) is not null && !_subjects.ContainsKey(scienceEvent.SubjectId) && Touch(scienceEvent) is not null)
                    Changed?.Invoke();
                break;
            case ScienceEventKind.Transmitted:
            case ScienceEventKind.Recovered:
                BankData(scienceEvent);
                break;
            case ScienceEventKind.LabRecovered:
                BankPoints(scienceEvent, scienceEvent.ValueEstimate * RewardMultiplier, null);
                break;
        }
    }

    private ScienceSubjectRecord? Touch(ScienceEvent e)
    {
        if (string.IsNullOrEmpty(e.SubjectId))
            return null;
        if (_subjects.TryGetValue(e.SubjectId, out var existing))
            return existing;
        var record = new ScienceSubjectRecord(e.SubjectId, e.ExperimentId, e.BodyName, e.Situation, BiomeOf(e.SubjectId, e.BodyName, e.Situation), 0.0);
        _subjects[e.SubjectId] = record;
        return record;
    }

    private void BankData(ScienceEvent e)
    {
        if (Resolver?.Invoke(e.ExperimentId, e.BodyName, e.Situation) is not { } value || Touch(e) is not { } record)
            return;
        var transmit = e.Kind == ScienceEventKind.Transmitted;
        var yield = Yield(value, e.DataMits, WayFactor(value, e.Kind, e.Factor), record.Earned, transmit ? TransmitRoom(value, e.Factor, record.Transmitted) : double.PositiveInfinity);
        record.Earned += yield;
        if (transmit)
            record.Transmitted += yield;
        BankPoints(e, yield * RewardMultiplier, value.Title);
    }

    private void BankPoints(ScienceEvent e, double points, string? title)
    {
        // Plan 424: a strategy may turn part of a field gain into another currency; only what is left is banked here (the subject's earned amount is unchanged).
        if (points > 0.0 && PointsFilter is { } filter)
            points = filter(e.Kind, points);
        SetBalance(RawBalance + points);
        Changed?.Invoke();
        if (points > 0.0)
            Gained?.Invoke(new ScienceGain(e.Kind, e.SubjectId, title ?? "", points, Balance, e.UniversalTime));
    }

    /// <summary>Adds points to the balance without a subject (a debug cheat or a later step's reward); the balance never goes below 0.</summary>
    public void Add(double points)
    {
        if (!Enabled || points == 0.0)
            return;
        SetBalance(RawBalance + points);
        Changed?.Invoke();
    }

    /// <summary>
    /// Spends <paramref name="points"/> from the balance (plan 407, a tech node's cost). False, and nothing changes, when science is off or the balance is short. The launch mark gives up the same points
    /// (to at most its own balance), so a revert never refunds what was spent after the launch.
    /// </summary>
    public bool TrySpend(double points)
    {
        if (!Enabled || points < 0.0 || RawBalance + 1e-9 < points)
            return false;
        if (points == 0.0)
            return true;
        SetBalance(RawBalance - points);
        if (_launch is not null)
            _launch = _launch with { Balance = System.Math.Max(0.0, _launch.Balance - points) };
        Changed?.Invoke();
        return true;
    }

    /// <summary>The biome key at the tail of a subject id (<c>experiment@BodyNameSituationBiome</c>), or empty.</summary>
    public static string BiomeOf(string subjectId, string bodyName, ScienceSituation situation)
    {
        var marker = "@" + bodyName + situation.Token();
        var at = subjectId.IndexOf(marker, StringComparison.Ordinal);
        return at < 0 ? "" : subjectId.Substring(at + marker.Length);
    }

    // ---- revert ------------------------------------------------------------------------------------------------------------------

    /// <summary>Remembers the balance and the subjects as they are now: a launch (a revert puts them back, <c>career/README</c> rule 3).</summary>
    public void MarkLaunch() => _launch = new Snapshot(RawBalance, _subjects.Values.Select(s => s.Clone()).ToList());

    /// <summary>True when a launch was marked.</summary>
    public bool HasLaunchMark => _launch is not null;

    /// <summary>Puts the balance and the subjects back to what <see cref="MarkLaunch"/> remembered (nothing when none).</summary>
    public void RestoreLaunch()
    {
        if (_launch is null)
            return;
        SetBalance(_launch.Balance);
        _subjects.Clear();
        foreach (var r in _launch.Subjects)
            _subjects[r.Id] = r.Clone();
        Changed?.Invoke();
    }

    private sealed record Snapshot(double Balance, List<ScienceSubjectRecord> Subjects);

    // ---- save and load -----------------------------------------------------------------------------------------------------------

    /// <summary>The save node's name (in a save point at file scope, and the single node of the game's <see cref="FileName"/>).</summary>
    public const string NodeName = "PERIAPSIS_SCIENCE_LEDGER";

    /// <summary>The game folder's file name.</summary>
    public const string FileName = "science.cfg";

    private const string SubjectNode = "SUBJECT";
    private const string LaunchNode = "LAUNCH";

    /// <summary>The ledger as a config node: the balance, the subjects and the launch mark.</summary>
    public ConfigNode ToNode()
    {
        var node = new ConfigNode(NodeName);
        node.Add(new ConfigPair("version", "1"));
        node.Add(new ConfigPair("balance", ConfigWriter.FormatFloat(RawBalance)));
        foreach (var r in _subjects.Values.OrderBy(r => r.Id, StringComparer.Ordinal))
            node.Add(SubjectToNode(r));
        if (_launch is not null)
        {
            var launch = new ConfigNode(LaunchNode);
            launch.Add(new ConfigPair("balance", ConfigWriter.FormatFloat(_launch.Balance)));
            foreach (var r in _launch.Subjects.OrderBy(r => r.Id, StringComparer.Ordinal))
                launch.Add(SubjectToNode(r));
            node.Add(launch);
        }
        return node;
    }

    private static ConfigNode SubjectToNode(ScienceSubjectRecord r) => new(SubjectNode, new ConfigElement[]
    {
        new ConfigPair("id", r.Id),
        new ConfigPair("experiment", r.ExperimentId),
        new ConfigPair("body", r.BodyName),
        new ConfigPair("situation", r.Situation.ToString()),
        new ConfigPair("biome", r.Biome),
        new ConfigPair("earned", ConfigWriter.FormatFloat(r.Earned)),
        new ConfigPair("transmitted", ConfigWriter.FormatFloat(r.Transmitted)),
    });

    /// <summary>Replaces the balance, the subjects and the launch mark with what <paramref name="node"/> holds. A node that is not the ledger's gives an empty ledger; a damaged subject is skipped.</summary>
    public void LoadFrom(ConfigNode? node)
    {
        _subjects.Clear();
        _launch = null;
        SetBalance(0.0);
        if (node is not null && node.Name == NodeName)
        {
            SetBalance(ReadNumber(node, "balance"));
            foreach (var s in node.Nodes.Where(n => n.Name == SubjectNode))
                if (ReadSubject(s) is { } r)
                    _subjects[r.Id] = r;
            if (node.Nodes.FirstOrDefault(n => n.Name == LaunchNode) is { } launch)
                _launch = new Snapshot(ReadNumber(launch, "balance"), launch.Nodes.Where(n => n.Name == SubjectNode).Select(ReadSubject).Where(r => r is not null).Select(r => r!).ToList());
        }
        Changed?.Invoke();
    }

    private static double ReadNumber(ConfigNode node, string key) =>
        node.GetValues(key).FirstOrDefault() is { } text && double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && !double.IsNaN(v) && !double.IsInfinity(v) ? System.Math.Max(0.0, v) : 0.0;

    private static ScienceSubjectRecord? ReadSubject(ConfigNode n)
    {
        var id = n.GetValues("id").FirstOrDefault();
        var experiment = n.GetValues("experiment").FirstOrDefault();
        var body = n.GetValues("body").FirstOrDefault();
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(experiment) || string.IsNullOrEmpty(body)
            || !Enum.TryParse<ScienceSituation>(n.GetValues("situation").FirstOrDefault(), out var situation) || !Enum.IsDefined(typeof(ScienceSituation), situation))
            return null;
        return new ScienceSubjectRecord(id!, experiment!, body!, situation, n.GetValues("biome").FirstOrDefault() ?? "", ReadNumber(n, "earned"), ReadNumber(n, "transmitted"));
    }

    /// <summary>The game file's text (a file holding just the ledger node).</summary>
    public string ToFileText() => ConfigWriter.WriteToString(new ConfigFile(new[] { ToNode() }));

    /// <summary>Loads the text of a game file; null, empty or unreadable text gives an empty ledger.</summary>
    public void LoadFromFileText(string? text)
    {
        ConfigNode? node = null;
        if (!string.IsNullOrWhiteSpace(text))
        {
            var parsed = ConfigParser.Parse(text!);
            if (parsed.File is not null)
                node = parsed.File.Nodes.FirstOrDefault(n => n.Name == NodeName);
        }
        LoadFrom(node);
    }
}
