# PressureProbe — observation instrument for `Q-16-pressure-model`

A small plugin for the **reference install** that writes what the game reports for atmospheric pressure to CSV, so
`16` §5.5's stored pressure curve can be confirmed (or refuted) against behaviour. It is an observation tool
(`11` §4's disposable overlay), not part of Periapsis.

**Provenance.** Written from the game's public modding surface only; member names are code literals so the plugin
binds. No decompiled source was read. It records output, it does not interpret it.

## Build (once, on the machine that has the install)

```
dotnet build -c Release -p:KspInstall="<install root>" -o out
```

`<install root>` is the folder holding the game executable. The build references the install's public assemblies and
copies nothing from them. (Needs the .NET SDK; the first build restores the .NET Framework reference assemblies.)

## Run

1. **Back up or use a copy of the install** (`11` §4). Copy `out/PressureProbe.dll` to
   `<install>/GameData/PeriapsisObs/PressureProbe/PressureProbe.dll`. Stock GameData otherwise, no other mods.
2. Start the game, any sandbox save, launch any craft from the pad on the home body.
3. **Function sweep (30 seconds):** on the pad press **Alt+F10**. It calls the current body's own pressure and
   temperature functions every 100 m from 0 to the atmosphere depth and writes
   `<install>/PluginData/PressureProbe/sweep-<Body>-<time>.csv`. This is *function output*, not a readout.
4. **Flight log (the observation proper):** fly up through the atmosphere. Every 250 m of altitude change it writes a
   row of the values the flight readouts report. Any ascent will do: a rocket to 25 km covers the keyframes that
   matter most, a long climb to 40 km+ covers more. Ground to 12 km alone already separates the candidate models.
   Optional: **Alt+F11** writes a marker row.
5. Quit. The files are in `<install>/PluginData/PressureProbe/`. Delete the overlay folder afterwards.

Optional, for another body: repeat on `Duna` or `Eve` (the plugin logs whichever body the vessel is at).

## Compare

```
python ../pressureprobe-compare.py ../curvescan-output.txt flight-*.csv sweep-*.csv
```

It evaluates the stored curve (and temperature curve) at every recorded altitude and prints the relative error
per file. **Reading it:** a flight log agreeing to a fraction of a percent promotes `16` §5.5 from `[P]` to `[C]`
for the profile; a large error means the original computes pressure some other way, and the recorded
altitude/pressure pairs are the data for the next fit (`atmopressurefit.py` has the candidate models).
A sweep that agrees but a flight log that does not (or the reverse) is itself a finding: say which.

Record the run as `observations/OBS-<date>-pressure-profile.md` from `_TEMPLATE.md`: question `Q-16-pressure-model`,
the game's version string, the two CSVs' summaries, and the comparison output verbatim. The CSVs are plain numbers
and may be attached; they contain no game content.

## Auto-check (`PressureCurveCheck.cs`)

A second, self-contained file: it embeds the five stored pressure curves (data from `curvescan-output.txt`), and
when a flight scene starts (or on Alt+F10) it samples the build's own `GetPressure` at every keyframe altitude plus
199 points between, and prints **PASS/FAIL per body** (worst relative error, ≤ 0.5 % passes) to the log and to
`PluginData/PressureCurveCheck/result.txt`. No CSV, no comparison step. Drop it into the plugin project (or any
project holding the game's scripts) and run a flight scene. A pass in the original install is an observation; a
pass in the B-side reconstruction caps what cites it at `[P]` (same rule as `OBS-2026-10-03`, §0).

## Unity Editor menu check (`Editor/PressureCurveCheckMenu.cs`)

The same check as a menu item, for a Unity project that holds the game's scripts (the B-side reconstruction):
put the file under any `Editor` folder, then **Tools > Pressure Curve > Check**. PASS/FAIL per body goes to the
Console, the clipboard and `<project>/Logs/PressureCurveCheck.txt`. Bodies must exist in a scene: if none are found
it says so, and Play Mode in the flight scene fixes that. Compiled against the install's public assemblies with a
stand-in for the editor's `MenuItem` attribute; not run in a Unity project.
