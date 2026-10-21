// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Data.Robotics;
using Periapsis.Sim.Config;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Frames;
using Periapsis.Sim.Math;
using Periapsis.Sim.Physics;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Robotics;
using SimWorld = Periapsis.Sim.World.World;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 459, robotics step 7: the KAL controller. The program model and its closed-form playback (a cubic Hermite curve through keys with tangents, the shape of the original's curve keys), the saved forms (the original's
/// <c>ModuleRoboticController</c> module with <c>CONTROLLEDAXES</c>, the editor draft round trip, the flight record), the editing rules, and a KAL in a flight session: it drives a hinge as commands at the program's times (the
/// servo follows at its own speed limit, no overshoot), the loop modes, pause and stop, action groups, a dropped part reference, a split and a resume. The saved form and the action ids are read from the install's own crafts
/// (<see cref="KalInstall459Tests"/>); what the controller does with them is <c>[H]</c>, and the tests pin the rule as built, so an owner observation changes a named constant and these numbers with it.
/// </summary>
public class Kal459Tests
{
    private static KalProgram Sample()
    {
        var tracks = new List<KalTrack>
        {
            new("hinge-a", KalField.Target, new[] { new KalKey(0.0, 0.0), new KalKey(0.1 + 0.2, 1.0 / 3.0, Mode: KalTangents.Flat), new KalKey(1.0 / 7.0 + 2.0, -45.123456789012345, 1.5, -2.5, KalTangents.Free), new KalKey(10.0, 90.0, Mode: KalTangents.Step) }),
            new("hinge-a", KalField.Speed, new[] { new KalKey(0.0, 30.0), new KalKey(4.0, 180.0) }),
            new("piston-b", KalField.Target, new[] { new KalKey(0.0, 0.0), new KalKey(3.0, 0.8) }),
            new("rotor-c", KalField.TorqueLimit, new[] { new KalKey(0.0, 100.0), new KalKey(2.5, 40.0) }),
            new("blade-d", KalField.DeployAngle, new[] { new KalKey(0.0, 0.0), new KalKey(1.0, 25.0) }),
            new("rotor-c", KalField.Locked, new[] { new KalKey(0.0, 1.0, Mode: KalTangents.Step), new KalKey(5.0, 0.0, Mode: KalTangents.Step) }),
        };
        return new KalProgram(tracks, KalMode.PingPong, 0.5, 12.5, "priorityField = 3\nwindowSize = (600, 300)\n");
    }

    private static ConfigNode Reparse(ConfigNode node) =>
        ConfigParser.Parse(ConfigWriter.WriteToString(new ConfigFile(new ConfigElement[] { node }))).File!.Elements.OfType<ConfigNode>().Single();

    // ── The model ────────────────────────────────────────────────────────────────────

    [Fact]
    public void A_program_round_trips_through_the_saved_module_to_the_bit_and_a_state_keeps_its_play_head_and_pause()
    {
        var program = Sample();
        var node = Reparse(KalCodec.WriteModule(program, id => "pid-" + id, t => KalAxisNames.For(t.Field, RoboticKind.Hinge))!);
        var back = KalCodec.ReadModule(node, id => id.StartsWith("pid-", StringComparison.Ordinal) ? id.Substring(4) : null, out var dropped);
        Assert.Equal(0, dropped);
        Assert.Equal(program, back.Program);
        // Bit for bit, not just to a tolerance; the tangent modes are read back from the numbers.
        Assert.Equal(program.Tracks[0].Keys[1].Time, back.Program.Tracks[0].Keys[1].Time);
        Assert.Equal(program.Tracks[0].Keys[2].Value, back.Program.Tracks[0].Keys[2].Value);
        Assert.Equal(KalTangents.Free, back.Program.Tracks[0].Keys[2].Mode);
        Assert.Equal(KalTangents.Step, back.Program.Tracks[0].Keys[3].Mode);
        Assert.True(double.IsPositiveInfinity(back.Program.Tracks[0].Keys[3].OutTangent));
        Assert.Equal(KalMode.PingPong, back.Program.Mode);
        Assert.Equal(0.5, back.Program.Speed, 1e-12);
        Assert.Equal(12.5, back.Program.Length, 1e-12);
        // What the build does not understand is kept as read.
        Assert.Contains("priorityField = 3", back.Program.Extra);
        Assert.Contains("windowSize = (600, 300)", back.Program.Extra);
        Assert.Contains("sequencePlaySpeed = 50", ConfigWriter.WriteToString(new ConfigFile(new ConfigElement[] { node })));

        var state = new KalState(program, 4.123456789012345, KalRun.Paused, -1, true);
        var states = new Dictionary<string, ServoState> { ["kal"] = new ServoState(new RoboticSettings(), 0.0, Kal: state) };
        var reread = RoboticModuleCodec.ReadStates(Reparse(RoboticModuleCodec.WriteStates(states)!))!["kal"].Kal!;
        Assert.Equal(state, reread);
        Assert.Equal(state.PlayHead, reread.PlayHead);
    }

    [Fact]
    public void A_default_program_writes_nothing_and_an_unreadable_track_is_dropped_and_counted()
    {
        Assert.Null(KalCodec.WriteModule(KalProgram.Empty, id => id, t => "x"));
        Assert.Null(KalCodec.WriteModule(null, id => id, t => "x"));
        // A part the saver cannot name is not written (6 tracks, one on that part).
        var node = KalCodec.WriteModule(Sample(), id => id == "piston-b" ? null : id, t => KalAxisNames.For(t.Field, null))!;
        Assert.Equal(5, node.Nodes.First(n => n.Name == KalCodec.AxesNode).Nodes.Count(n => n.Name == KalCodec.AxisNode));
        // A part the reader cannot resolve is dropped and counted (two tracks name the rotor).
        var read = KalCodec.ReadModule(node, id => id == "rotor-c" ? null : id, out var dropped);
        Assert.Equal(2, dropped);
        Assert.Equal(3, read.Program.Tracks.Count);
        Assert.Equal(KalMode.PingPong, read.Program.Mode);
        Assert.Equal(12.5, read.Program.Length, 1e-12);
        // An axis this build does not drive is dropped and counted too.
        var odd = ConfigParser.Parse("""
            MODULE
            {
                name = ModuleRoboticController
                CONTROLLEDAXES
                {
                    AXIS
                    {
                        persistentId = 7
                        axisName = somethingElse
                        timeValueCurve
                        {
                            key = 0 0 0 1
                            key = 1 1 1 0
                        }
                    }
                }
            }
            """).File!.Elements.OfType<ConfigNode>().Single();
        Assert.Empty(KalCodec.ReadModule(odd, id => id, out var oddDropped).Program.Tracks);
        Assert.Equal(1, oddDropped);
    }

    [Fact]
    public void The_installs_own_module_text_reads_to_its_axes_with_the_mirrors_and_its_keys_to_their_tangent_modes()
    {
        // Two axes as the install saves them (Kerbodyne Rotodyne, trimmed): a part and its mirrors share a row, a key with equal slopes is free.
        const string text = """
            MODULE
            {
                name = ModuleRoboticController
                isEnabled = True
                displayName = KAL-1000 Controller
                sequencePosition = 0
                sequencePlaySpeed = 100
                sequenceLength = 5
                priorityField = 3
                windowPosition = (-522, -300)
                windowSize = (600, 300)
                stagingEnabled = True
                sequenceIsPlaying = False
                sequenceDirection = Forward
                sequenceLoopMode = Once
                ACTIONS
                {
                    TogglePlayAction
                    {
                        actionGroup = None
                        wasActiveBeforePartWasAdjusted = False
                    }
                }
                CONTROLLEDAXES
                {
                    AXIS
                    {
                        persistentId = 3368895507
                        moduleId = 2883775783
                        partNickName = Propeller Blade Type A
                        rowIndex = 0
                        axisName = deployAngle
                        SYMPARTS
                        {
                            symPersistentId = 3474244550
                            symPersistentId = 2480590834
                        }
                        timeValueCurve
                        {
                            key = 0 0 0 25
                            key = 0.102 10 25 25
                            key = 1 25 25 0
                        }
                    }
                    AXIS
                    {
                        persistentId = 1580572166
                        moduleId = 87818599
                        partNickName = R7000 Turboshaft Engine
                        rowIndex = 1
                        axisName = rpmLimit
                        timeValueCurve
                        {
                            key = 0 460 0 -60
                            key = 1 400 -60 0
                        }
                    }
                }
                CONTROLLEDACTIONS
                {
                }
            }
            """;
        var module = ConfigParser.Parse(text).File!.Elements.OfType<ConfigNode>().Single();
        var (program, state) = KalCodec.ReadModule(module, id => "p" + id, out var dropped);
        Assert.Equal(0, dropped);
        Assert.Equal(5.0, program.Length);
        Assert.Equal(1.0, program.Speed);
        Assert.Equal(KalMode.Once, program.Mode);
        Assert.Equal(KalRun.Stopped, state.Run);
        Assert.Equal(1, state.Direction);
        // The first axis names three parts (the row and its two mirrors): one track each, the same keys.
        Assert.Equal(4, program.Tracks.Count);
        Assert.Equal(new[] { "p3368895507", "p3474244550", "p2480590834", "p1580572166" }, program.Tracks.Select(t => t.PartId));
        Assert.Equal(new[] { KalField.DeployAngle, KalField.DeployAngle, KalField.DeployAngle, KalField.Target }, program.Tracks.Select(t => t.Field));
        var keys = program.Tracks[0].Keys;
        // The deploy angle's keys carry tangents that are not the straight lines between them: all three are free, and keep their numbers. The rotor's two are straight lines (slope -60).
        Assert.Equal(new[] { KalTangents.Free, KalTangents.Free, KalTangents.Free }, keys.Select(k => k.Mode));
        Assert.Equal(25.0, keys[1].InTangent);
        Assert.Equal(25.0, keys[1].OutTangent);
        Assert.Equal(new[] { KalTangents.Auto, KalTangents.Auto }, program.Tracks[3].Keys.Select(k => k.Mode));
        // The value in the middle of the first free segment (0 to 10 over 0.102 s, both tangents 25) is the midpoint by symmetry: 5.
        Assert.Equal(5.0, KalPlayback.Evaluate(program.Tracks[0], 0.051)!.Value, 1e-9);
        // The rotor's straight line from 460 to 400 rpm over a second.
        Assert.Equal(430.0, KalPlayback.Evaluate(program.Tracks[3], 0.5)!.Value, 1e-9);
        // The module's other fields are kept, its ACTIONS (the action groups') are not.
        Assert.Contains("priorityField = 3", program.Extra);
        Assert.Contains("CONTROLLEDACTIONS", program.Extra);
        Assert.DoesNotContain("TogglePlayAction", program.Extra);
        // And it writes back to the same numbers.
        var rewritten = KalCodec.ReadModule(Reparse(KalCodec.WriteModule(program, id => id, t => KalAxisNames.For(t.Field, null))!), id => id, out _).Program;
        Assert.Equal(program, rewritten);
    }

    [Fact]
    public void A_track_is_a_hermite_curve_of_its_keys_held_outside_them_a_step_key_holds_and_a_flat_key_eases()
    {
        var track = new KalTrack("p", KalField.Target, new[]
        {
            new KalKey(1.0, 10.0), new KalKey(3.0, 50.0, Mode: KalTangents.Step), new KalKey(5.0, 0.0, Mode: KalTangents.Flat), new KalKey(9.0, 100.0),
        });
        Assert.Equal(10.0, KalPlayback.Evaluate(track, 0.0)!.Value, 1e-12);
        Assert.Equal(10.0, KalPlayback.Evaluate(track, 1.0)!.Value, 1e-12);
        // Straight lines between two automatic neighbours.
        Assert.Equal(30.0, KalPlayback.Evaluate(track, 2.0)!.Value, 1e-12);
        Assert.Equal(50.0, KalPlayback.Evaluate(track, 3.0)!.Value, 1e-12);
        Assert.Equal(50.0, KalPlayback.Evaluate(track, 4.9)!.Value, 1e-12);
        Assert.Equal(0.0, KalPlayback.Evaluate(track, 5.0)!.Value, 1e-12);
        // 5 to 9 s: out tangent 0 (flat), in tangent 25 (the slope the next key was given). The curve at 6 and 7 s from the Hermite basis.
        Assert.Equal(10.9375, KalPlayback.Evaluate(track, 6.0)!.Value, 1e-9);
        Assert.Equal(37.5, KalPlayback.Evaluate(track, 7.0)!.Value, 1e-9);
        Assert.Equal(100.0, KalPlayback.Evaluate(track, 9.0)!.Value, 1e-12);
        Assert.Equal(100.0, KalPlayback.Evaluate(track, 99.0)!.Value, 1e-12);
        Assert.Null(KalPlayback.Evaluate(new KalTrack("p", KalField.Target, Array.Empty<KalKey>()), 1.0));
        // A free key's numbers are not touched by its neighbours.
        var free = new KalTrack("p", KalField.Target, new[] { new KalKey(0.0, 0.0, 0.0, 3.0, KalTangents.Free), new KalKey(2.0, 10.0, -1.0, 7.0, KalTangents.Free) });
        Assert.Equal(3.0, free.Keys[0].OutTangent);
        Assert.Equal(-1.0, free.Keys[1].InTangent);
    }

    [Fact]
    public void A_thousand_keys_are_searched_not_scanned_and_agree_with_the_scan()
    {
        var keys = Enumerable.Range(0, KalConstants.MaxKeysPerTrack).Select(i => new KalKey(i * 0.01, System.Math.Sin(i * 0.37) * 80.0)).ToArray();
        var track = new KalTrack("p", KalField.Target, keys);
        Assert.Equal(KalConstants.MaxKeysPerTrack, track.Keys.Count);
        var maxGap = 0.0;
        for (var t = 0.0; t < 10.5; t += 0.00731)
        {
            double expected;
            if (t <= keys[0].Time)
                expected = keys[0].Value;
            else if (t >= keys[^1].Time)
                expected = keys[^1].Value;
            else
            {
                var i = Array.FindLastIndex(keys, k => k.Time <= t);
                var u = (t - keys[i].Time) / (keys[i + 1].Time - keys[i].Time);
                expected = keys[i].Value + (keys[i + 1].Value - keys[i].Value) * u;
            }
            maxGap = System.Math.Max(maxGap, System.Math.Abs(expected - KalPlayback.Evaluate(track, t)!.Value));
        }
        Assert.True(maxGap < 1e-9, "the search and the scan differ by " + maxGap);
        // One more key than the bound is not kept.
        Assert.Equal(KalConstants.MaxKeysPerTrack, new KalTrack("p", KalField.Target, keys.Append(new KalKey(99.0, 1.0))).Keys.Count);
    }

    private static KalState Playing(KalMode mode, double length = 4.0, double speed = 1.0, int direction = 1) =>
        new(new KalProgram(new[] { new KalTrack("p", KalField.Target, new[] { new KalKey(0.0, 0.0), new KalKey(length, 100.0) }) }, mode, speed, length), 0.0, KalRun.Playing, direction);

    private static KalState Run(KalState s, double seconds, double dt = 0.02)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / dt); i++)
            s = KalPlayback.Advance(s, dt).State;
        return s;
    }

    [Fact]
    public void Once_stops_at_the_end_having_written_the_last_values_repeat_loops_at_the_period_and_ping_pong_reflects()
    {
        // Once: the step that reaches the end writes the last values and stops there.
        var s = Run(Playing(KalMode.Once), 3.98);
        Assert.Equal(KalRun.Playing, s.Run);
        var (end, write) = KalPlayback.Advance(s, 0.04);
        Assert.True(write);
        Assert.Equal(KalRun.Stopped, end.Run);
        Assert.Equal(4.0, end.PlayHead, 1e-12);
        Assert.Equal(100.0, KalPlayback.ValuesAt(end.Program, end.PlayHead)[0].Value, 1e-12);
        Assert.False(KalPlayback.Advance(end, 0.5).Write);

        // Repeat: the head is the time modulo the length, whatever the step.
        foreach (var dt in new[] { 0.02, 0.37, 1.3, 9.0 })
        {
            var loop = Run(Playing(KalMode.Loop), 18.0, dt);
            var steps = (int)System.Math.Round(18.0 / dt);
            Assert.Equal((steps * dt) % 4.0, loop.PlayHead, 1e-9);
        }

        // Ping-pong: out and back, the direction turns, the head is the fold of 2 L.
        var pp = Playing(KalMode.PingPong);
        var at = KalPlayback.Advance(pp, 5.0).State;
        Assert.Equal(3.0, at.PlayHead, 1e-12);
        Assert.Equal(-1, at.Direction);
        // Another 4 s from 3 going back: down to 0 (3 s), then 1 s out again.
        var again = KalPlayback.Advance(at, 4.0).State;
        Assert.Equal(1.0, again.PlayHead, 1e-9);
        Assert.Equal(1, again.Direction);
        var small = Run(pp, 11.0);
        var large = KalPlayback.Advance(pp, 11.0).State;
        Assert.Equal(large.PlayHead, small.PlayHead, 1e-9);
        Assert.Equal(large.Direction, small.Direction);
        // Backward play reflects at 0 and goes forward again.
        var back = Run(Playing(KalMode.PingPong, direction: -1) with { PlayHead = 1.0 }, 1.5);
        Assert.Equal(0.5, back.PlayHead, 1e-9);
        Assert.Equal(1, back.Direction);
    }

    [Fact]
    public void The_speed_scales_the_head_pause_holds_stop_resets_flipping_and_loop_modes_and_a_seek_writes_once()
    {
        var half = Run(Playing(KalMode.Once, length: 40.0, speed: 0.5), 10.0);
        Assert.Equal(5.0, half.PlayHead, 1e-9);
        // Speed is a share of full: nothing runs faster, nothing runs at zero.
        Assert.Equal(1.0, new KalProgram(Array.Empty<KalTrack>(), speed: 7.0).Speed);
        Assert.Equal(0.0, new KalProgram(Array.Empty<KalTrack>(), speed: -1.0).Speed);
        Assert.Equal(0.0, Run(Playing(KalMode.Once, speed: 0.0), 3.0).PlayHead);
        var paused = KalPlayback.Pause(half);
        Assert.Equal(KalRun.Paused, paused.Run);
        var (held, wrote) = KalPlayback.Advance(paused, 3.0);
        Assert.False(wrote);
        Assert.Equal(5.0, held.PlayHead, 1e-12);
        Assert.Equal(KalRun.Playing, KalPlayback.Toggle(paused).Run);
        Assert.Equal(KalRun.Paused, KalPlayback.Toggle(half).Run);
        var stopped = KalPlayback.Stop(half);
        Assert.Equal(0.0, stopped.PlayHead);
        Assert.Equal(KalRun.Stopped, stopped.Run);
        Assert.True(stopped.WriteDue);
        var (after, writeOnce) = KalPlayback.Advance(stopped, 0.02);
        Assert.True(writeOnce);
        Assert.False(after.WriteDue);
        Assert.False(KalPlayback.Advance(after, 0.02).Write);
        var sought = KalPlayback.Seek(paused, 12.0);
        Assert.Equal(12.0, sought.PlayHead, 1e-12);
        Assert.Equal(KalRun.Paused, sought.Run);
        Assert.Equal(40.0, KalPlayback.ToEnd(paused).PlayHead, 1e-12);
        Assert.Equal(0.0, KalPlayback.ToStart(paused).PlayHead, 1e-12);
        // The direction flips and the loop mode cycles once, repeat, ping-pong.
        Assert.Equal(-1, KalPlayback.ToggleDirection(half).Direction);
        Assert.Equal(KalMode.Loop, KalPlayback.ToggleMode(half).Program.Mode);
        Assert.Equal(KalMode.PingPong, KalPlayback.ToggleMode(KalPlayback.ToggleMode(half)).Program.Mode);
        Assert.Equal(KalMode.Once, KalPlayback.ToggleMode(KalPlayback.ToggleMode(KalPlayback.ToggleMode(half))).Program.Mode);
        // Playing a finished "once" program again starts it over, in either direction.
        var finished = Run(Playing(KalMode.Once), 5.0);
        Assert.Equal(0.0, KalPlayback.Play(finished, 1).PlayHead, 1e-12);
        Assert.Equal(4.0, KalPlayback.Play(KalPlayback.Stop(finished), -1).PlayHead, 1e-12);
    }

    [Fact]
    public void The_edits_keep_keys_in_time_order_and_settle_tangents_refuse_what_does_not_fit_and_ids_are_rewritten()
    {
        var program = KalEdit.AddTrack(KalProgram.Empty, "a", KalField.Target, 12.0);
        Assert.Single(program.Tracks);
        Assert.Equal(program, KalEdit.AddTrack(program, "a", KalField.Target, 1.0));
        program = KalEdit.AddKey(program, 0, 4.0, 40.0);
        program = KalEdit.AddKey(program, 0, 2.0, 20.0);
        Assert.Equal(new[] { 0.0, 2.0, 4.0 }, program.Tracks[0].Keys.Select(k => k.Time));
        // The straight-line keys' tangents follow the neighbours: a key between 12, 20, 40 has in 4 and out 10.
        Assert.Equal(4.0, program.Tracks[0].Keys[1].InTangent, 1e-12);
        Assert.Equal(10.0, program.Tracks[0].Keys[1].OutTangent, 1e-12);
        // A key at the same time replaces the one that stands.
        program = KalEdit.AddKey(program, 0, 2.0, 25.0);
        Assert.Equal(3, program.Tracks[0].Keys.Count);
        Assert.Equal(25.0, program.Tracks[0].Keys[1].Value);
        Assert.Equal(6.5, program.Tracks[0].Keys[1].InTangent, 1e-12);
        // Moving a key past another puts the keys in order again and says where it went.
        program = KalEdit.SetKey(program, 0, 1, program.Tracks[0].Keys[1] with { Time = 7.0 }, out var index);
        Assert.Equal(2, index);
        Assert.Equal(new[] { 0.0, 4.0, 7.0 }, program.Tracks[0].Keys.Select(k => k.Time));
        program = KalEdit.RemoveKey(program, 0, 0);
        Assert.Equal(2, program.Tracks[0].Keys.Count);
        Assert.Equal(program, KalEdit.RemoveKey(program, 5, 0));
        // A key set free keeps its numbers while its neighbours move.
        var free = KalEdit.SetKey(program, 0, 0, program.Tracks[0].Keys[0] with { InTangent = 2.0, OutTangent = 3.0, Mode = KalTangents.Free }, out _);
        free = KalEdit.AddKey(free, 0, 9.0, 0.0);
        Assert.Equal(3.0, free.Tracks[0].Keys[0].OutTangent);
        // Switches default to a held value, other fields to a straight line.
        var withSwitch = KalEdit.AddTrack(program, "a", KalField.Locked, 0.0);
        Assert.Equal(KalTangents.Step, withSwitch.Tracks[1].Keys[0].Mode);
        Assert.Equal(KalTangents.Auto, program.Tracks[0].Keys[0].Mode);
        // The bounds are the named constants.
        var full = KalProgram.Empty;
        for (var i = 0; i < KalConstants.MaxTracks + 5; i++)
            full = KalEdit.AddTrack(full, "p" + i, KalField.Target, 0.0);
        Assert.Equal(KalConstants.MaxTracks, full.Tracks.Count);
        var longTrack = KalEdit.AddTrack(KalProgram.Empty, "a", KalField.Target, 0.0);
        for (var i = 1; i < KalConstants.MaxKeysPerTrack + 5; i++)
            longTrack = KalEdit.AddKey(longTrack, 0, i, i);
        Assert.Equal(KalConstants.MaxKeysPerTrack, longTrack.Tracks[0].Keys.Count);
        // Docking renames the parts a track names.
        var renamed = withSwitch.RenameParts(new Dictionary<string, string> { ["a"] = "b" });
        Assert.All(renamed.Tracks, t => Assert.Equal("b", t.PartId));
        Assert.Equal(2, withSwitch.Missing(id => id != "a").Count);
        // A pasted free key becomes a straight-line key, a pasted step key stays a step.
        Assert.Equal(KalTangents.Auto, KalEdit.PasteKey(program, 0, new KalKey(1.0, 3.0, 1.0, 1.0, KalTangents.Free), 8.0).Tracks[0].Keys.Last().Mode);
    }

    // ── The part, the editor and the craft ───────────────────────────────────────────

    private const string Parts = """
        PART
        {
            name = flightPod
            title = Pod
            category = Pods
            mass = 0.5
            node_stack_top = 0, 0.5, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -0.5, 0, 0, -1, 0, 1
            node_stack_left = -0.5, 0, 0, -1, 0, 0, 1
            node_stack_right = 0.5, 0, 0, 1, 0, 0, 1
            RESOURCE
            {
                name = ElectricCharge
                amount = 100
                maxAmount = 100
                flowMode = ALL_VESSEL
            }
        }
        PART
        {
            name = flightTank
            title = Tank
            category = Propulsion
            mass = 1.0
            node_stack_top = 0, 1, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -1, 0, 0, -1, 0, 1
        }
        PART
        {
            name = demoKal
            title = KAL
            category = Control
            mass = 0.01
            mapActionsToSymmetryParts = false
            node_stack_top = 0, 0.1, 0, 0, 1, 0, 1
            node_stack_bottom = 0, -0.1, 0, 0, -1, 0, 1
            MODULE
            {
                name = ModuleRoboticController
                RESOURCE
                {
                    name = ElectricCharge
                    rate = 0.1
                }
            }
        }
        """;

    private static PartCatalogue Catalogue() => PartCatalogue.FromText(Parts + ServoKinematics432Tests.PartsText);

    [Fact]
    public void The_install_style_part_reads_as_a_controller_and_offers_the_twelve_actions_the_installs_crafts_name()
    {
        var kal = Catalogue().ByName["demoKal"];
        Assert.NotNull(kal.Robotics!.Controller);
        Assert.Equal(0.1, kal.Robotics.Controller!.ElectricChargeRate, 1e-12);
        Assert.False(kal.Robotics.Controller.MapActionsToSymmetryParts);
        var names = ActionCatalogue.For(kal).Where(a => a.Key.Module == "ModuleRoboticController").Select(a => a.Key.Action).ToList();
        Assert.Equal(
            new[]
            {
                "TogglePlayAction", "ToggleLoopModeAction", "ToggleDirectionAction", "PlaySequenceAction", "StopSequenceAction", "SequenceForwardAction", "SequenceReverseAction",
                "SequenceLoopOnceAction", "SequenceLoopRepeatAction", "SequenceLoopPingPongAction", "SequencePlaySpeedZeroAction", "SequencePlaySpeedFullAction",
            },
            names);
    }

    [Fact]
    public void A_program_in_the_editor_draft_is_written_with_persistent_ids_and_read_back_never_fanned_out_over_symmetry()
    {
        var catalogue = Catalogue();
        var draft = new EditorAssemblyDraft();
        var pod = draft.PlaceRoot("flightPod", 0.5);
        AttachmentNode Node(string part, string key) => catalogue.ByName[part].GetAttachmentNodes().First(n => n.Key == key);
        var hinge = draft.Attach(pod, Node("flightPod", "node_stack_top"), "demoHinge", Node("demoHinge", "node_stack_bottom"), 0.1);
        var tank = draft.Attach(hinge, Node("demoHinge", "node_stack_top"), "flightTank", Node("flightTank", "node_stack_bottom"), 1.0);
        var kal = draft.Attach(pod, Node("flightPod", "node_stack_bottom"), "demoKal", Node("demoKal", "node_stack_top"), 0.01);
        var program = new KalProgram(new[]
        {
            new KalTrack(hinge, KalField.Target, new[] { new KalKey(0.0, 0.0), new KalKey(3.0, 90.0) }),
            new KalTrack(hinge, KalField.Motor, new[] { new KalKey(0.0, 1.0, Mode: KalTangents.Step), new KalKey(2.0, 0.0, Mode: KalTangents.Step) }),
            new KalTrack("gone-entry", KalField.Target, new[] { new KalKey(0.0, 1.0) }),
        }, KalMode.Loop, 0.5, 8.0);
        draft.SetKalProgram(kal, program);
        Assert.Equal(program, draft.KalProgramOf(kal));
        Assert.Null(draft.KalProgramOf(tank));

        var text = EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "t").ToConfigString();
        Assert.Contains("name = ModuleRoboticController", text);
        Assert.Contains("sequenceLoopMode = Repeat", text);
        Assert.Contains("sequencePlaySpeed = 50", text);
        Assert.Contains("sequenceLength = 8", text);
        Assert.Contains("axisName = targetAngle", text);
        // The track whose part is not in the craft is not written; the other two name the hinge by its persistentId, which the hinge's PART carries.
        Assert.Equal(2, text.Split("axisName = ").Length - 1);
        Assert.DoesNotContain("gone-entry", text);
        var hingeBlock = text.Substring(text.IndexOf("part = demoHinge", StringComparison.Ordinal));
        Assert.Contains("persistentId = ", hingeBlock.Substring(0, hingeBlock.IndexOf("pos = ", StringComparison.Ordinal)));
        var loaded = (EditorAssemblyDraftCraftLoader.LoadResult.Success)EditorAssemblyDraftCraftLoader.Load(CraftDocument.Parse(text), catalogue);
        var reloaded = loaded.Draft;
        var reloadedKal = reloaded.Entries.First(e => e.PartName == "demoKal");
        var reloadedHinge = reloaded.Entries.First(e => e.PartName == "demoHinge");
        var back = reloaded.KalProgramOf(reloadedKal.EntryId)!;
        Assert.Equal(2, back.Tracks.Count);
        Assert.All(back.Tracks, t => Assert.Equal(reloadedHinge.EntryId, t.PartId));
        Assert.Equal(KalMode.Loop, back.Mode);
        Assert.Equal(0.5, back.Speed, 1e-12);
        Assert.Equal(8.0, back.Length, 1e-12);
        Assert.Equal(program.Tracks[0].Keys, back.Tracks[0].Keys);
        // A craft with no program has no module at all.
        draft.SetKalProgram(kal, null);
        Assert.DoesNotContain("ModuleRoboticController", EditorAssemblyDraftCraftWriter.Write(draft, catalogue, "t").ToConfigString());
        // The editor's window row.
        var model = PartWindowModel.BuildEditor(draft, kal, catalogue.ByName["demoKal"], "KAL", null);
        Assert.Contains(model.Actions, a => a.Id == PartWindowModel.EditorActionKalOpen);
        Assert.Null(PartWindowModel.ApplyEditor(draft, kal, catalogue.ByName["demoKal"], PartWindowModel.EditorActionKalOpen));
    }

    // ── In flight ────────────────────────────────────────────────────────────────────

    private const string BodyText = """
        BODY
        {
            id = 2
            name = Earth
            mu = 3.5316e12
            radius = 600000
            soi = 84159286
            parent = 0
            rotPeriod = 21600
        }
        """;

    /// <summary>A KAL module body: the sequence fields and the axes (each <c>persistentId</c>, <c>axisName</c> and its keys as <c>t v in out</c> lines).</summary>
    private static string Module(string mode = "Once", double length = 5.0, double speedPercent = 100.0, params (string Part, string Axis, string[] Keys)[] axes)
    {
        var ci = CultureInfo.InvariantCulture;
        var text = $"        sequenceLength = {length.ToString(ci)}\n        sequencePlaySpeed = {speedPercent.ToString(ci)}\n        sequenceLoopMode = {mode}\n        CONTROLLEDAXES\n        {{\n";
        foreach (var (part, axis, keys) in axes)
            text += $"            AXIS\n            {{\n                persistentId = {part}\n                axisName = {axis}\n                timeValueCurve\n                {{\n{string.Concat(keys.Select(k => "                    key = " + k + "\n"))}                }}\n            }}\n";
        return text + "        }\n";
    }

    private static readonly string[] ZeroToNinety = { "0 0 0 30", "3 90 30 0" };

    private static string CraftText(string? kalModuleBody = null, string extraParts = "", string extraLinks = "") => $$"""
        ship = Armed
        version = periapsis-test
        type = VAB

        PART
        {
            part = flightPod_1
            persistentId = 1001
            pos = 0,-1,0
            rot = 0,0,0,1
            link = demoHinge_2
            link = demoKal_4
            {{extraLinks}}
        }
        PART
        {
            part = demoHinge_2
            persistentId = 1002
            pos = 0,0,0
            rot = 0,0,0,1
            link = flightTank_3
        }
        PART
        {
            part = flightTank_3
            persistentId = 1003
            pos = 0,1.5,0
            rot = 0,0,0,1
        }
        PART
        {
            part = demoKal_4
            persistentId = 1004
            pos = 0.6,-1,0
            rot = 0,0,0,1
            MODULE
            {
                name = ModuleRoboticController
        {{kalModuleBody ?? Module(axes: new[] { ("1002", "targetAngle", ZeroToNinety) })}}
            }
        }
        {{extraParts}}
        """;

    private const int P = DemoFreePlaySession.PrimaryVesselIndex;
    private const string Hinge = "demoHinge_2", Kal = "demoKal_4", Tank = "flightTank_3";

    private static IReadOnlyDictionary<string, RoboticJointGeometry> Geometry() => new Dictionary<string, RoboticJointGeometry>(StringComparer.Ordinal)
    {
        ["demoHinge"] = new RoboticJointGeometry
        {
            PartName = "demoHinge",
            Pivot = new RoboticVector(0, 0, 0),
            Axis = new RoboticVector(1, 0, 0),
            MovingBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, 0, -0.3), new RoboticVector(0.3, 0.5, 0.3)) },
            BaseBoxes = new[] { new RoboticBox(new RoboticVector(-0.3, -0.5, -0.3), new RoboticVector(0.3, 0, 0.3)) },
        },
    };

    private static DemoFreePlaySession CreateSession(string? craft = null)
    {
        var catalogue = Catalogue();
        var densities = CraftResourceBuilder.DensityMap(ResourceDefinitionConfig.ParseAll(TestCraftHelper.TestResourcesText));
        var dir = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "periapsis-459-" + Guid.NewGuid().ToString("N"));
        System.IO.Directory.CreateDirectory(dir);
        var craftPath = System.IO.Path.Combine(dir, "kal.craft");
        System.IO.File.WriteAllText(craftPath, craft ?? CraftText());
        var s = DemoFreePlaySession.Create(
            bodyId: 2, altitudeAboveSurface: DemoFreePlaySession.DefaultAltitudeMetres, bodiesConfigText: BodyText, spawnOnPad: false, elevationSampler: null,
            externalCraftPath: craftPath, externalPartCatalogue: catalogue, externalResourceDensities: densities,
            physicsConfig: DemoFreePlayRotationTests.MinimalPhysics());
        s.RoboticGeometryByPartName = Geometry();
        var position = new Vec3(600_000.0 + 1.5, 0, 0);
        s.SetPrimaryPhysics(new PhysicsState(2, position, BodyFixedFrame.SurfaceVelocity(position, 21600), s.UniversalTime, s.PrimaryInventory?.TotalMassKg ?? 800));
        s.SetPrimaryAttitude(Quat.FromAxisAngle(Vec3.UnitY, System.Math.PI / 2));
        return s;
    }

    private static void Step(DemoFreePlaySession s, double seconds)
    {
        for (var i = 0; i < (int)System.Math.Round(seconds / 0.02); i++)
            s.Step(0.02);
    }

    private static KalInfo Info(DemoFreePlaySession s) => s.GetKalInfo(P, Kal)!.Value;

    private static double Coordinate(DemoFreePlaySession s) => s.GetServoInfo(P, Hinge)!.Value.Coordinate;

    [Fact]
    public void A_craft_with_a_program_launches_with_the_kal_stopped_at_the_start_and_a_craft_without_one_has_a_stopped_empty_kal()
    {
        var s = CreateSession();
        var info = Info(s);
        Assert.Equal(KalRun.Stopped, info.Run);
        Assert.Equal(0.0, info.PlayHead);
        Assert.Equal(5.0, info.Duration, 1e-12);
        Assert.Equal(1, info.Tracks);
        Assert.Equal(0, info.Missing);
        Assert.Equal(1.0, info.Speed);
        var empty = CreateSession(CraftText(kalModuleBody: ""));
        Assert.Equal(0, Info(empty).Tracks);
        Assert.Null(empty.GetKalInfo(P, Hinge));
        Assert.Contains("stopped", DemoFreePlaySession.KalLineText(info));
        // The track resolved the hinge by its persistentId; the craft's own saved play state (here: playing, at 1 s, in reverse) is kept.
        var saved = CreateSession(CraftText(Module(length: 4.0, axes: new[] { ("1002", "targetAngle", ZeroToNinety) }).Replace("sequenceLength", "sequencePosition = 1\n        sequenceIsPlaying = True\n        sequenceDirection = Reverse\n        sequenceLength")));
        Assert.Equal(KalRun.Playing, Info(saved).Run);
        Assert.Equal(-1, Info(saved).Direction);
        Assert.Equal(1.0, Info(saved).PlayHead, 1e-12);
    }

    [Fact]
    public void A_linear_two_key_program_drives_a_hinge_to_ninety_in_three_seconds_and_a_slow_servo_trails_it_at_its_limit_without_overshoot()
    {
        // A servo faster than the program keeps up: the target is where the program is, the joint follows to a step.
        var fast = CreateSession();
        Assert.Null(fast.ChangeServoSettings(P, Hinge, r => r with { Speed = 180.0 }));
        Assert.Null(fast.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward));
        Step(fast, 1.5);
        Assert.Equal(45.0, Coordinate(fast), 1.0);
        Assert.Equal(1.5, Info(fast).PlayHead, 0.03);
        Step(fast, 1.6);
        // The program runs its whole length (5 s) and holds its last value; the joint stands on it.
        Assert.Equal(90.0, Coordinate(fast), 1e-9);
        Step(fast, 2.0);
        Assert.Equal(KalRun.Stopped, Info(fast).Run);
        Assert.Equal(5.0, Info(fast).PlayHead, 1e-9);
        Assert.Equal(90.0, Coordinate(fast), 1e-9);

        // A slow servo (20 deg/s against the program's 30 deg/s): it trails at its limit, never passes the program's value, and gets to 90 at 4.5 s.
        var slow = CreateSession();
        Assert.Null(slow.ChangeServoSettings(P, Hinge, r => r with { Speed = 20.0 }));
        Assert.Null(slow.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward));
        var worst = double.NegativeInfinity;
        for (var i = 0; i < 150; i++)
        {
            slow.Step(0.02);
            var t = (i + 1) * 0.02;
            var program = System.Math.Min(30.0 * t, 90.0);
            worst = System.Math.Max(worst, Coordinate(slow) - program);
        }
        Assert.True(worst <= 1e-9, "the joint went past the program by " + worst);
        Assert.Equal(60.0, Coordinate(slow), 0.5);
        Step(slow, 1.52);
        Assert.Equal(90.0, Coordinate(slow), 1e-9);
        // The settings carry the program's last command (the KAL wrote it).
        Assert.Equal(90.0, slow.World.Vessels[P].ServoStates![Hinge].Settings.Target!.Value, 1e-9);
    }

    [Fact]
    public void A_playing_kal_draws_charge_and_with_the_pool_empty_the_play_head_freezes()
    {
        var s = CreateSession(CraftText(Module("Repeat", 4.0, 100.0, ("1002", "targetAngle", new[] { "0 0 0 10", "4 40 10 0" }))));
        Assert.Equal(0.0, s.LastKalDrawRate);
        s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlay);
        Step(s, 0.5);
        Assert.Equal(0.1, s.LastKalDrawRate, 1e-12);
        Assert.Equal(0.1, Info(s).EcPerSecond, 1e-12);
        // Drain the pool: the head stops where it is.
        s.SetPooledEc(0.0);
        s.Step(0.02);
        var head = Info(s).PlayHead;
        Step(s, 1.0);
        Assert.Equal(head, Info(s).PlayHead, 1e-12);
        Assert.True(Info(s).NoPower);
        Assert.Equal(0.0, s.LastKalDrawRate);
        Assert.Contains("no power", DemoFreePlaySession.KalLineText(Info(s)));
    }

    [Fact]
    public void Repeat_ping_pong_once_pause_stop_and_the_flip_actions_in_a_session()
    {
        string Body(string mode) => Module(mode, 2.0, 100.0, ("1002", "targetAngle", new[] { "0 0 0 30", "2 60 30 0" }));
        var loop = CreateSession(CraftText(Body("Repeat")));
        Assert.Null(loop.ChangeServoSettings(P, Hinge, r => r with { Speed = 180.0 }));
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        Step(loop, 5.0);
        Assert.Equal(1.0, Info(loop).PlayHead, 0.03);
        Assert.Equal(KalRun.Playing, Info(loop).Run);
        // Pause holds, resume goes on, stop resets the head and writes the start values.
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalToggle);
        var held = Info(loop).PlayHead;
        Step(loop, 1.0);
        Assert.Equal(held, Info(loop).PlayHead, 1e-12);
        Assert.Equal(KalRun.Paused, Info(loop).Run);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalStop);
        Step(loop, 0.1);
        Assert.Equal(0.0, Info(loop).PlayHead);
        Assert.Equal(0.0, loop.World.Vessels[P].ServoStates![Hinge].Settings.Target!.Value, 1e-9);
        // The loop mode actions set and cycle the mode, the speed actions set the ends, the direction flips.
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalLoopPingPong);
        Assert.Equal(KalMode.PingPong, Info(loop).Mode);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalToggleLoopMode);
        Assert.Equal(KalMode.Once, Info(loop).Mode);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalLoopRepeat);
        Assert.Equal(KalMode.Loop, Info(loop).Mode);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalLoopOnce);
        Assert.Equal(KalMode.Once, Info(loop).Mode);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalSpeedZero);
        Assert.Equal(0.0, Info(loop).Speed);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalSpeedFull);
        Assert.Equal(1.0, Info(loop).Speed);
        loop.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalToggleDirection);
        Assert.Equal(-1, Info(loop).Direction);

        var pingPong = CreateSession(CraftText(Body("PingPong")));
        pingPong.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        Step(pingPong, 3.0);
        Assert.Equal(1.0, Info(pingPong).PlayHead, 0.03);
        Assert.Equal(-1, Info(pingPong).Direction);
        pingPong.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayReverse);
        Step(pingPong, 0.5);
        Assert.Equal(0.5, Info(pingPong).PlayHead, 0.03);

        var once = CreateSession(CraftText(Body("Once")));
        // Reverse from the start of a "once" program starts at the end and runs back to 0, where it stops.
        once.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayReverse);
        Step(once, 0.5);
        Assert.Equal(1.5, Info(once).PlayHead, 0.03);
        Assert.Equal(KalRun.Playing, Info(once).Run);
        Step(once, 2.0);
        Assert.Equal(KalRun.Stopped, Info(once).Run);
        Assert.Equal(0.0, Info(once).PlayHead, 1e-9);
        once.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        Step(once, 5.0);
        Assert.Equal(KalRun.Stopped, Info(once).Run);
        Assert.Equal(2.0, Info(once).PlayHead, 1e-9);
    }

    [Fact]
    public void A_kal_play_assigned_to_custom_group_one_plays_in_flight_and_each_listed_action_is_offered()
    {
        var s = CreateSession();
        var map = new Dictionary<string, ActionAssignments>();
        var def = Catalogue().ByName["demoKal"];
        var action = ActionCatalogue.For(def).Single(a => a.Key.Action == "SequenceForwardAction");
        map[Kal] = ActionCatalogue.Set(null, action, ActionGroupFlags.Custom01);
        s.World.SetActionAssignments(P, map);
        Assert.Single(s.ActionGroupEntries(P, ActionGroupFlags.Custom01));
        var result = s.TriggerActionGroup(ActionGroupFlags.Custom01);
        Assert.Equal(1, result.Ran);
        Assert.Equal(KalRun.Playing, Info(s).Run);
        Step(s, 1.0);
        Assert.Equal(1.0, Info(s).PlayHead, 0.03);
        var offered = s.GetAvailableActions(P, Kal).Select(a => a.ActionId).ToList();
        foreach (var id in new[] { DemoFreePlaySession.ActionKalToggle, DemoFreePlaySession.ActionKalPlayForward, DemoFreePlaySession.ActionKalPlayReverse, DemoFreePlaySession.ActionKalStop, DemoFreePlaySession.ActionKalOpenEditor })
            Assert.Contains(id, offered);
    }

    [Fact]
    public void A_dropped_part_reference_loads_warns_once_and_the_other_tracks_play()
    {
        var s = CreateSession(CraftText(Module(length: 3.0, axes: new[] { ("9999", "targetAngle", new[] { "0 0 0 1", "3 5 1 0" }), ("1002", "targetAngle", ZeroToNinety) })));
        Assert.Equal(1, Info(s).Tracks);
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Speed = 180.0 }));
        s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        Step(s, 3.1);
        Assert.Equal(90.0, Coordinate(s), 1e-9);
        // The part is gone later (after a split): the track is kept and skipped, and the message is posted once.
        var kept = new KalProgram(new[] { new KalTrack("noSuchPart_9", KalField.Target, new[] { new KalKey(0.0, 1.0) }), s.GetKalState(P, Kal)!.Program.Tracks[0] });
        Assert.Null(s.SetKalProgram(P, Kal, kept));
        Assert.Equal(1, Info(s).Missing);
        s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalStop);
        s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        Step(s, 1.0);
        Step(s, 1.0);
        Assert.Equal(1, s.Messages.NewestFirst().Count(m => m.Title == "KAL tracks skipped"));
        Assert.Contains("skipped", DemoFreePlaySession.KalLineText(Info(s)));
        Assert.Equal(60.0, s.World.Vessels[P].ServoStates![Hinge].Settings.Target!.Value, 1.0);
    }

    [Fact]
    public void Two_kals_on_one_field_the_one_later_in_part_order_wins_and_a_program_can_be_replaced_in_flight()
    {
        // A second KAL later in the part list writes the same field with another program.
        var second = $$"""
            PART
            {
                part = demoKal_5
                persistentId = 1005
                pos = -0.6,-1,0
                rot = 0,0,0,1
                MODULE
                {
                    name = ModuleRoboticController
            {{Module(axes: new[] { ("1002", "targetAngle", new[] { "0 10 0 0", "3 10 0 0" }) })}}
                }
            }
            """;
        var s = CreateSession(CraftText(extraParts: second, extraLinks: "link = demoKal_5"));
        Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Speed = 180.0 }));
        s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
        s.ExecuteAction(P, "demoKal_5", DemoFreePlaySession.ActionKalPlayForward);
        Step(s, 2.0);
        var order = s.World.Vessels[P].AssemblyParts!.Select(p => p.PartInstanceId).ToList();
        var later = order.IndexOf("demoKal_5") > order.IndexOf(Kal) ? 10.0 : 60.0;
        Assert.Equal(later, s.World.Vessels[P].ServoStates![Hinge].Settings.Target!.Value, 1e-9);

        // Replace the first KAL's program while it plays: the head is kept inside the new program.
        var next = new KalProgram(new[] { new KalTrack(Hinge, KalField.Target, new[] { new KalKey(0.0, 0.0), new KalKey(1.0, 5.0) }) }, length: 1.5);
        Assert.Null(s.SetKalProgram(P, Kal, next));
        Assert.Equal(1.5, Info(s).PlayHead, 1e-9);
        Assert.Equal(next, s.GetKalState(P, Kal)!.Program);
        Assert.Equal("not a KAL", s.SetKalProgram(P, Hinge, next));
    }

    [Fact]
    public void A_kal_saved_mid_play_resumes_to_the_bit_and_goes_with_its_part_through_a_split_and_the_flight_save()
    {
        var straight = CreateSession();
        var resumed = CreateSession();
        foreach (var s in new[] { straight, resumed })
        {
            Assert.Null(s.ChangeServoSettings(P, Hinge, r => r with { Speed = 25.0 }));
            s.ExecuteAction(P, Kal, DemoFreePlaySession.ActionKalPlayForward);
            Step(s, 1.0);
        }
        // Through the flight record: write the states, read them back, put them on the other session.
        var states = RoboticModuleCodec.ReadStates(Reparse(RoboticModuleCodec.WriteStates(resumed.World.Vessels[P].ServoStates)!))!;
        resumed.World.SetServoStates(P, states);
        Step(straight, 1.0);
        Step(resumed, 1.0);
        Assert.Equal(Info(straight).PlayHead, Info(resumed).PlayHead, 1e-9);
        Assert.Equal(Coordinate(straight), Coordinate(resumed), 1e-9);
        var a = straight.World.Vessels[P].AssemblyParts!.First(p => p.PartInstanceId == Tank).LocalPose;
        var b = resumed.World.Vessels[P].AssemblyParts!.First(p => p.PartInstanceId == Tank).LocalPose;
        Assert.True((a.Position - b.Position).Magnitude < 1e-9);

        // The whole flight save: the program is in the file and comes back.
        var saved = straight.World.ToFlightSaveText();
        Assert.Contains("sequencePosition", saved);
        var loaded = SimWorld.FromFlightSave(saved, straight.World.Bodies);
        var kalState = loaded.Vessels[0].ServoStates![Kal].Kal!;
        Assert.Equal(straight.GetKalState(P, Kal), kalState);

        // A split: the KAL stays with the vessel that holds its part; the piece without it has no KAL record.
        var debris = straight.World.DecouplerSplit(P, new[] { Hinge });
        Assert.Equal(1, debris);
        var withKal = straight.World.Vessels.Where(v => v.AssemblyParts!.Any(p => p.PartInstanceId == Kal)).ToList();
        Assert.Single(withKal);
        Assert.NotNull(withKal[0].ServoStates![Kal].Kal);
    }

    [Fact]
    public void A_dock_renames_the_parts_a_kal_track_names()
    {
        var states = new Dictionary<string, ServoState>
        {
            ["kal"] = new ServoState(new RoboticSettings(), 0.0, Kal: new KalState(new KalProgram(new[] { new KalTrack("b-hinge", KalField.Target, new[] { new KalKey(0.0, 1.0) }) }))),
        };
        var renamed = new Dictionary<string, string> { ["b-hinge"] = "b-hinge#2", ["kal"] = "kal#2" };
        var method = typeof(SimWorld).GetMethod("RenameServoStates", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;
        var result = (IReadOnlyDictionary<string, ServoState>)method.Invoke(null, new object?[] { states, renamed })!;
        Assert.Equal("b-hinge#2", result["kal#2"].Kal!.Program.Tracks[0].PartId);
    }
}
