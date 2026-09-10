# 031-start-menu-and-save-load.md — Start menu, and saving/loading a game

> **Status: planned.** Supersedes the skeleton. Investigation notes are folded into "Problem" below;
> two of the skeleton's seed observations were wrong and are corrected there.

## Goal

The game opens on a start menu instead of dropping the player straight into the space centre. The
menu shows the product name over a slowly rotating home body on the right, with **Resume**,
**New Game**, **Load**, **Settings** and **Exit** stacked on the left. From it a player resumes where
they left off, begins a fresh game, picks a named save, adjusts settings, or quits. In flight and at
the space centre they can save their progress under a name and come back to it in a later session.

## Problem

There is no menu today, and no notion of a *game* that can be resumed. What exists:

- Entry is `PathPicker → LoadingScene → WorldScene`. `LoadingSceneManager.Start()`
  (`unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs:57`) routes to `PathPicker` when
  `ContentRootService.Instance.Roots.InstallRoot` is empty, otherwise runs the nine-phase load
  pipeline and finishes at line 452 with an unconditional `EditorLaunchHandoff.RequestSpaceCenter()`
  followed by `SceneManager.LoadScene("WorldScene")`. **The loader always hands off to the space
  centre.** There is no seam where a menu, or a save, could redirect it.
- `EditorLaunchHandoff` carries a single consume-once `WorldEntryIntent` (`Mode` + optional
  `CraftPath`), produced by `EditorLaunchUI` and the loader, consumed by `DemoFreePlayHost.Start()`.
  `WorldMode` has exactly two members relevant here — `SpaceCenter` and `Flight`. Resuming a saved
  game is a third thing this struct cannot currently express.
- **There are three producers of `RequestSpaceCenter()`, not one**, and only one of them goes through
  the loader. Besides `LoadingSceneManager:452`, `PathPickerUI.LoadNextScene()` (:246) fires it before
  loading its serialised `nextSceneName`, and `PathPickerUI.OnDemoOnly()` (:226) fires it and jumps
  **straight to `WorldScene`, skipping the loading scene entirely**. All three have to route to the
  menu instead, and the demo-only path is precisely the case with no stock textures — so it is the
  path most likely to expose a backdrop that cannot resolve its texture.
- `EditorSaveLoadUI` saves **craft**, not games, to `Application.persistentDataPath/Craft/*.craft`
  (lines 322–325), and lists them with a plain `Directory.GetFiles` (line 367). That is the
  convention to follow for a save browser, and `persistentDataPath` is the precedent for
  player-authored data — deliberately **not** the cache root
  (`UnityCachePathProvider.GetCacheRootPath()`, which advertises itself as safe to delete).

Two corrections to the skeleton's seed observations, which it flagged as unverified:

- **The sim already serialises session state, and the skeleton assumed it might not.**
  `sim/Save/FlightSave.cs` parses `VESSEL` nodes out of save-shaped config text, `FlightVesselSnapshot`
  maps one to a `RailsVessel`, and `World.FromFlightSave` / `World.ToFlightSaveText`
  (`sim/World/World.cs:202` and `:264`) already round-trip a world. `tools/Headless/Program.cs:1387`
  and `:2379` exercise both. So the format question is not "invent one" but "extend the one that
  exists".
- **That round-trip is lossy, and this is the plan's central risk.** `ToFlightStateTree` writes only
  `UT` plus, per vessel, `name`, optional `sit`, the `ORBIT` node, and bare `PART` *names*.
  `FromFlightSave` reconstructs each vessel with `Inventory: null` (`sim/World/World.cs:231`), so
  **fuel state is discarded on load**, as is attitude, staging position, physics-vs-rails mode, and
  the part *attachment tree* — only a flat list of part names survives. A "resume" built on this
  today would return the player a differently-fuelled craft with no assembly geometry. Closing that
  gap is in scope; pretending it is closed is not.

Why it matters: without a menu there is no way to have more than one game, and the loading pipeline
plan 030 just made fast has no consumer other than "go to the space centre". Without a save the
player loses everything on exit, which makes every session a demo.

## Solution

### Entry flow

```
PathPicker  (first run only, unchanged trigger: no install root)
     ↓
LoadingScene  (unchanged nine-phase pipeline; now ends at the menu)
     ↓
StartMenu   (new — the screen the player chooses from)
     ↓
WorldScene  (entered directly, with the menu's intent)
```

The menu sits **after** the loader. This is the load-bearing decision in the plan, and it is chosen
over the reverse for a reason that was measured rather than assumed:

- **The backdrop texture is already warm by the time the menu exists.**
  `LoadingSceneManager.CollectTextureNames()` (:941) iterates `BodyRenderer.BodyTextureNames` —
  precisely the map the backdrop resolves against — skipping only the star (id 1), decodes every
  entry during the Decoding phase and commits them to `BodyTextureLoader`'s static cache via
  `ApplyPreheatedTextures()` (:387). The home body's diffuse and normal are therefore *guaranteed*
  present. The backdrop's texture lookup becomes a static-cache hit rather than a fresh decode, and
  the most likely cause of an invisible globe is eliminated by construction rather than mitigated.
- **The loader's terminal handoff gets simpler, not more complex.** Line 452's hardcoded
  `RequestSpaceCenter()` is simply deleted and the scene load retargeted to `StartMenu`. The loader
  stops deciding anything. The menu becomes the sole producer of a world-entry intent and loads
  `WorldScene` itself.
- **There is no routing loop to guard against.** Menu-before-loader would require the loader to
  distinguish "cold start, show the menu" from "the player chose, run the pipeline" — a mode flag on
  a scene that currently has none. Loader-before-menu is unidirectional: each scene has exactly one
  successor.
- **Resume and Load do not re-enter the loader.** Both go straight to `WorldScene` with an intent,
  because the pipeline has already run. A save is loadable without repeating work the loader did.

The cost is that the player waits through the load before seeing the menu. That is the same wait they
have today, and plan 030's caching and pre-warm is what makes it acceptable; the menu is not being
asked to hide a slow load.

Both of `PathPickerUI`'s exits change. Save-and-continue continues to the loader as it does now (and
so reaches the menu with warm textures). **Demo-only is the exception that keeps the fallback
honest:** it skips the loader entirely, so a demo-only player reaches the menu with nothing decoded.
That path must still produce a globe.

### What the menu is made of

One new scene, `StartMenu.unity`, built by `SceneBuilder` alongside the existing five, containing:

- **A backdrop object** — a primitive sphere, right of centre, filling roughly the right third of the
  frame and bleeding off the edges, rotating slowly about its own tilted polar axis. It reuses
  `BodyRenderer.BodyTextureNames[5]` for the diffuse/normal names and `BodyTextureLoader.TryLoadFirst`
  to fetch them, so the texture identity lives in one place. It does **not** use the quadsphere, the
  LOD tiers, the ocean pass or any sim state — it is a decorative globe, and coupling it to
  `BodyRenderer` would drag `DemoFreePlayHost` and a `World` into a menu scene for nothing.
  Lit by one directional light from screen left so the terminator falls across the visible face.
- **A starfield**, via the existing `StarfieldSkybox` component, so the globe has something behind it.
- **A menu column** on the left: the product name as a header, a subtitle beneath it, then the five
  buttons in a vertical stack.
- **A settings overlay**, reusing the existing `SettingsUI` component and its `Toggle()` method rather
  than building a second settings surface. Plan 032 owns making that pane good; this plan only needs
  the button to open it.

**Naming constraint, non-negotiable.** `AGENTS.md` forbids the original's celestial body names in
project-authored text — prose, identifiers, and UI strings alike. The backdrop is *the home body*
(`docs/06-terminology.md`). The component, its fields, its comments and any log line use that phrase
or a neutral one like "backdrop"; the stock texture names are must-byte-match data literals and are
allowed only as such, which is exactly why they are reached through the existing
`BodyTextureNames` map rather than retyped as string constants in a new file.

Header text is the product name. The subtitle is a short joke about what a periapsis actually is —
default **"Your lowest point. Mathematically speaking."** (alternatives noted under Future
Enhancements; it is one string in one place and cheap to change).

### Backdrop failure behaviour

With the loader running first the normal path is a cache hit, but the texture can still be absent:
**demo-only mode skips the loader entirely**, an install root may validate yet lack the scaled-space
textures, and a decode can fail. The menu must never show a blank right-hand side. Order of
preference:

1. Stock diffuse texture via `BodyTextureLoader.TryLoadFirst`.
2. Failing that, the flat placeholder colour `BodyRenderer` already keeps for body 5 in its
   `BodyColors` map — an untextured but correctly-coloured, still-rotating globe. That field is
   currently `private static`; widening it to `internal static` is preferable to defining a second
   colour constant in the backdrop, so the fallback palette stays single-sourced.
3. The rotation and lighting are independent of texture success, so a fallback globe still reads as a
   planet rather than as a bug.

A texture miss logs a warning naming which candidate names were tried. Silence here is what makes this
class of failure expensive to diagnose.

### Button semantics

| Button | Behaviour | Disabled when |
|---|---|---|
| **Resume** | Load the most recently modified save and enter `WorldScene` directly in its stored mode | No saves exist |
| **New Game** | Prompt for a name, create a save slot, enter `WorldScene` at the space centre with a fresh world | Never |
| **Load** | List saves — name, in-game time, real timestamp, vessel count — newest first; pick one to load | No saves exist |
| **Settings** | Toggle the existing `SettingsUI` overlay in place; the menu stays behind it | Never |
| **Exit** | `Application.Quit()`; in the Editor, stop play mode | Never |

Resume and Load being disabled rather than hidden keeps the menu's shape stable between a first run
and a later one. A greyed button is honest; a menu that changes height is confusing.

### What a save contains, and where it lives

**Location.** `Application.persistentDataPath/Saves/<slug>/`, mirroring the existing `Craft/` folder
deliberately. Never under the cache root. Each slot holds:

- `persistent.sfs` — the world state, written by an extended `World.ToFlightSaveText()`.
- `meta.json` — display name, save-format version, in-game UT, real-world write time, vessel count,
  and the world mode to re-enter. The menu's Load list reads **only** this, so listing N saves costs N
  small JSON reads instead of N full config parses.

**Format.** Extend the existing config-text `FLIGHTSTATE` tree rather than inventing a second format,
because the format is already specified (`docs/01`, §12.4) and already round-tripped by the headless
tool. The extension must carry what `FromFlightSave` currently drops: per-vessel resource inventory,
attitude, staging index, flight mode, and a reference to the craft assembly (a stored `.craft`-shaped
`PART` tree, not merely part names) sufficient to rebuild the vessel's geometry.

**Versioning.** `meta.json` carries an integer format version. An unknown *newer* version is
**refused with a clear message, never guessed at** — a save is the one artefact in this project that
is not reconstructible, unlike every cache plan 030 introduced. Loading a recognised older version is
a migration, written deliberately or not at all.

### Round-trip invariant

The plan's acceptance hinges on one test that does not go through the Unity Editor: save a world,
load it back, and compare the loaded state to **what was saved** — not to what the loader recomputes.
Universal time, and per vessel the orbital elements, resource quantities, attitude and part count,
must match within the epsilon conventions `AGENTS.md` mandates (never `==` on a double). This lives in
the existing sim test project and is the thing that proves the format is not lossy, independently of
anything visual.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/BodyRenderer.cs` | Modify | Widen `BodyColors` to `internal` so the backdrop shares the fallback palette |
| `unity/Assets/Periapsis/Scripts/StartMenuUI.cs` | New | Header, subtitle, five buttons, save-list panel, new-game name prompt |
| `unity/Assets/Periapsis/Scripts/MenuBackdrop.cs` | New | The rotating home-body globe, its light, texture resolution and colour fallback |
| `unity/Assets/Periapsis/Scripts/GameSaveService.cs` | New | Enumerate / read / write save slots under `persistentDataPath/Saves`; owns `meta.json` |
| `unity/Assets/Periapsis/Editor/SceneBuilder.cs` | Modify | Add `BuildStartMenuScene()`; register it in `BuildScenes()` and in `UpdateBuildSettings()` between `LoadingScene` and `WorldScene`; extend `EditorStartScene` to cover it |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Drop the hardcoded `RequestSpaceCenter()` at line 452 and load `StartMenu` instead of `WorldScene`. The loader stops choosing a mode |
| `unity/Assets/Periapsis/Scripts/PathPickerUI.cs` | Modify | `OnDemoOnly` goes to `StartMenu` rather than straight to `WorldScene`; neither exit produces a world-entry intent any more |
| `unity/Assets/Periapsis/Scripts/EditorLaunchHandoff.cs` | Modify | Let `WorldEntryIntent` carry a save slot to resume, not just a craft path |
| `unity/Assets/Periapsis/Scripts/WorldState.cs` | Modify | Track the active save slot so an in-game save knows where to write |
| `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs` | Modify | Honour a resume intent: build the world from the save instead of a fresh one |
| `unity/Assets/Periapsis/Scripts/SettingsUI.cs` | Modify | Add a "Save Game" affordance; tolerate being present in a scene with no `DemoFreePlayHost` |
| `sim/Save/GameSave.cs` | New | Save-document model and format version constant, above `FlightSave` |
| `sim/World/World.cs` | Modify | `ToFlightStateTree` writes inventory / attitude / staging / mode / PART tree; `FromFlightSave` reads them back instead of `Inventory: null` |
| `sim/Save/FlightVesselSnapshot.cs` | Modify | Carry the added per-vessel fields through to `ToRailsVessel` |
| `sim/Save/FlightSave.cs` | Modify | Parse the added child nodes |
| `tests/Periapsis.Sim.Tests/GameSaveRoundTripTests.cs` | New | The round-trip invariant above |

## Implementation Order

Blocks 1–4 deliver a working menu against the lossy save format that exists today; blocks 5–7 close
the fidelity gap. Splitting there is intentional — it means the visual work the user has to verify in
the Editor is reviewable before the sim serialisation churn lands, and the two failure modes never get
tangled.

1. **`GameSaveService` + slot layout.** Enumerate, read and write slots and `meta.json`; no UI.
   Independently checkable by writing a slot from a test and reading it back.
2. **`MenuBackdrop`.** The rotating globe, light, texture resolution, colour fallback, starfield.
   Nothing else. This is the block whose result is "a planet is visible on the right".
3. **`StartMenuUI` + `SceneBuilder` scene.** Header, subtitle, the five buttons wired to service calls,
   the save list, the new-game prompt, settings toggle. Register the scene in build settings between
   `LoadingScene` and `WorldScene`.
4. **Entry-flow rewiring.** `LoadingSceneManager` ends at `StartMenu` and stops setting an intent;
   `PathPickerUI.OnDemoOnly` goes to the menu; the menu becomes the sole intent producer and loads
   `WorldScene` itself; `WorldEntryIntent` extended for resume; `WorldState` tracks the slot;
   `DemoFreePlayHost` honours a resume. **End of block 4 the menu is fully usable** — with the known
   save-fidelity caveat.
5. **Sim save fidelity.** Extend `ToFlightStateTree` / `FromFlightSave` / `FlightVesselSnapshot` /
   `FlightSave` to carry inventory, attitude, staging, mode and the PART tree. Bump the format version.
6. **Round-trip test.** The invariant above. Must fail against block 4's format and pass after 5.
7. **In-game save.** The `SettingsUI` "Save Game" affordance writing the active slot.

`unity/sync-plugins.ps1` must run after blocks 5 and 6 before any Editor verification — a new `sim/`
type compiles and tests clean on the .NET side while Unity still sees the stale DLL.

## Verification

**Functional — Editor, cannot be delegated:**

| Check | Expected |
|---|---|
| Launch with a configured install | Loader runs as today, then the start menu appears |
| Backdrop | A textured globe fills the right third, bleeding off the frame edge, rotating slowly and visibly; terminator visible |
| Backdrop, after a normal load | Textured, and the log shows a cache hit rather than a fresh decode |
| Backdrop, demo-only (loader skipped) | A flat-coloured globe, still rotating; a warning naming the tried texture names in the log; never a blank half-screen |
| Menu column | Header + subtitle top-left, five buttons beneath, left third, not overlapping the globe |
| First run, no saves | Resume and Load greyed; New Game, Settings, Exit active |
| New Game | Name prompt → `WorldScene` at the space centre, with no second trip through the loader |
| Save in flight, quit, relaunch, Resume | Returns to the saved world at the saved UT |
| Load | Lists saves newest first with name, in-game time, real timestamp, vessel count; picking one loads it |
| Settings | Existing pane opens over the menu; menu still behind it; closing returns cleanly |
| Exit | Quits the built app; stops play mode in the Editor |
| First run, no install root | `PathPicker` → loader → menu; demo-only → menu |

**Regression:** the `PathPicker → LoadingScene → WorldScene` path must still work end to end;
launching a craft from the vessel editor must be unaffected (it produces the same `Flight` intent);
`SettingsUI` must still work in `WorldScene` and `PartsViewer`, where there is no save slot.

**Automated:** `dotnet test Periapsis.sln` green, including the new round-trip test. The round-trip
test is the only claim in this plan that does not rest on someone looking at a screen, so it carries
the format's correctness on its own.

**Reject:** "the menu came up and looked right" without the save round-trip measured, or a Resume
verified only by the scene loading rather than by the restored state matching what was saved.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Save-format churn breaks a player's existing saves | **High** | A save is not reconstructible, unlike every cache in plan 030. Versioned `meta.json`; unknown newer version refused with a message, never guessed; older versions migrated deliberately or not at all |
| The lossy format shipping as if complete | **High** | Blocks 5–7 exist precisely for this, and block 6's round-trip test fails against block 4's format by design. If blocks 5–7 are deferred, the menu must say the save is partial rather than imply otherwise |
| Backdrop invisible — unlit, behind the camera, or scaled wrong | **Medium** | Ordering the loader first removes the *texture* cause by construction (`CollectTextureNames` warms exactly the map the backdrop reads). What remains is framing and lighting, checked in the Editor. The three-step fallback and its logged warning still cover demo-only. This is the failure the user already asked about once |
| Player waits through the load before seeing any menu | **Medium** | Deliberate, and the same wait as today; plan 030's cache and pre-warm is what pays for it. The alternative costs a guaranteed-warm backdrop and adds a loader mode flag |
| `SettingsUI` reused in a scene with no `DemoFreePlayHost` | **Medium** | It already guards its in-flight buttons in `RefreshFromSettings`; verify that path rather than assume it, and treat a null host as "menu context" |
| Stale `Periapsis.Sim.dll` after blocks 5–6 makes Unity throw `CS0246` on types that test clean | **Medium** | `unity/sync-plugins.ps1` before any Editor verification, per `AGENTS.md` |
| Body name leaking into an identifier or UI string | **Medium** | "the home body" / "backdrop" in all project-authored text; stock texture names reached only through the existing `BodyTextureNames` map, never retyped |
| Scope: menu and save/load are two features in one plan | **Low** | The block split at 4/5 keeps them separately reviewable |

## Future Enhancements

1. Subtitle alternatives, should the default wear thin: "Where the ground comes up to meet you.",
   "An open-source excuse to lose spacecraft.", "Every descent is a landing, eventually."
2. Autosave on scene transition and on quit, as a distinct reserved slot.
3. Save thumbnails — a captured frame per slot in the Load list.
4. Delete and rename in the Load list.
5. Drift the backdrop camera slowly so the menu is not perfectly static.
6. Fold the path picker into the menu entirely once plan 032's settings pane subsumes it.
7. Career-ish state (funds, science, reputation) in the save document, once such state exists.
