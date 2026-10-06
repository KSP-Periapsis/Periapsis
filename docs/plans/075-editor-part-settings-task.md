# 075 task — editor part launch settings

Read `docs/plans/075-editor-part-settings.md` first for the full context. Branch: `075-editor-part-settings`.

**Rules**
- Stop before committing. Block A has its own gate: stop after it and report the measured keys.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. MCP `RunCommand` cannot see `Periapsis.Sim`
  types, so measurements go through harness methods. Do not hand in-Editor checks back to the user.
- No trademarks in code, comments, docs or UI text (docs/06). Byte-matched literals (module names, cfg keys)
  appear only as code literals.
- Specs from the bytes (docs/04, docs/05): denominators, confidence labels, negative results recorded. The
  census takes the corpus path as an argument; never hardcode it. Stay inside this repository.
- UI style lives in the kit (`Ui/UiKit`, `UiTheme`): build the window from kit widgets only.
- Every tuning constant is public, grouped, and doc-commented `[H]` / "our choice".

**Read before starting**
- `sim/Craft/EditorAssemblyDraft.cs` (entry record, symmetry groups, `GetGroupMembers`, pick-up/restore).
- `sim/Craft/EditorAssemblyDraftCraftWriter.cs`, `sim/Craft/EditorAssemblyDraftCraftLoader.cs` and their tests.
- `sim/Craft/CraftResourceBuilder.cs` (`ResourcesForInstance`), `sim/Craft/CraftDeployStates.cs`.
- `sim/Craft/EditorStageAnalysis.cs` (`BuildSyntheticInventory`).
- `sim/Presentation/PartActions.cs` (thrust limit, deploy actions, `DeployStateOf`), `sim/Save/FlightSave.cs`
  (thrust limits and deploy states in saves).
- `unity/Assets/Periapsis/Scripts/Parts/PartActionWindows.cs` (flight window layout and thrust row),
  `Ui/UiKit.cs`.
- `unity/Assets/Periapsis/Scripts/VesselEditor/PlacementController.cs` (right-press slop, drop, `FindInstanceIndex`),
  `EditorPreviewRenderer.cs`, `EditorStagingUI.cs`.
- `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs` (plan 074).
- `docs/analysis-tools/` for census style.

## Block A — census — gate

- [x] Tool over every stock `.craft` (corpus path argument): for each `MODULE` named
      `ModuleDeployableSolarPanel`, `ModuleDeployableAntenna`, `ModuleDeployableRadiator`, `ModuleEngines`,
      `ModuleEnginesFX`, list every key with value distribution and counts. For instance `RESOURCE` nodes,
      list the keys, and count parts whose `amount` < `maxAmount`.
- [x] Record the results in `docs/` with labels and denominators (follow docs/README for placement).
- [x] **Stop and report** the keys to be written and read.

## Block B — draft and craft round-trip (sim)

- [x] `PartLaunchSettings`: deploy choice (unset / extended / retracted), per-resource amounts (by resource
      name; unset = full), thrust limit (unset = 1.0). Immutable; equality by value.
- [x] `EditorAssemblyDraftEntry` carries optional settings. A draft operation sets a part's settings and every
      current symmetry-group member's. Pick-up/cancel and symmetry placement keep settings.
- [x] Writer emits the Block A keys only for set fields, in stock order. Plan 074's wheel block now follows the
      deploy setting (unset → legs retracted, gear extended).
- [x] Loader reads the same keys back into settings, including from stock craft.
- [x] Tests: round-trip of each setting kind; stock-style craft keeps amounts and states through load/save;
      unset writes nothing new; symmetry-wide set.

## Block C — launch and editor analysis (sim)

- [x] `CraftDeployStates` covers panels, antennas and radiators with the measured keys; unset defaults stay.
- [x] Launch seeds deploy states for all families and thrust limits from the craft into the existing stores.
- [x] `EditorStageAnalysis` uses each entry's fills (default full) and thrust limits.
- [x] Tests: launch from a craft with each setting; editor dV/TWR with a 50% tank and a 60% engine against a
      hand calculation. (`PartLaunchSettingsLaunchTests`, review 2026-10-06.)

## Block D — Unity

- [x] `EditorPartWindow`: kit-built, pinnable like the flight windows. Sections only when the part has them:
      deploy toggle, resource rows (bar + 0/25/50/75/100% + ±5%), engine thrust row, symmetry note. Writes
      through the draft operation, and the staging/dV UI refreshes.
- [x] `PlacementController`: a still right-click (existing slop) with nothing in hand, on a placed part, not
      over UI, opens the window. Right-drag still orbits; a still right-click with a part in hand still drops it.
- [x] `EditorPreviewRenderer`: deploy presenter on deployable preview parts, posed instantly from the setting.
      (Review 2026-10-06; also replaces the model's stored pose with the launch default when unset.)
- [x] Harness: editor methods to open a part's window by entry, set settings, and read back the draft settings
      and the dV readout.
- [x] Live: legs/panel/tank/engine windows (screenshots); set → dV changes → save → reload → launch → flight
      shows the same states, fills and thrust limit; preview pose. Camera orbit and drop-in-hand: code path
      unchanged, not driven live (no mouse injection in the harness).

## Review 2026-10-06 (`/review-plan 075`)

Live run on a harness-built craft (`EditorBuildTestCraft`: pod, FL-T400, LV-T30 `_v2`, 2× legs, 2× OX-4L):
- Defaults: dV 1800 m/s, TWR 5.47. Tank 90/180 LF + 110/220 Ox, engine 60%, legs and panels extended →
  readout 1031 m/s, TWR 4.22. Symmetry: setting one member set both (and all 4 xenon tanks on Viewmatic).
- Saved file holds only the measured keys; reload restores all settings; launch → flight reads legs and panels
  `Extended:1.00`, tank 90/180 and 110/220, thrust limit 0.6, flight dV 1032 m/s.
- Right-click via the placement controller's raycast (`EditorRightClickPart`) resolves pod/tank/engine/leg.
- Stock Viewmatic loads with its 10 `deployState = EXTENDED` blocks read back as Extended.

Bugs found and fixed:
1. Harness did not compile (`DeployChoice` is nested in `PartLaunchSettings`; missing `System.` on
   `StringComparison`; `EditorFacility` lives in `Periapsis.Data.Scene`).
2. dV/TWR readout did not refresh on a settings change: `EditorStagingUI` signature only covered stages.
3. Pick-up and re-place (and symmetry copies of it) dropped settings: re-placing creates new entries.
4. Window titles showed raw `#autoLOC_…` keys; now resolved like the part catalogue.
5. Resource row's 7 buttons wrapped their labels; now two rows.
6. Radiators got no deploy toggle, and static panels (no `animationName`) got a launch deploy state; one
   shared test `CraftDeployStates.DeployableModuleName` now serves writer, launch and window.
7. Clicking the lit deploy button reset to "unset" and lit neither; buttons now always show the effective
   state (explicit choice, else the part's default) and set it explicitly.
8. `PartLaunchSettings` compared fill dictionaries by reference despite "equality by value".

Deferred to known-bugs: most stock VAB craft do not load into the editor; old `scale = 0.1` parts mate off-node.

**Gate 075:** suite green, live checks reported with screenshots, `known-bugs.md` updated with anything
deferred, plan status updated with outcomes.

Owner changes after review (2026-10-06):
- Resource fills and thrust limit are now sliders (`UiKit.Slider`, new kit widget): notches and snapping every
  5%, 1% while Shift is held. Live: LF slider set to 0.42 → snapped 40% → 72/180; thrust 0.58 → 60%. Shift
  fine-step not driven live (no keyboard injection in the harness).
- Deploy is one toggle button showing the effective state (replaces the Extended/Retracted pair, so fix 7's
  two-button wording above is superseded).
- A right-click on a part closes every other unpinned editor part window, as in flight. Live: right-click tank
  then engine → only the engine window open.
- One part window for editor and flight: `Ui/PartWindowView` draws a `PartWindowModel` (deploy toggle,
  resources, thrust slider, info lines, crew, actions, note) and updates it in place. `EditorPartWindow` builds
  the model from the draft (editable sliders, writes `SetLaunchSettings`); `PartActionWindows` builds it from
  the session (read-only resource bars; the deploy/retract/gear actions drive the toggle; thrust slider runs
  `ActionThrustLimit`). Live: editor sliders → 90/180, 110/220, 60%, legs extended, dV 1031; same craft in
  flight shows the same layout, thrust slider 0.73 → limit 0.75, leg toggle → "Retracting 67%".
  Harness: `SetPartWindowSlider(windowKey, sliderName, value)`.
