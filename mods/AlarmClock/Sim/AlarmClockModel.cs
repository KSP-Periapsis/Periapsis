// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;

namespace Periapsis.Mod.AlarmClock;

/// <summary>
/// What an alarm waits for. The file names (<see cref="AlarmClock.TypeName"/>) are the original's <c>type</c> values: only <c>AlarmTypeManeuver</c> occurs in the install's saves (census, 6 alarms in 45 saves,
/// all one alarm), so the other names follow its pattern and are [H].
/// </summary>
public enum AlarmType
{
    /// <summary>A time the player chose (with a title and optionally a vessel).</summary>
    Raw,

    /// <summary>A manoeuvre node: the node's time less the margin, or the burn's start less the margin.</summary>
    Maneuver,

    /// <summary>A vessel leaving or entering a sphere of influence on its predicted path, a margin before.</summary>
    Soi,

    /// <summary>A vessel's next apoapsis, a margin before.</summary>
    Apoapsis,

    /// <summary>A vessel's next periapsis, a margin before.</summary>
    Periapsis,

    /// <summary>Plan 1566: the next transfer window from the home body to another planet (no vessel), a margin before. The file name is [H].</summary>
    TransferWindow,
}

/// <summary>What the clock does to the time warp when an alarm fires (the original's <c>actionWarp</c>: <c>KillWarp</c> in the census; <c>DoNothing</c> is [H]).</summary>
public enum AlarmWarpAction
{
    /// <summary>The warp is left as it is.</summary>
    DoNothing,

    /// <summary>The warp drops to 1x.</summary>
    KillWarp,
}

/// <summary>One alarm, with the original's scenario keys (<c>id type title description ut vesselId triggered actioned eventOffset marginEntry maneuverUT maneuverStartBurnUT useBurnTimeMargin</c>, and <c>actionWarp actionMessage actionSound actionDelete</c>).</summary>
public sealed class Alarm
{
    /// <summary>Unique within the clock; never reused.</summary>
    public long Id { get; set; }

    /// <summary>What it waits for.</summary>
    public AlarmType Type { get; set; }

    /// <summary>One line the player gave (or the clock made).</summary>
    public string Title { get; set; } = "";

    /// <summary>More words (may be empty).</summary>
    public string Description { get; set; } = "";

    /// <summary>The universal time the alarm fires (the event less its margin).</summary>
    public double Ut { get; set; }

    /// <summary>The vessel it is about (its <c>pid</c>), or null for none.</summary>
    public string? VesselId { get; set; }

    /// <summary>True once the time was reached.</summary>
    public bool Triggered { get; set; }

    /// <summary>True once the player acknowledged it.</summary>
    public bool Actioned { get; set; }

    /// <summary>Seconds from <see cref="Ut"/> to the event the alarm is about (the margin; 0 for a raw alarm).</summary>
    public double EventOffset { get; set; }

    /// <summary>The margin the player asked for, seconds.</summary>
    public double MarginEntry { get; set; }

    /// <summary>A manoeuvre alarm: the node's time.</summary>
    public double ManeuverUt { get; set; }

    /// <summary>A manoeuvre alarm: when the burn starts (the node's time less half the burn).</summary>
    public double ManeuverStartBurnUt { get; set; }

    /// <summary>A manoeuvre alarm: the margin counts from the burn's start rather than from the node.</summary>
    public bool UseBurnTimeMargin { get; set; }

    /// <summary>What the warp does when it fires.</summary>
    public AlarmWarpAction ActionWarp { get; set; } = AlarmWarpAction.KillWarp;

    /// <summary>A message is posted when it fires.</summary>
    public bool ActionMessage { get; set; } = true;

    /// <summary>The alarm sound is played when it fires.</summary>
    public bool ActionSound { get; set; } = true;

    /// <summary>The alarm is deleted once it has fired.</summary>
    public bool ActionDelete { get; set; }

    /// <summary>The time of the event the alarm is about.</summary>
    public double EventUt => Ut + EventOffset;

    /// <summary>A copy.</summary>
    public Alarm Clone() => (Alarm)MemberwiseClone();
}

/// <summary>The clock's own settings, the original's <c>SETTINGS</c> node and the scenario's top keys.</summary>
public sealed class AlarmClockSettings
{
    /// <summary>The offset a new raw alarm starts at, seconds from now (original 300).</summary>
    public double DefaultRawTime { get; set; } = 300.0;

    /// <summary>The margin a new manoeuvre alarm starts with, seconds (original 60).</summary>
    public double DefaultManeuverMargin { get; set; } = 60.0;

    /// <summary>The margin a new SOI, apoapsis or periapsis alarm starts with, seconds. [H] our choice.</summary>
    public double DefaultEventMargin { get; set; } = 60.0;

    /// <summary>The alarm sound: a clip name under <c>Squad/Alarms/Sounds</c> (original <c>Classic</c>).</summary>
    public string SoundName { get; set; } = AlarmClock.DefaultSoundName;

    /// <summary>How many times the sound plays (original 3 in the install's saves).</summary>
    public int SoundRepeats { get; set; } = 3;

    /// <summary>The original's <c>warpChangeTimeSafteyMultiplier</c> (sic): the warp rate is cut so that a step reaches no nearer to the alarm than this many times the step's own length.</summary>
    public double WarpChangeTimeSafetyMultiplier { get; set; } = 1.2;

    /// <summary>The original's <c>warpChangeIndicatorDuration</c>: how long the head shows that the warp was changed for an alarm, seconds.</summary>
    public double WarpChangeIndicatorDuration { get; set; } = 3.0;

    /// <summary>The original's <c>UIUpdatePeriod</c>: seconds between refreshes of the alarm list.</summary>
    public double UiUpdatePeriod { get; set; } = 0.1;
}

/// <summary>
/// The alarm clock (the original's <c>AlarmClockScenario</c>): the game's alarms and settings, the rule that cuts a warp before an alarm, the firing, and the file (<see cref="ToCfg"/>, <see cref="Parse"/>:
/// the scenario's own keys). Pure logic, no engine and no session: the session owns one, advances it with the universal time and posts what fires.
/// </summary>
public sealed class AlarmClock
{
    /// <summary>The scenario's name in a save.</summary>
    public const string ScenarioName = "AlarmClockScenario";

    /// <summary>The original's alarm sound (a file under <c>Squad/Alarms/Sounds</c>).</summary>
    public const string DefaultSoundName = "Classic";

    /// <summary>The install folder of the alarm sounds, relative to <c>GameData</c>, without a file extension on the clip.</summary>
    public const string SoundFolder = "Squad/Alarms/Sounds/";

    /// <summary>Wall-clock seconds the warp cut looks ahead (the rate reaches 1x this many seconds, times the safety multiplier, before the alarm). [H] our choice, with the original's safety multiplier on top.</summary>
    public const double WarpLookaheadSeconds = 1.0;

    /// <summary>The most alarms kept.</summary>
    public const int Capacity = 200;

    /// <summary>The alarms, unsorted: the order they were added in. <see cref="Alarms"/> sorts a copy for the readers, so the storage never has to be kept in order.</summary>
    private readonly List<Alarm> _alarms = new();

    /// <summary>Raised after any change to the list or to an alarm.</summary>
    public event Action? Changed;

    /// <summary>The settings.</summary>
    public AlarmClockSettings Settings { get; private set; } = new();

    /// <summary>The alarms in time order (a new list each call).</summary>
    public IReadOnlyList<Alarm> Alarms
    {
        get
        {
            var list = new List<Alarm>(_alarms);
            list.Sort((a, b) => a.Ut != b.Ut ? a.Ut.CompareTo(b.Ut) : a.Id.CompareTo(b.Id));
            return list;
        }
    }

    /// <summary>How many alarms there are.</summary>
    public int Count => _alarms.Count;

    /// <summary>The alarm with this id, or null.</summary>
    public Alarm? Find(long id) => _alarms.Find(a => a.Id == id);

    /// <summary>Raises <see cref="Changed"/> (after a caller edited an alarm it got from <see cref="Find"/>).</summary>
    public void NotifyChanged() => Changed?.Invoke();

    /// <summary>The file name of an alarm type.</summary>
    public static string TypeName(AlarmType type) => type switch
    {
        AlarmType.Maneuver => "AlarmTypeManeuver",
        AlarmType.Soi => "AlarmTypeSOI",
        AlarmType.Apoapsis => "AlarmTypeApoapsis",
        AlarmType.Periapsis => "AlarmTypePeriapsis",
        AlarmType.TransferWindow => "AlarmTypeTransferWindow",
        _ => "AlarmTypeRaw",
    };

    /// <summary>The alarm type a file name stands for, or null when it is none of ours.</summary>
    public static AlarmType? TypeFromName(string? name)
    {
        foreach (var type in Enum.GetValues<AlarmType>())
        {
            if (string.Equals(TypeName(type), name, StringComparison.Ordinal))
                return type;
        }
        return null;
    }

    /// <summary>The words a player reads for a type.</summary>
    public static string TypeLabel(AlarmType type) => type switch
    {
        AlarmType.Maneuver => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_manoeuvre"),
        AlarmType.Soi => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_soi"),
        AlarmType.Apoapsis => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_apoapsis"),
        AlarmType.Periapsis => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_periapsis"),
        AlarmType.TransferWindow => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_transfer"),
        _ => Periapsis.Data.Localization.OwnText.Get("#PERI_sim_al_manual"),
    };

    /// <summary>
    /// The id a new alarm takes: one more than the largest id held (1 for an empty clock). Ids are never reused while an alarm with the larger one is kept, so an id names one alarm.
    /// </summary>
    private long NextId()
    {
        // Step 1: the largest id in use is found by a scan; the clock holds at most <see cref="Capacity"/> alarms, so the scan is short.
        long max = 0;
        foreach (var a in _alarms)
            max = System.Math.Max(max, a.Id);
        // Step 2: the next id is the one after it, so it is unique among the alarms held.
        return max + 1;
    }

    /// <summary>Adds an alarm (given an id when it has none). False when the clock is full.</summary>
    public bool Add(Alarm alarm)
    {
        if (_alarms.Count >= Capacity)
            return false;
        if (alarm.Id <= 0 || Find(alarm.Id) is not null)
            alarm.Id = NextId();
        _alarms.Add(alarm);
        Changed?.Invoke();
        return true;
    }

    /// <summary>A manual alarm at <paramref name="ut"/>.</summary>
    public Alarm AddRaw(string title, double ut, string? vesselId = null, string description = "")
    {
        var alarm = new Alarm { Type = AlarmType.Raw, Title = title, Description = description, Ut = ut, VesselId = vesselId };
        Add(alarm);
        return alarm;
    }

    /// <summary>
    /// A manoeuvre alarm. The alarm's time is the node's time less the margin, or with <paramref name="useBurnTimeMargin"/> the burn's start (<paramref name="burnStartUt"/>) less the margin,
    /// as the original's census alarm does (<c>ut</c> = <c>maneuverStartBurnUT</c> less <c>marginEntry</c>; <c>eventOffset</c> = the node's time less <c>ut</c>).
    /// </summary>
    public Alarm AddManeuver(string title, double nodeUt, double burnStartUt, double marginSeconds, bool useBurnTimeMargin, string? vesselId = null, string description = "")
    {
        var alarm = new Alarm
        {
            Type = AlarmType.Maneuver, Title = title, Description = description, VesselId = vesselId,
            ManeuverUt = nodeUt, ManeuverStartBurnUt = burnStartUt, MarginEntry = marginSeconds, UseBurnTimeMargin = useBurnTimeMargin,
        };
        alarm.Ut = (useBurnTimeMargin ? burnStartUt : nodeUt) - marginSeconds;
        alarm.EventOffset = nodeUt - alarm.Ut;
        Add(alarm);
        return alarm;
    }

    /// <summary>An SOI, apoapsis or periapsis alarm for an event at <paramref name="eventUt"/>, <paramref name="marginSeconds"/> before it.</summary>
    public Alarm AddEvent(AlarmType type, string title, double eventUt, double marginSeconds, string? vesselId, string description = "")
    {
        var alarm = new Alarm { Type = type, Title = title, Description = description, VesselId = vesselId, MarginEntry = marginSeconds };
        alarm.Ut = eventUt - marginSeconds;
        alarm.EventOffset = marginSeconds;
        Add(alarm);
        return alarm;
    }

    /// <summary>Deletes an alarm; false when there is no such one.</summary>
    public bool Remove(long id)
    {
        var i = _alarms.FindIndex(a => a.Id == id);
        if (i < 0)
            return false;
        _alarms.RemoveAt(i);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Deletes every alarm.</summary>
    public void Clear()
    {
        if (_alarms.Count == 0)
            return;
        _alarms.Clear();
        Changed?.Invoke();
    }

    /// <summary>Changes the title and description of an alarm.</summary>
    public bool Rename(long id, string title, string? description = null)
    {
        if (Find(id) is not { } alarm)
            return false;
        alarm.Title = title ?? "";
        if (description is not null)
            alarm.Description = description;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Moves an alarm to fire at <paramref name="ut"/> (its event keeps the offset it had). Moving it to a time still ahead of <paramref name="now"/> arms it again (not triggered, not actioned).
    /// </summary>
    public bool Reschedule(long id, double ut, double now)
    {
        if (Find(id) is not { } alarm || !double.IsFinite(ut))
            return false;
        alarm.Ut = ut;
        if (alarm.Type == AlarmType.Raw)
            alarm.EventOffset = 0.0;
        if (ut > now)
        {
            alarm.Triggered = false;
            alarm.Actioned = false;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>A predicted event that moved by less than this many seconds leaves its alarm alone (the clock is written to the game's folder at every change).</summary>
    public const double MoveEventThresholdSeconds = 0.5;

    /// <summary>A predicted event moved: the alarm fires <see cref="Alarm.MarginEntry"/> before the new event time. Nothing for an alarm that has fired.</summary>
    public bool MoveEvent(long id, double eventUt)
    {
        if (Find(id) is not { } alarm || alarm.Triggered || !double.IsFinite(eventUt))
            return false;
        var ut = eventUt - alarm.EventOffset;
        if (System.Math.Abs(ut - alarm.Ut) < MoveEventThresholdSeconds)
            return false;
        alarm.Ut = ut;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Changes the margin of an event alarm (a manoeuvre, SOI, apoapsis or periapsis alarm): it fires <paramref name="marginSeconds"/> before the event (a manoeuvre alarm before the burn's start
    /// with <paramref name="useBurnTimeMargin"/>, else before the node). A time still ahead of <paramref name="now"/> arms it again. False for a manual alarm or an unknown id.
    /// </summary>
    public bool SetMargin(long id, double marginSeconds, bool? useBurnTimeMargin, double now)
    {
        if (Find(id) is not { } alarm || alarm.Type == AlarmType.Raw || !double.IsFinite(marginSeconds))
            return false;
        var margin = System.Math.Max(0.0, marginSeconds);
        var eventUt = alarm.EventUt;
        if (alarm.Type == AlarmType.Maneuver)
        {
            if (useBurnTimeMargin is bool use)
                alarm.UseBurnTimeMargin = use;
            alarm.Ut = (alarm.UseBurnTimeMargin ? alarm.ManeuverStartBurnUt : alarm.ManeuverUt) - margin;
            alarm.EventOffset = alarm.ManeuverUt - alarm.Ut;
        }
        else
        {
            alarm.Ut = eventUt - margin;
            alarm.EventOffset = margin;
        }
        alarm.MarginEntry = margin;
        if (alarm.Ut > now)
        {
            alarm.Triggered = false;
            alarm.Actioned = false;
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>The player acknowledged a fired alarm.</summary>
    public bool Acknowledge(long id)
    {
        if (Find(id) is not { } alarm || alarm.Actioned)
            return false;
        alarm.Actioned = true;
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// Fires every alarm whose time has come at <paramref name="now"/> and was not fired: marks it triggered and returns it (time order). An alarm with <see cref="Alarm.ActionDelete"/> is removed
    /// (the returned copy still carries its words). The first call after a load fires the alarms that came due while the game was away.
    /// </summary>
    public IReadOnlyList<Alarm> Fire(double now)
    {
        List<Alarm>? fired = null;
        foreach (var alarm in _alarms)
        {
            if (alarm.Triggered || alarm.Ut > now)
                continue;
            alarm.Triggered = true;
            (fired ??= new List<Alarm>()).Add(alarm.Clone());
        }
        if (fired is null)
            return Array.Empty<Alarm>();
        fired.Sort((a, b) => a.Ut.CompareTo(b.Ut));
        _alarms.RemoveAll(a => a.Triggered && a.ActionDelete);
        Changed?.Invoke();
        return fired;
    }

    /// <summary>The time of the next alarm that has not fired and is due after <paramref name="now"/>; one already due (not yet fired) gives <paramref name="now"/>. Null when none waits.</summary>
    public double? NextPendingUt(double now)
    {
        double? best = null;
        foreach (var alarm in _alarms)
        {
            if (alarm.Triggered)
                continue;
            var ut = System.Math.Max(alarm.Ut, now);
            if (best is null || ut < best)
                best = ut;
        }
        return best;
    }

    /// <summary>Whether any alarm that has not fired is due at or before <paramref name="now"/>.</summary>
    public bool AnyDue(double now) => _alarms.Exists(a => !a.Triggered && a.Ut <= now);

    /// <summary>
    /// The warp rate an alarm leaves: <paramref name="requested"/> while no alarm is near, and as one nears the rate falls so that a step of <see cref="WarpLookaheadSeconds"/> of wall time at the
    /// rate, times the safety multiplier, still ends before it. It reaches 1x within about a second of the alarm, so the warp stops at the alarm. Never below 1.
    /// </summary>
    public double LimitWarpRate(double requested, double now)
    {
        if (NextPendingUt(now) is not double next)
            return requested;
        var remaining = next - now;
        var cap = remaining / (System.Math.Max(1.0, Settings.WarpChangeTimeSafetyMultiplier) * WarpLookaheadSeconds);
        return System.Math.Max(1.0, System.Math.Min(requested, cap));
    }

    /// <summary>The most simulated seconds a step from <paramref name="now"/> may take so that it does not pass the next alarm (the step ends on it); <paramref name="seconds"/> when none is near.</summary>
    public double LimitStepSeconds(double seconds, double now)
    {
        if (NextPendingUt(now) is not double next)
            return seconds;
        return System.Math.Min(seconds, System.Math.Max(next - now, 1e-3) + 1e-3);
    }

    /// <summary>Takes <paramref name="other"/>'s alarms and settings as this clock's own (a game's clock loaded from its folder).</summary>
    public void ReplaceWith(AlarmClock other)
    {
        _alarms.Clear();
        _alarms.AddRange(other._alarms);
        Settings = other.Settings;
        Changed?.Invoke();
    }

    // ---- the file -----------------------------------------------------------------------------------------------------------------

    /// <summary>
    /// Writes a number for the file: the shortest text that reads back as the same double ("R"), in the invariant culture, so a file written on one machine reads on another.
    /// </summary>
    /// <param name="v">The number.</param>
    private static string F(double v) => v.ToString("R", CultureInfo.InvariantCulture);

    /// <summary>
    /// Makes a text safe to write as one value of the file: a line break becomes the two characters <c>\n</c> (one value stays on one line), and <c>//</c> becomes <c>/ /</c>, because the
    /// shared format treats <c>//</c> as the start of a comment, so a title with it would be cut short on the next read.
    /// </summary>
    /// <param name="text">The title or description (null is written as an empty text).</param>
    private static string Text(string? text) => (text ?? "").Replace("\r", "").Replace("\n", "\\n").Replace("//", "/ /");

    /// <summary>The reverse of <see cref="Text"/> for a line break: <c>\n</c> becomes a real line break. (The <c>//</c> spacing is not undone: the title keeps the space the writer put in.)</summary>
    /// <param name="text">The value as read from the file.</param>
    private static string Untext(string text) => text.Replace("\\n", "\n");

    /// <summary>
    /// The file text: a <c>SCENARIO</c> node as the original saves it (<c>name = AlarmClockScenario</c>, <c>scene = 5, 6, 7, 8</c>, the warp and update keys, an <c>ALARMS</c> node of <c>ALARM</c> nodes and a
    /// <c>SETTINGS</c> node), in the shared configuration format.
    /// </summary>
    public string ToCfg()
    {
        // Step 1: the settings are read once; the file is built from the clock as it is now, so a write is always the whole clock (no partial file).
        var s = Settings;
        // Step 2: the root node is the scenario node the original names (its name key is what <see cref="Parse"/> looks for); the scene list is the original's, kept as written.
        var scenario = new ConfigNode("SCENARIO");
        scenario.Add(new ConfigPair("name", ScenarioName));
        scenario.Add(new ConfigPair("scene", "5, 6, 7, 8"));
        // Step 3: the three timing settings, written with the shortest exact text (F) so they read back unchanged.
        scenario.Add(new ConfigPair("UIUpdatePeriod", F(s.UiUpdatePeriod)));
        scenario.Add(new ConfigPair("warpChangeTimeSafteyMultiplier", F(s.WarpChangeTimeSafetyMultiplier))); // sic, the original's key
        scenario.Add(new ConfigPair("warpChangeIndicatorDuration", F(s.WarpChangeIndicatorDuration)));
        // Step 4: one ALARM node per alarm, in the clock's time order (the readers sort anyway, so the file reads the same as the screen).
        var alarms = new ConfigNode("ALARMS");
        foreach (var a in Alarms)
        {
            // Step 4a: the type is written by its file name (<see cref="TypeName"/>), not by the enum's number, so a new type does not renumber the old ones.
            var node = new ConfigNode("ALARM");
            node.Add(new ConfigPair("type", TypeName(a.Type)));
            node.Add(new ConfigPair("id", a.Id.ToString(CultureInfo.InvariantCulture)));
            node.Add(new ConfigPair("title", Text(a.Title)));
            node.Add(new ConfigPair("description", Text(a.Description)));
            node.Add(new ConfigPair("ut", F(a.Ut)));
            node.Add(new ConfigPair("eventOffset", F(a.EventOffset)));
            node.Add(new ConfigPair("triggered", ConfigWriter.FormatBool(a.Triggered)));
            node.Add(new ConfigPair("actioned", ConfigWriter.FormatBool(a.Actioned)));
            if (!string.IsNullOrEmpty(a.VesselId))
                node.Add(new ConfigPair("vesselId", a.VesselId!));
            node.Add(new ConfigPair("actionWarp", a.ActionWarp == AlarmWarpAction.KillWarp ? "KillWarp" : "DoNothing"));
            node.Add(new ConfigPair("actionMessage", a.ActionMessage ? "Yes" : "No"));
            node.Add(new ConfigPair("actionSound", ConfigWriter.FormatBool(a.ActionSound)));
            node.Add(new ConfigPair("actionDelete", ConfigWriter.FormatBool(a.ActionDelete)));
            node.Add(new ConfigPair("maneuverUT", F(a.ManeuverUt)));
            node.Add(new ConfigPair("maneuverStartBurnUT", F(a.ManeuverStartBurnUt)));
            node.Add(new ConfigPair("marginEntry", F(a.MarginEntry)));
            node.Add(new ConfigPair("useBurnTimeMargin", ConfigWriter.FormatBool(a.UseBurnTimeMargin)));
            alarms.Add(node);
        }
        // Step 5: the alarms node goes under the scenario, then the SETTINGS node: the defaults for new alarms, the sound and its repeat count.
        scenario.Add(alarms);
        var settings = new ConfigNode("SETTINGS");
        settings.Add(new ConfigPair("defaultRawTime", F(s.DefaultRawTime)));
        settings.Add(new ConfigPair("defaultManeuverMargin", F(s.DefaultManeuverMargin)));
        settings.Add(new ConfigPair("defaultEventMargin", F(s.DefaultEventMargin)));
        settings.Add(new ConfigPair("soundName", s.SoundName));
        settings.Add(new ConfigPair("soundRepeats", s.SoundRepeats.ToString(CultureInfo.InvariantCulture)));
        scenario.Add(settings);
        // Step 6: the one root node is written to text in the shared format; the caller writes that text to the game's file.
        return ConfigWriter.WriteToString(new ConfigFile(new ConfigElement[] { scenario }));
    }

    /// <summary>Reads a clock file (or any text holding an <c>AlarmClockScenario</c> node). Missing keys take their defaults; an alarm of an unknown type is skipped; null or unreadable text gives an empty clock.</summary>
    public static AlarmClock Parse(string? text)
    {
        // Step 1: the clock starts empty with the default settings; every early return below hands back this empty clock, so a bad file never half-loads.
        var clock = new AlarmClock();
        // Step 2: null or blank text (a new game has no file) gives the empty clock at once.
        if (string.IsNullOrWhiteSpace(text))
            return clock;
        // Step 3: the shared parser reads the text; a text it cannot parse (bad syntax) is logged by nobody and read as empty, so one bad file cannot stop the game.
        ConfigParseResult parsed;
        try
        {
            parsed = ConfigParser.Parse(text);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return clock;
        }
        if (parsed.File is null)
            return clock;
        // Step 4: find the scenario node by its name. The file may hold other top-level nodes, so only the one this clock wrote is taken.
        ConfigNode? scenario = null;
        foreach (var node in parsed.File.Nodes)
        {
            if (node.Name == "SCENARIO" && node.GetValues("name") is { Count: > 0 } names && names[0] == ScenarioName)
            {
                scenario = node;
                break;
            }
        }
        if (scenario is null)
            return clock;
        // Step 5: the timing settings of the scenario node; a missing key keeps its default (see Number), so an older file still reads.
        var s = clock.Settings;
        s.UiUpdatePeriod = Number(scenario, "UIUpdatePeriod", s.UiUpdatePeriod);
        s.WarpChangeTimeSafetyMultiplier = Number(scenario, "warpChangeTimeSafteyMultiplier", s.WarpChangeTimeSafetyMultiplier);
        s.WarpChangeIndicatorDuration = Number(scenario, "warpChangeIndicatorDuration", s.WarpChangeIndicatorDuration);
        // Step 6: the SETTINGS node holds the defaults for new alarms and the sound; the repeat count is clamped to 0..20 so a hand-edited file cannot repeat a sound forever.
        foreach (var settings in scenario.Nodes)
        {
            if (settings.Name != "SETTINGS")
                continue;
            s.DefaultRawTime = Number(settings, "defaultRawTime", s.DefaultRawTime);
            s.DefaultManeuverMargin = Number(settings, "defaultManeuverMargin", s.DefaultManeuverMargin);
            s.DefaultEventMargin = Number(settings, "defaultEventMargin", s.DefaultEventMargin);
            if (First(settings, "soundName") is { Length: > 0 } sound)
                s.SoundName = sound;
            s.SoundRepeats = (int)System.Math.Clamp(Number(settings, "soundRepeats", s.SoundRepeats), 0, 20);
        }
        // Step 7: the ALARMS node holds one ALARM node per alarm; each is read in turn.
        foreach (var container in scenario.Nodes)
        {
            if (container.Name != "ALARMS")
                continue;
            foreach (var node in container.Nodes)
            {
                // Step 7a: an alarm whose type this build does not know is skipped (a file from a newer build, or a damaged one); the rest still load.
                if (node.Name != "ALARM" || TypeFromName(First(node, "type")) is not AlarmType type)
                    continue;
                // Step 7b: each field is read with its key and its default (Number, Flag, First); the title and description undo the file's escaping (Untext).
                var alarm = new Alarm
                {
                    Type = type,
                    Id = (long)Number(node, "id", 0),
                    Title = Untext(First(node, "title") ?? ""),
                    Description = Untext(First(node, "description") ?? ""),
                    Ut = Number(node, "ut", 0),
                    EventOffset = Number(node, "eventOffset", 0),
                    VesselId = First(node, "vesselId") is { Length: > 0 } vessel ? vessel : null,
                    Triggered = Flag(node, "triggered", false),
                    Actioned = Flag(node, "actioned", false),
                    ActionWarp = string.Equals(First(node, "actionWarp"), "DoNothing", StringComparison.Ordinal) ? AlarmWarpAction.DoNothing : AlarmWarpAction.KillWarp,
                    ActionMessage = Flag(node, "actionMessage", true),
                    ActionSound = Flag(node, "actionSound", true),
                    ActionDelete = Flag(node, "actionDelete", false),
                    ManeuverUt = Number(node, "maneuverUT", 0),
                    ManeuverStartBurnUt = Number(node, "maneuverStartBurnUT", 0),
                    MarginEntry = Number(node, "marginEntry", 0),
                    UseBurnTimeMargin = Flag(node, "useBurnTimeMargin", false),
                };
                // Step 7c: an id already held (a duplicate in a damaged file) is dropped to 0, so Add gives the alarm a fresh id instead of two alarms sharing one.
                if (alarm.Id > 0 && clock.Find(alarm.Id) is not null)
                    alarm.Id = 0;
                // Step 7d: the alarm joins the clock through Add, which gives an id to one that has none and refuses one past the capacity.
                clock.Add(alarm);
            }
        }
        // Step 8: the clock as read; the caller keeps it (the mod's Attach) and writes it back on the next change.
        return clock;
    }

    /// <summary>The first value of a key in a node, trimmed, or null when the key is not there.</summary>
    /// <param name="node">The node to read.</param>
    /// <param name="key">The key's name.</param>
    private static string? First(ConfigNode node, string key) => node.GetValues(key) is { Count: > 0 } v ? v[0].Trim() : null;

    /// <summary>A key's value as a finite number (invariant culture), or <paramref name="fallback"/> when the key is missing, not a number, or not finite.</summary>
    /// <param name="node">The node to read.</param>
    /// <param name="key">The key's name.</param>
    /// <param name="fallback">The value when the key does not give a number.</param>
    private static double Number(ConfigNode node, string key, double fallback) =>
        First(node, key) is { } v && double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) && double.IsFinite(n) ? n : fallback;

    /// <summary>
    /// A key's value as a flag: True or Yes is true, False or No is false (either case), and anything else gives <paramref name="fallback"/>. The original writes Yes/No for
    /// actionMessage and True/False for the rest, so both words are read for every flag.
    /// </summary>
    /// <param name="node">The node to read.</param>
    /// <param name="key">The key's name.</param>
    /// <param name="fallback">The value when the key is missing or not a flag word.</param>
    private static bool Flag(ConfigNode node, string key, bool fallback) => First(node, key) switch
    {
        null => fallback,
        var v when v.Equals("True", StringComparison.OrdinalIgnoreCase) || v.Equals("Yes", StringComparison.OrdinalIgnoreCase) => true,
        var v when v.Equals("False", StringComparison.OrdinalIgnoreCase) || v.Equals("No", StringComparison.OrdinalIgnoreCase) => false,
        _ => fallback,
    };
}
