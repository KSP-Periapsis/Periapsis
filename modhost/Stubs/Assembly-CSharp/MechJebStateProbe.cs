// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;

namespace Periapsis.ModHost.Native.Engine;

/// <summary>
/// Plan 1945 (diagnostic, <c>PERIAPSIS_MJ_DIAG=1</c>): the state a MechJeb module reads, taken just before the host dispatches a call into it (the
/// part's <c>OnGUI</c> pass and the part's <c>OnFixedUpdate</c>/<c>OnUpdate</c>). It records the module's part, the part's vessel, the vessel's main body and
/// that body's atmosphere flag, the vessel's part count and any null entries in its part list, and logs one line when one of them is null. Read only;
/// it changes no state and runs for MechJeb modules (namespaces <c>MuMech</c> and <c>MechJebLib</c>) only.
/// Plan 1950: every dispatched core is remembered (weakly), and <see cref="Describe"/> reads the stage stats and simulation state of each of them, with
/// the thread that made the last dispatch, so a fault in one core's stats is not judged by another core's state.
/// </summary>
public static class MechJebStateProbe
{
    internal static readonly bool Enabled = Environment.GetEnvironmentVariable("PERIAPSIS_MJ_DIAG") == "1";

    private const int LogLimit = 300;
    private static int _logged;

    /// <summary>Calls seen and the cases with a null, by kind (for the run's summary line).</summary>
    internal static int Calls, NullPart, NullVessel, NullBody, NullEntries;

    /// <summary>The last MechJeb module dispatched to (read by <see cref="Describe"/> when a MechJeb frame faults).</summary>
    private static PartModule _last;

    /// <summary>Plan 1950: the managed thread id of the last dispatch, and of the first (the main thread's, in a flight).</summary>
    internal static int LastThread = -1, FirstThread = -1;

    /// <summary>Plan 1950: every MechJeb core dispatched to, weakly, in the order first seen (capped).</summary>
    private static readonly List<WeakReference<object>> Cores = new();
    private const int CoreLimit = 64;

    private const System.Reflection.BindingFlags Any =
        System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;

    private static void Remember(object core)
    {
        foreach (var w in Cores)
            if (w.TryGetTarget(out var c) && ReferenceEquals(c, core))
                return;
        if (Cores.Count < CoreLimit)
        {
            Cores.Add(new WeakReference<object>(core));
            NoteFirstDispatch(core);
        }
    }

    /// <summary>Plan 1961: the parts the provider lists (vessel key, part id, part), set by the native provider when the diagnostic is on.</summary>
    public static Func<IReadOnlyList<(string Vessel, string PartId, Part Part)>> FlightPartsSource;

    /// <summary>Plan 1961: where each part that carries a MechJeb core was made (the call stack at its construction), weakly.</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Part, string> Origins = new();

    /// <summary>Plan 1961 (diagnostic): whether the probe is on (a caller checks it before it builds the arguments of <see cref="NoteOrigin"/>).</summary>
    public static bool On => Enabled;

    /// <summary>Plan 1961 (diagnostic): notes where a part was made, with the first frames of its construction stack.</summary>
    public static void NoteOrigin(Part part, string made)
    {
        if (!Enabled || part is null)
            return;
        var frames = new System.Diagnostics.StackTrace(1, false).GetFrames() ?? Array.Empty<System.Diagnostics.StackFrame>();
        var text = made + ": " + string.Join(" < ", frames.Take(14).Select(f => f.GetMethod() is { } m ? (m.DeclaringType?.Name ?? "?") + "." + m.Name : "?"));
        Origins.AddOrUpdate(part, text);
    }

    /// <summary>Plan 1961 (diagnostic): one line when a core is first dispatched to: whether its part is among the provider's flight parts, and where it was made.</summary>
    /// <summary>Plan 2002 (diagnostic, changes nothing): a part a removal has just taken away, its object and its modules' liveness.</summary>
    public static void NoteRemoved(Part part)
    {
        if (!Enabled || part is null)
            return;
        var total = 0;
        var live = 0;
        var mechJeb = 0;
        var mechJebLive = 0;
        foreach (var m in part.Modules)
        {
            total++;
            var isLive = m != null;
            if (isLive)
                live++;
            if (m is not null && (m.GetType().Namespace ?? "").StartsWith("MuMech", StringComparison.Ordinal))
            {
                mechJeb++;
                if (isLive)
                    mechJebLive++;
            }
        }
        EngineRuntime.Current?.LogSink?.Invoke(LogKind.Info,
            $"[2002] removed part #{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(part)} {part.partInfo?.name ?? part.name}: object destroyed {part.gameObject == null}, " +
            $"modules {total} (live {live}), MechJeb cores {mechJeb} (live {mechJebLive})");
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PartModule, object> ForeignSeen = new();

    /// <summary>
    /// Plan 2002 (diagnostic, changes nothing): a module called by a part other than its own <c>module.part</c>, logged once per module. A module whose
    /// part is not in the flight but which the flight's part calls is the census's "unlisted core" (its OnFixedUpdate runs on the owner's ACTIVE state).
    /// </summary>
    public static void NoteForeign(Part owner, PartModule module, string site)
    {
        if (!Enabled || owner is null || module is null || ReferenceEquals(module.part, owner))
            return;
        if (ForeignSeen.TryGetValue(module, out _))
            return;
        ForeignSeen.Add(module, new object());
        var own = module.part;
        var ownListed = FlightPartsSource is null ? "listing unknown" : FlightPartsSource().Any(e => ReferenceEquals(e.Part, own)) ? "listed" : "NOT listed";
        var callerListed = FlightPartsSource is null ? "listing unknown" : FlightPartsSource().Any(e => ReferenceEquals(e.Part, owner)) ? "listed" : "NOT listed";
        EngineRuntime.Current?.LogSink?.Invoke(LogKind.Info,
            $"[2002] foreign module {module.GetType().Name} called by {site} on part {owner.partInfo?.name ?? owner.name} flightID {owner.flightID} state {owner.State} ({callerListed}); " +
            $"the module's own part {own?.partInfo?.name ?? own?.name ?? "NULL"} flightID {own?.flightID} state {own?.State} ({ownListed}), vessel {(own?.vessel is null ? "NULL" : "set")}");
    }

    private static void NoteFirstDispatch(object core)
    {
        if (!Enabled || core is not PartModule module)
            return;
        var part = module.part;
        var listed = FlightPartsSource is null ? "listing unknown"
            : FlightPartsSource().Any(e => ReferenceEquals(e.Part, part)) ? "listed" : "NOT listed";
        var origin = part is null ? "no part" : Origins.TryGetValue(part, out var o) ? o : "origin not noted";
        EngineRuntime.Current?.LogSink?.Invoke(LogKind.Info,
            $"[1961] core {Cores.Count} #{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(core)} (destroyed {module == null}) first dispatched on thread {Environment.CurrentManagedThreadId}: part #{(part is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(part))} {part?.partInfo?.name ?? part?.name ?? "NULL"}, " +
            $"flightID {part?.flightID}, {listed} among the provider's flight parts, object active {part?.gameObject?.activeInHierarchy}, state {part?.State}, " +
            $"vessel {(part?.vessel is null ? "NULL" : "set")}; made by {origin}");
    }

    /// <summary>
    /// Plan 1945/1950: the state at the last MechJeb dispatch and of every core seen: the core's <c>VesselState</c>, the stage stats' two managers and
    /// each manager's <c>_vessel</c>, the job's <c>_task</c>, and the threads. Never throws (it runs inside a fault).
    /// </summary>
    public static string Describe()
    {
        try
        {
            return DescribeDispatch() + "; census: " + Census() + "; cores: " + CoreCensus();
        }
        catch (Exception e)
        {
            return "Describe failed: " + e.GetType().Name;
        }
    }

    /// <summary>Plan 2002: "null" for no object, "destroyed" for an object Unity's null test calls null, else "live".</summary>
    private static string Liveness(object o)
    {
        if (o is null)
            return "null";
        return o is UnityEngine.Object u && u == null ? "destroyed" : "live";
    }

    /// <summary>Plan 1950: the dispatched cores and the last dispatch (the part of <see cref="Describe"/> before the census).</summary>
    private static string DescribeDispatch()
    {
        try
        {
            var planetarium = Planetarium.fetch == null ? "NULL" : "set";
            var threads = $"dispatch thread {LastThread} (first {FirstThread}), faulting thread {Environment.CurrentManagedThreadId}";
            if (_last is null)
                return $"no MechJeb dispatch seen; Planetarium.fetch {planetarium}; {threads}";
            var core = CoreOf(_last);
            var vesselState = core?.GetType().GetField("VesselState", Any)?.GetValue(core);
            var others = new List<string>();
            foreach (var w in Cores)
                if (w.TryGetTarget(out var c) && !ReferenceEquals(c, core))
                    others.Add(Stats(c));
            // Plan 2002: the dispatching module, its core, vessel, main body and part transform, and whether each is destroyed (Unity's null: a destroyed
            // object compares equal to null, so a reference to one reads as null through `== null` but still holds the object).
            var vessel = _last.part?.vessel;
            var dispatched = $"[2002] dispatched {_last.GetType().Name} #{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_last)} {Liveness(_last)}, " +
                $"core #{(core is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(core))} {Liveness(core)}, " +
                $"part #{(_last.part is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(_last.part))} {Liveness(_last.part)} " +
                $"(part transform {Liveness(_last.part?.transform)}), vessel #{(vessel is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(vessel))} {Liveness(vessel)}, " +
                $"main body {Liveness(vessel?.mainBody)}";
            return dispatched + "; " + $"last dispatch {_last.GetType().Name} (core {(core is null ? "NULL" : "set")}, core.VesselState {(vesselState is null ? "NULL" : "set")}, " +
                $"part {(_last.part is null ? "NULL" : "set")}), Planetarium.fetch {planetarium}; {threads}; last core: {(core is null ? "none" : Stats(core))}; " +
                $"{Cores.Count} core(s) seen, others: [{string.Join(" | ", others)}]";
        }
        catch (Exception e)
        {
            return "Describe failed: " + e.GetType().Name;
        }
    }

    /// <summary>
    /// Plan 1955: every <c>MechJebModuleStageStats</c> the flight vessels and the editor ship hold, dispatched or not: whether it is a dispatched core's,
    /// its core and that core's <c>VesselState</c>, and each of its two managers with the manager's <c>_vessel</c>. The rows with a null field come first
    /// (at most <see cref="CensusRows"/>), so a fault is matched to the instance whose field it reads. Read only; never throws.
    /// </summary>
    internal const int CensusRows = 8;

    /// <summary>Plan 1955: the provider's flight modules of a class (set by the native provider when the diagnostic is on; the stand-in assembly cannot name it).</summary>
    public static Func<string, IReadOnlyList<(string Vessel, object Module)>> FlightModulesSource;

    /// <summary>
    /// Plan 1965: every core dispatched in this process (weak), with the state of its part at the fault: whether the part is
    /// listed among the provider's live flight parts, its state (ACTIVE or not) and its vessel. A core whose part is not listed,
    /// not ACTIVE, or has no vessel is "bad" and comes first (at most <see cref="CensusRows"/> rows). Read only; never throws.
    /// </summary>
    internal static string CoreCensus()
    {
        try
        {
            var live = new HashSet<object>(ReferenceEqualityComparer.Instance);
            if (FlightPartsSource is not null)
                foreach (var entry in FlightPartsSource())
                    if (entry.Part is not null)
                        live.Add(entry.Part);
            var bad = new List<string>();
            var good = new List<string>();
            foreach (var w in Cores)
            {
                if (!w.TryGetTarget(out var core))
                    continue;
                var module = core as PartModule;
                var part = module?.part;
                var vessel = part?.vessel;
                var listed = part is not null && live.Contains(part);
                var active = part is not null && part.State == PartStates.ACTIVE;
                var vesselState = core.GetType().GetField("VesselState", Any)?.GetValue(core);
                var row = $"core #{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(core)}: part {(part is null ? "NULL" : part.name)}" +
                    $" #{(part is null ? 0 : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(part))}, state {(part is null ? "n/a" : part.State.ToString())}, " +
                    $"listed {listed}, vessel {(vessel is null ? "NULL" : "#" + System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(vessel) + " body " + (vessel.mainBody is null ? "NULL" : "set"))}, " +
                    $"VesselState {(vesselState is null ? "NULL" : "set")}, {Stats(core)}";
                if (part is null || vessel is null || !listed || !active)
                    bad.Add(row);
                else
                    good.Add(row);
            }
            return $"{Cores.Count} dispatched core(s), {bad.Count} bad" +
                (bad.Count > 0 ? ": " + string.Join(" || ", bad.Take(CensusRows)) : string.Empty) +
                (good.Count > 0 ? "; good: " + string.Join(" || ", good.Take(2)) : string.Empty);
        }
        catch (Exception e)
        {
            return "core census failed: " + e.GetType().Name + " " + e.Message;
        }
    }

    internal static string Census()
    {
        try
        {
            var rows = new List<string>();
            var bad = new List<string>();
            var total = 0;
            var dispatched = 0;
            var flightVessels = 0;
            // The provider's flight parts hold the stand-in parts with the mod modules (FlightGlobals.Vessels' parts carry none of them).
            // The stage stats are a submodule of the core (a ComputerModule, not a PartModule), so the walk reads each core's stats field.
            if (FlightModulesSource is not null)
                foreach (var (vessel, module) in FlightModulesSource("MechJebCore"))
                {
                    if (Submodule(module, "MechJebModuleStageStats") is not { } stats)
                        continue;
                    flightVessels++;
                    total++;
                    Row(stats, "flight " + vessel, rows, bad, ref dispatched);
                }
            var ship = EditorLogic.fetch?.ship?.parts;
            var editor = 0;
            if (ship is not null)
                foreach (var part in ship)
                    if (part is not null)
                        editor += Scan(part, "editor", rows, bad, ref dispatched);
            total += editor;
            var shown = string.Join(" || ", bad.Take(CensusRows));
            return $"{total} stage stats ({editor} in the editor, {total - editor} in {flightVessels} flight vessel(s)), {dispatched} dispatched, " +
                $"{bad.Count} with a null field{(bad.Count > 0 ? ": " + shown : string.Empty)}";
        }
        catch (Exception e)
        {
            return "census failed: " + e.GetType().Name;
        }
    }

    /// <summary>Scans one part's modules for stage stats, adds a row per stats module (and the bad ones), returns how many it found.</summary>
    private static int Scan(Part part, string place, List<string> rows, List<string> bad, ref int dispatched)
    {
        var found = 0;
        foreach (var module in part.Modules.Cast<PartModule>())
        {
            if (module is null || module.GetType().Name != "MechJebCore" || Submodule(module, "MechJebModuleStageStats") is not { } stats)
                continue;
            found++;
            Row(stats, place + " part " + (part.partInfo?.name ?? part.name), rows, bad, ref dispatched);
        }
        return found;
    }

    /// <summary>One stage stats module's census row; a row with a null field goes to <paramref name="bad"/>.</summary>
    private static void Row(object module, string place, List<string> rows, List<string> bad, ref int dispatched)
    {
        {
            var core = Field(module, "Core");
            var isDispatched = false;
            if (core is not null)
                foreach (var w in Cores)
                    if (w.TryGetTarget(out var c) && ReferenceEquals(c, core))
                        isDispatched = true;
            if (isDispatched)
                dispatched++;
            var vesselState = core is null ? null : core.GetType().GetField("VesselState", Any)?.GetValue(core);
            var vac = Field(module, "_vesselManagerVac");
            var atmo = Field(module, "_vesselManagerAtmo");
            var row = $"{place} stats #{System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(module)}: " +
                $"{(isDispatched ? "dispatched" : "not dispatched")}, core {(core is null ? "NULL" : "set")}, VesselState {(vesselState is null ? "NULL" : "set")}, " +
                $"vac {Manager(vac)}, atmo {Manager(atmo)}";
            rows.Add(row);
            var managerNull = vac is null || atmo is null || Field(vac, "_vessel") is null || Field(atmo, "_vessel") is null;
            if (core is null || vesselState is null || managerNull)
                bad.Add(row);
        }
    }

    private static object CoreOf(PartModule module) =>
        module.GetType().GetField("Core", Any)?.GetValue(module) ?? (module.GetType().Name == "MechJebCore" ? module : null);

    /// <summary>One core's stage stats, as text.</summary>
    private static string Stats(object core)
    {
        var stats = Submodule(core, "MechJebModuleStageStats");
        if (stats is null)
            return "no stage stats";
        return $"vac {Manager(Field(stats, "_vesselManagerVac"))}, atmo {Manager(Field(stats, "_vesselManagerAtmo"))}";
    }

    private static string Manager(object manager)
    {
        if (manager is null)
            return "NULL";
        var vessel = Field(manager, "_vessel");
        var fuel = Field(manager, "FuelFlowSimulation");
        var task = fuel is null ? null : FieldUp(fuel, "_task");
        return $"(_vessel {(vessel is null ? "NULL" : "set")}, FFS {(fuel is null ? "NULL" : "set")}, _task {(fuel is null ? "n/a" : task is null ? "null" : "set")})";
    }

    private static object FieldUp(object owner, string name)
    {
        for (var t = owner.GetType(); t != null; t = t.BaseType)
        {
            var f = t.GetField(name, Any | System.Reflection.BindingFlags.DeclaredOnly);
            if (f is not null)
                return f.GetValue(owner);
        }
        return null;
    }

    private static object Submodule(object owner, string typeName)
    {
        foreach (var f in owner.GetType().GetFields(Any))
        {
            var value = f.GetValue(owner);
            if (value is not null && value.GetType().Name == typeName)
                return value;
        }
        return null;
    }

    private static object Field(object owner, string name) => owner.GetType().GetField(name, Any)?.GetValue(owner);

    /// <summary>Plan 2002 (diagnostic): the fuel-flow jobs seen running at a dispatch and not yet seen finished.</summary>
    private static readonly HashSet<object> JobsRunning = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Plan 2002 (PERIAPSIS_MJ_DIAG=1, diagnostic): a stage stats module's fuel-flow job, seen at a dispatch. A job logs "running" when a dispatch
    /// first finds its task, and "finished" at the next dispatch that finds it done (with ResultReady). A job that starts and finishes between two
    /// dispatches logs nothing, so its run time is bounded by the dispatch interval. Never throws.
    /// </summary>
    private static void NoteJobs(PartModule module)
    {
        try
        {
            if (module.GetType().Name != "MechJebModuleStageStats")
                return;
            foreach (var name in new[] { "_vesselManagerVac", "_vesselManagerAtmo" })
            {
                var manager = Field(module, name);
                var job = manager is null ? null : Field(manager, "FuelFlowSimulation");
                if (job is null)
                    continue;
                var label = name.Contains("Vac", StringComparison.Ordinal) ? "vac" : "atmo";
                var task = Field(job, "_task");
                var ready = Field(job, "ResultReady");
                string text = null;
                if (task is not null && JobsRunning.Add(job))
                    text = $"[2002] {label} fuel-flow job seen running at a dispatch (ResultReady {ready})";
                else if (task is null && JobsRunning.Remove(job))
                    text = $"[2002] {label} fuel-flow job seen finished at the next dispatch (ResultReady {ready})";
                if (text is not null)
                    EngineRuntime.Current?.LogSink?.Invoke(LogKind.Info, text);
            }
        }
        catch (Exception)
        {
        }
    }

    public static void Before(object behaviour, string site)
    {
        if (!Enabled || behaviour is not PartModule module)
            return;
        NoteJobs(module);
        var type = module.GetType();
        var ns = type.Namespace;
        if (ns is null || !(ns.StartsWith("MuMech", StringComparison.Ordinal) || ns.StartsWith("MechJebLib", StringComparison.Ordinal)))
            return;
        _last = module;
        LastThread = Environment.CurrentManagedThreadId;
        if (FirstThread < 0)
            FirstThread = LastThread;
        var core = CoreOf(module);
        if (core is not null)
            Remember(core);
        Calls++;
        var part = module.part;
        var vessel = part?.vessel;
        var body = vessel?.mainBody;
        var count = 0;
        var entries = 0;
        if (vessel is not null)
        {
            count = vessel.parts.Count;
            foreach (var p in vessel.parts)
                if (p is null)
                    entries++;
        }
        var nullPart = part is null;
        var nullVessel = vessel is null;
        var nullBody = body is null;
        if (nullPart) NullPart++;
        if (nullVessel) NullVessel++;
        if (nullBody) NullBody++;
        if (entries > 0) NullEntries++;
        if (!(nullPart || nullVessel || nullBody || entries > 0) || _logged >= LogLimit)
            return;
        _logged++;
        var atmosphere = body is null ? "n/a" : body.atmosphere.ToString();
        EngineRuntime.Current?.LogSink?.Invoke(LogKind.Info,
            $"[1945] MechJeb state before {site} of {ns}.{type.Name}: part {(nullPart ? "NULL" : "set")}, vessel {(nullVessel ? "NULL" : "set")}, " +
            $"mainBody {(nullBody ? "NULL" : "set")}, atmosphere {atmosphere}, vessel.parts {count}, null part entries {entries}, " +
            $"module enabled {module.enabled}, part state {part?.State}");
    }
}
