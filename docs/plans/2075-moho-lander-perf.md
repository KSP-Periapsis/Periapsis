# Plan 2075: the moho lander's frame time in the editor and at the pad (mod list)

**Status:** partly done. The host cache fix is in and measured. The launch cost is measured and named but not fixed.
Acceptance (<= 16 ms editor drag, <= 16 ms launch) is **not met** yet. See "Remaining".

## Problem (owner)

- (a) Editor: dragging a 3x-symmetry antenna with the Move gizmo drops the frame rate from about 170 to about 20 fps.
- (b) Flight: the launch runs at about 17 fps, and at about 170 fps with the Esc menu open. The cost is per step or per frame while unpaused.

## Setup

- Craft: `moho lander.craft` (owner's, not committed): 70 parts with mods, 59 without (11 ReStock parts are left out in the stock run).
  The craft has no antenna in a 3-copy group. Its antennas are single. The 3-copy groups are `miniLandingLeg` and `restock-decoupler-radial-tiny`,
  so the gizmo phase drags a `miniLandingLeg`.
- Mods: the standard list (`modhost/README.md`, plan 1966), `PERIAPSIS_MODHOST_NATIVE=1`, install `KSP-modtest`.
- Stock: install `Kerbal Space Program`, no mods.
- Runs: uncapped, vsync off, `PERIAPSIS_FRAME_PROF=1`, `-harness-stall 400` (mod load exceeds the default 90 s stall), background mode.
- Measurement noise: other agents' Godot and dotnet processes were running. Idle with mods read 49, 41, 30 and 31 ms across runs of the same build.
  Treat differences under about 15 % as noise.

## Measurements

### Editor (`-harness editor-perf`, wall ms per frame, mean)

| Run | Idle | Hover | Whole-craft drag | Gizmo drag (mean / median / p95) | GC pause per drag frame |
|---|---|---|---|---|---|
| Stock, no mods (59 parts) | 22.4 | 20.3 | 13.5 | 26.7 / 26.6 / - | 0.2 |
| Mods, before the fix (70 parts, ep-mod-5) | 30.4 | 27.7 | 31.6 | 81.5 / 71.3 / 142 | 18.5 |
| Mods, after the fix (70 parts, ep-mod-8) | 31.2 | 35.2 | 26.8 | 78.3 / 74.5 / 132 | 6.2 |

Scopes in the gizmo drag, after the fix (ms per frame): `mod.supply-editor-craft` 6.0, `ed.status` 1.2, `mod KerbalEngineer OnGUI` 1.4,
`ed.gizmo` 0.3, `mod.update-modules` 0.3. The listed scopes sum to about 10 ms. The rest of the 78 ms is not yet attributed (see Remaining).

Before the fix the same drag showed `mod Scale Awake` 3.3, `mod MechJeb2 OnDestroy` 1.8, `mod FerramAerospaceResearch Start/Awake`, and
`mod Scale OnDestroy`, plus 729 gen0 collections over 240 frames (about 4 per frame). After the fix these are gone from the top scopes,
and gen0 falls to 186 over 240 frames.

### Flight (`-harness pad-idle`, mods, after the fix)

| Measure | ms per frame |
|---|---|
| Frame mean (300 frames, incl. warm-up) | 59.3 |
| Frame mean after warm-up | 31.0 |
| `session-step` (after warm-up profile) | 23.9 |
| of which `tick.science` | 22.2 |
| `np.gui` | 12.1 |
| `mod KerbalEngineer OnGUI` | 7.0 |
| `np.world-tick` | 6.8 |
| `pose-nodes` | 6.2 |
| `mod MechJeb2 OnGUI` | 4.0 |
| GPU render (mean) | 5.7 |

Not measured: stock pad-idle, `-harness launch` with the craft, and the Esc-menu comparison. Those are the next runs.

## Cause and fix (mod host, `modhost/Runtime/NativeModuleProvider.cs`)

The editor passes the craft to the mod provider through `ExternalSceneHost.SupplyCraft`, at most every 0.5 s while the craft changes.
`NativeModuleProvider.SupplyEditorCraft` then destroyed every stand-in part and built every part again, on each call. Each build runs the
mods' `Awake`, `OnEnable`, `Start` and `OnDestroy` for every module. That is the mod churn in the drag, and it is also the GC load.

Fix: the stand-ins are kept in `_editorHostCache`, keyed by the craft's part id, with the definition name and a signature of the saved nodes
(`SavedSignature`). A part that stays with the same definition and saved state is reused, and only its links are made again
(`ResetEditorLinks`: parent, children, fuel targets, the stack links that `LinkAttachment` added, the surface link). A part that left, or whose
saved state changed, is removed or rebuilt. A moved part is the same part, so a move does not rebuild it. Flight ids come from a counter that
keeps rising, so a reused stand-in never collides with a new one.

Classification: **mod host only** (`modhost/Runtime/NativeModuleProvider.cs`). Harness and profiling scopes (`EditorCheck.Perf.cs`,
`ExternalSceneHost.cs`, `mod.update-modules`) are **core head** and change no behaviour.

Test: `PERIAPSIS_MOD_CORPUS=<install> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "EditorShip|ModSetEditor"`: 8 passed, 0 failed.

### Stock pad-idle baseline (no mods, 59 parts)

| Measure | ms per frame |
|---|---|
| Frame mean (incl. warm-up) | 13.6 |
| Frame mean after warm-up | 6.0 |

Against 31.0 ms after warm-up with mods: the mod host is about 25 ms of the pad frame.

### Flight with mods: where `tick.science` goes (ep, `pad-mod-2`, after warm-up)

`tick.science` is `TickScience` (transmissions and labs: not in the top scopes, under 0.02 ms) plus `TickExternalModules` (`ext.whole-step`).

| Scope | ms per frame |
|---|---|
| `session-step` | 24.3 |
| `tick.science` = `ext.whole-step` | 22.7 |
| `ext.provider-step` (mod provider step) | 20.3 |
| `np.gui` (GUI pass, Layout + Repaint, every OnGUI) | 12.9 |
| `np.world-tick` (the mods' world tick) | 6.4 |
| `pose-nodes` | 6.8 |

So `tick.science` is the mod provider's step, not the science code. Its 12.9 ms GUI pass is every mod's `OnGUI` run twice per frame
(KerbalEngineer about 7 ms, MechJeb2 about 4 ms, per the earlier split). The GUI pass cannot skip the Layout call: the Repaint pass needs the
layout rects of the same frame. Not changed here.

### Editor supply (ep, `ep-mod-9`, gizmo drag, mods)

| Scope | ms per frame (240 frames) |
|---|---|
| `mod.supply-editor-craft` | 7.4 |
| `mod.supply-fire` (`onEditorShipModified` handlers of the mods) | 3.6 |
| `mod.supply-gui` | 0.5 |
| `mod.update-modules` | 0.3 |
| The rest (parts loop, links) | about 3 |

`mod.build-craft` is not in the top scopes. The supply runs at most every 0.5 s (`ExternalSceneHost.CraftSupplySeconds`), and the mods'
handlers take half of it.

## Remaining

1. **Editor drag, about 50 ms over the stock drag.** The supply is now measured: 7.4 ms per frame, half of it in the mods' handlers of the
   ship-modified event. The rest of the drag (about 40 ms) is not attributed by any scope yet.
2. **Flight, the mod provider step 20 ms** (GUI pass 13 ms, the world tick 6 ms). Not changed: the cost is the mods' own `OnGUI` and tick
   code, and a cache would change what they draw. Options that keep the picture: none measured yet.
3. The 170 fps the owner sees with the Esc menu open is consistent with cost in `session-step` (paused = no step). Not verified here.

## Checks

- `dotnet build Periapsis.sln --no-incremental`: 0 errors, 0 warnings.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 errors, 0 warnings.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Sim 6233 passed, 1 skipped; Data 1389 passed; ModHost native 533 passed, 8 skipped (no corpus set in that run). 0 failed.
- Targeted: the EditorShip and ModSetEditor tests with `PERIAPSIS_MOD_CORPUS` set: 8 passed.
- The temporary counters (`ed.count-*`) were removed before the commit.
