# 1911: merge the MechJeb burn-vector and TweakScale error branches, one full ascent run

Branch `1911-mechjeb-orbit-merge`, from `origin/experimental-native-modssupport` (2cd52338). Not pushed.

## Goal

Put 1902, 1906 and 1909 (the MechJeb ignition, circularise and burn-vector work) and 1908 (TweakScale errors) on one branch, check that
it builds clean and the quick tier passes, and run one full MechJeb ascent through circularisation to read the closed orbit.

## Merges

- `1909-mechjeb-burn-vector` (contains 1902, 1906, 1909): merged `--no-ff`, no conflicts. Adds 1902, 1906, 1909 plan docs,
  `modhost/Stubs/Assembly-CSharp/World.cs` (the burn vector fix), `modhost/Runtime/NativeModuleProvider.Autopilot.cs`,
  `godot/Scripts/Harness/Editor/EditorCheck.AutopilotAscent.cs`, and three test classes under `modhost/Tests/`.
- `1908-tweakscale-errors`: merged `--no-ff`, no conflicts. Adds the 1908 plan doc and a 4-line change in `modhost/Runtime/NativeWorld.cs`.
- The three merged plan docs named the MechJeb corpus folder with a personal home path. Replaced with `<corpus>` (the owner's rule:
  no personal paths in committed files). Only lines this branch adds were touched.

## Build and tests

- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Quick tier, `dotnet test Periapsis.sln --no-build --filter "Tier!=Install&Tier!=Slow"`, with `PERIAPSIS_KSP_INSTALL` set to the reference install:
  - `Periapsis.ModHost.Native.Tests`: Passed 326, Skipped 7, Failed 0 (of 333)
  - `Periapsis.Data.Tests`: Passed 1335, Failed 0 (of 1335)
  - `Periapsis.Sim.Tests`: Passed 6196, Skipped 1, Failed 0 (of 6197)

## Full ascent run (harness `ascent`, native mod host on, 58 mods listed in the brief)

Run folder `C:/tmp/p1911-run1` (deleted with the other `C:/tmp/p1911-*` items). Craft `Kerbal X`, install `KSP-modtest` (read only).

| Item | Value |
|---|---|
| Final apoapsis | 116,476 m (target 80 to 120 km: in range) |
| Final periapsis | 73,147 m (target 80 to 120 km: **out of range**, 6.9 km under 80 km) |
| Circularisation burn | started UT 244.4 (flight), alt 79,098 m, apoapsis 79,656 m, periapsis -335,088 m (suborbital at ignition) |
| Burn end | UT 261.0 (flight), throttle cut by the executor at "Done: periapsis 73147 m" (17 s at full throttle, thrust 5.2 t/w) |
| Node dv | not reported by the harness; not measured in this run |
| Node removed | not reported by the harness; not measured in this run |
| Orbit | closed (`orbitHeld` true, `situationEnd` Orbiting), coasted 2,001 s after cutoff |
| Mod exceptions | 8 (digest), 0 suppressed |

Stop: the run ended by itself (exit 0) at world UT 13,937 (flight 2,262 s), not at the `-ascent-until 12400` requested. The
`-ascent-until` bound did not end it; the sample span did.

## Findings (not fixed here)

- **The circularisation burn was cut early.** The orbit closed but periapsis stopped at 73.1 km instead of 80 km and apoapsis rose to
  116 km. The executor's done rule fired while periapsis was still under the target. Read against the ascent window: this is the
  same symptom plan 1909 hoped to close; it is not closed by the merge alone.
- **The reference install folder had no `PartDatabase.cfg`.** The harness logged `PartDatabase.cfg not loaded ... most parts will have
  no drag data`. Drag-free parts can shift the ascent numbers; the run was not repeated with a stock `PartDatabase.cfg` copy.
- **The harness check fails on mod exceptions.** Eight exceptions are logged (mostly mod-loader and FAR warnings), as in 1906 and 1909.
- Earlier warnings (TweakScale `Science.cfg` parse error, unclosed config blocks in Firespitter and NearFuture files) are unchanged.
