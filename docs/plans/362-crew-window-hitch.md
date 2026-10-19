# 362-crew-window-hitch.md - The Crew window and the EVA press no longer freeze the game

**Status:** DONE (2026-10-19). Godot head (Unity frozen, ADR-017); one rule and one data reader in `sim/` and `data/`. **Branch:** `362-crew-window-hitch`. Follows plans 348 (crew figures) and 352 (crew portraits).

## Goal

Pressing **Crew** in flight shows the window at once, and pressing **EVA** puts the person outside at once: neither reads a prefab, decodes a texture, builds a figure, compiles a shader or builds a craft on the frame of the press. Three small owner requests that came with it: the person steps out of the part's **hatch** (not onto the top of a cockpit), and the person's **turn and strafe keys are swapped** (A/D turn, Q/E strafe).

## Problem (measured, `eva -site pad -eva-script portraits`, Kerbal X, three crew, before)

The harness now has a hitch probe (`EvaCheck.Portraits.cs`: `Press`, `ProbeFrame`): the cost of the press call, then the wall time of the next 120 frames, reported as the worst frame over the median one (`stall`).

| Press | Call | Worst frame after | Median frame | Stall |
|---|---|---|---|---|
| Crew window, once the prefetch is done | 47 to 51 ms | 342 to 360 ms | 50 to 64 ms | **295 ms** |
| EVA button | 30 to 56 ms | 617 to 694 ms | 34 to 40 ms | **577 to 660 ms** |

(The machine was shared with other Godot runs; the stall, worst over median, is the figure that survives that.) Where the time went, found by timing the segments of the frame:

- The prefetch of plan 348 already read the prefabs and decoded the textures on a background thread. What stayed on the main thread was everything that touches the engine: each texture's upload and each material (`CrewFigureLibrary.MaterialOf`), the build of the figure (237 nodes, three skinned meshes, 67 to 86 ms), the portrait tiles (three `SubViewport`s with a world each: the call itself) and the figures built in them one per frame (116, 47, 29 ms), and the first draw of every new material (shader compilation).
- Going outside **also rebuilt the craft**: the controlled craft becomes an "other vessel", a second `VesselNodes` that built all 73 parts of the Kerbal X again (186 ms; 480 to 1100 ms in the first run of a session) while the person's `VesselNodes` built the figure (67 to 107 ms), and `MeasureLowestPoint` then walked every face of every mesh of both (some 50 ms for the figure alone).
- `CrewFigureLibrary.Ready`-style checks did not exist: a portrait tile built on its first visible frame called into the library, which holds one lock while it reads a prefab (a second or more), so a window opened while the prefetch was running stopped on that lock.

## Solution

**Warm-up (`godot/Scripts/CrewWarmup.cs`, new).** Once the background prefetch is done (`CrewFigureLibrary.PrefetchBusy` false), a node in the flight does one small step per piece of work under a 4 ms budget per frame (a step larger than that runs alone): one texture and material at a time (`CrewFigureLibrary.MaterialSteps`), the walking figure of each sex built ahead (`CrewFigureLibrary.Prebuild`, taken by `Create` when the person goes outside) and drawn once in a 64 x 64 viewport of its own so its shaders compile (the viewport is freed after two frames), the Crew window's tiles made while the panel is hidden (`CrewPanel.Prewarm`: one tile per call), and each portrait built and drawn once (`CrewPortraitTile.Prebuild`). Measured: 119 steps, 45 to 84 ms of main thread in all (it was 600 ms of stalls across the presses), the largest step 21 to 36 ms. Boot starts it whenever the flight has crew (`Boot._Ready`); `PERIAPSIS_CREW_WARMUP=off` turns it off for a comparison.

**Cached per session.** Models, textures, materials and the prebuilt figures live in `CrewFigureLibrary` (static, as before). `CrewFigureLibrary.Ready(dataDirectory, female, cockpit)` says whether a prefab and its textures are done; it reads its own lock (`PrefetchedGate`), not the one the prefab read holds, so asking it never waits.

**Placeholders.** A tile waits for `Ready` (an empty framed slot, nothing built) and then builds one per frame; its `SubViewport` is created with the figure, not with the tile, so a window opened before the warm-up costs labels only. `CrewPanel` makes one missing tile per refresh and keeps empty slots of the tile's size meanwhile.

**EVA.** `VesselNodes` hands a craft that stops being its layout over instead of freeing it (`StashOutgoing`, `TryAdopt`, `HandoverStore`): the built parts, their effects and the lowest point wait under a hidden holder; the vessel that now draws that craft (the other-vessel entry the controlled craft became) takes them over whole, moving the holders and the lists, so nothing is built again (the stash 3 ms, the adoption 1 ms). `Boot.PoseNodes` calls `_vessel.Prepare(primary)` before `_others.Update` so the stash exists when the entry looks for it. A stash nobody takes in the frame is hidden at the primary's update and freed after 300 frames; staging, which used to free the old layout at once, keeps it for that long. A person's lowest point is the sim's person radius below the centre (`MeasureLowestPoint` no longer walks the figure's faces), and an adopted craft keeps its measured one.

**Hatch (owner).** `data/Parts/AirlockData` reads the object a model tags `Airlock` (`docs/02` §5.1: 33 objects in the install; the part configs have no `airlockName`): the point and the way out (the object's -Z; every stock airlock's +Z points into the cabin) in the part's body frame, by the same chain as the ladders (`LadderData`). A model with several uses the object named `airlock` (any case), else the first. `DemoFreePlaySession.GoEva` carries it by the part's pose and the vessel's attitude (`HatchPoint`) and moves the person out along the way out until their sphere stands clear of every part box by `AirlockClearanceMetres` (0.05 m; `AirlockExit`, steps of 2 cm), facing outward. A part with no hatch keeps the old rule (beside its collision sphere, facing the part); the sphere list is then only built when it is needed. The Mk1 Command Pod, Mk1 Cockpit and Mk2 Cockpit all have one. `PartBoxesOfControlled` reads the boxes at the attitude now: `PartBoxesOf` reads the world record's, which for the controlled vessel is only written when control leaves it.

**Keys (owner).** `crew.eva_left` / `crew.eva_right` default to **Q / E** and `crew.eva_yaw_left` / `crew.eva_yaw_right` to **A / D**; the actions keep their ids, so rebinding works and a settings file that holds the old keys keeps them. The controls page reads the catalogue, so its labels follow. `OriginalDefaultKeys323Tests` no longer compares those four with `Qwerty.cfg` and asserts the swap instead.

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `godot/Scripts/CrewWarmup.cs` | New | The stepped warm-up |
| `godot/Scripts/CrewFigureLibrary.cs` | Modify | `Ready`, `MaterialSteps`, `Prebuild` / `Held`, the pool, `SeedFor`, a lock of its own for `Ready` |
| `godot/Scripts/Ui/CrewPortraitTile.cs`, `Ui/CrewPanel.cs` | Modify | Lazy viewport, `Prebuild`, wait for `Ready`, one tile per refresh, `Prewarm` |
| `godot/Scripts/VesselNodes.cs`, `Boot.cs` | Modify | Hand-over of a left craft, `Prepare`, the person's lowest point, warm-up wiring |
| `godot/Scripts/EvaCheck.cs`, `EvaCheck.Portraits.cs`, `EvaCheck.Controls.cs` | Modify | Hitch probe (`coldOpenHitch`, `openHitch`, `evaHitch`, `evaFigure`), hatch checks, key labels |
| `data/Parts/AirlockData.cs`, `LadderData.cs` | New / modify | The hatch from the model |
| `sim/Presentation/DemoFreePlaySession.Eva.cs`, `DemoFreePlaySession.cs`, `sim/Presentation/CrewInputRules.cs` | Modify | Hatch exit, boxes at the attitude now, loader, comments |
| `data/Settings/InputActionCatalog.cs` | Modify | The swapped defaults |
| `tests/Periapsis.Data.Tests/AirlockData362Tests.cs`, `tests/Periapsis.Sim.Tests/Airlock362Tests.cs`, `OriginalDefaultKeys323Tests.cs` | New / modify | Hatch data, hatch exit, the swap |
| `godot/README.md`, `docs/00-project-plan.md` | Modify | Rows and notes |

## Verification

`eva -site pad -eva-script portraits` (Kerbal X, three crew), after, three runs on the same shared machine:

| Press | Call | Worst frame | Median | Stall | Held |
|---|---|---|---|---|---|
| Crew window, warm-up done (`openHitch`) | **0.5 to 0.7 ms** | 31 to 46 ms | 21 to 26 ms | **8 to 20 ms** | press 8 ms, stall 40 ms |
| EVA button (`evaHitch`) | 16 to 18 ms | 40 to 41 ms | 16 ms | **23 to 25 ms** | press 50 ms, stall 100 ms |
| Crew window at the first frame, prefetch running (`coldOpenHitch`) | 19 to 22 ms | 87 ms | 25 to 29 ms | 58 to 62 ms | press 60 ms, stall 120 ms |

The window opens in under a millisecond of main thread once the warm-up is done (target: a few ms) and the stall falls from 295 to 8 to 20 ms. The EVA press went from a 577 to 660 ms stall to 23 to 25 ms but **is not a few milliseconds**: what is left is the sim's own switch of control (`GoEva`: the hatch exit and its part boxes 5 ms, the new vessel, `SwitchControlTo` 9 ms, the first step of the new vessel 19 ms; each is a few ms of first-call JIT and of real work, no one piece dominates). The cold press shows placeholders and never waits on the prefab read (it stopped for 90 to 145 ms on the lock before `PrefetchedGate`). A control run with no press at the same moment of the cold window has a 41 ms stall of its own (the scene is still starting), so the press adds about 20 ms.
- Other `eva` scripts after the change, all exit 0: `hatch` (Kerbal X: gap to the part boxes 0.059 m, 0.56 m from the hatch point, outward cosine 1; Aeris 4A on the runway: Mk1 Cockpit hatch, gap 0.062 m, 1.54 m out because the fuselage stands in the way), `ground`, `controls` (`strafeE`, `strafeQ`, `turnRight-ground`), `collide`, `orbit`, `chute`. The `ground`, `controls` and `collide` scripts clear the hatch table (`AirlocksByPartName = null`): the Crater Crawler's cabin hatch is on its truss 8 m up, where the person steps out onto the vehicle and never reaches the ground the script walks on.
- Tests (`dotnet test Periapsis.sln` with `PERIAPSIS_KSP_INSTALL` set, once): Data 1235 of 1235 (new: 5 in `AirlockData362Tests`, 1 in `OriginalDefaultKeys323Tests`); Sim 3238 of 3239 on the full run, the one failure `EvaChuteTests.Descent_semi_then_full...` (the person now starts a metre above the pod, so the semi-deploy radar read 1,501.0 against a 1,500 bound; the bound is now 1,505 with the reason in a comment) and the 77 EVA-related Sim tests re-run green afterwards (new: 2 in `Airlock362Tests`).

## Not done

- The EVA press still costs a measured 16 to 26 ms in the sim plus about 25 ms of stall in the next frame (see above); a person who goes outside in the first seconds of a flight, before the prefetch is done, still waits on the prefab read (`CrewFigureLibrary.Create` falls back to a blocking build).
- Boarding again still builds the craft's nodes in the primary vessel (the other-vessel entry is not handed back).
- The shaders are compiled in a viewport of their own; the main viewport's variants (shadows, fog) compile on the first frame the figure is in the world, which the measured frame (40 ms worst) includes.
