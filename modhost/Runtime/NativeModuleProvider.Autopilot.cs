// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1680: a mod's autopilot. The original builds the controlled vessel's control state from the pilot's input each physics frame, then hands it to the
/// vessel's autopilot callbacks and its fly-by-wire chain, which may change it, and the parts act on the result [P: the modder API's documented order].
/// After the world's tick the layer does the same on a copy of the pilot's controls and keeps the result for the session when a callback changed it.
/// </summary>
public sealed partial class NativeModuleProvider
{
    private readonly Dictionary<string, ExternalAutopilotCommand> _autopilot = new(StringComparer.Ordinal);

    /// <summary>How many fly-by-wire passes changed the pilot's controls since the provider started (for checks).</summary>
    public int AutopilotPasses { get; private set; }

    /// <summary>How many steps ran a fly-by-wire chain at all (a callback registered), changed or not.</summary>
    public int FlyByWireRuns { get; private set; }

    /// <inheritdoc />
    public ExternalAutopilotCommand? AutopilotCommand(string vesselKey) => _autopilot.TryGetValue(vesselKey, out var a) ? a : null;

    /// <summary>Plan 1872 (diagnostics): the fly-by-wire result of the last pass per vessel, changed or not (the commanded throttle is in it).</summary>
    private readonly Dictionary<string, ExternalAutopilotCommand> _requests = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public ExternalAutopilotCommand? AutopilotRequest(string vesselKey) => _requests.TryGetValue(vesselKey, out var r) ? r : null;

    /// <summary>Plan 1683: stage requests a mod made that the session has not taken yet (plan 1686: a count, each one stage).</summary>
    private int _stagesPending;

    /// <summary>
    /// Plan 1686: the stage the stand-in vessel was moved to by a mod's requests, held against the mirror until the session's own stage has caught up
    /// with it (a request is fired one or two steps later); null when none is outstanding.
    /// </summary>
    private int? _stageAhead;

    /// <summary>Plan 1686: steps the held stage has waited with no request pending.</summary>
    private int _stageAheadSteps;

    /// <summary>Plan 1683: how many stage requests mods made since the provider started (for checks).</summary>
    public int StageRequests { get; private set; }

    /// <inheritdoc />
    public bool TakeStageRequest()
    {
        if (_stagesPending <= 0)
            return false;
        _stagesPending--;
        return true;
    }

    /// <summary>
    /// Plan 1683: the staging stack's next-stage call (an autopilot's autostage) reaches our staging through <see cref="TakeStageRequest"/>. Plan 1686: as
    /// in the original the call moves the vessel's stage at once (and announces it), so the caller sees the stage it fired: the stage was only ours a step
    /// or two later, and the autopilot, still seeing the old stage, asked again each step, so every stage of the Kerbal X fired within two seconds.
    /// </summary>
    private void ListenForStaging() => KSP.UI.Screens.StageManager.PeriapsisActivateNextStage = _stageHook ??= () =>
    {
        // One stage at a time: the original drops a stage's parts within the call, ours a step or two later, so until ours has caught up the parts the
        // last stage drops are still on the stand-in and a second call would judge the next stage by them (it fired two stages per call that way).
        if (_stageAhead is not null)
            return;
        _stagesPending++;
        StageRequests++;
        if (FlightGlobals.ActiveVessel is { } active && active.currentStage > 0)
        {
            active.currentStage--;
            _stageAhead = active.currentStage;
            GameEvents.onStageActivate.Fire(active.currentStage);
        }
        // Plan 1686 (diagnostics): what the vessel looked like when a mod asked for a stage (the first 12 requests).
        if (StageRequestLog.Count < 12 && FlightGlobals.ActiveVessel is { } v)
            StageRequestLog.Add(FormattableString.Invariant($"t={Planetarium.GetUniversalTime():F1} currentStage={v.currentStage} parts={v.parts.Count} engines=")
                + string.Join(";", v.parts.SelectMany(p => p.Modules.Cast<PartModule>().OfType<ModuleEngines>().Select(e =>
                    $"{p.partInfo?.name}@{p.inverseStage}{(e.EngineIgnited ? "+ign" : "")}{(e.engineShutdown ? "+shut" : "")}{(e.flameout ? "+out" : "")}")))
                + " from " + string.Join(" < ", new System.Diagnostics.StackTrace().GetFrames().Skip(2).Take(5).Select(f => f.GetMethod() is { } m ? m.DeclaringType?.Name + "." + m.Name : "?")));
    };

    /// <summary>Plan 1686 (diagnostics): the vessel's engines at each of the first stage requests a mod made.</summary>
    public List<string> StageRequestLog { get; } = new();

    private Action? _stageHook;

    private static void SetControls(FlightCtrlState s, ExternalAutopilotCommand c)
    {
        s.pitch = (float)c.Pitch;
        s.yaw = (float)c.Yaw;
        s.roll = (float)c.Roll;
        s.mainThrottle = (float)c.Throttle;
        s.X = (float)c.X;
        s.Y = (float)c.Y;
        s.Z = (float)c.Z;
    }

    private static ExternalAutopilotCommand Read(FlightCtrlState s) => new(s.pitch, s.yaw, s.roll, s.mainThrottle, s.X, s.Y, s.Z);

    /// <summary>Runs the controlled vessel's autopilot callbacks and fly-by-wire chain on the pilot's controls (each callback guarded).</summary>
    private void RunFlyByWire(ExternalVesselState active)
    {
        _autopilot.Clear();
        _requests.Remove(active.VesselKey);
        if (_world is null)
            return;
        var vessel = _world.VesselFor(active.VesselKey, active.VesselName);
        var chain = new[] { vessel.OnAutopilotUpdate, vessel.OnFlyByWire };
        if (chain.All(c => c is null))
            return;
        FlyByWireRuns++;
        var state = new FlightCtrlState();
        SetControls(state, active.PlayerControls);
        // Plan 1968: one culture pass for the chain (each guard would change the culture twice on the launch thread, every step).
        using var culturePass = Periapsis.ModHost.Native.Engine.EngineRuntime.EnterModCulturePass();
        foreach (var callback in chain)
            if (callback is not null)
                foreach (var d in callback.GetInvocationList())
                    _world.Runtime.Guard(() => ((FlightInputCallback)d)(state));
        var result = Read(state);
        _requests[active.VesselKey] = result;
        var pilot = Read(Copy(active.PlayerControls));
        if (Differs(result, pilot))
        {
            _autopilot[active.VesselKey] = result;
            AutopilotPasses++;
            // The vessel's own state shows what the parts act on (a mod reads it back in its next frame); otherwise it keeps plan 1681's surface command.
            SetControls(vessel.ctrlState, result);
        }
    }

    /// <summary>The pilot's controls as the stand-in's single-precision state holds them, so a pass that changed nothing compares equal.</summary>
    private static FlightCtrlState Copy(ExternalAutopilotCommand c)
    {
        var s = new FlightCtrlState();
        SetControls(s, c);
        return s;
    }

    /// <summary>
    /// Diagnostics: every field of the items of class <paramref name="itemClass"/> in list field <paramref name="listField"/> of module
    /// <paramref name="moduleClass"/> on the controlled vessel, one "name=value" each, and one level into the fields whose type's name ends in
    /// "Controller" (a mod's own controller object).
    /// </summary>
    public IEnumerable<string> DumpModuleItem(string moduleClass, string listField, string itemClass)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        foreach (var p in v.parts.ToList())
            foreach (var m in p.Modules)
                if (m.GetType().Name == moduleClass && itemClass.Length == 0)
                {
                    foreach (var line in DumpFields(m, "", 0))
                        yield return line;
                }
                else if (m.GetType().Name == moduleClass && m.GetType().GetField(listField, any)?.GetValue(m) is System.Collections.IEnumerable items)
                    foreach (var item in items)
                        if (item is not null && item.GetType().Name == itemClass)
                            foreach (var line in DumpFields(item, "", 0))
                                yield return line;
    }

    /// <summary>Plan 1686 (diagnostics): the value fields of the object in field <paramref name="field"/> of module <paramref name="moduleClass"/> on the controlled vessel.</summary>
    public IEnumerable<string> DumpModuleField(string moduleClass, string field)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.IgnoreCase;
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        foreach (var p in v.parts.ToList())
            foreach (var m in p.Modules)
                if (m.GetType().Name == moduleClass)
                {
                    var t = m.GetType();
                    var value = t.GetField(field, any)?.GetValue(m) ?? t.GetProperty(field, any)?.GetValue(m);
                    if (value is null)
                        yield break;
                    foreach (var line in DumpFields(value, "", 1).Where(l => !l.Contains("=<", StringComparison.Ordinal)))
                        yield return line;
                    yield break;
                }
    }

    /// <summary>
    /// Plan 1700 (diagnostics): the controlled stand-in's frames and the reference vectors an autopilot reads (its transform, root part, reference
    /// transform, orbital velocity, angular velocity, control state), one line.
    /// </summary>
    public string DumpStandIn()
    {
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            return "standin=none";
        var t = v.transform.rotation;
        var rt = v.ReferenceTransform;
        var rr = rt.rotation;
        var root = v.rootPart?.transform;
        var rootRot = root != null ? root.rotation : t;
        var obt = v.obt_velocity;
        var ang = v.angularVelocity;
        var cs = v.ctrlState;
        // Plan 1700: the world rate measured from the vessel's own rotation between two changes of it (the rotation the vessel turned by, over the time
        // between), to check the rate the stand-in is given against the rotation it is drawn with: a world rate from the rotation's own derivative.
        var ut = Planetarium.GetUniversalTime();
        var numeric = Vector3.zero;
        if (_lastStandInRotation is { } last && ut > _lastStandInUt + 1e-6 && Quaternion.Angle(last, t) > 1e-7f)
        {
            // The rotation t * last^-1 as an axis and an angle: w = cos(a/2), the axis is the vector part over sin(a/2).
            var dq = t * Quaternion.Inverse(last);
            var half = System.Math.Acos(System.Math.Clamp(System.Math.Abs(dq.w), -1.0, 1.0));
            var sign = dq.w < 0 ? -1f : 1f;
            var s = System.Math.Sin(half);
            var axis = s > 1e-12 ? new Vector3(sign * dq.x, sign * dq.y, sign * dq.z) / (float)s : Vector3.zero;
            numeric = axis * (float)(2.0 * half / (ut - _lastStandInUt));
        }
        if (_lastStandInRotation is null || Quaternion.Angle(_lastStandInRotation.Value, t) > 1e-7f)
        {
            _lastStandInRotation = t;
            _lastStandInUt = ut;
        }
        var f = FormattableString.Invariant;
        return f($"standin vesselRot=({t.x:F4},{t.y:F4},{t.z:F4},{t.w:F4}) rootRot=({rootRot.x:F4},{rootRot.y:F4},{rootRot.z:F4},{rootRot.w:F4}) refRot=({rr.x:F4},{rr.y:F4},{rr.z:F4},{rr.w:F4}) refUp=({rt.up.x:F3},{rt.up.y:F3},{rt.up.z:F3}) refFwd=({rt.forward.x:F3},{rt.forward.y:F3},{rt.forward.z:F3}) obt=({obt.x:F1},{obt.y:F1},{obt.z:F1}) angVel=({ang.x:F4},{ang.y:F4},{ang.z:F4}) numWorld=({numeric.x:F4},{numeric.y:F4},{numeric.z:F4}) stage={v.currentStage} ctrl=({cs.pitch:F2},{cs.yaw:F2},{cs.roll:F2}) ecc={v.orbit?.eccentricity ?? double.NaN:F4} sma={v.orbit?.semiMajorAxis ?? double.NaN:F0}");
    }

    /// <summary>Plan 1700 (diagnostics): the last rotation of the controlled stand-in and the time it was seen (for the measured world rate).</summary>
    private static Quaternion? _lastStandInRotation;
    private static double _lastStandInUt;

    /// <summary>
    /// Plan 1825 (diagnostics): the flight engineer's simulated stages, read by reflection from its static simulation manager (<c>SimManager.Stages</c>):
    /// one line per stage with every numeric and boolean field it holds (its mass, delta-v, thrust, Isp, ...), headed by its index. Nothing is written
    /// to a file; the harness puts the lines in its report.
    /// </summary>
    public IEnumerable<string> DumpEngineerStages()
    {
        const System.Reflection.BindingFlags all = System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
        var sim = Loader?.Assemblies.FirstOrDefault(a => a.GetName().Name == "KerbalEngineer")?.GetType("KerbalEngineer.VesselSimulator.SimManager", false);
        if (sim is null)
        {
            yield return "no KerbalEngineer SimManager loaded";
            yield break;
        }
        var stages = sim.GetProperty("Stages", all)?.GetValue(null) ?? sim.GetField("Stages", all)?.GetValue(null);
        if (stages is not System.Collections.IEnumerable list)
        {
            yield return "SimManager.Stages is not a list";
            yield break;
        }
        var i = 0;
        foreach (var st in list)
        {
            if (st is null)
            {
                yield return $"stage[{i++}] null";
                continue;
            }
            var values = st.GetType().GetFields(all).Where(x => !x.IsStatic && (x.FieldType == typeof(double) || x.FieldType == typeof(float) || x.FieldType == typeof(int) || x.FieldType == typeof(bool)))
                .Select(x => FormattableString.Invariant($"{x.Name}={x.GetValue(st)}"));
            yield return $"stage[{i++}] " + string.Join(" ", values);
        }
    }

    /// <summary>
    /// Plan 1888 (diagnostics): the inputs of MechJeb's attitude controller that a burn turns on, one line each: the vessel's inertia, angular velocity and
    /// centre of mass, every gimbal's lever and torque (its part's position, the centre of mass it reads, the engines' thrust, the gimbal range and
    /// <c>GetPotentialTorque</c>), every reaction wheel's torque, and the first manoeuvre node's remaining burn.
    /// </summary>
    public IEnumerable<string> DumpTorqueProbe()
    {
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        var ci = System.Globalization.CultureInfo.InvariantCulture;
        string Vec(Vector3 a) => FormattableString.Invariant($"({a.x:G6},{a.y:G6},{a.z:G6})");
        yield return "vessel MOI=" + Vec(v.MOI) + " w=" + Vec(v.angularVelocity) + " L=" + Vec(v.angularMomentum) + " com=" + Vec(v.PeriapsisLocalCoM);
        foreach (var p in v.parts.ToList())
        {
            foreach (var m in p.Modules)
            {
                if (m is ModuleGimbal g)
                {
                    var thrust = 0f;
                    foreach (var e in p.Modules)
                        if (e is ModuleEngines eng)
                            thrust += eng.finalThrust;
                    g.GetPotentialTorque(out var pos, out var neg);
                    yield return $"gimbal {p.partInfo?.name ?? p.name}#{p.flightID} local={Vec(p.transform.localPosition)} thrust={thrust.ToString("G6", ci)} range={g.gimbalRange.ToString("G6", ci)} lock={g.gimbalLock} pos={Vec(pos)} neg={Vec(neg)}";
                }
                else if (m is ModuleReactionWheel w)
                    yield return $"wheel {p.partInfo?.name ?? p.name}#{p.flightID} pitch={w.PitchTorque.ToString("G6", ci)} yaw={w.YawTorque.ToString("G6", ci)} roll={w.RollTorque.ToString("G6", ci)}";
            }
        }
        var nodes = v.patchedConicSolver?.maneuverNodes;
        if (nodes is { Count: > 0 } && v.orbit is { } orbit)
        {
            var burn = nodes[0].GetBurnVector(orbit);
            yield return FormattableString.Invariant($"node count={nodes.Count} remaining={burn.magnitude:F2} burn=({burn.x:F2},{burn.y:F2},{burn.z:F2})");
        }
    }

    /// <summary>
    /// Plan 1902 (diagnostics): the live orbit's elements and the first node's patch orbit (the orbit it was made on), one line: to see whether a planned
    /// orbit and the live one differ, and whether the live orbit's energy changes between the node's creation and its burn.
    /// </summary>
    public string DumpLiveOrbit()
    {
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            return "live=none";
        var o = v.orbit;
        var f = FormattableString.Invariant;
        var line = f($"live sma={o.semiMajorAxis:F0} e={o.eccentricity:F5} ApR={o.ApR:F0} PeR={o.PeR:F0} epoch={o.epoch:F2}");
        var nodes = v.patchedConicSolver?.maneuverNodes;
        if (nodes is { Count: > 0 } && nodes[0].patch is { } p)
            line += f($" | nodePatch sma={p.semiMajorAxis:F0} e={p.eccentricity:F5} ApR={p.ApR:F0} epoch={p.epoch:F2}");
        return line;
    }

    /// <summary>
    /// Plan 1902 (diagnostics): the timing of the controlled stand-in's orbit and its first manoeuvre node, one line each: the clock, the orbit's epoch,
    /// period, eccentricity, its time since periapsis now, the next apsis times (the fields and the functions MechJeb reads), the apsides, and the node's UT.
    /// </summary>
    public IEnumerable<string> DumpNodeTiming()
    {
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        var o = v.orbit;
        var now = Planetarium.GetUniversalTime();
        var f = FormattableString.Invariant;
        yield return f($"timing now={now:F2} epoch={o.epoch:F2} period={o.period:F2} e={o.eccentricity:F5} sma={o.semiMajorAxis:F0} M0={o.meanAnomalyAtEpoch:F5} ObTNow={o.getObtAtUT(now):F2} ObTAtEpochField={o.ObT:F2}");
        yield return f($"timing timeToApField={o.timeToAp:F2} timeToPeField={o.timeToPe:F2} nextApUT={o.GetNextApoapsisTime(now):F2} nextPeUT={o.GetNextPeriapsisTime(now):F2} ApA={o.ApA:F0} PeA={o.PeA:F0}");
        var nodes = v.patchedConicSolver?.maneuverNodes;
        if (nodes is { Count: > 0 })
        {
            var ut = nodes[0].UT;
            var r = o.getRelativePositionAtUT(ut).magnitude;
            var speed = o.getOrbitalVelocityAtUT(ut).magnitude;
            var mu = o.referenceBody.gravParameter;
            var visViva = Math.Sqrt(Math.Max(0.0, mu * (2.0 / r - 1.0 / o.semiMajorAxis)));
            var circular = Math.Sqrt(mu / r);
            yield return f($"timing node count={nodes.Count} UT={ut:F2} dv={nodes[0].DeltaV.magnitude:F2} nodeUTminusNow={ut - now:F2}");
            yield return f($"timing atNode r={r:F0} speedStandIn={speed:F2} visVivaSpeed={visViva:F2} circularSpeed={circular:F2} circularDv={circular - speed:F2} visVivaDv={circular - visViva:F2} mu={mu:G6} ApRa={o.ApR:F0} sma={o.semiMajorAxis:F0} e={o.eccentricity:F5}");
            // Plan 1902: the rotating-frame speed at the node for each candidate spin axis (|v - w x r|), to match the speed MechJeb's circularisation implies.
            var rv = o.getRelativePositionAtUT(ut);
            var vv = o.getOrbitalVelocityAtUT(ut);
            var body = o.referenceBody;
            var w = body.rotationPeriod > 0 ? 2.0 * Math.PI / body.rotationPeriod : 0.0;
            yield return f($"timing vecs r=({rv.x:F0},{rv.y:F0},{rv.z:F0}) v=({vv.x:F2},{vv.y:F2},{vv.z:F2}) w={w:G6} rotPeriod={body.rotationPeriod:F2}");
            foreach (var (name, axis) in new[] { ("X", new Vector3d(1, 0, 0)), ("Y", new Vector3d(0, 1, 0)), ("Z", new Vector3d(0, 0, 1)) })
            {
                var rel = vv - Vector3d.Cross(axis * w, rv);
                yield return f($"timing rotatingFrame axis={name} relSpeed={rel.magnitude:F2} circularDvRel={circular - rel.magnitude:F2}");
            }
        }
    }

    /// <summary>
    /// Plan 1902 (diagnostics): the value of a MechJeb editable field (an <c>EditableDouble</c>-style object) held by field <paramref name="field"/> of
    /// module <paramref name="moduleClass"/> on the controlled vessel. Reads its <c>_val</c> field, its <c>val</c> property, or its ToString.
    /// </summary>
    public string ReadEditableValue(string moduleClass, string field)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.IgnoreCase;
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            return "none";
        // MechJeb's computer modules are items of its core module's list, not part modules: look in the list too.
        var candidates = new List<object>();
        foreach (var p in v.parts.ToList())
            foreach (var m in p.Modules)
            {
                if (m.GetType().Name == moduleClass)
                    candidates.Add(m);
                else if (m.GetType().Name == "MechJebCore" && m.GetType().GetField("_unorderedComputerModules", any)?.GetValue(m) is System.Collections.IEnumerable items)
                    foreach (var item in items)
                        if (item is not null && item.GetType().Name == moduleClass)
                            candidates.Add(item);
            }
        foreach (var m in candidates)
        {
            var holder = m.GetType().GetField(field, any)?.GetValue(m);
            if (holder is null)
                return field + "=null";
            var t = holder.GetType();
            var raw = t.GetField("_val", any)?.GetValue(holder) ?? t.GetProperty("val", any)?.GetValue(holder);
            return field + " type=" + t.Name + " val=" + (raw?.ToString() ?? "?") + " toString=" + holder.ToString();
        }
        return field + "=notfound";
    }

    /// <summary>Plan 1686 (diagnostics): the controlled stand-in vessel's parts: name, stage, parent, modules (an engine's state) and resources.</summary>
    public IEnumerable<string> DumpActiveVesselParts()
    {
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        yield return $"vessel {v.vesselName} currentStage={v.currentStage} situation={v.situation} parts={v.parts.Count} staticPressurekPa={v.staticPressurekPa:F3}";
        foreach (var p in v.parts.ToList())
            yield return PartDumpLine(p, q => (q.partInfo?.name ?? q.name) + "#" + q.flightID);
    }

    /// <summary>
    /// Plan 1825 (diagnostics): the editor's ship parts in the format of <see cref="DumpActiveVesselParts"/>, each part named by its index in the editor's
    /// list (the flight engineer's editor simulation reads these parts; the index lets the two dumps be compared part by part).
    /// </summary>
    public IEnumerable<string> DumpEditorShipParts()
    {
        var parts = _editorShipParts.Values.ToList();
        var index = new Dictionary<Part, int>();
        for (var i = 0; i < parts.Count; i++)
            index[parts[i]] = i;
        yield return $"editor parts={parts.Count}";
        foreach (var p in parts)
            yield return PartDumpLine(p, q => (q.partInfo?.name ?? q.name) + "@" + (index.TryGetValue(q, out var i) ? i.ToString(System.Globalization.CultureInfo.InvariantCulture) : "-"));
    }

    /// <summary>One part as a diagnostic line: stage, parent, crossfeed flag, fuel lookup targets, modules (an engine's state), resources (with the flow state), attach nodes and decouplers.</summary>
    private static string PartDumpLine(Part p, Func<Part, string> label)
    {
        return $"{p.partInfo?.name ?? p.name} stage={p.inverseStage} parent={(p.parent == null ? "-" : p.parent.name)} xf={p.fuelCrossFeed} set=["
            + string.Join(",", (p.crossfeedPartSet?.GetParts() ?? new HashSet<Part>()).Select(label)) + "] lookup=["
            + string.Join(",", p.fuelLookupTargets.Select(q => q == null ? "null" : label(q))) + "] modules=["
            + string.Join(",", p.Modules.Cast<PartModule>().Select(m => m is ModuleEngines e
                ? $"{m.GetType().Name}(ign={e.EngineIgnited} shut={e.engineShutdown} flameout={e.flameout} enabled={e.isEnabled} thrust={e.finalThrust:F1} maxThrust={e.maxThrust:F1} "
                    + $"atm0={e.atmosphereCurve.Evaluate(0f):F2} atm1={e.atmosphereCurve.Evaluate(1f):F2} atmPad={e.atmosphereCurve.Evaluate((float)(p.vessel?.staticPressurekPa ?? 0.0) / 101.325f):F2} "
                    + "keys=" + string.Join(";", e.atmosphereCurve.Curve.keys.Select(k => FormattableString.Invariant($"{k.time:F3}:{k.value:F2}:{k.inTangent:F2}:{k.outTangent:F2}"))) + ")"
                : m.GetType().Name))
            + "] res=[" + string.Join(",", p.Resources.Cast<PartResource>().Select(r => FormattableString.Invariant($"{r.resourceName}:{r.amount:F0}/{r.maxAmount:F0}{(r.flowState ? "" : "(noflow)")}"))) + "]"
            // Plan 1713: the attach nodes and each decoupler's explosive node, as MechJeb's staging reads them.
            + " an=[" + string.Join(",", p.attachNodes.Select(a => a.id + "->" + (a.attachedPart is null ? "none" : label(a.attachedPart)))) + "]"
            + " dec=[" + string.Join(",", p.Modules.Cast<PartModule>().OfType<ModuleDecouplerBase>().Select(DecouplerLine)) + "]";
    }

    /// <summary>Plan 1713 (diagnostics): one decoupler's explosive node (its id, the part it names, whether that is the parent side), and its fired and staging flags.</summary>
    private static string DecouplerLine(ModuleDecouplerBase d)
    {
        var node = d.ExplosiveNode;
        var named = node?.attachedPart;
        return $"{d.explosiveNodeID}:node={node?.id ?? "null"}:to={(named is null ? "none" : (named.partInfo?.name ?? named.name) + "#" + named.flightID)}"
            + $":parentSide={(named is not null && named == d.part.parent)}:fired={d.isDecoupled}:stagingEnabled={d.stagingEnabled}:stagingOn={d.part.stagingOn}:inv={d.part.inverseStage}";
    }

    /// <summary>
    /// Plan 1686 (diagnostics): the items of list field <paramref name="innerList"/> of the computer-module item <paramref name="itemClass"/> (as
    /// <see cref="DumpModuleItem"/> finds it), each item's value fields on one line headed by its index (the autopilot's per-stage statistics).
    /// </summary>
    public IEnumerable<string> DumpModuleItemList(string moduleClass, string listField, string itemClass, string innerList)
    {
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        var v = FlightGlobals.ActiveVessel;
        if (v == null)
            yield break;
        foreach (var p in v.parts.ToList())
            foreach (var m in p.Modules)
                if (m.GetType().Name == moduleClass && m.GetType().GetField(listField, any)?.GetValue(m) is System.Collections.IEnumerable items)
                    foreach (var item in items)
                        if (item is not null && item.GetType().Name == itemClass && item.GetType().GetField(innerList, any | System.Reflection.BindingFlags.IgnoreCase)?.GetValue(item) is System.Collections.IEnumerable list)
                        {
                            var i = 0;
                            foreach (var e in list)
                                yield return i++ + ": " + (e is null ? "null" : string.Join(" ", DumpFields(e, "", 1).Where(l => !l.Contains("=<", StringComparison.Ordinal))));
                            yield break;
                        }
    }

    private static IEnumerable<string> DumpFields(object o, string prefix, int depth)
    {
        for (var t = o.GetType(); t is not null && t != typeof(object); t = t.BaseType)
            foreach (var f in t.GetFields(System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly))
            {
                object? value;
                try
                {
                    value = f.GetValue(o);
                }
                catch (Exception e)
                {
                    value = e.GetType().Name;
                }
                if (value is null || value.GetType().IsPrimitive || value is string || value.GetType().IsValueType)
                    yield return prefix + f.Name + "=" + value;
                else if (depth == 0 && value.GetType().Name.EndsWith("Controller", StringComparison.Ordinal))
                    foreach (var inner in DumpFields(value, f.Name + ".", 1))
                        yield return inner;
                else if (value is System.Collections.IDictionary d)
                {
                    foreach (System.Collections.DictionaryEntry de in d)
                        yield return prefix + f.Name + "[" + de.Key + "]=<" + (de.Value is System.Collections.ICollection dc ? dc.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : de.Value?.GetType().Name) + ">";
                }
                else // plan 1684: a set reference shows as set (a collection with its count)
                    yield return prefix + f.Name + "=<" + value.GetType().Name + (value is System.Collections.ICollection c ? " " + c.Count : "") + ">";
            }
    }

    /// <summary>
    /// Plan 1684 (diagnostics): every field of each live component whose type is named <paramref name="typeName"/> (a mod's window controller), as
    /// <see cref="DumpModuleItem"/> prints them, each component's lines headed by its object's name; with <paramref name="field"/>, the fields of the object in that field.
    /// </summary>
    public IEnumerable<string> DumpComponents(string typeName, string? field = null)
    {
        var runtime = Periapsis.ModHost.Native.Engine.EngineRuntime.Current;
        if (_world is null || runtime is null)
            yield break;
        foreach (var go in runtime.Objects.ToList())
            if (go != null)
                foreach (var c in go.GetComponents<UnityEngine.Component>())
                    if (c != null && c.GetType().Name == typeName)
                    {
                        yield return "== " + go.name;
                        var target = field is null ? c : c.GetType().GetField(field, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)?.GetValue(c);
                        if (target is null)
                            continue;
                        foreach (var line in DumpFields(target, "", 0))
                            yield return line;
                    }
    }

    private static bool Differs(ExternalAutopilotCommand a, ExternalAutopilotCommand b) =>
        System.Math.Abs(a.Pitch - b.Pitch) > 1e-6 || System.Math.Abs(a.Yaw - b.Yaw) > 1e-6 || System.Math.Abs(a.Roll - b.Roll) > 1e-6
        || System.Math.Abs(a.Throttle - b.Throttle) > 1e-6 || System.Math.Abs(a.X - b.X) > 1e-6 || System.Math.Abs(a.Y - b.Y) > 1e-6 || System.Math.Abs(a.Z - b.Z) > 1e-6;
}
