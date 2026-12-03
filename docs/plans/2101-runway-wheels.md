# Plan 2101: stock gear fall through the runway with the native mod host

**Fixes:** the known-bugs entry "Aeris 4A spawned on the runway: its wheels fall through the runway (owner, 2026-11-29)" (deleted).
Branch `2101-runway-wheels`, on `experimental-native-modssupport`.

## Problem

Owner report, 2026-11-29, sandbox save, native host on, all mods: launching the stock `Aeris 4A` on the runway, the wheels fall through the runway; most wheels do, the fixed gear LY-01 only partly.

## Cause

Not plans 2096, 2098 or 2099 and not a start-order problem: plan 1799 (commit 5a023038). `NativeModuleProvider.ColliderWheelOf` called a part a "mod collider wheel" when any of its modules was supplied by a loaded DLL
and its model held a WheelCollider. TweakScale's patch gives every stock gear a `TweakScale` module, and the stock gear models hold wheel colliders, so every stock gear counted. `WheelPartData.TryParseWheel` was right (stock
`ModuleWheelBase` first), but `TakeWheelDrives` then sent the sim the stand-in collider's live values each step: spring 0 (a default collider), so the wheel gave no load and the craft sank onto its hull. A fixed gear has no
suspension spring to lose, hence "partly" (not measured separately).

## Changes

`ColliderWheelOf` returns null for a part with a `ModuleWheelBase` module (a stock wheel is the config's). Test `TweakScaleFromDllTests.Stock_gear_with_a_TweakScale_module_is_no_collider_wheel`
(needs `PERIAPSIS_MOD_CORPUS`; not run here, skipped like its neighbours).

## Outcome

`-harness contacts -site runway`, Aeris 4A, 2 s settle then 25 s at full throttle, `Kerbal Space Program Modded` (59 mod folders), runs in fresh temp saves:

| Run | wheel compression (settled) and load | altitude / speed at end |
|---|---|---|
| stock install, no mods | 7.5 / 30.7 / 31.1 mm, 188.9 kN of 189.9 kN weight | 1.63 m, 297 m/s |
| modded, native host off | the same | 1.63 m, 297 m/s |
| modded, native host on, before | 121 / 86 / 88 mm (past the 120 mm travel), load 0 N | 1.59 m, 25.6 m/s (wheels BOTTOMED, load 6 N each) |
| modded, native host on, after | 7.4 / 32.0 / 32.5 mm, 195.8 kN of 196.8 kN | 1.64 m, 296.6 m/s |

Not run: the baseline `dfbaae52` (the cause is in 1799's code, present there); the hub-to-runway launch path and the LY-01 gear.
Quick tier: ModHost 568 passed, Data 1384, Sim 6254, 0 failed. 0 warnings (Periapsis.sln and godot, `--no-incremental`).
