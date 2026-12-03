// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Godot;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1647, <c>-harness science -science-script modroundtrip -mods-roundtrip play|resume</c>: the flight half of a save and resume with the native mod
/// layer, across two launches of the head on one <c>-saves</c> folder. The play run (with <c>-craft</c> naming a craft with the scanning mod's radar
/// altimeter, a B9 part and a heat sink, <c>-site orbit</c>) starts the scanner and switches the part's subtype through the mods' own methods, flies on,
/// records what the mods hold (<see cref="ModStateProbe"/>) and saves the game as F5 does. The resume run (<c>-resume-game sandbox</c>: the flight is
/// that save, not a new launch) reads the same and compares: coverage kept (not less), still scanning, the same subtype, the same heat loops (id,
/// nominal temperature, members), the battery mod's vessel data built, no mod exception. The record is <c>mods-flight-roundtrip.json</c> in the saves folder.
/// </summary>
public sealed partial class ScienceCheck
{
    /// <summary>Set by the boot: F5's save of the flight's game (true when written).</summary>
    public Func<bool>? SaveGame { get; set; }

    /// <summary>The part name prefixes the round trip reads (the craft's parts).</summary>
    public const string RoundTripScanner = "scansat-radar-poseidon-3b-1", RoundTripSwitch = "B9_Aero_HL_Extension_A", RoundTripSink = "systemheat-sink-1";

    private static string ModRoundTripFile =>
        Path.Combine(FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-saves") ?? Path.GetTempPath(), "mods-flight-roundtrip.json");

    private void BuildModRoundTripScript()
    {
        var phase = FlowCheckInput.Arg(OS.GetCmdlineUserArgs(), "-mods-roundtrip") ?? "play";
        NativeModuleProvider? Native() => ExternalModules.Provider as NativeModuleProvider;
        ModStateProbe.State Read() => ModStateProbe.Read(Native()!, RoundTripScanner, RoundTripSwitch, RoundTripSink);
        object Describe(ModStateProbe.State s) => new
        {
            s.Coverage, s.Scanning, s.Subtype, s.SinkSaved, s.DbsReady,
            Loops = s.Loops.Select(l => $"loop {l.Id}: nominal {l.Nominal:F3} K, {l.Members} members, {l.Temperature:F2} K").ToArray(),
        };
        _script.Add(("mod layer", () =>
        {
            Check("mod layer", Native()?.World is not null, "the native mod layer runs the flight (PERIAPSIS_MODHOST_NATIVE=1)");
            return 30;
        }));
        if (phase == "play")
        {
            _script.Add(("start scan and switch subtype", () =>
            {
                var native = Native();
                if (native is null)
                    return 0;
                Check("scanner started", ModStateProbe.StartScan(native, RoundTripScanner), RoundTripScanner);
                Check("subtype switched", ModStateProbe.SwitchSubtype(native, RoundTripSwitch, "MonoPropellant"), RoundTripSwitch + " to MonoPropellant");
                return 300; // ten seconds of flight with the scanner on
            }));
            _script.Add(("record and save", () =>
            {
                if (Native() is null)
                    return 0;
                var s = Read();
                Check("scanning", s.Scanning && s.Coverage > 0, $"coverage {s.Coverage:F4} %");
                Check("subtype", s.Subtype == "MonoPropellant", s.Subtype);
                Check("heat loop runs", s.Loops.Count > 0, ModStateProbe.HeatModuleMembers(Native()!.World!.Vessel));
                Check("battery data", s.DbsReady, "vessel data built");
                File.WriteAllText(ModRoundTripFile, JsonSerializer.Serialize(s));
                _steps.Add(new System.Collections.Generic.Dictionary<string, object?> { ["step"] = "played", ["state"] = Describe(s) });
                Check("saved", SaveGame?.Invoke() == true, "F5's save of the flight");
                Shot("modroundtrip-play");
                return 10;
            }));
        }
        else
        {
            _script.Add(("compare after the resume", () =>
            {
                var native = Native();
                if (native is null)
                    return 0;
                var before = File.Exists(ModRoundTripFile) ? JsonSerializer.Deserialize<ModStateProbe.State>(File.ReadAllText(ModRoundTripFile)) : null;
                Check("play record", before is not null, ModRoundTripFile);
                if (before is null)
                    return 0;
                var after = Read();
                _steps.Add(new System.Collections.Generic.Dictionary<string, object?> { ["step"] = "resumed", ["before"] = Describe(before), ["after"] = Describe(after) });
                Check("coverage kept", after.Coverage >= before.Coverage - 1e-9 && after.Coverage > 0, $"{before.Coverage:F4} % -> {after.Coverage:F4} %");
                Check("still scanning", after.Scanning, "the scanner's state");
                Check("same subtype", after.Subtype == before.Subtype, $"{before.Subtype} -> {after.Subtype}");
                string Key(ModStateProbe.State s) => string.Join(" ", s.Loops.Select(l => $"{l.Id}/{l.Nominal:F3}/{l.Members}"));
                Check("same heat loops", after.Loops.Count > 0 && Key(after) == Key(before), $"{Key(before)} -> {Key(after)}");
                Check("battery data", after.DbsReady, "vessel data built");
                Check("no mod exception", native.Digest.Groups.Count == 0, "groups " + native.Digest.Groups.Count + ": "
                    + string.Join(" | ", native.Digest.Groups.Take(5).Select(g => g.Type + " " + g.ModFrame)));
                Shot("modroundtrip-resume");
                return 10;
            }));
        }
    }
}
