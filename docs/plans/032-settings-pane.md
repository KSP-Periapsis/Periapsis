# 032-settings-pane.md — An overall settings pane

> **Status: skeleton, with one section already specified.** Headings and seed material only, *except*
> "A. Cache panel", which arrived here fully specified as block 10 of plan 030 — see below. Whoever
> picks this up writes the rest of the plan proper: read `docs/plans/how-to-implement-a-plan.md` first,
> then fill the sections and write the companion `032-settings-pane-task.md` before any code.

## Goal

*(One paragraph, user-visible terms. Roughly: one coherent settings surface where a player inspects and
changes how the game is configured — content paths, graphics, controls, and the derived-data cache —
instead of the current single-purpose screens.)*

## Problem

*(What exists now. Seed observations, noted in passing during plan 030 and to be verified, not
trusted.)*

- `SettingsUI.cs` and `PathPickerUI.cs` both exist and both read `ContentRootService.Instance`. Whether
  the settings pane subsumes the path picker, or sits alongside it, is a decision this plan owns.
- `ContentRootService.Reload()` / `SaveAndReload()` / `ClearAndReload()` are the existing mutation
  points. `Reload()` was made to also reset the in-memory body-texture cache and texture pool during
  plan 030 — read it before adding a second path that changes the install root.
- Settings are persisted by `ContentRootSettingsStore`. Whether *all* settings share that mechanism or
  only content roots is unresolved.
- `ContentRootService` resolves its state in `Awake()` (moved there during plan 030 to fix a `Start()`
  ordering race that routed a configured install to the path picker). Anything new that reads its state
  must not reintroduce that race.

### Removed from the ESC menu (plan 031) — needs a new home

Plan 031 stripped the following controls from `SettingsUI.cs` because they did not belong in a flight
pause menu. They are **not deleted** — the underlying `ContentRootService` API is unchanged — but the
UI surface that exposed them is gone and this plan must provide a replacement:

- **Install path display** — showed the current reference install path (or "demo-only" when empty).
- **Browse button** — opened a folder picker to change the install root.
- **Path input field** — allowed manual editing of the install path.
- **Validate button** — ran `ContentRootService.ValidatePath()` and showed the result.
- **Validation status text** — showed "Valid (path)" or an error code.
- **Save / Clear buttons** — called `SaveAndReload()` / `ClearAndReload()` to persist or reset the
  install path setting.
- **Cache statistics** — showed mesh count, texture count, and total cache size from
  `CacheManager.GetStatistics()`.
- **Clear Cache button** — called `CacheManager.ClearCache()`.

These were previously accessible from the ESC menu in both `WorldScene` and `StartMenu`. The pause
menu now only has flight exits, save game, exit-to-menu, and exit-game. A dedicated settings pane
(reachable from the start menu's Settings button and possibly from the ESC menu via a separate affordance)
is where these controls belong.

## Solution

### A. Cache panel — **specified; arrived from plan 030 as its block 10**

This is the one part of this plan that is already designed. It was cut from plan 030 because it belongs
with the settings surface rather than bolted onto a loader plan, and because nothing in 030 depends on
it: the cache root carries a `README.txt` explaining itself, and its path is logged on every run. It is
a convenience, not a prerequisite.

**Modify**: `unity/Assets/Periapsis/Scripts/SettingsUI.cs`.

Show three things:

- **The resolved cache root path.** It must read as one product-named folder. If a company segment or
  `LocalLow` appears in it, plan 030's root change has regressed — that is a useful canary, so display
  the resolved path rather than a reconstruction of it.
- **Entry counts and total size**, which `CacheManager.GetStatistics()`
  (`data/Cache/CacheManager.cs:184`) already computes and which nothing currently displays.
- **A clear button** calling `ClearCache()`, which covers every subfolder including previews.

The point is to turn "where is my cache and what is in it" into a question the game answers about
itself, rather than one answered by documentation nobody has open.

**Measured figures, so they are not re-derived** (from plan 030's implementation runs on the reference
install):

| Fact | Value |
|---|---|
| Cache root (Windows) | `%LOCALAPPDATA%\Periapsis\Cache` |
| Body-texture blobs | **1.1 GB** / 30 files — six are 128 MiB each (8192×4096 maps, BC7/BC4 software-decoded to RGBA32) |
| Part-texture blobs | **0.36 GB** projected across 632 PNGs — measured from IHDR dimensions, ~9.6× expansion over the PNGs' 38.4 MB on disk |
| Part previews | ~492 of 516 parts (24 parts do not load — a separate, known issue) |
| Config index | ~5 MB |
| Projected total | **~1.5 GB** |

Cache size was explicitly accepted at this scale: modern games ship 20–50 GB, and 1.5–3 GB of derived
cache is a fair price for the load-time improvement it buys (cold decode 72 s → warm 0.4–1.0 s). Do not
reopen that decision in this plan; if eviction is ever wanted it is a separate concern.

**Verification note:** clearing the cache from this panel puts the *next* run on the cold path, which is
several minutes of work on the reference install. That is correct behaviour, not a bug — but the button
should say so before it does it.

### B. The rest of the settings surface

*(To be designed. At minimum this plan has to decide: what belongs in the pane; whether it replaces the
path picker; how settings persist; and whether changing the install root mid-session is supported at all
or requires a restart — plan 030 found that path is where stale in-memory caches surface.)*

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Cache panel: root path, `GetStatistics()` counts and size, clear button |
| *(rest to be filled)* | | |

## Implementation Order

1. *(to be filled — the cache panel is small and self-contained; it can land first or last without
   affecting anything else)*

## Verification

*(To be filled. In-Editor and visual checks cannot be delegated — see `how-to-implement-a-plan.md`.
For the cache panel specifically: the displayed path must match the folder the loader actually writes
to, and a clear must leave no artefact file behind in any subfolder, previews included.)*

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| A clear button that silently costs the player a multi-minute cold start | Medium | Say what it will cost before doing it |
| Changing the install root mid-session leaves stale in-memory state | Medium | `ContentRootService.Reload()` already resets the body-texture cache and texture pool; any new mutation path must go through it rather than around it |
| *(rest to be filled)* | | |

## Future Enhancements

1. **Replace the `DefaultCompany`/`unity` placeholders in `ProjectSettings.asset`.** Inherited from
   plan 030, where it was deliberately dropped: once the cache root stopped deriving from
   `Application.persistentDataPath`, the placeholder no longer affected the cache. It still governs the
   PlayerPrefs registry key and the player log location, which makes it a settings concern rather than a
   loader one. Note there is no company for this project, so pick a value accordingly.
2. **Cache eviction / size bounds.** Nothing bounds cache growth. Out of scope per the decision above,
   recorded so it is not lost.
