// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-ambient</c> scenario (plan 546): the small ambient figures and the vehicles of the two vessel-editor buildings, at each facility level asked for (<c>PERIAPSIS_AMBIENT_TIERS</c>,
/// default <c>1,2,3</c>). Per building and level it checks the counts against <c>docs/observations/OBS-2026-10-23-editor-ambient-crew-and-vehicles.md</c> (figures 41 in a hangar and 40 in an assembly
/// building, in groups of 8 ground crew, 28 or 27 mechanics and 5 scientists; 9 kinds; 35 waypoints in four families; every script read exactly, every figure a copy of its kind's prototype, every clip the walker
/// asks for in the kind's list), that the figures walk (routed ones move and stay inside the room's waypoints, the ones with no route stand), that a posed figure plays the clip the walker asked for and a view
/// away from the room poses none, and, at the top level only, that the scene's own truck loops play (the elevator truck rides 64 m). It measures the frame cost in a view full of figures (the 120-frame mean and 95th percentile, the profiler's
/// scopes with <c>PERIAPSIS_FRAME_PROF=1</c>) and takes a picture of the best-filled view. With <c>PERIAPSIS_EDITOR_AMBIENT=off</c> the figures are left out and only the frame cost is measured (the baseline of the comparison).
/// Arguments as for <c>editor</c>. Writes <c>harness-editor-ambient.json</c> and <c>editor-ambient-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The ambient crew scenario (plan 546, <c>EditorCheck.Ambient.cs</c>).</summary>
    public const string AmbientScenario = "editor-ambient";

    private bool _ambientMode;
    private (double X, double Z)[] _ambientStart = Array.Empty<(double, double)>();
    private double[] _ambientMoved = Array.Empty<double>();
    private Vector3 _ambientCentre, _ambientCamera;

    private void AddAmbientScript()
    {
        var tiers = (System.Environment.GetEnvironmentVariable("PERIAPSIS_AMBIENT_TIERS") ?? "1,2,3").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(t => int.Parse(t, CultureInfo.InvariantCulture)).ToArray();
        Do(() =>
        {
            _report["perf"] = _perf;
            // The frame cost is read with vsync off, so a frame is what the work costs and not the refresh interval.
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        });
        foreach (var facility in new[] { CraftFacility.Vab, CraftFacility.Sph })
        {
            foreach (var tier in tiers)
            {
                AddAmbientBuilding(facility, tier, tier == tiers[^1]);
                Do(() => Flight!.CloseEditor());
                // The editor is built once per building; forget it so the next level builds its own room.
                Do(() => Flight!.ForgetEditors());
            }
        }
        Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, null));
        Do(Finish);
    }

    private void AddAmbientBuilding(CraftFacility facility, int tier, bool shoot)
    {
        var vab = facility == CraftFacility.Vab;
        // Plan 550: tier 0 forces nothing, so the room is the one the game's own rule picks (a sandbox game: level 3).
        var unforced = tier == 0;
        if (unforced)
            tier = 3;
        var tag = $"{(vab ? "VAB" : "SPH")}-T{tier}{(unforced ? "-unforced" : "")}";
        var off = System.Environment.GetEnvironmentVariable(EditorInterior.AmbientVariable) == "off";
        var report = new Dictionary<string, object?>();
        _report[tag] = report;
        Do(() => System.Environment.SetEnvironmentVariable(VesselEditor.TierVariable, unforced ? null : tier.ToString(CultureInfo.InvariantCulture)));
        OpenAndWait(facility);
        if (!off)
        {
            Add(() =>
            {
                if (Editor.Interior.Ambient is { Done: true })
                    return true;
                if (_stepSeconds > 180)
                {
                    Fail($"{tag}: the ambient figures were not built after 180 s");
                    return true;
                }
                return false;
            });
        }
        Do(() =>
        {
            Editor.SetUiVisible(false);
            Check(Editor.Interior.BuiltTier == tier, $"{tag}: the room built is tier {Editor.Interior.BuiltTier}");
            report["interiorSeconds"] = Math.Round(Editor.Interior.ReadySeconds, 2);
            if (off)
                return;
            AmbientCounts(tag, vab, tier, report);
            AmbientVehicles(tag, vab, tier, report);
        });
        if (!off)
        {
            // The figures walk: a short run at forty times the clock, sampled eight times.
            Do(() =>
            {
                var ambient = Editor.Interior.Ambient!;
                ambient.TimeScale = 40.0;
                _ambientStart = ambient.Snapshot().Select(s => (s.X, s.Z)).ToArray();
                _ambientMoved = new double[_ambientStart.Length];
            });
            for (var i = 0; i < 8; i++)
            {
                Wait(0.8);
                Do(() =>
                {
                    var snap = Editor.Interior.Ambient!.Snapshot().ToArray();
                    for (var k = 0; k < snap.Length; k++)
                        _ambientMoved[k] = Math.Max(_ambientMoved[k], Math.Sqrt(Math.Pow(snap[k].X - _ambientStart[k].X, 2) + Math.Pow(snap[k].Z - _ambientStart[k].Z, 2)));
                });
            }
            Do(() =>
            {
                var ambient = Editor.Interior.Ambient!;
                ambient.TimeScale = 1.0;
                AmbientMovement(tag, report, ambient);
            });
        }
        // The best-filled view: the camera in the hall, a little above the crowd, looking at the middle of it.
        Do(() => FrameAmbientCrowd(tag, report, off));
        Wait(1.2);
        Do(() =>
        {
            if (off)
                return;
            var ambient = Editor.Interior.Ambient!;
            var snap = ambient.Snapshot().ToArray();
            var nodes = ambient.Nodes().ToArray();
            var matching = 0;
            for (var k = 0; k < snap.Length; k++)
            {
                if (snap[k].Shown && nodes[k].CurrentClip == snap[k].Clip)
                    matching++;
            }
            report["shownInCrowdView"] = ambient.ShownCount;
            report["posedLastFrame"] = ambient.PosedLastFrame;
            report["matchingClips"] = matching;
            Check(ambient.ShownCount > 0, $"{tag}: a view of the crowd must draw figures");
            Check(matching > 0, $"{tag}: a figure that is drawn must play the clip its walker asked for");
            Check(ambient.MissingClipCount == 0, $"{tag}: every clip the walkers ask for must exist in the kind's list ({ambient.MissingClipCount} missing)");
        });
        if (shoot)
            Do(() => Shot($"editor-ambient-{tag.ToLowerInvariant()}.png"));
        PerfPhase($"idle-{tag}", 120, _ => { });
        if (!off)
        {
            // A view straight up: no figure may be posed (and none is drawn).
            Do(() =>
            {
                var from = _ambientCamera;
                Editor.Scene.Camera.SetFreeView(from, from + new Vector3(0f, 1f, -0.3f).Normalized() * 10f);
                Editor.Scene.Camera.Pose();
            });
            Wait(0.8);
            Do(() =>
            {
                var ambient = Editor.Interior.Ambient!;
                report["shownLookingUp"] = ambient.ShownCount;
                report["posedLookingUp"] = ambient.PosedLastFrame;
                Check(ambient.ShownCount < ambient.Built / 2, $"{tag}: a view up at the ceiling must draw fewer than half the figures ({ambient.ShownCount} of {ambient.Built})");
                Check(ambient.PosedLastFrame <= ambient.ShownCount, $"{tag}: no more figures may be posed than are drawn");
            });
        }
        Do(() => Editor.Scene.Camera.ClearFreeView());
    }

    private void AmbientCounts(string tag, bool vab, int tier, Dictionary<string, object?> report)
    {
        var ambient = Editor.Interior.Ambient;
        Check(ambient is not null, $"{tag}: the room must have its ambient figures");
        var crew = ambient?.Crew;
        Check(crew is not null, $"{tag}: the scene's crew must be read");
        if (ambient is null || crew is null)
            return;
        var expected = vab ? 40 : 41;
        report["actors"] = crew.Actors.Count;
        report["built"] = ambient.Built;
        report["waypoints"] = crew.Waypoints.Count;
        report["kinds"] = crew.Kinds.ToDictionary(k => k.Name, k => (object?)k.Count);
        report["malformedScripts"] = crew.MalformedScripts;
        report["prototypeMismatches"] = crew.PrototypeMismatches;
        report["mismatchDetails"] = crew.MismatchDetails.ToArray();
        report["readySeconds"] = Math.Round(ambient.ReadySeconds, 2);
        Check(crew.Actors.Count == expected, $"{tag}: the scene has {expected} figures, read {crew.Actors.Count}");
        Check(ambient.Built == crew.Actors.Count, $"{tag}: every figure must be built ({ambient.Built} of {crew.Actors.Count})");
        var ground = crew.Actors.Count(a => a.Group == "GroundCrew");
        var mechanics = crew.Actors.Count(a => a.Group == "Mechanics");
        var scientists = crew.Actors.Count(a => a.Group.StartsWith("Scientist", StringComparison.Ordinal));
        report["groups"] = new { ground, mechanics, scientists };
        Check(ground == 8 && mechanics == (vab ? 27 : 28) && scientists == 5, $"{tag}: groups must be 8 ground crew, {(vab ? 27 : 28)} mechanics and 5 scientists, read {ground}/{mechanics}/{scientists}");
        Check(crew.Kinds.Count == 9, $"{tag}: nine kinds of figure, read {crew.Kinds.Count}");
        var lug = crew.Kinds.FirstOrDefault(k => k.Name == "MechanicLugWrench")?.Count ?? 0;
        Check(lug == (vab ? 3 : 4), $"{tag}: MechanicLugWrench count must be {(vab ? 3 : 4)}, read {lug}");
        Check(crew.Waypoints.Count == 35, $"{tag}: 35 waypoints, read {crew.Waypoints.Count}");
        var families = new[] { "MechanicWaypoint", "PlatformWaypoint", "ScientistWaypoint", "ShellWaypoint" }.Select(f => crew.Waypoints.Count(w => w.Name.StartsWith(f, StringComparison.Ordinal))).ToArray();
        report["waypointFamilies"] = families;
        Check(families.SequenceEqual(new[] { 20, 8, 1, 6 }), $"{tag}: waypoint families must be 20/8/1/6, read {string.Join("/", families)}");
        Check(crew.MalformedScripts == 0, $"{tag}: every actor script must be 12 + 12 n bytes with every pointer a waypoint ({crew.MalformedScripts} are not)");
        Check(crew.PrototypeMismatches == 0, $"{tag}: every figure must be a copy of its kind's prototype ({crew.PrototypeMismatches} differ)");
        var routed = crew.Actors.Count(a => a.Waypoints.Count > 0);
        report["routed"] = routed;
        Check(routed == (vab ? 30 : 31), $"{tag}: figures with a route must be {(vab ? 30 : 31)}, read {routed}");
        Check(crew.Actors.All(a => a.Waypoints.Count is 0 or 2 or 6 or 8 or 10 or 11), $"{tag}: route lengths must be 0, 2, 6, 8, 10 or 11");
        Check(crew.Actors.Where(a => a.Group == "Mechanics" || a.Group.StartsWith("Scientist", StringComparison.Ordinal)).All(a => Math.Abs(a.Field0 - 0.7f) < 1e-6f || a.Waypoints.Count == 0 && Math.Abs(a.Field0 - 0.7f) < 1e-6f),
            $"{tag}: the script's first value is 0.7 on every mechanic and scientist");
        Check(crew.Actors.Where(a => a.Group == "GroundCrew").All(a => a.Field0 == 0f), $"{tag}: the script's first value is 0 on every ground crew figure");
        report["tier"] = tier;
    }

    private void AmbientVehicles(string tag, bool vab, int tier, Dictionary<string, object?> report)
    {
        var animators = Editor.Interior.Animators;
        report["animators"] = animators.Select(a => $"{a.OwnerName}: {a.ClipName} {a.ClipLength:F3} s, drives {a.DrivenNodes}, unbound {a.UnboundCurves}, loops {a.Looping}").ToArray();
        var props = animators.Where(a => a.ClipName.Contains("props", StringComparison.Ordinal)).ToList();
        if (tier < 3)
        {
            Check(props.Count == 0, $"{tag}: only the top level has vehicles, found {props.Count} prop animations");
            return;
        }
        var room = Editor.Interior.Holder!;
        if (!vab)
        {
            var sph = props.FirstOrDefault(a => a.ClipName == "model_sph_interior_props_anim");
            Check(sph is not null && Math.Abs(sph.ClipLength - 30.0) < 0.01 && sph.Looping, $"{tag}: the hangar's truck loop (30 s, looping) must play");
            Check(sph is not null && sph.DrivenNodes >= 4, $"{tag}: the hangar's loop must move its four trucks and the spotlight, drives {sph?.DrivenNodes}");
            if (sph is not null)
                MovedBy(tag, report, room, sph, "model_prop_truck_h02", 1f, 12f, 50.0, 400.0);
            return;
        }
        var p2 = props.FirstOrDefault(a => a.ClipName == "model_vab_interior_props2_anim");
        Check(p2 is not null && Math.Abs(p2.ClipLength - 30.0) < 0.01 && p2.Looping, $"{tag}: the assembly building's truck loop (30 s, looping) must play");
        Check(p2 is not null && p2.DrivenNodes >= 3 && p2.UnboundCurves >= 1, $"{tag}: the loop must move three trucks (the fourth's curve has no target), drives {p2?.DrivenNodes}, unbound {p2?.UnboundCurves}");
        if (p2 is not null)
            MovedBy(tag, report, room, p2, "model_prop_truck_h02", 1f, 12f, 50.0, 400.0);
        var p1 = props.FirstOrDefault(a => a.ClipName == "model_vab_interior_props1_anim");
        Check(p1 is not null && Math.Abs(p1.ClipLength - 62.017) < 0.01 && p1.Looping, $"{tag}: the elevator truck's loop (62 s, looping) must play");
        if (p1 is not null)
        {
            Check(p1.DrivenNodes >= 3, $"{tag}: the loop must move the truck and two elevator platforms, drives {p1.DrivenNodes}");
            // The truck rides up to 64 m (model units; the room is at 0.9): its height at 35 s against its height at 0.
            MovedBy(tag, report, room, p1, "model_vab_prop_truck_01", 0f, 35f, 50.0, 70.0, vertical: true);
            p1.Seek(0f);
        }
    }

    /// <summary>Seeks the animator to two times and checks the named node moved by a distance (or a height) between the bounds, in metres.</summary>
    private void MovedBy(string tag, Dictionary<string, object?> report, Node3D room, FacilityAnimator animator, string node, float from, float to, double min, double max, bool vertical = false)
    {
        var target = room.FindChild(node, true, false) as Node3D;
        Check(target is not null, $"{tag}: the room must have {node}");
        if (target is null)
            return;
        animator.Seek(from);
        var a = target.GlobalPosition;
        animator.Seek(to);
        var b = target.GlobalPosition;
        var distance = vertical ? Math.Abs(b.Y - a.Y) : a.DistanceTo(b);
        report[$"{node}Moved"] = Math.Round(distance, 2);
        Check(distance >= min && distance <= max, $"{tag}: {node} moved {distance:F1} m between {from} s and {to} s of its loop, expected {min} to {max}");
    }

    private void AmbientMovement(string tag, Dictionary<string, object?> report, EditorAmbientFigures ambient)
    {
        var crew = ambient.Crew!;
        var snap = ambient.Snapshot().ToArray();
        var routedMoved = 0;
        var routed = 0;
        var staticStill = true;
        for (var k = 0; k < snap.Length; k++)
        {
            if (crew.Actors[k].Waypoints.Count > 0)
            {
                routed++;
                if (_ambientMoved[k] > 2.0)
                    routedMoved++;
            }
            else if (_ambientMoved[k] > 0.01)
            {
                staticStill = false;
            }
        }
        // Everything stays inside the box of the waypoints and the start positions, with a metre to spare.
        double minX = double.MaxValue, maxX = double.MinValue, minZ = double.MaxValue, maxZ = double.MinValue;
        void Grow(double x, double z)
        {
            minX = Math.Min(minX, x);
            maxX = Math.Max(maxX, x);
            minZ = Math.Min(minZ, z);
            maxZ = Math.Max(maxZ, z);
        }
        foreach (var w in crew.Waypoints)
            Grow(w.X, w.Z);
        foreach (var a in crew.Actors)
            Grow(a.X, a.Z);
        var inside = snap.All(s => s.X >= minX - 1 && s.X <= maxX + 1 && s.Z >= minZ - 1 && s.Z <= maxZ + 1);
        var walking = snap.Count(s => s.Walking);
        report["routedFigures"] = routed;
        report["routedMoved"] = routedMoved;
        report["walkingAtEnd"] = walking;
        report["maxMovedMetres"] = Math.Round(_ambientMoved.Max(), 1);
        Check(routed > 0 && routedMoved >= (int)Math.Ceiling(routed * 0.9), $"{tag}: figures with a route must move ({routedMoved} of {routed} moved more than 2 m)");
        Check(staticStill, $"{tag}: a figure with no route must stand where it is placed");
        Check(inside, $"{tag}: every figure must stay inside the box of its waypoints");
    }

    private void FrameAmbientCrowd(string tag, Dictionary<string, object?> report, bool off)
    {
        // A run without the figures looks from where the run with them did (the file is in the same -out folder), so the two frame costs are of one view.
        var file = System.IO.Path.Combine(_outDir, "ambient-cameras.txt");
        if (off && System.IO.File.Exists(file))
        {
            foreach (var line in System.IO.File.ReadAllLines(file))
            {
                var parts = line.Split('|');
                if (parts.Length != 3 || parts[0] != tag)
                    continue;
                var a = parts[1].Split(';').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                var b = parts[2].Split(';').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                _ambientCamera = new Vector3(a[0], a[1], a[2]);
                _ambientCentre = new Vector3(b[0], b[1], b[2]);
                Editor.Scene.Camera.SetFreeView(_ambientCamera, _ambientCentre);
                Editor.Scene.Camera.Pose();
                return;
            }
        }
        var points = new List<Vector3>();
        var ambient = Editor.Interior.Ambient;
        if (ambient is not null && ambient.Built > 0)
        {
            foreach (var node in ambient.Nodes())
                points.Add(node.GlobalPosition);
        }
        if (points.Count == 0)
        {
            var hall = Editor.Scene.HallBounds() ?? new Aabb(new Vector3(-20, 0, -20), new Vector3(40, 30, 40));
            points.Add(hall.GetCenter() with { Y = (float)Editor.Scene.GroundHeight });
        }
        // The figure with the most others within 9 m, and the middle of those.
        var best = 0;
        var bestCount = -1;
        for (var i = 0; i < points.Count; i++)
        {
            var near = points.Count(p => p.DistanceTo(points[i]) < 9f);
            if (near > bestCount)
            {
                bestCount = near;
                best = i;
            }
        }
        var members = points.Where(p => p.DistanceTo(points[best]) < 9f).ToList();
        var centre = members.Aggregate(Vector3.Zero, (sum, p) => sum + p) / members.Count + new Vector3(0f, 0.7f, 0f);
        var hallBounds = Editor.Scene.HallBounds() ?? new Aabb(new Vector3(-20, 0, -20), new Vector3(40, 30, 40));
        var inward = hallBounds.GetCenter() - centre;
        inward.Y = 0f;
        inward = inward.Length() < 0.5f ? new Vector3(1f, 0f, 1f) : inward.Normalized();
        _ambientCentre = centre;
        _ambientCamera = centre + inward * 9f + new Vector3(0f, 3.2f, 0f);
        if (!off)
        {
            System.IO.File.AppendAllText(file, string.Create(CultureInfo.InvariantCulture, $"{tag}|{_ambientCamera.X};{_ambientCamera.Y};{_ambientCamera.Z}|{_ambientCentre.X};{_ambientCentre.Y};{_ambientCentre.Z}\n"));
        }
        report["crowdFigures"] = bestCount;
        report["crowdCentre"] = new[] { Math.Round(centre.X, 1), Math.Round(centre.Y, 1), Math.Round(centre.Z, 1) };
        Editor.Scene.Camera.SetFreeView(_ambientCamera, _ambientCentre);
        Editor.Scene.Camera.Pose();
    }
}
