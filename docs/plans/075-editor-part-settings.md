# 075-editor-part-settings.md — Right-click a part in the VAB/SPH to set its launch state

**Status:** DONE (2026-10-06). Shipped: per-part launch settings (deploy, fills, thrust limit) in the draft,
craft round-trip, launch and editor dV; one shared part window (`Ui/PartWindowView`) for editor and flight with
5%-notch sliders (Shift = 1%) and a single deploy toggle; preview pose. Deferred: see known-bugs (stock VAB craft
mostly fail to load in the editor; `scale = 0.1` parts mate off-node).

**Outcome:** verified live through `PeriapsisHarness` + MCP screenshots — settings change dV (1800 → 1031 m/s),
survive save/reload, and launch into flight (legs/panels extended, tank 90/180 + 110/220, thrust 0.6, flight
dV 1032); the same window drives flight (thrust slider, deploy toggle). Not driven live: Shift fine-step,
right-drag orbit / drop-in-hand, pick-up-and-re-place keeping settings (no mouse/keyboard injection in the
harness). Details in the task doc's review section. Originally PLANNED (2026-10-06). Builds on plan 074 (deploy states, `CraftDeployStates`), plan 072a/b/c
(flight part windows, thrust limit, deploy actions) and plan 073 (UI kit).

## Goal

In the VAB and SPH, a still right-click on a placed part opens a small settings window in the same style as
the flight part windows. The player sets how that part starts the flight: whether a deployable (landing leg,
gear, solar panel, antenna, radiator) starts extended or retracted, how full each of its tanks is, and an
engine's thrust limit. Settings apply to the part's symmetry counterparts too. They are saved in the craft
file, survive load/save, and are what the vessel launches with. The editor's dV/TWR readout and mass use the
chosen fuel levels, and the editor preview shows deployables in their chosen pose.

## Problem

Today the editor has nowhere to keep per-part state, so the craft file can only carry defaults:

- **`EditorAssemblyDraftEntry`** (`sim/Craft/EditorAssemblyDraft.cs`) holds pose, mass, stage, parent and
  symmetry group only.
- **The writer** (`sim/Craft/EditorAssemblyDraftCraftWriter.cs`) emits no `RESOURCE` nodes and, since plan
  074, a fixed-default `ModuleWheelDeployment` block. **The loader**
  (`sim/Craft/EditorAssemblyDraftCraftLoader.cs`) drops every `MODULE` and `RESOURCE` child, so loading a
  stock craft and saving it again silently resets its fuel amounts and gear state.
- **Launch** already honours instance `RESOURCE` amounts (`CraftResourceBuilder.ResourcesForInstance`) and
  wheel deploy state (`CraftDeployStates.ForLaunch`), but not panel/antenna/radiator state, and it does not
  read an engine's saved thrust limit: every engine starts at 100%.
- **Editor dV** (`sim/Craft/EditorStageAnalysis.cs`, `BuildSyntheticInventory`) fills every tank from the
  part definition, so a half-fuelled stage would read wrong.
- **Input:** in the editor a right-drag orbits the camera and a still right-click drops the held part
  (`PlacementController.Update`). A still right-click with nothing in hand does nothing, so it is free.

The craft-file keys for panel/antenna/radiator state and engine thrust limit are **not yet measured**. Plan
074 only measured `ModuleWheelDeployment` (`stateString`, `position`; docs/21 is about animation, not saved
module state). Specs come from the bytes (docs/04, docs/05). Block A measures them before anything writes
them.

## Solution

**Measure first (Block A).** A census tool in `docs/analysis-tools/` (corpus path as argument), run over the
stock `Ships/`, reports with denominators:
- for `ModuleDeployableSolarPanel`, `ModuleDeployableAntenna` and `ModuleDeployableRadiator` blocks in
  `.craft` files, every key and its value distribution (expected: a deploy-state key);
- for `ModuleEngines`/`ModuleEnginesFX`, the thrust-limit key and its range;
- for instance `RESOURCE` nodes, the keys (`name`, `amount`, `maxAmount`, flags) and how often `amount` <
  `maxAmount`.

The record goes in `docs/` (a new short section in the config-format doc or a new numbered doc, following
docs/README), with confidence labels. **Gate:** report the numbers. Later blocks use only the keys measured
here, written byte-for-byte as the stock files do.

**Per-part launch settings in the draft (Block B, sim).** `EditorAssemblyDraftEntry` gains one optional,
immutable *launch settings* value: a deploy choice (extended / retracted / unset), per-resource fill amounts,
and a thrust limit (0–1, unset = 100%). Unset fields mean "the part's default", so existing drafts and craft
are unchanged. The draft offers one operation to set a part's settings that also applies them to every
member of its symmetry group. Cloning, symmetry placement and pick-up/cancel carry settings like they carry
pose.

**Craft round-trip (Block B).**
- The writer emits, per part: instance `RESOURCE` nodes when a fill differs from full (or for every
  resource, if Block A shows stock always writes them); the deployable module block with its state key;
  and the engine module block with its thrust-limit key. It emits only the measured keys, and nothing for an
  unset field. Plan 074's fixed `ModuleWheelDeployment` default becomes "unset → legs retracted, gear
  extended", emitted the same way.
- The loader reads those same keys back into launch settings. A stock craft loaded and saved keeps its
  amounts and states. Unrecognised modules are still dropped (no change to the 018b scope beyond these).

**Launch (Block C, sim).** Launch reads the new keys. `CraftDeployStates` generalises from wheels to every
deployable family (panels, antennas, radiators), keeping its unset defaults. Engine thrust limits from the
craft seed the flight's thrust-limit state, the same store the flight window and `FlightSave` already use.
Resources already flow through `ResourcesForInstance`.

**Editor analysis (Block C).** `EditorStageAnalysis` builds its inventory from each entry's fill amounts
(default full) and applies each engine's thrust limit to TWR and burn time, so dV/TWR/mass match what will
launch.

**Editor window (Block D, Unity).** A still right-click on a placed part, with nothing in hand and not over
UI, opens an editor part window. It is built from the same UI kit as the flight windows (plan 073; style
lives in the kit), positioned and pinnable the same way. It shows only the sections the part has:
- **Deploy at launch:** an Extended / Retracted toggle for legs, gear, deployable panels, antennas and
  radiators. Static panels get no toggle.
- **Resources:** one row per resource with the amount / max and a bar. Buttons set 0%, 25%, 50%, 75%, 100%,
  and ±5% step buttons do fine adjustment (the flight thrust row's pattern; no new slider widget).
- **Engine:** thrust limit with the same buttons as the flight window.
- A note "applies to N symmetry parts" when the part has counterparts.

Every change writes through the draft operation (symmetry-wide). The staging/dV readout and mass refresh
from the draft as they already do. Right-drag still orbits the camera, and a still right-click while holding a
part still drops it.

**Preview pose (Block D).** The editor preview attaches the plan 074 deploy presenter to deployable parts and
drives it from the chosen state (instant, no transition), so the VAB shows legs and panels as they will
launch. It also fixes today's mismatch, where the editor shows the model's stored pose: gear stored extended,
legs stowed.

Rejected: a generic "edit any module field" inspector. Too broad, and it would write keys nobody has
measured.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `docs/analysis-tools/craftmodulecensus.*` | New | Block A census over stock `.craft` (corpus path argument) |
| `docs/01-config-container-format.md` (or new `docs/NN-*.md`) | Modify/New | Measured craft keys with labels |
| `sim/Craft/EditorAssemblyDraft.cs` | Modify | Launch settings per entry; symmetry-wide set |
| `sim/Craft/PartLaunchSettings.cs` | New | The settings value (deploy, fills, thrust limit) |
| `sim/Craft/EditorAssemblyDraftCraftWriter.cs` | Modify | Emit measured RESOURCE/module keys |
| `sim/Craft/EditorAssemblyDraftCraftLoader.cs` | Modify | Read them back |
| `sim/Craft/CraftDeployStates.cs` | Modify | All deployable families, not just wheels |
| `sim/Presentation/DemoFreePlaySession.cs`, `PartActions.cs` | Modify | Seed deploy states and thrust limits at launch |
| `sim/Craft/EditorStageAnalysis.cs` | Modify | Fills and thrust limits in editor dV/TWR |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPartWindow.cs` | New | The right-click window |
| `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` | Modify | Still right-click on a part → window |
| `unity/Assets/Periapsis/Scripts/VesselEditor/EditorPreviewRenderer.cs` | Modify | Deploy presenter on preview parts |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Editor harness: open window, set settings, read draft |
| tests (`Periapsis.Sim.Tests`) | New/Modify | See Verification |

## Implementation Order

1. Block A census and docs record. **Gate: report the measured keys** before anything writes them.
2. Block B: launch-settings value, draft storage and symmetry-wide set, writer and loader round-trip.
3. Block C: launch reads every deployable family and thrust limits; editor analysis uses fills and limits.
4. Block D: editor window, right-click wiring, preview pose, harness methods.
5. Live verification, known-bugs and plan status.

## Verification

- **Census:** keys and value distributions with denominators; the tool reruns reproducibly.
- **Unit (sim):**
  - round-trip a draft with every setting kind through writer → text → loader and get them back;
  - a stock-style craft keeps its `RESOURCE` amounts and deploy states through load/save;
  - unset settings write nothing new and launch with today's defaults;
  - setting one part of a symmetry group sets all of them;
  - launch seeds panel/antenna/radiator states and thrust limits;
  - editor dV with a half-empty tank and a 50% engine matches a hand calculation.
- **Live (harness + MCP screenshots):**
  - right-click a leg, a panel, a tank and an engine in the VAB; each window shows only its sections;
  - set legs extended, a tank to 50% and an engine to 60%; the dV readout changes; save, reload and launch;
  - in flight, legs are extended, the tank reads 50% and the thrust limit reads 60%;
  - the preview poses deployables as set;
  - right-drag still orbits and a still right-click while holding a part still drops it.
- **Regression:** existing writer/loader tests, plan 074 deploy tests, the flight part windows, stock craft
  launch (Kerbal X, Dynawing, Munsplorer).

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Stock key names or value formats differ from expectation | Medium | Block A measures first; only measured keys are written |
| Writing partial module blocks that other readers misinterpret | Low | Emit exactly the stock key set Block A shows for each block |
| Right-click conflicts with camera orbit or drop-in-hand | Medium | Same slop rule as today; window only when idle, on a part, not over UI |
| Symmetry edits diverge after a counterpart is moved or re-grouped | Low | Settings live per entry; the set operation writes all current group members |
| Editor preview presenter cost with many parts | Low | Presenter does no work while its fraction is unchanged (plan 074) |

## Future Enhancements

1. Crossfeed / flow-enable toggles per tank (`flowState`), if Block A shows the key.
2. Per-part action-group assignment in the same window.
3. Parachute deploy pressure/altitude settings.
4. Engine gimbal limit and on/off at launch.
