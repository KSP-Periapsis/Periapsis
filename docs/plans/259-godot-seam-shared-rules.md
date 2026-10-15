# 259-godot-seam-shared-rules.md — Shared rules out of the Unity head (Godot step 1, part A)


**Status:** DONE (2026-10-15). Model-path resolver, body texture table and flight-input rules shared by both heads; HUD climb rate from the sim; probe-fallback clock fixed. Part B is plan 260.
**Fixes:** the "World clock stands still while the only vessel is in physics" entry, removed from `known-bugs.md`
(probe-fallback `StepPowered` branch never advanced the world clock; test `FlightClockTests`).

## Goal

Both presentation heads use one copy of the rules the Godot head had to duplicate in plan 258: which `.mu`
file a part uses, which texture paints each body, and how keys become throttle, attitude rates and warp.
A HUD climb rate comes from the sim so neither head derives it, and the probe-fallback vessel's world clock
ticks. Roadmap: `docs/plans/godot/README.md` step 1. Part B (resume, the second runway path, crew manifest,
spawn/hub decisions, diagnostics, pad contact rule, the asymmetric-craft visual proof) is plan 260.

## Problem

Plan 258's seam audit (`258-godot-presentation-head-task.md`, end) lists game rules sitting in Unity scripts:

- **Part model path.** `unity/.../PartLoader.ExtractModelPath` (direct `model`, `MODEL { model }`, legacy
  `mesh` relative to the config directory, `.mu` default extension, `_v2` folder+file fallback, single-`.mu`
  fallback) was re-written as `godot/Scripts/VesselNodes.cs` `PartModelPath`. Two copies drift.
- **Body colour maps.** `BodyRenderer.BodyTextureNames` (id → diffuse and normal candidate names, from
  `docs/14` §7.12) was copied as `godot/Scripts/BodyNodes.cs` `BodyDiffuseNames`. `LoadingSceneManager` and
  `MenuBackdrop` also read the Unity table.
- **Flight input rules.** `DemoFreePlayHost.ApplyFlightInput` holds the throttle ramp (1/s, clamp 0..1, max/cut),
  the attitude rate (45°/s per held axis, sign conventions), translate axes, and the warp ladder stepping;
  `godot/Scripts/FlightInput.cs` repeats them. Only key reading is presentation.
- **Climb rate.** Neither head gets vertical speed from `FlightHudSnapshot`; the Godot HUD derives it.
- **Probe-fallback clock stall** (`known-bugs.md`, "World clock stands still…"): with the probe fallback (no
  `ResourceInventory`) the early branch of `StepPowered` never advances `World.UniversalTime`.

## Solution

- **`data/Parts`: a part model path resolver.** A static resolver taking the parsed PART node (or
  `PartDefinition` plus its config path) and the GameData root, returning the absolute `.mu` path or null, with
  exactly the Unity rule set and order above. No logging in `data/` (callers log). Unity's `ExtractModelPath`
  becomes a thin call to it (keeping its warning logs); Godot's `PartModelPath` is deleted and callers use it.
  If the two existing copies disagree on any branch, the Unity behaviour wins and the difference is noted in the task doc.
- **`data/Scene`: body texture names.** A table (id → diffuse names, normal names) next to `BodyTextureCatalog`,
  keyed like `StockBodyConfigGenerator.BodyIdByName`. `BodyRenderer.BodyTextureNames` becomes a reference to it
  (or is removed and its three readers repointed); Godot's `BodyDiffuseNames` is deleted.
- **`sim/Presentation`: flight-input rules.** A small pure type (e.g. `FlightInputRules`) that takes a frame's
  abstract input state (held/pressed per flight action, dt, previous throttle and warp) and returns the next
  throttle, the pitch/yaw/roll rates, translate values and the warp step. Both heads keep their own key
  reading (Unity `InputBindings`, Godot `Key`) and map keys to that state. The rate constants live in it; the
  Unity serialized fields `attitudeRateDegrees` / `throttleRampPerSecond` may stay as overrides passed in. Crew,
  docking, gear, cheats and dev keys stay in Unity for now (part B / later steps).
- **`FlightHudSnapshot` climb rate.** Add vertical speed (radial component of surface-relative velocity,
  m/s, positive up), filled where the snapshot is built. Godot HUD reads it; Unity HUD may switch to it if it
  derives its own today.
- **Clock stall.** In `StepPowered`'s early (no inventory) branch, advance the world clock the same way the
  normal branch does. Test first: world UT equals primary physics UT within one step after N landed and N
  flying steps with the probe fallback, and the same with a stock craft.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `data/Parts/PartModelPathResolver.cs` | New | One model-path rule |
| `data/Scene/BodyTextureNames.cs` | New | One body texture table |
| `sim/Presentation/FlightInputRules.cs` | New | Throttle/attitude/translate/warp rules |
| `sim/Presentation/FlightHudSnapshot.cs` (+ builder) | Modify | Vertical speed field |
| `sim/Presentation/DemoFreePlaySession*.cs` (`StepPowered`) | Modify | Clock stall fix |
| `unity/.../PartLoader.cs`, `BodyRenderer.cs`, `LoadingSceneManager.cs`, `MenuBackdrop.cs`, `DemoFreePlayHost.cs` | Modify | Call shared code |
| `godot/Scripts/VesselNodes.cs`, `BodyNodes.cs`, `FlightInput.cs`, `Hud.cs` | Modify | Call shared code, drop copies |
| `tests/…` | New | Resolver, table, rules, snapshot, clock tests |
| `docs/plans/known-bugs.md`, `godot/README.md` roadmap, plan 258 seam audit | Modify | Close items |

## Implementation Order

1. Clock stall test + fix (independent).
2. Model path resolver + tests; repoint Unity and Godot.
3. Body texture table; repoint both.
4. Flight input rules + tests; repoint both.
5. Climb rate field + test; Godot HUD.
6. Sync plugins, build both heads, run harnesses, docs.

## Verification

- **Unit:** resolver against real stock parts in the install (a `model` part, a `MODEL{}` part, a legacy `mesh`
  part, a `_v2` part) — expected paths chosen by listing the folders, not by the resolver. Every stock part
  resolves to an existing file under both old Unity code paths and the new one (count with denominator).
  Rules: 0.5 s held throttle-up from 0 gives 0.5; clamp at 1; W gives +45°/s pitch (sign per docs/23 and the
  existing comment); warp ladder steps match `TimeWarp.Steps`. Climb rate: a pad vessel ≈ 0; a vessel given a
  known radial velocity reports it. Clock: world UT tracks physics UT for the probe fallback.
- **Regression:** `dotnet test Periapsis.sln` green; Unity compiles after `unity/sync-plugins.ps1`; Unity
  `Plan258LaunchParity` and Godot `-harness launch` / `pad-idle` numbers unchanged against values recorded
  before the change; Godot HUD shows the same vertical speed as before.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Unity and Godot copies already differ | Medium | Diff them first; Unity wins; record differences |
| Input rule extraction changes feel (dt, ordering) | Medium | Same order as Unity; parity numbers before/after |
| `data/` cannot log | Low | Return null; callers log as today |
| Unity C# 9 limits | Low | Shared code is netstandard2.1; Unity call sites stay C# 9 |

## Future Enhancements

1. Plan 260: the rest of the seam audit.
2. Rebindable keys shared between heads via `InputActionCatalog` once Godot has a settings screen (step 6).

## Outcome

- `dotnet test Periapsis.sln`: 851 + 2434 passed. Plugins synced.
- Unity runtime scripts compiled offline as C# 9 against the synced plugins (AGENTS.md recipe). In-Editor parity (`Plan258LaunchParity`) not run.
- Godot harness, main vs branch: `pad-idle` and `launch` identical (launch at 30 s: altitude 3895.4942 m, vertical speed 264.8431 m/s, 70 parts).
- Resolver: 543 of 565 stock parts resolve to an existing file; 15 name no model, 7 are `zDeprecated` parts whose files are gone (same as before).
