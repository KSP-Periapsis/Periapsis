# 375-action-groups.md - action groups: assign part actions in the editor, trigger them in flight

**Status:** DONE (2026-10-19). Godot head only (Unity frozen, ADR-017); shared rules in `sim/` and `data/`. Branch `375-action-groups`. See "Owner decisions" and "Outcome" at the end; where they differ from the text above, they win.

## Goal

As in the original: in the vessel editor an Action Groups mode where the player picks a group, clicks a part and puts that part's actions into the group (symmetry counterparts follow); in flight the keys 1-0, Backspace, G, U, R, T and B trigger the groups; the HUD shows which groups are on; the assignments and group states survive `.craft` and `.sfs`. Plan 340's brake, gear and light buttons and the SAS and RCS buttons become views of the same groups instead of five special cases.

## What exists today

- **No assignment model.** Nothing in `sim/`, `data/` or `godot/` reads or writes `actionGroup`. Only a comment in `PartStagingEligibility.IsActionGroupCandidate` (display only, plan 018) names the idea. The craft loader (`EditorAssemblyDraftCraftLoader.ReadLaunchSettings`) and writer (`EditorAssemblyDraftCraftWriter`, MODULE blocks for deploy, thrust limit, converter, hibernation, variants, flag and steering only) never see an `ACTIONS` node.
- **Flight triggers are hard-wired.** `FlightInput` maps G to `ExecuteAction(ActionToggleGear)` (every leg), U to `ToggleAllLights`, B held to `FlightControls.Brake` plus the plan 340 latch (`BrakeLatched`, `BrakesApplied`), R to `ToggleRcs`, T to `ToggleStabilityAssist`, Space to staging. No abort, no custom groups. Backspace (`camera.clear_focus`) and 0 (`camera.focus_primary_craft`) are bound to camera actions, which the original's abort and custom-10 keys need.
- **Part actions exist as a flat list** in `DemoFreePlaySession.GetAvailableActions` / `ExecuteAction` (`PartActions.cs`: `ActionActivatePart`, `ActionDecoupleHere`, `ActionDeployPanel` / `Retract`, antenna, radiator, leg, `ActionToggleAnimation`, `ActionToggleLight`, `ActionToggleConverter`, drill, hibernation, `ActionParachuteDeploy` / `Cut`, engine mode and auto-switch, wheel steering, `ActionToggleGear`). `PartWindowModel` renders them; the editor part window (`PartWindowModel.Editor`) edits launch settings only.
- **Gaps in the sim's actions:** no engine shutdown or toggle (an engine can only be activated: `ActivatedPartIds` only grows; `JetFlameout` is not a player shutdown); no abort; wheel braking is vessel-wide (`FlightControls.Brake`), not per wheel; the airbrake deploys on that same brake input (plan 125).
- **Persistence pattern.** Flight state per vessel is sparse part-id dictionaries on `WorldVessel` (`LightStates`, `DeployStates`, `ThrustLimits`...), written as `PERIAPSIS_*` keys by `World.BuildVesselNode`, read back through `FlightVesselSnapshot`, and carried through split, merge, rename and `KeepForParts` in `World.cs`. Craft state at launch is read with `CraftDeployStates.Read*(craft)` in `DemoFreePlaySession` (around line 3105).
- **Editor UI.** `VesselEditor` hosts the catalogue panel, the staging column (`EditorStagingColumn`), the tool strip (Place, Move, Rotate), the top bar (Save, Load, Launch, Crew, Flag) and part windows. There is no mode concept beyond the hangar tool.

## The original's model, from the shipped files

Evidence is a census of the install's files (read-only), run with a throwaway script outside the repo; denominators are given. Confidence: **[C]** for what the counts show, **[P]** for the runtime behaviour inferred from names.

### Groups

Seventeen named flags: `Stage`, `Gear`, `Light`, `RCS`, `SAS`, `Brakes`, `Abort`, `Custom01` ... `Custom10`. A vessel keeps a state (on or off) and a time for each; an action carries a set of groups.

### `.craft` and `.sfs` part data **[C]**

- Every `MODULE` that has assignable actions holds an `ACTIONS` child. Each action is a child node named by the action (`ToggleAction`, `ActivateAction`, ...) with `actionGroup = <flags>` (sometimes `active = False`). The part-level `ACTIONS` node never carries an assigned action (every assigned one in the corpus sits under a `MODULE`).
- The value is a **flag list**: `None`, one name, or several joined by `, ` in enum order (`Custom02, Custom03, Custom04`, `Brakes, Abort, Custom06`).
- Corpus, 220 `.craft` files in the install (59 under `Ships/`): **174 of 220** have at least one assigned action (57 of 59 under `Ships/`); **1,407 of 50,964** action nodes are assigned (49,557 `None`); 28 of the 1,407 carry two or more groups. Groups used: Light 428, Brakes 331, Gear 236, Custom01 116, Custom02 78, Abort 54 (+2 mixed with others), Custom03 31, Custom04 28, Custom05 28, Custom10 16, Custom06 15, Custom09 14, Custom07 3, Custom08 1, plus the 28 multi-group values. **`Stage`, `RCS` and `SAS` are never assigned to a part action** (0 of 1,407). Custom groups used per craft: 0 in 152, 1 in 31, 2 in 15, 3 in 9, 4 in 6, 5 in 2, 6 in 4, 9 in 1.
- 75 `.sfs` files hold 1,248 `VESSEL` nodes; their part nodes carry the same shape (126,573 `None`; assigned: Gear 216, Light 106, Custom10 84, Brakes 82, Custom01 35, ...), 46 of 75 files with any assignment.
- **Symmetry counterparts always agree:** of 7,116 `sym` pairs in the 220 crafts (6,365 parts with `sym`), **0** differ in their action assignments. So the editor assigns a counterpart set together, and a craft never needs a per-part difference to be valid (one that has it still round-trips).

### Default assignments **[C]**

A part that has just been placed is already assigned for four module kinds, so a new craft needs no editing for the basic keys:

| Module (action) | Default group | Corpus |
|---|---|---|
| `ModuleLight` (`ToggleLightAction`) | Light | 135 of 135 assigned; cfg `defaultActionGroup = Light` on 30 part configs |
| `ModuleWheelDeployment` (`ActionToggle`) | Gear | 121 of 121 assigned (no cfg key: the module's own default) |
| `ModuleWheelBrakes` (`BrakeAction`) | Brakes | 134 of 134 assigned (no cfg key) |
| `ModuleAeroSurface` (`ActionToggleBrakes`) | Brakes | 16 of 16; cfg `defaultActionGroup = Brakes` (plan 125) |

Everything else defaults to `None`; the stock crafts' Custom and Abort assignments are the designers'. Examples from the corpus: solar panels' `ExtendPanelsAction` on Custom01-05; `ModuleEnginesFX` `ShutdownAction` / `ActivateAction` and `ModuleAnchoredDecoupler` `DecoupleAction` on Abort (the escape tower); `ModuleResourceConverter` `ToggleResourceConverterAction` on Custom01. A craft with no `ACTIONS` entry for a part (ours, written before this plan) takes the defaults above.

### Vessel group state in `.sfs` **[C]**

A `VESSEL` node holds `ACTIONGROUPS { Stage = True, 277732.34 ... }`: all 17 names in the order above, each `<bool>, <time>`. 938 vessels have the filled node (259 more have it empty). On: SAS 739, Stage 439, Gear 92, Custom10 30, RCS 28, Brakes 13, Custom01 11, Light 7, Custom02 6, every other 0 (Abort never). The `.craft` has no such node (0 of 220): a launched craft starts with every group off, except what the sim sets itself (SAS on by default today).

### Runtime behaviour **[P]**

Pressing a group's key flips its state and records the time, then runs every action assigned to the group once, passing the new state. A toggle action flips its part; actions named for one direction (`ActivateAction`, `ExtendAction`, `ShutdownAction`, `RetractAction`) do just that; the brake action follows the state (on while B is down). The state itself is a latch for the HUD and the save. The part names in the corpus point to this shape (`ModuleEnginesFX` carries three actions, `ModuleControlSurface` three; `ModuleLight`, `ModuleWheelDeployment` and `ModuleWheelBrakes` one each). What the files do not show: how the original resolves a toggle action whose part was changed by hand since the group last flipped (Risks).

## Solution

### 1. Shared model (`sim/Craft`, `data/`)

- An `ActionGroup` flag set of the 17 groups with the original's text form (names joined by `, `, `None`), tolerant parse (order-free; an unknown token drops that assignment with a logged line, the craft still loads).
- A per-part assignment is keyed by **module ordinal, module name and action name** (a part can carry two `ModuleEnginesFX`; the ordinal is the position among the part's `MODULE` nodes) and holds a flag set. A vessel's or draft's assignments are sparse.
- An **action catalogue** derives from a `PartDefinition`'s modules the actions the player can assign and what each runs. First set, each with a sim implementation or a small one added here:

| Module | Actions (original ids) | Runs |
|---|---|---|
| engines (`ModuleEngines`, `ModuleEnginesFX`, `MultiModeEngine`) | `ActivateAction`, `ShutdownAction`, `OnAction` (toggle), `ModeAction` | activate (exists), **shutdown and toggle (new)**, engine mode (plan 092) |
| decouplers | `DecoupleAction` | existing decouple |
| parachutes | `DeployAction` | existing deploy |
| panels, antennas, radiators | `ExtendPanelsAction`, `ExtendAction`, `RetractAction`, `ToggleRadiatorAction` | existing deploy toggles |
| animated parts, ladders, bays | `ToggleAction`, `ToggleModuleAction` | `ActionToggleAnimation`, ladder, bay |
| `ModuleLight` | `ToggleLightAction` | `ToggleLight` |
| `ModuleWheelDeployment` | `ActionToggle` | leg or gear toggle |
| `ModuleWheelBrakes` | `BrakeAction` | wheel brake (see 3) |
| `ModuleAeroSurface` | `ActionToggleBrakes` | airbrake deploy (plan 125) |
| `ModuleResourceConverter`, drills | `ToggleResourceConverterAction`, start / stop | `ToggleConverter`, `ToggleDrill` |
| `ModuleCommand` | `HibernateToggle` | `ToggleHibernation` |
| `ModuleDockingNode` | `UndockAction` | undock |

  Actions of the corpus that nothing in the sim implements (control-surface deploy `ActionExtend` / `ActionRetract` / `ActionToggle`, KerbNet, transmission, `MakeReferenceToggle`, ...) are **not offered** in the editor but are **kept verbatim** when a craft carrying them is loaded and saved. Labels shown are ours, not the original's strings; the ids are byte-match literals.
- **Defaults:** the four rows of the default table, plus a part config's `defaultActionGroup` key, applied when a part is placed and when a craft has no `ACTIONS` entry for it.
- Group **state** per vessel: a bool and a time for each of the 17.

### 2. Editor: Action Groups mode (`godot/Scripts/Editor`, `Ui`)

- A top-bar button (beside Crew and Flag, `EditorTopBar`) switches the editor between Parts and Action Groups, as the original's tabs do. In Action Groups mode the catalogue, tool strip, gizmo and staging column are hidden and parts cannot be moved; the craft stays rotatable and zoomable.
- **Group list** (left panel): Brakes, Gear, Light, RCS, SAS, Abort and Custom 01 ... Custom 10, one selected at a time, each with the count of actions in it. `Stage` is not listed: staging has its own column. The corpus assigns RCS and SAS to no part action, so those two are listed (the original has them) but normally empty.
- **Clicking a part** (hover lights it, as the staging chips do) selects the part set and fills an **actions panel** with each assignable action of the part: its label, the groups it is in, and an Add / Remove button for the selected group (an action may be in several groups, as the 28 corpus nodes are). Parts with no assignable action are not selectable.
- **Contents panel** (right): the selected group's actions as rows "part name: action"; hovering a row lights the part; an x removes the entry.
- **Symmetry:** an assignment applies to the whole counterpart set (the draft's symmetry group), since 7,116 of 7,116 corpus pairs agree. Removing removes it from every counterpart. Detaching or deleting a part drops its entries; a copy (symmetry copy, subassembly) copies the entries with the part.
- Defaults appear in the lists at once (placing a leg puts its toggle in Gear), so the player sees why G works.
- Draft: a per-entry assignment field on `EditorAssemblyDraftEntry`, kept in step with `LaunchSettings` (the same symmetry fan-out; undo through the existing snapshot copy).

### 3. Flight (`sim/Presentation`, `godot/Scripts`)

- **One trigger function** on the session: flip the group's state, record the time, run each assigned action of the controlled vessel with the new state. A group with no assigned action still flips its state (the HUD and the save see it). Actions go through the existing per-part code, so refusals (a leg carrying load, no charge for a light) are collected and said as one flight message per press, not one per part.
- **Held versus latched:** Brakes keeps plan 340's rule: B held sets the group while the key is down, a click on the button latches it, the group is on while either holds it. All other keys are edge presses.
- **Standard groups map onto existing state:** SAS and RCS are `StabilityAssistEnabled` and `RcsEnabled` (T and R flip them as now; the group state is read from them, never stored twice). Gear and Light keep latches, but the **indicator** keeps plan 340's reading of the real parts (`GearDown`, `LightsOn`), so a leg moved by hand still shows right. Stage flips on each stage press so a saved vessel round-trips the original's field.
- **Abort** (Backspace) triggers the Abort group (engine shutdown and activation, decouplers...). With no abort action assigned the key does nothing and says so once.
- **Custom 01-10** (keys 1 ... 9, 0): the same trigger.
- **Brakes per wheel:** a wheel brakes when any group its `BrakeAction` is in is on. The default is the Brakes group, so unmodified crafts and the airbrake behave as now. If the wheel code cannot take a per-wheel flag cheaply, wheels moved off Brakes are stored and shown but brake with the Brakes group only (a Risk entry, settled when the code is read).
- **Engine shutdown** is new: the action removes the part from `ActivatedPartIds` (spool-down through the existing path); Toggle flips it; the engine part window gains "Shutdown engine" beside "Activate engine".
- Groups run only on the controlled craft (as the stage key requires). While a person is controlled outside, none of the keys fires (`ControlState.Craft`).

### 4. Keys (`data/Settings/InputActionCatalog.cs`, `FlightInput`)

From `GameData/Squad/Controls/Qwerty.cfg`, read by physical position as plan 323 set up:

| Original name | Key | Action id |
|---|---|---|
| `CustomActionGroup1` ... `9`, `10` | `Alpha1` ... `Alpha9`, `Alpha0` | new `flight.action_group_01` ... `_10`, `ControlState.Craft` |
| `AbortActionGroup` | Backspace | new `flight.abort` |
| `LANDING_GEAR`, `HEADLIGHT_TOGGLE`, `BRAKES`, `RCS_TOGGLE`, `SAS_TOGGLE`, `LAUNCH_STAGES` | G, U, B, R, T, Space | existing ids, now trigger groups |

Two of the new defaults collide with our own camera keys (no original counterpart, plan 323's table): `camera.clear_focus` (Backspace) and `camera.focus_primary_craft` (`Digit0`). They move to free keys with no original meaning, proposed **Delete** and **End**; the key-conflict test (`FlightKeyConflicts286Tests`) decides, and the plan 323 table is updated in the same change. The settings controls page lists the new actions from the catalogue.

### 5. HUD

- Plan 340's buttons (BRK, GEAR, LGT) and plan 327's SAS and RCS stay where they are and look the same; a click calls the group trigger. Lit = the reading described above.
- **New:** an ABRT button, shown only when the craft has abort actions, red while the group is on; a click aborts.
- **New, an addition to the original** (owner to confirm): a row of numbered chips 1-0 under the hold column, shown only for custom groups that have an assigned action; lit = group on; the tooltip lists the first actions; a click triggers it. The keys work without them.
- `FlightHudSnapshot` gains the 17 group states and a "has actions" mask; `BrakesOn`, `GearDown`, `LightsOn` stay.

### 6. Flight part window

- Keeps its action buttons (they run an action directly, as now). Gains one read-only "Groups: Light, Custom 02" line per assigned action; there is **no assigning in flight**, as in the original. Engines get shutdown and toggle buttons. The window's action list comes from the same catalogue, so the editor and flight cannot disagree about what an action is.

### 7. Persistence

- **`.craft`:** on write, for each part emit, inside the matching `MODULE` (creating a minimal one with `name` and an `ACTIONS` child where the writer has none), one action node per assigned or default action with `actionGroup = <flags>`; actions the editor does not offer are written back exactly as read. On read, `CraftActionGroups.Read(craft)` (the pattern of `CraftDeployStates.Read*`) fills the draft and the launch.
- **`.sfs`:** the vessel's group state as the original's `ACTIONGROUPS` node (17 lines, `<bool>, <time>`); the vessel's assignments as one `PERIAPSIS_ACTION_GROUPS` key (compact, escaped like `DockedNamesCodec`) next to the other `PERIAPSIS_*` keys, because our `PART` nodes carry no `MODULE` subtrees. Both read in `FlightVesselSnapshot` and go through split, merge, rename and `KeepForParts`; merging two vessels on docking keeps the primary's states and unions the assignments. Reading a stock `ACTIONGROUPS` node restores RCS and SAS state too (RCS off in 910 of 938 vessels): the original's behaviour, applied to a loaded save only, not to a fresh launch (Risks).

## File Changes Summary

See the task doc's block table. In short: new `sim/Craft/ActionGroup*.cs` and `ActionCatalogue.cs` (flags, assignment, catalogue, defaults, codec); edits to `EditorAssemblyDraft*` (entry field, loader, writer), `PartActions.cs` and the session (trigger, engine shutdown, brake per wheel), `World.cs` and `FlightVesselSnapshot.cs` (state and assignments), `InputActionCatalog.cs`, `FlightInput.cs`, `Hud.cs`, `FlightReadouts.cs`, `FlightHudSnapshot.cs`, the editor top bar and a new `EditorActionGroupsPanel`, `PartWindowModel`, a `-harness actiongroups` scenario, tests.

## Implementation Order

1. Model, text form, defaults, catalogue and the `.craft` codec with tests (corpus round trip first; no sim change yet).
2. Draft integration: placement defaults, symmetry fan-out, loader and writer.
3. Session: group state, trigger, engine shutdown and toggle, brake per wheel, SAS and RCS reading; `.sfs` state and assignments with the World plumbing.
4. Keys and `FlightInput`; move the two camera defaults; re-point G, U, B and the plan 340 buttons.
5. Editor Action Groups mode.
6. HUD (ABRT, chips) and the flight part window.
7. Harness scenario, full suite, plan 323 table and `00-project-plan.md` updates.

## Verification

**Unit (install-backed where noted; set `PERIAPSIS_KSP_INSTALL`):**

| Test | Expectation |
|---|---|
| Flag text round trip | every distinct `actionGroup` string of the 220 crafts parses and prints back identically |
| Corpus read and rewrite (install) | 220 of 220 crafts: read, write, read again, assignment sets equal; 1,407 assigned nodes found; 0 anomalies |
| Defaults (install) | `ModuleLight`, `ModuleWheelDeployment`, `ModuleWheelBrakes`, `ModuleAeroSurface` instances get Light, Gear, Brakes, Brakes when their craft has no entry (135, 121, 134, 16 in the corpus), and the craft's own value when it has one |
| Symmetry | 7,116 of 7,116 pairs agree after load; assigning on one member fills the set; removing empties it |
| Unknown actions | a craft with `ActionExtend = Custom02` (not offered) survives load and save verbatim |
| Trigger | flips state and time; assigned toggles flip once; a refusal is returned once; an empty group flips only the state |
| `.sfs` | `ACTIONGROUPS` round trip, empty node tolerated (259 in the corpus), stock `VESSEL` state read, split and merge keep entries |
| Keys | `FlightKeyConflicts286Tests` with the new ids and the moved defaults; `OriginalDefaultKeys323Tests` extended with the 11 new install rows |

**Harness `-harness actiongroups`** (with `-saves <temp> -content-settings <temp>`, never the owner's saves): a stock craft with gear, lights and brakes (G, U, B as plan 340 left them); a craft assigning two panels to Custom 01 and an engine pair to Abort (key 1 extends both, Backspace shuts and activates as assigned, chips and ABRT light); editor: assign a part action to Custom 03 by clicking, the counterparts show it, save, reload, launch, key 3 runs it. Screenshots `actiongroups-*.png`. Run once at completion.

**Regression:** plan 340 `-harness switches`, plan 327 SAS and RCS, plan 125 airbrake, staging scenarios, editor staging and symmetry harnesses, `dotnet test Periapsis.sln`.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The original's rule for a toggle action when the part was changed by hand ([P]) | Medium | Toggle actions flip the part; the group latch never gates. The choice lives in the trigger function alone; the owner can check one reading in the shipped game |
| `.craft` MODULE blocks written for a part that has none today (name plus `ACTIONS` only) | Medium | Module matched by ordinal and name; round-trip tests on 220 crafts; loading our files in the original is not a goal of this plan |
| `.sfs` plumbing (split, merge, rename, `KeepForParts`) is large and easy to miss | High | Same checklist as `LightStates` and `DeployStates`: grep every use, add the field beside them, one test per path |
| RCS off on a loaded save versus RCS on at fresh spawn | Low | Fresh launch keeps today's default; only a saved state is restored |
| Per-wheel braking needs wheel code to take a per-wheel flag | Medium | Fall back to Brakes-group-only braking and record it in known-bugs; defaults are unaffected |
| Digit keys and Backspace change two camera defaults | Low | Moved to Delete and End, conflict test, plan 323 table updated; rebinding works as before |
| Action Groups mode hides tools other harnesses click | Medium | Separate mode state; the default is Parts; harnesses start in Parts |
| Chips and ABRT are additions to the original's HUD | Low | Hidden when nothing is assigned; the owner may drop them without touching the model |
| Actions the sim cannot run are not offered | Low | Kept verbatim; the list grows through the catalogue in later plans |

## Open questions for the owner

1. List `Stage` in the editor? (Proposed: no.) Keep RCS and SAS in the list although no stock craft uses them?
2. A way to assign one counterpart alone? (Proposed: no; the data model allows it.)
3. Keep the numbered chips and the ABRT button in the HUD?
4. Move the two camera keys to Delete and End?
5. Per-wheel braking in this plan, or only the Brakes group (proposed: try per-wheel, fall back)?

## Future enhancements

1. Control-surface deploy actions and the other corpus actions the sim does not run yet.
2. Assigning groups from a flight part window (the original has none).


## Owner decisions (2026-10-19, answering the open questions)

1. **Stage is not listed** in the editor's group list (staging stays on Space; the corpus never assigns it). RCS and SAS stay listed.
2. **Symmetry counterparts are always assigned together** (no single-counterpart assignment).
3. **No HUD group chips and no Abort button in flight** (the original shows none; clutter). Groups work by their keys and the part windows only. Section 5's chips and ABRT are dropped; the BRK, GEAR, LGT, SAS and RCS buttons stay and their clicks press the groups. The flight part window shows the groups read-only.
4. **The original's stock controls are kept:** 1 to 9 and 0 are Custom 01 to 10 and Backspace is Abort (`Qwerty.cfg`). The two camera actions that used 0 and Backspace moved: `camera.clear_focus` to **Delete** and `camera.focus_primary_craft` to **End** (the original has no counterpart for either; the conflict test and the plan 323 table are updated).
5. **Brakes:** the Brakes group triggers every assigned brake together, as the original does; no per-wheel braking work beyond what exists (the brake input is vessel-wide, see Outcome).

## Outcome

### What was built

- **Model** (`sim/Craft`): `ActionGroupFlags` and `ActionGroups` (the 17 names, text form joined by a comma and a space in enum order, tolerant parse, labels, the editor's list without Stage), `ActionKey` (module name, position among the part's modules of that name, action name) and `ActionAssignments` (immutable overrides over the defaults, text form for saves), `ActionCatalogue` (the actions a part offers from its modules and their default groups, with the `defaultActionGroup` key; the task doc's separate defaults file lives here), `CraftActionGroups` (read a part's `MODULE`/`ACTIONS` nodes, write them inside the matching module, padding with name-only modules where a key's ordinal needs it), `ActionGroupStates` (17 on/off flags with times, the `ACTIONGROUPS` node), `EditorActionGroups` (an entry's actions, add and remove, a group's contents with one row per symmetry set).
- **Draft**: assignments are a field of `PartLaunchSettings` (`Actions`), so undo, copy with the part and the writer follow for free; `EditorAssemblyDraft.SetActionAssignments(entry, actions, wholeSet)` (the editor always passes the whole set; the craft loader sets per entry so a craft whose counterparts differ keeps the difference). Unoffered actions of a loaded craft are kept in the same overrides and written back as read.
- **Flight** (`DemoFreePlaySession.ActionGroups.cs`): `TriggerActionGroup` is the one trigger (keys, buttons); `ActionGroupState`, `ActionGroupEntries`, `PartGroupLines`; the engine shutdown already existed (plan 370) and Toggle picks whichever of activate or shutdown the part offers. `NoteStageFired` flips Stage with each stage press. SAS and RCS are the assist and thruster switches themselves; Brakes is `BrakesApplied`; Gear and Light read the parts (plan 340); the rest are latches on the vessel record.
- **World and saves**: `WorldVessel.ActionAssignmentsByPart` (`PERIAPSIS_ACTION_GROUPS`, escaped like the docked names) and `ActionGroups` (the original's `ACTIONGROUPS` node), carried through snapshot load, split (both pieces), merge on docking (host's states, union of assignments with the target's ids renamed) and `KeepForParts`. A save syncs the live switches first (`PrepareWorldForSave`); a resumed save restores SAS, RCS and the brake latch from its node (`FlightResume`), a fresh launch keeps today's defaults.
- **Keys**: `flight.action_group_01` to `_10` (Digit1 to Digit9, Digit0) and `flight.abort` (Backspace) are in `InputActionCatalog`; G, U, R, T, B and the buttons go through the same trigger (B stays held-or-latched).
- **Editor** (Godot): a **Groups** button in the top bar switches to Action Groups mode (Parts is the default); the catalogue, tool strip, symmetry bar and staging column hide, `EditorActionGroupsPanel` shows the 16 groups with counts, the clicked part's actions (Add to or Remove from the selected group) and the selected group's contents (one row per symmetry set and action, an x, a hover that lights the parts); a click on the craft picks a part that has an action (`EditorPlacementController.ActionGroupsMode`), hover lights it and its set, the outline marks the picked set.
- **Flight part window**: one "Groups" line per assigned action. No assigning in flight.

- **Cabin lights (plan 373, rebased in):** the cockpit, pod, cabin and docking-port lights are a `ModuleColorChanger` on the emissive colour with `defaultActionGroup = Light` (`ColorChangerSpec`). The catalogue offers its `ToggleAction` as a light action in the Light group by default (the 127 assigned `ModuleColorChanger.ToggleAction` nodes of the corpus), so U and the Lights button still switch them, together with the lamps, through the one trigger.

### Rules the files do not show ([P]), all in `TriggerActionGroup`

1. A toggle action flips its part by its own state, except Gear and Light, which switch together to one target (any leg up: lower all, else raise all; any light on: all off, else all on): the rule plan 340 settled for G and U. The group latch never gates.
2. A group with nothing in it flips its state and records the time; Gear and Light say "no landing legs" or "no lights" and leave the state alone; Abort says "no abort actions assigned" once.
3. Engine, parachute, panel and similar actions run only where the part can do it now and are skipped quietly otherwise; refusals that exist (a leg carrying load, no charge for a light) are collected into one message per press.
4. Decouplers and undocks run after every other action of the group (they split the craft: an escape tower shuts its engine, then lets go).
5. Wheel and air brake actions follow the vessel-wide brake input: in the Brakes group nothing more is done (B and the button already brake); in another group the press latches the brake with the group (no per-wheel braking, owner decision 5; a wheel moved off Brakes is stored and shown but still brakes with B).

### Corrections to the plan's numbers

- The census of the install's 220 crafts counts the action nodes by `MODULE`: 24,855 nodes carry an `actionGroup` (the plan's 50,964 counted part-level `ACTIONS` nodes too), **1,407 assigned** as the plan said. The default rows measure **290** `ModuleLight` toggles, **234** `ModuleWheelDeployment` toggles, **297** `ModuleWheelBrakes` actions and **16** `ModuleAeroSurface` actions, all assigned (the plan's 135, 121, 134, 16 were counted another way). `defaultActionGroup = Light` is on 30 part configs but on their `ModuleColorChanger` (the light's glow), not on `ModuleLight`; that action is not offered and is kept verbatim.
- Symmetry: 14,232 directed `sym` pairs (**7,116 pairs**) in the 220 crafts, 0 differ.

### Verification

- Tests (`ActionGroups375Tests`, `ActionGroupsDraft375Tests`, `ActionGroupFlight375Tests`, `ActionGroupDock375Tests`, `OriginalDefaultKeys323Tests`): flag text round trip on all 21 distinct corpus values; **220 of 220 crafts read, write (through the module writer), read again with equal assignments; 1,407 assigned nodes; 0 unknown tokens; 9,474 parts, 533 with overrides beyond the defaults**; 14,232 of 14,232 directed symmetric pairs agree; through the editor draft **147 of 220 crafts load** (the other 73 name parts missing from the catalogue) and **147 of 147 load, write, load again with equal assignments** (90 with assignments beyond the defaults); assign and remove across a whole symmetry set on 39 stock crafts; a new light writes `actionGroup = Light` and a removed default stays removed through a save; the flight trigger (lamps, legs, a panel, abort with an engine and a decoupler, engine toggle, an empty group, save round trip, split, dock, resume restoring SAS, RCS and brakes); the 11 new install key rows against `Qwerty.cfg`.
- Harness `editor-actiongroups` (temp saves and settings, low quality): passes. Editor: the Groups button swaps the panels, 16 groups and no Stage, a real click on the engine picks it, Add puts activate in Custom 01 and shutdown in Abort, an x takes it out and Add puts it back, the three decouplers (picked directly: their boosters hide them from a click) go to Custom 03 with one assignment ("Decouple x3"), save writes `actionGroup = Custom03` three times, load back gives the same contents, Parts mode returns. Flight after Launch: key 3 releases the three boosters (4 vessels), key 1 starts the engine, Backspace shuts it down, the engine's window lists "Custom 01" and "Abort", no chip or abort button is drawn, keys 3 and Backspace resolve to the group keys and Delete and End to the camera. Pictures `actiongroups-*.png` (run folders, not committed).
- Regression: `-harness switches` (G, U, B and their buttons as plan 340 left them), `-harness input` (T, R, SAS and RCS buttons), `-harness editor-staging` pass; `dotnet test Periapsis.sln` and the builds are in the merge report.

### Not done / open

- Per-wheel braking (decision 5): a `BrakeAction` taken out of Brakes still brakes with B (listed in `known-bugs.md`).
- Control-surface deploy, KerbNet, transmission, `MakeReferenceToggle` and the other corpus actions the sim does not run are not offered and are kept verbatim; the list grows through `ActionCatalogue`.
- Craft files we write carry `ACTIONS` blocks in modules we created (name plus `ACTIONS`), which the original may not accept; loading our files in the original is not a goal.
- Unity is frozen: nothing under `unity/` was touched.

### Owner follow-ups (same day)

- **B tap and hold:** a press of B shorter than 0.3 s (wall clock, `FlightInput.BrakeCommand`) toggles the latched Brakes group (the BRK button state); a longer press brakes while down and returns to the latched state on release. B on EVA is the board key and is not read in craft control. Checked in `-harness switches` (tap on, tap off, hold, release).
- **Wheel steering on A/D in the plane layout:** `FlightControls.WheelSteer` carries the A/D axis (zero in the rocket layout); the wheels steer from yaw plus it. `-harness switches` (Aeris 4A on the runway): holding D rolls right and turns the nose wheel right (0.52 rad).
- `InputActionCatalogTests` pinned count 84 to 95.
