# 018c-editor-launch.md — Fly what you just built

**Status: SKETCH.** Not a ready-to-implement plan. No task doc. Depends on 018b
(needs a writer to produce a file). Part of the family `018-editor-staging.md`
split into — see that file's Family table. Product decision confirmed
2026-08-27: editor gets a Launch control (not a FreePlay-side craft picker).

## Goal

A Launch control in the vessel editor scene: click it, the current draft is
written to disk via 018b's writer, and the FreePlay scene loads with that file
as the session vessel instead of the hardcoded demo craft. This is the plan
that actually closes M2 ("save and reload it").

## Why this is its own plan

No scene-transition code exists between `VesselEditor.unity` and `FreePlay.unity`
today — confirmed by search, zero `SceneManager.LoadScene` call sites in either
scene's scripts. `DemoFreePlayHost.craftPath`
(`unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs:59`) is the existing hook a
launch flow needs to point at a saved file, but it's an Inspector-only serialized
field today — nothing sets it at runtime, and nothing carries a value across a
scene load. That's real, independent scope from writing the file itself (018b).

## Likely contains

- A save-location convention: `Application.persistentDataPath` (confirmed
  2026-08-27 — this project's existing convention for Periapsis-owned data,
  already used by `ContentRootService`'s disk cache), e.g. under a `Craft/`
  subfolder, never the reference install's own `saves/`/`Ships/` trees (hard
  rule, `CLAUDE.md`/sketch carryover — the reference install is read-only).
- A way to carry the chosen path across the `SceneManager.LoadScene` boundary
  from `VesselEditor` to `FreePlay` — a small static handoff (a launch-request
  singleton/struct) is the simplest fit given `DemoFreePlayHost.craftPath` is
  already a plain string the host reads in its own `Start`/init path; check
  that path's exact read order (`DemoFreePlayHost.cs` around line 128–182)
  before choosing the mechanism, so the handoff value is available before it's
  needed.
- A Launch button in the vessel editor UI (same procedural-UGUI convention as
  the rest of `VesselEditor/`), disabled/greyed when the draft has no root part
  or fails whatever minimal-validity check 018b's writer needs (e.g. a
  connected tree — `EditorAssemblyDraft.IsConnectedToRoot` already exists for
  detecting orphaned free-placed parts).
- Verification that entering FreePlay via this path still gets `WorldScale.Factor`
  rewritten correctly. Note: investigation for 018 already found this mostly
  self-resolves — `SolarSystemCamera` rewrites `Factor` from `orbitMetres`
  unconditionally every frame it's active in FreePlay (013 Locked decision 9),
  regardless of what scene was active before. This plan should still add an
  explicit check (first-frame screenshot/log, not just code-reading) rather than
  trust that reasoning blind, since it's the one thing the original 018 sketch
  flagged as a real risk.

## Depends on

- 018b (a writer to call before loading FreePlay).
- `LoadingSceneManager` (`unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs`)
  if the transition should go through the existing async loading scene rather
  than a direct scene load — check whether that's required or whether a direct
  `SceneManager.LoadScene("FreePlay")` is acceptable for this transition weight.

## Open questions (for the real plan)

- Exact handoff mechanism (static field vs a small `PlayerPrefs`/settings entry
  vs a dedicated `LaunchRequest` object) — pick one during Stage 1 investigation
  of the real plan, informed by how `PathPickerUI`/`ContentRootService` already
  persist the install-path setting (a precedent worth following for
  consistency, not necessarily the right shape for a transient per-launch
  value).
- Whether Launch should also offer "launch on the pad" vs "launch to orbit"
  (both already exist as `CraftSpawn.ToSurface`/`ToCircularOrbit` and as
  `DemoFreePlaySession.Create(spawnOnPad:)`) or whether this plan only wires
  one of the two paths and leaves the choice for later.

## Out of scope here

FreePlay growing its own craft picker (explicitly decided against, 2026-08-27
— editor-side Launch only). Loading a saved craft back into the editor (018d).
Action groups. Career hangar, funds, unlocking parts.
