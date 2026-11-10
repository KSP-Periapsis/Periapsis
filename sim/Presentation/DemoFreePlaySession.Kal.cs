// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Messages;
using Periapsis.Sim.Resources;
using Periapsis.Sim.Robotics;
using Periapsis.Sim.World;
using Txt = Periapsis.Data.Localization.OwnText;

namespace Periapsis.Sim.Presentation;

/// <summary>What a KAL's window and the harness read (plan 459, robotics step 7): the play head, what it is doing and what is wrong with it.</summary>
/// <param name="Run">Stopped, playing or paused.</param>
/// <param name="PlayHead">Seconds from the program's start.</param>
/// <param name="Duration">The program's length, seconds.</param>
/// <param name="Mode">Once, loop or ping-pong.</param>
/// <param name="Speed">The play speed as a share of full (1 is 100 percent).</param>
/// <param name="Direction">+1 forward, -1 backward.</param>
/// <param name="Tracks">How many tracks the program has.</param>
/// <param name="Missing">How many of them name a part that is no longer on the vessel (they are skipped).</param>
/// <param name="NoPower">The vessel's charge ran out: the play head froze.</param>
/// <param name="EcPerSecond">The charge the KAL draws now.</param>
public readonly record struct KalInfo(KalRun Run, double PlayHead, double Duration, KalMode Mode, double Speed, int Direction, int Tracks, int Missing, bool NoPower, double EcPerSecond);

/// <summary>
/// plan 459, robotics step 7: the KAL controller in flight. A KAL part keeps a program (tracks of key frames, each driving one field of a servo, rotor or blade) and a play head in its record in <see cref="WorldVessel.ServoStates"/>
/// (<see cref="ServoState.Kal"/>), so the program rides through a save, a split and a dock like every servo record. Each step a playing KAL advances its play head (<see cref="KalPlayback"/>) and writes the interpolated values into
/// the driven fields as commands: the servos then follow by their own speed limits (<see cref="DemoFreePlaySession.StepServos"/> runs after this), so a program asking for more than a servo can do lags like any command. A blade's
/// deploy angle is written as the pitch of the rotor that carries it. A playing KAL draws its part's charge; with the pool empty the play head freezes. A track whose part is gone is skipped and said so once. Several KALs on
/// one field: the last in part order writes last, so it wins (documented, <c>[H]</c>). Only the controlled vessel's KALs run (as its servos do). Every rule is <c>[H]</c> (<see cref="KalConstants"/>); the saved form and the action ids are <c>[C]</c>.
/// </summary>
public sealed partial class DemoFreePlaySession
{
    /// <summary>plan 459: <c>TogglePlayAction</c>. The session's action ids are ours (<c>[H]</c>), as the servo actions'; the catalogue's keys are the install's.</summary>
    public const string ActionKalToggle = "KalToggle";

    /// <summary><c>ToggleLoopModeAction</c>.</summary>
    public const string ActionKalToggleLoopMode = "KalToggleLoopMode";

    /// <summary><c>ToggleDirectionAction</c>.</summary>
    public const string ActionKalToggleDirection = "KalToggleDirection";

    /// <summary><c>PlaySequenceAction</c>: play in the direction it last played.</summary>
    public const string ActionKalPlay = "KalPlay";

    /// <summary><c>StopSequenceAction</c>: stop and go back to the start <c>[H]</c>.</summary>
    public const string ActionKalStop = "KalStop";

    /// <summary><c>SequenceForwardAction</c>: forward, and play <c>[H]</c>.</summary>
    public const string ActionKalPlayForward = "KalPlayForward";

    /// <summary><c>SequenceReverseAction</c>.</summary>
    public const string ActionKalPlayReverse = "KalPlayReverse";

    public const string ActionKalLoopOnce = "KalLoopOnce";

    public const string ActionKalLoopRepeat = "KalLoopRepeat";

    public const string ActionKalLoopPingPong = "KalLoopPingPong";

    /// <summary><c>SequencePlaySpeedZeroAction</c>.</summary>
    public const string ActionKalSpeedZero = "KalSpeedZero";

    /// <summary><c>SequencePlaySpeedFullAction</c>.</summary>
    public const string ActionKalSpeedFull = "KalSpeedFull";

    /// <summary>plan 459: the head's request to open the KAL window (the session does nothing for it).</summary>
    public const string ActionKalOpenEditor = "KalOpenEditor";

    private readonly Dictionary<string, double> _kalAxisLast = new(StringComparer.Ordinal);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<KalProgram, string?> _kalAxisByProgram = new();

    /// <summary>The control axis a KAL's play head is bound to (plan 465), parsed once per program.</summary>
    private string? KalSequenceAxisOf(KalProgram program)
    {
        if (program.Extra is null)
            return null;
        if (!_kalAxisByProgram.TryGetValue(program, out var axis))
        {
            axis = KalAxisBinding.SequenceAxis(program.Extra);
            _kalAxisByProgram.Add(program, axis);
        }
        return axis;
    }

    private double _kalDrawRate;
    private readonly HashSet<string> _kalFrozen = new(StringComparer.Ordinal);
    private readonly HashSet<string> _kalChecked = new(StringComparer.Ordinal);
    private IReadOnlyList<CraftAssemblyPart>? _kalCheckedRoot;
    private Dictionary<string, ServoPart>? _kalTargets;
    private List<(string Id, string PartName)> _kalParts = new();
    private readonly Dictionary<string, (IReadOnlyList<CraftAssemblyPart> Root, KalProgram Program, int Missing)> _kalMissing = new(StringComparer.Ordinal);
    private Dictionary<string, (string RotorId, double RangeDegrees)>? _kalBlades;
    private IReadOnlyList<CraftAssemblyPart>? _kalTargetsRoot;

    /// <summary>EC per second the playing KALs drew over the last step.</summary>
    public double LastKalDrawRate => _kalDrawRate;

    private PartDefinition? DefinitionByName(string? partName)
    {
        if (_partCatalogueByName is null || partName is null)
            return null;
        return _partCatalogueByName.TryGetValue(partName, out var def) || _partCatalogueByName.TryGetValue(partName.Replace('.', '_'), out def) ? def : null;
    }

    /// <summary>True for a KAL controller part type.</summary>
    public bool IsKalPart(string? partName) => DefinitionByName(partName)?.Robotics?.Controller is not null;

    /// <summary>The KAL of a part of a vessel (a KAL with nothing programmed yet has an empty program), or null for a part that is not a KAL.</summary>
    public KalState? GetKalState(int vesselIndex, string partInstanceId)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count)
            return null;
        var entry = World.Vessels[vesselIndex];
        if (!TryFindPart(entry, partInstanceId, out var part) || !IsKalPart(part.PartName))
            return null;
        return entry.ServoStates is { } states && states.TryGetValue(partInstanceId, out var held) && held.Kal is { } kal ? kal : new KalState(KalProgram.Empty);
    }

    /// <summary>What a KAL's window shows, or null for a part that is not a KAL.</summary>
    public KalInfo? GetKalInfo(int vesselIndex, string partInstanceId)
    {
        if (GetKalState(vesselIndex, partInstanceId) is not { } kal)
            return null;
        var entry = World.Vessels[vesselIndex];
        TryFindPart(entry, partInstanceId, out var part);
        // The tracks that name a part no longer on the vessel: counted once per program and part set (the window reads this every frame).
        var missing = 0;
        if (kal.Program.Tracks.Count > 0 && entry.AssemblyParts is { } parts)
        {
            var root = PartListLineage.RootOf(parts);
            if (_kalMissing.TryGetValue(partInstanceId, out var cached) && ReferenceEquals(cached.Root, root) && ReferenceEquals(cached.Program, kal.Program))
                missing = cached.Missing;
            else
            {
                var ids = new HashSet<string>(parts.Select(p => p.PartInstanceId), StringComparer.Ordinal);
                missing = kal.Program.Missing(ids.Contains).Count;
                _kalMissing[partInstanceId] = (root, kal.Program, missing);
            }
        }
        var frozen = vesselIndex == PrimaryVesselIndex && _kalFrozen.Contains(partInstanceId);
        var rate = kal.Run == KalRun.Playing && !frozen ? KalEcRate(part.PartName) : 0.0;
        return new KalInfo(kal.Run, kal.PlayHead, kal.Program.Duration, kal.Program.Mode, kal.Program.Speed, kal.Direction, kal.Program.Tracks.Count, missing, frozen, rate);
    }

    /// <summary>The servos, rotors and rotor blades of a vessel a KAL track can drive, in part order, the titles of parts that share one told apart with a number.</summary>
    public IReadOnlyList<KalTargetPart> GetKalTargets(int vesselIndex)
    {
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts)
            return Array.Empty<KalTargetPart>();
        var blades = KalBladesFor(parts);
        var raw = new List<(string Id, string Title, RoboticServoSpec? Spec, double Range)>();
        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        string TitleOf(string partName)
        {
            if (!titles.TryGetValue(partName, out var title))
                titles[partName] = title = PartDefinitionByName(partName) is { } def ? PartDisplayName(def) : partName;
            return title;
        }
        foreach (var p in parts)
        {
            if (ServoParts.TryGet(p.PartName, out var servo) || ServoParts.TryGetRotor(p.PartName, out servo))
                raw.Add((p.PartInstanceId, TitleOf(p.PartName), servo.Spec, 0.0));
            else if (blades.TryGetValue(p.PartInstanceId, out var blade))
                raw.Add((p.PartInstanceId, TitleOf(p.PartName), null, blade.RangeDegrees));
        }
        var seen = new Dictionary<string, int>(StringComparer.Ordinal);
        var list = new List<KalTargetPart>(raw.Count);
        foreach (var (id, title, spec, range) in raw)
        {
            var total = raw.Count(r => r.Title == title);
            seen[title] = seen.TryGetValue(title, out var n) ? n + 1 : 1;
            list.Add(new KalTargetPart(id, total > 1 ? title + " " + seen[title].ToString(CultureInfo.InvariantCulture) : title, spec, range));
        }
        return list;
    }

    /// <summary>The value a field of a servo, rotor or blade has now (what a new KAL track starts at), or 0 for a part that is none of them.</summary>
    public double KalFieldValue(int vesselIndex, string partInstanceId, KalField field)
    {
        if (TryGetServoState(vesselIndex, partInstanceId, out var state, out var part))
            return KalFields.CurrentValue(field, part.Spec, state.Settings);
        if (vesselIndex < 0 || vesselIndex >= World.Vessels.Count || World.Vessels[vesselIndex].AssemblyParts is not { } parts
            || !KalBladesFor(parts).TryGetValue(partInstanceId, out var blade) || !TryGetServoState(vesselIndex, blade.RotorId, out var rotorState, out var rotor))
            return 0.0;
        return KalFields.CurrentValue(field, rotor.Spec, rotorState.Settings, blade.RangeDegrees);
    }

    private double KalEcRate(string partName) => DefinitionByName(partName)?.Robotics?.Controller?.ElectricChargeRate ?? 0.0;

    private static string KalModeWord(KalMode mode) => mode switch
    {
        KalMode.Loop => Txt.Get("#PERI_kal_m_repeat"),
        KalMode.PingPong => Txt.Get("#PERI_kal_m_ping_pong"),
        _ => Txt.Get("#PERI_kal_m_once"),
    };

    /// <summary>The KAL line of a part window: "KAL: playing 3.2 of 10.0 s (repeat, 100 %), 4 tracks, 0.10 EC/s".</summary>
    public static string KalLineText(KalInfo info)
    {
        var ci = CultureInfo.InvariantCulture;
        var mode = KalModeWord(info.Mode);
        var state = info.NoPower ? Txt.Get("#PERI_kal_frozen")
            : info.Run switch { KalRun.Playing => info.Direction < 0 ? Txt.Get("#PERI_kal_playing_in_reverse") : Txt.Get("#PERI_kal_playing"), KalRun.Paused => Txt.Get("#PERI_kal_paused"), _ => Txt.Get("#PERI_kal_stopped") };
        var line = Txt.Get("#PERI_kal_line", state, info.PlayHead.ToString("0.0", ci), info.Duration.ToString("0.0", ci), mode, (info.Speed * 100.0).ToString("0", ci), info.Tracks.ToString(ci));
        if (info.Missing > 0)
            line += Txt.Get("#PERI_kal_line_skipped", info.Missing.ToString(ci));
        if (info.EcPerSecond > 0)
            line += Txt.Get("#PERI_line_ec", info.EcPerSecond.ToString("0.00", ci));
        return line;
    }

    /// <summary>Change a KAL's state (program, play head, run). Returns null on success, else why not.</summary>
    public string? ChangeKalState(int vesselIndex, string partInstanceId, Func<KalState, KalState> change)
    {
        Guard.ThrowIfNull(change);
        if (GetKalState(vesselIndex, partInstanceId) is not { } kal)
            return Txt.Get("#PERI_l4_not_kal");
        var entry = World.Vessels[vesselIndex];
        var next = change(kal);
        var held = entry.ServoStates is { } existing && existing.TryGetValue(partInstanceId, out var value) ? value : new ServoState(new RoboticSettings(), 0.0);
        var map = entry.ServoStates is { } current
            ? new Dictionary<string, ServoState>(current, StringComparer.Ordinal)
            : new Dictionary<string, ServoState>(StringComparer.Ordinal);
        map[partInstanceId] = held with { Kal = next };
        World.SetServoStates(vesselIndex, map);
        return null;
    }

    /// <summary>Replace a KAL's program (the play head stays where it was, kept inside the new program). Returns null on success, else why not.</summary>
    public string? SetKalProgram(int vesselIndex, string partInstanceId, KalProgram program)
    {
        Guard.ThrowIfNull(program);
        _kalChecked.Remove(partInstanceId);
        return ChangeKalState(vesselIndex, partInstanceId, s => s with { Program = program, PlayHead = System.Math.Clamp(s.PlayHead, 0.0, program.Duration) });
    }

    private static bool IsKalActionId(string actionId) =>
        actionId is ActionKalToggle or ActionKalToggleLoopMode or ActionKalToggleDirection or ActionKalPlay or ActionKalStop or ActionKalPlayForward or ActionKalPlayReverse
            or ActionKalLoopOnce or ActionKalLoopRepeat or ActionKalLoopPingPong or ActionKalSpeedZero or ActionKalSpeedFull or ActionKalOpenEditor;

    private string? ExecuteKalAction(int vesselIndex, string partInstanceId, string actionId)
    {
        if (GetKalState(vesselIndex, partInstanceId) is null)
            return Txt.Get("#PERI_l4_not_kal");
        Func<KalState, KalState>? change = actionId switch
        {
            ActionKalToggle => KalPlayback.Toggle,
            ActionKalToggleLoopMode => KalPlayback.ToggleMode,
            ActionKalToggleDirection => KalPlayback.ToggleDirection,
            ActionKalPlay => s => KalPlayback.Play(s, s.Direction),
            ActionKalStop => KalPlayback.Stop,
            ActionKalPlayForward => s => KalPlayback.Play(s, +1),
            ActionKalPlayReverse => s => KalPlayback.Play(s, -1),
            ActionKalLoopOnce => s => s with { Program = s.Program.WithMode(KalMode.Once) },
            ActionKalLoopRepeat => s => s with { Program = s.Program.WithMode(KalMode.Loop) },
            ActionKalLoopPingPong => s => s with { Program = s.Program.WithMode(KalMode.PingPong) },
            ActionKalSpeedZero => s => s with { Program = s.Program.WithSpeed(KalConstants.MinPlaySpeed) },
            ActionKalSpeedFull => s => s with { Program = s.Program.WithSpeed(KalConstants.MaxPlaySpeed) },
            _ => null,
        };
        if (actionId == ActionKalOpenEditor)
            return null;
        return change is null ? Txt.Get("#PERI_l4_unknown_kal_action", actionId) : ChangeKalState(vesselIndex, partInstanceId, change);
    }

    private void AddKalActions(List<PartAction> actions, int vesselIndex, string partInstanceId, string partName, bool isControlled)
    {
        if (!IsKalPart(partName) || GetKalState(vesselIndex, partInstanceId) is not { } kal)
            return;
        string? reason = isControlled ? null : ActionText.NotControlled;
        var playing = kal.Run == KalRun.Playing;
        actions.Add(new PartAction(ActionKalToggle, playing ? Txt.Get("#PERI_kal_pause") : kal.Run == KalRun.Paused ? Txt.Get("#PERI_act_kal_resume") : Txt.Get("#PERI_kal_play"), isControlled, reason));
        actions.Add(new PartAction(ActionKalPlayForward, Txt.Get("#PERI_act_kal_play_forward"), isControlled, reason));
        actions.Add(new PartAction(ActionKalPlayReverse, Txt.Get("#PERI_act_kal_play_reverse"), isControlled, reason));
        var canStop = kal.Run != KalRun.Stopped || kal.PlayHead > 0.0;
        actions.Add(new PartAction(ActionKalStop, Txt.Get("#PERI_kal_stop"), isControlled && canStop, reason ?? (canStop ? null : Txt.Get("#PERI_act_kal_already_stopped"))));
        actions.Add(new PartAction(ActionKalToggleLoopMode, Txt.Get("#PERI_act_kal_loop", KalModeWord(kal.Program.Mode)), isControlled, reason));
        actions.Add(new PartAction(ActionKalOpenEditor, Txt.Get("#PERI_act_kal_open_editor"), true, null));
    }

    private Dictionary<string, ServoPart> KalTargetsFor(IReadOnlyList<CraftAssemblyPart> parts)
    {
        var root = PartListLineage.RootOf(parts);
        if (_kalTargets is not null && ReferenceEquals(_kalTargetsRoot, root))
            return _kalTargets;
        var map = new Dictionary<string, ServoPart>(StringComparer.Ordinal);
        var kals = new List<(string Id, string PartName)>();
        foreach (var p in parts)
        {
            if (ServoParts.TryGet(p.PartName, out var servo) || ServoParts.TryGetRotor(p.PartName, out servo))
                map[p.PartInstanceId] = servo;
            else if (IsKalPart(p.PartName))
                kals.Add((p.PartInstanceId, p.PartName));
        }
        _kalTargets = map;
        _kalParts = kals;
        _kalTargetsRoot = root;
        _kalBlades = null;
        return map;
    }

    /// <summary>The blades each rotor of the vessel carries, by blade part id: the rotor's id and the blade's control range in degrees (the rotor's pitch is a deploy angle as a share of it, <c>[H]</c>).</summary>
    private Dictionary<string, (string RotorId, double RangeDegrees)> KalBladesFor(IReadOnlyList<CraftAssemblyPart> parts)
    {
        KalTargetsFor(parts);
        if (_kalBlades is not null)
            return _kalBlades;
        var map = new Dictionary<string, (string, double)>(StringComparer.Ordinal);
        if (ServoParts.HasRotors && _liftingSurfacesByPartName is not null)
        {
            var rig = RotorRigFor(parts);
            foreach (var link in rig.Links)
            {
                foreach (var m in link.Moving)
                {
                    if (_liftingSurfacesByPartName.TryGetValue(parts[m].PartName, out var entry) && entry.DisplaceVelocity)
                        map[parts[m].PartInstanceId] = (link.ServoId, entry.ControlRangeDegrees ?? 0.0);
                }
            }
        }
        _kalBlades = map;
        return map;
    }

    private void WarnMissingKalTracks(IReadOnlyList<CraftAssemblyPart> parts, string kalId, KalState kal)
    {
        var root = PartListLineage.RootOf(parts);
        if (!ReferenceEquals(_kalCheckedRoot, root))
        {
            _kalChecked.Clear();
            _kalCheckedRoot = root;
        }
        if (!_kalChecked.Add(kalId))
            return;
        var ids = new HashSet<string>(parts.Select(p => p.PartInstanceId), StringComparer.Ordinal);
        var missing = kal.Program.Missing(ids.Contains);
        if (missing.Count > 0)
            PostMessage(MessageCategory.Vessel, MessageSeverity.Warning, Txt.Get("#PERI_kal_skipped_title"), Txt.Get("#PERI_kal_skipped_text", missing.Count.ToString(CultureInfo.InvariantCulture)));
    }

    /// <summary>
    /// A playing KAL advances its play head by <paramref name="seconds"/> of simulated time (the step times the warp rate) and writes the program's values at the new play head into the driven servos' and rotors' settings; a
    /// stopped or paused one with a hand-moved play head writes once. Runs before <see cref="StepServos"/>, which then moves the joints toward what was written.
    /// </summary>
    private void StepKals(double seconds)
    {
        _kalDrawRate = 0.0;
        if (_kalFrozen.Count > 0)
            _kalFrozen.Clear();
        if (seconds <= 0 || World.Vessels.Count <= PrimaryVesselIndex)
            return;
        var entry = World.Vessels[PrimaryVesselIndex];
        if (entry.ServoStates is not { Count: > 0 } states || entry.AssemblyParts is not { Count: > 0 } parts)
            return;
        // The KALs of the part list, in part order (cached with the targets while the part set stands): a craft with none costs nothing here.
        KalTargetsFor(parts);
        if (_kalParts.Count == 0)
            return;
        Dictionary<string, ServoState>? changed = null;
        double? pool = null;
        var poolRead = false;
        foreach (var (kalId, kalPartName) in _kalParts)
        {
            if (!states.TryGetValue(kalId, out var held) || held.Kal is not { } kal)
                continue;
            WarnMissingKalTracks(parts, kalId, kal);
            // plan 465: a play head bound to a control axis (the throttle of the stock helicopter) follows the axis while the KAL is not playing on its own.
            if (kal.Run != KalRun.Playing && KalSequenceAxisOf(kal.Program) is { } axisName && KalAxisBinding.AxisValue(axisName, _controls) is { } axisValue)
            {
                var position = System.Math.Clamp(KalAxisBinding.PositionFor(axisName, axisValue, kal.Program.Length), 0.0, kal.Program.Duration);
                // Only when the axis has moved (or at the first step): a program the player played by hand stands where it ended until the axis is touched.
                var seen = _kalAxisLast.TryGetValue(kalId, out var last);
                if (!seen || System.Math.Abs(position - last) > 1e-9)
                {
                    _kalAxisLast[kalId] = position;
                    if (!seen || System.Math.Abs(position - kal.PlayHead) > 1e-9)
                        kal = kal with { PlayHead = position, WriteDue = true };
                }
            }
            if (kal.Run != KalRun.Playing && !kal.WriteDue)
                continue;
            if (kal.Run == KalRun.Playing)
            {
                if (!poolRead)
                {
                    pool = ServoPoolFraction(entry);
                    poolRead = true;
                }
                // With the pool empty the play head freezes (and the KAL draws nothing).
                if (pool is { } fraction && fraction <= ElectricalSystem.Epsilon)
                {
                    _kalFrozen.Add(kalId);
                    continue;
                }
                _kalDrawRate += KalEcRate(kalPartName);
            }
            var (next, write) = KalPlayback.Advance(kal, seconds);
            if (write)
            {
                var targets = KalTargetsFor(parts);
                foreach (var value in KalPlayback.ValuesAt(next.Program, next.PlayHead))
                {
                    var targetId = value.PartId;
                    var bladeRange = 0.0;
                    if (!targets.TryGetValue(targetId, out var target))
                    {
                        // A blade's deploy angle is the pitch of the rotor that carries it.
                        if (value.Field != KalField.DeployAngle || !KalBladesFor(parts).TryGetValue(targetId, out var blade) || !targets.TryGetValue(blade.RotorId, out target))
                            continue;
                        targetId = blade.RotorId;
                        bladeRange = blade.RangeDegrees;
                    }
                    var current = changed is not null && changed.TryGetValue(targetId, out var c) ? c
                        : states.TryGetValue(targetId, out var s) ? s : ServoMotion.Initial(target.Spec, null);
                    var settings = KalPlayback.Apply(target.Spec, current.Settings, value.Field, value.Value, bladeRange);
                    if (settings != current.Settings || !states.ContainsKey(targetId))
                        (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[targetId] = current with { Settings = settings };
                }
            }
            if (next != kal)
                (changed ??= new Dictionary<string, ServoState>(states, StringComparer.Ordinal))[kalId] = held with { Kal = next };
        }
        if (changed is not null)
            World.SetServoStates(PrimaryVesselIndex, changed);
    }
}
