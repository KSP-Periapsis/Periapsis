// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.Data.Parts;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1863, <c>editor-part-mods -mods-part-flight &lt;part[,part...]&gt;</c>: one test craft per run, a stock probe core as the root, a battery (<c>battery-25</c>)
/// and the named part(s) surface-attached to it (an engine named in <see cref="PartFlightFeedEngines"/> hangs under the tank of its propellant). Launched, then flown for 60 s on
/// the pad: every enabled button of every named part is pressed once at 5 s, and at 0, 10, 20 ... 60 s the readouts of each part, the craft's electric charge pool and
/// whether it is thrusting are recorded. An engine (if any) is held at full throttle for the flight. Writes <c>harness-editor-part-mods.json</c> (<c>partFlight</c>)
/// and <c>partflight-*.png</c>. Run with the sun up (<c>-sun-elevation 70</c>).
/// </summary>
public sealed partial class EditorCheck
{
    private const string PartFlightRoot = "probeCoreOcto_v2";
    private const string PartFlightBattery = "battery-25";

    /// <summary>The engines that need propellant through a stack link; each hangs from the tank of its own propellant (<see cref="PartFlightFeedFor"/>).</summary>
    private static readonly HashSet<string> PartFlightFeedEngines = new() { "ionArgon-0625", "nflv-engine-ar1-1" };

    /// <summary>
    /// Plan 1869: the tanks an engine can hang from, in order. XenonHallThrusters turns the ion's ArgonGas into XenonGas, so an argon tank under it
    /// never fed it (it read "flamed out" with its argon full): the tank is the first one holding a propellant the engine burns.
    /// </summary>
    private static readonly string[] PartFlightFeedTanks = { "argon-25-1", "xenon-25-1", "nflv-fueltank-5-1" };

    private string? PartFlightFeedFor(PartDefinition engine)
    {
        var propellants = engine.SourceNode.Nodes.Where(m => m.Name == "MODULE")
            .SelectMany(m => m.Nodes).Where(n => n.Name == "PROPELLANT" && n.GetValues("name") is { Count: > 0 })
            .Select(n => n.GetValues("name")![0].Trim()).Where(n => n != "ElectricCharge").ToHashSet(StringComparer.Ordinal);
        return PartFlightFeedTanks.FirstOrDefault(tank => Editor.Models.Definition(tank) is { } t && t.SourceNode.Nodes.Any(
            r => r.Name == "RESOURCE" && r.GetValues("name") is { Count: > 0 } rv && propellants.Contains(rv[0].Trim())));
    }

    /// <summary>
    /// Plan 1883: the result of one part action press as the row shows it. <c>ExecuteAction</c> returns no status from a mod's own refusal (DMagic's
    /// scope on the surface posts a screen message and nothing else), so the screen messages the mod posted during the press are part of the result.
    /// </summary>
    private static string PressResult(Func<string?> press)
    {
        var before = ModStateProbe.ScreenMessageCount;
        var result = press();
        var posted = ModStateProbe.ScreenMessagesFrom(before).ToArray();
        var text = result ?? "ok";
        return posted.Length == 0 ? text : $"{text}, screen message: \"{string.Join("\" \"", posted)}\"";
    }

    private void AddModPartFlightScript()
    {
        _timeoutSeconds = PartSweepTimeoutSeconds;
        var report = new Dictionary<string, object?>();
        _report["partFlight"] = report;
        // Plan 1885: the flight is sampled every 10 s up to this time (60 by default; -mods-part-flight-seconds 180 for a longer look at a loop's levelling).
        var sampleEnd = int.TryParse(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-mods-part-flight-seconds") ?? "", out var seconds) && seconds >= 60 ? seconds / 10 * 10 : 60;
        report["sampleEndSeconds"] = sampleEnd;
        var tested = (FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-mods-part-flight") ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(p => p != PartFlightBattery).ToArray();
        report["craft"] = PartFlightRoot + " + " + PartFlightBattery + " + " + string.Join(" + ", tested);
        var missing = new List<string>();
        var rows = new List<string>();
        var parts = new List<(string Part, string Id)>();
        report["rows"] = rows;
        var hasEngine = tested.Any(PartFlightFeedEngines.Contains);

        Do(() =>
        {
            Editor.Clear();
            PickFromCatalogue(PartFlightRoot);
        });
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 1, "the probe core must go on as the root");
            var root = Editor.Draft.Entries[0];
            var rootNode = new AttachmentNode("node_attach", 0, 0, 0, 0, 0, 1, null);
            var ringParts = new[] { PartFlightBattery }.Concat(tested.Where(p => !PartFlightFeedEngines.Contains(p))).ToArray();
            for (var i = 0; i < ringParts.Length; i++)
            {
                var part = ringParts[i];
                if (Editor.Models.Definition(part) is not { } def)
                {
                    missing.Add(part);
                    continue;
                }
                var childNode = def.GetAttachmentNodes().FirstOrDefault(n => n.Key == "node_attach") is { Key: not null } s ? s
                    : def.GetAttachmentNodes().FirstOrDefault() is { Key: not null } f ? f : new AttachmentNode("node_attach", 0, 0, 0, 0, 0, -1, null);
                // A ring of 5 m around the core, one part every 360/n degrees, at the core's height.
                var angle = 2 * Math.PI * i / ringParts.Length;
                var pos = root.AssemblyPose.Position + new Vec3(5.0 * Math.Cos(angle), 0, 5.0 * Math.Sin(angle));
                Editor.Draft.AttachAt(root.EntryId, rootNode, part, childNode, new Pose(pos, Quat.Identity), def.MassTonnes);
            }
            foreach (var part in tested.Where(PartFlightFeedEngines.Contains))
            {
                var feedName = Editor.Models.Definition(part) is { } engineDef ? PartFlightFeedFor(engineDef) : null;
                if (feedName is null || Editor.Models.Definition(part) is not { } def || Editor.Models.Definition(feedName) is not { } feed)
                {
                    missing.Add(part + " (stack under " + (feedName ?? "no tank holding its propellant") + ")");
                    continue;
                }
                var coreBottom = Editor.Models.Definition(PartFlightRoot)!.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
                var tankTop = feed.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
                var tankBottom = feed.GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
                var engineTop = def.GetAttachmentNodes().First(n => n.Key == "node_stack_top");
                var tankId = Editor.Draft.Attach(root.EntryId, coreBottom, feedName, tankTop, feed.MassTonnes);
                Editor.Draft.Attach(tankId, tankBottom, part, engineTop, def.MassTonnes);
            }
            Editor.Scene.Rebuild(Editor.Draft);
            report["missingParts"] = missing.ToArray();
            report["craftParts"] = Editor.Draft.Entries.Count;
        });
        // Plan 1863: a part switch with no subtype chosen throws in the editor's mass path (B9PartSwitch.get_CurrentSubtype, autosave every frame), so each
        // tested part's switches are chosen in its window as a player does: LFO where the part has it (a fuel switch), else its first subtype.
        Do(() =>
        {
            foreach (var entry in Editor.Draft.Entries.ToArray())
            {
                if (!tested.Contains(entry.PartName) || Editor.Models.Definition(entry.PartName) is not { B9Modules.Count: > 0 } def)
                    continue;
                foreach (var module in def.B9Modules)
                {
                    var st = module.Subtypes.FirstOrDefault(s => s.Name == "LFO") ?? module.Subtypes[0];
                    Editor.PartWindows.Open(entry.EntryId, new Vector2(40, 140));
                    var chose = Editor.PartWindows.Find(entry.EntryId)?.ChooseB9(module.ModuleId, st.Name) ?? false;
                    report["b9 " + entry.PartName + " " + module.ModuleId] = (chose ? "chose " : "NOT chosen ") + st.Name;
                }
            }
        });
        Wait(1.0);
        Do(() => Editor.PartWindows.CloseAll());
        Wait(0.5);
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Shot("partflight-editor.png");
            Editor.PartWindows.CloseAll();
            _partSweepWatch = true; // a flight end before the 60 s fails the check (PartSweepLostCraft)
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount >= 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var session = Flight!.Session!;
            CloseFirstRunNotices();
            var frame = session.CaptureFrame();
            var flightParts = frame.Vessels.Count > 0 ? frame.Vessels[0].Parts : null;
            foreach (var part in tested)
            {
                if (flightParts?.FirstOrDefault(p => p.PartName == part) is { PartInstanceId: { } id })
                    parts.Add((part, id));
                else
                {
                    rows.Add($"{part} | not on the launched vessel");
                    Check(false, $"{part}: not on the launched vessel");
                }
            }
            report["launchedParts"] = flightParts?.Count ?? 0;
            report["exceptionsAtLaunch"] = NativeProvider?.Digest.Total ?? -1;
            // Plan 1863: a full charge pool shows no production, so the electric charge of a craft without an engine starts empty (the battery and every tank).
            if (!hasEngine && parts.Count > 0)
            {
                var vi = PartSweepVessel(session, parts[0].Id);
                var inv = session.World.Vessels[vi].Inventory!;
                session.World.ReplaceInventory(vi, inv.WithTanks(inv.Tanks
                    .Select(t => t.Definition.Name == "ElectricCharge" ? t.WithAmount(0) : t).ToArray()));
                rows.Add("drained every electric charge tank at launch (a craft without an engine starts empty)");
            }
            if (hasEngine)
            {
                // The head's own input rewrites the throttle every frame; the scripted-controls hook holds it (as the part sweep does).
                var staged = false;
                Flight.ScriptedControls = s =>
                {
                    var stage = !staged;
                    staged = true;
                    return s.CurrentControls with { Throttle = 1.0, StageRequested = stage };
                };
            }
        });

        void SampleAll(int t)
        {
            Do(() =>
            {
                var session = Flight?.Session;
                if (session is null || parts.Count == 0)
                {
                    rows.Add($"t={t}s: no session or no parts");
                    return;
                }
                var vi = PartSweepVessel(session, parts[0].Id);
                var pool = session.World.Vessels[vi].Inventory is Periapsis.Sim.Resources.ResourceInventory inv
                    ? $"EC pool {inv.PoolElectricCharge:0.00} of {inv.PoolElectricChargeCapacity:0.00}"
                    : "no inventory";
                rows.Add($"t={t}s: {pool}; thrusting {session.IsThrusting}");
                foreach (var (part, id) in parts)
                {
                    var readouts = session.ExternalReadouts(PartSweepVessel(session, id), id);
                    rows.Add($"  t={t}s {part}: " + (readouts.Count == 0 ? "no readouts" : string.Join(", ", readouts.Select(r => r.Label + "=" + r.Value))));
                    // Plan 1881: a science part's stored data (ScienceData containers of the part, filed by its experiment modules).
                    var sci = session.ScienceStateOf(PartSweepVessel(session, id), id);
                    if (!sci.IsEmpty)
                        rows.Add($"  t={t}s {part} science: stored {sci.Stored.Count} ("
                            + string.Join(", ", sci.Stored.Select(d => d.Title + " " + d.Amount.ToString("0.0"))) + "), modules "
                            + string.Join(", ", sci.Experiments.Select(m => $"#{m.Module} deployed={m.Deployed} data={(m.Data is { } md ? md.Title : "none")}")));
                    else
                        rows.Add($"  t={t}s {part} science: none");
                    if (t % 10 == 0)
                    {
                        // Plan 1883: the heat mod's vessel module and simulator, and its loops, for the vessel that holds the parts (the stand-in
                        // placeholder vessel has none). Once per part row, so a second part's row shows the same vessel again.
                        var holders = NativeProvider?.World?.Vessels.Where(v => v.parts.Count > 0).ToList();
                        foreach (var hv in holders ?? [])
                            rows.Add($"  t={t}s {part} heat: " + ModStateProbe.HeatProbe(hv) + "; loops read " + ModStateProbe.Loops(hv).Count
                                + " [" + string.Join("; ", ModStateProbe.Loops(hv).Select(l => $"#{l.Id} nominal {l.Nominal:0.0} K members {l.Members} temp {l.Temperature:0.0} K")) + "]");
                    }
                    if ((t == 0 || t == 60) && session.GetPartInfo(PartSweepVessel(session, id), id) is { } pinfo)
                    {
                        var window = PartWindowModel.Build(session, pinfo);
                        rows.Add($"  t={t}s {part} window: info [{string.Join("; ", window.Info.Select(i => i.ToString()))}], "
                            + $"deploy [{(window.Deploy is { } dr ? dr.Text + (dr.Enabled ? "" : " (off)") : "none")}]");
                    }
                }
                if (t == 30)
                    Shot("partflight-30s.png");
            });
        }

        SampleAll(0);
        Wait(5.0);
        // Plan 1863: every enabled button of every part, once, at 5 s (what a player would press first); its refusal or effect is recorded.
        Do(() =>
        {
            var session = Flight?.Session;
            if (session is null)
                return;
            foreach (var (part, id) in parts)
            {
                var vessel = PartSweepVessel(session, id);
                if (session.GetPartInfo(vessel, id) is not { } info)
                {
                    rows.Add($"t=5s press {part}: no part info");
                    continue;
                }
                var model = PartWindowModel.Build(session, info);
                rows.Add($"t=5s {part}: buttons [{string.Join(", ", model.Actions.Select(a => a.Label + (a.Enabled ? "" : " (off)")))}]");
                foreach (var a in model.Actions.Where(a => a.Enabled))
                {
                    // Plan 1885: a radiator's Deactivate is pressed right after its Activate by this loop and switches the radiator off again, and
                    // a sink's Release Heat stops its storage (its flux goes to 0). The radiator is activated once it is deployed (the 10 s pass).
                    if (a.Label is "Deactivate Radiator" or "Release Heat")
                    {
                        rows.Add($"  press {a.Label}: skipped (plan 1885: the press order would switch the radiator or sink off again)");
                        continue;
                    }
                    // Plan 1873: a reactor's Enable Manual Control at the throttle its flight starts with (0: SystemHeat's flight Start resets it) takes the
                    // reactor's fuel request to 0, and the mod shuts the reactor off ("Reactor has no fuel!", its own code, as the original). The harness
                    // leaves the reactor on its automatic throttle, as a player who does not touch the throttle does.
                    if (a.Label == "Enable Manual Control")
                    {
                        rows.Add($"  press {a.Label}: skipped (manual control at throttle 0 shuts the reactor off, plan 1873)");
                        continue;
                    }
                    rows.Add($"  press {a.Label}: {PressResult(() => session.ExecuteAction(vessel, id, a.Id))}");
                }
                if (model.Deploy is { Enabled: true, ActionId: { } deployId })
                    rows.Add($"  press deploy: {PressResult(() => session.ExecuteAction(vessel, id, deployId))}");
            }
        });
        Wait(5.0);
        SampleAll(10);
        // Plan 1881: a science button ("Log ...") pressed at 5 s is often refused before the experiment is out (a magnetometer or scope must be extended first),
        // so every enabled "Log" button is pressed again at 10 s and its result is recorded.
        Do(() =>
        {
            var session = Flight?.Session;
            if (session is null)
                return;
            foreach (var (part, id) in parts)
            {
                var vessel = PartSweepVessel(session, id);
                if (session.GetPartInfo(vessel, id) is not { } info)
                    continue;
                // Plan 1885: a radiator's Activate is pressed again here, once its deploy (5 s) has run, so it cools from the deployed state.
                foreach (var a in PartWindowModel.Build(session, info).Actions.Where(a => a.Enabled && (a.Label.StartsWith("Log", StringComparison.Ordinal) || a.Label == "Activate Radiator")))
                    rows.Add($"  t=10s again {part} press {a.Label}: {PressResult(() => session.ExecuteAction(vessel, id, a.Id))}");
            }
        });
        for (var t = 20; t <= sampleEnd; t += 10)
        {
            Wait(10.0);
            SampleAll(t);
        }
        Do(() =>
        {
            var session = Flight?.Session;
            if (Flight is not null)
                Flight.ScriptedControls = null;
            if (session is not null)
                session.SetControls(session.CurrentControls with { Throttle = 0.0 });
            report["modExceptions"] = NativeProvider?.Digest.Total ?? -1;
            report["exceptionGroups"] = NativeProvider?.Digest.Groups.Select(g => $"x{g.Count} {g.Type} at {g.Site} ({g.ModFrame})").ToArray();
        });
    }
}
