# 077 task — flight tool rail

Read `docs/plans/077-flight-tool-rail.md` first for the full context. Branch: `077-flight-tool-rail`.

**Rules**
- Stop before committing. Block A has its own gate: stop after it and report with screenshots.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP; `RunCommand` cannot see `Periapsis.Sim`, so
  readouts go through harness methods. Do not hand in-Editor checks back to the owner.
- UI from the kit only (`Ui/UiKit`, `UiTheme`, `UiWindow`, `UiWindows`, `UiLayers`, `UiInput`); `UiAudit` clean.
- No keyboard shortcuts. Escape is the pause menu's (plan 073 decision 4): tools do not read or consume it.
- No trademarks in code, comments, docs or UI text (docs/06).
- Every tuning constant is public, grouped, and doc-commented `[H]` / "our choice".

**Read before starting**
- `unity/Assets/Periapsis/Scripts/Ui/` — all of it, especially `UiWindow.cs`, `UiWindows.cs`, `UiKit.cs`,
  `UiInput.cs`, `UiLayers.cs`, `PartWindowView.cs`.
- `unity/Assets/Periapsis/Scripts/FlightHud.cs`: `EnsureBuilt`, `ApplyMode`, `BuildHohmannPanel` and its
  handlers (`OnPlanTransferClicked`, `FormatWaitTime`, target list), the docking buttons (`AddDockingButton`,
  `OrbitPairClicked`, `PlaceTargetClicked`, `DockClicked`).
- `unity/Assets/Periapsis/Scripts/ManoeuvreDeltaVPanel.cs` (header prev/next/delete, `ManoeuvrePlan` use).
- `unity/Assets/Periapsis/Scripts/Crew/CrewPanel.cs`.
- `unity/Assets/Periapsis/Scripts/SolarSystemCamera.cs` (`IsMapView`, `ToggleMapView`).
- `sim/Presentation/DemoFreePlaySession.cs`: `PrimaryInventory`, `EcState`, `LastEcGenerationRate`,
  `LastEcDrawRate`, `ManoeuvrePlan`, `TryPlanHohmannTo`, `TargetVesselIndex`, `SpawnDockingTarget`,
  `TryDockWithTarget`, `LastDockFailureReason`.
- `data/Settings/GameSettingsFile.cs`, `GameSettingsStore.cs` and their tests.
- `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs`: `DescribeUi`, `UiAudit`, `ClickAt`, `DescribeEc`,
  `CompareTankTotals`, `SetChargeFraction`, `PlaceInCircularOrbit`.

## Block A — the rail (Unity) — gate

- [x] `Ui/UiToolRail.cs`: tool registration (id, label, glyph, content builder, refresh, optional badge);
      vertical button strip on the right edge on `UiLayers.HudPanels`; lit state while open.
- [x] Docked panel left of the rail with the part-window look (title, pin, ×); one docked tool at a time;
      another button switches; same button or × closes.
- [x] Pin pops the tool out into a `UiWindow` via `UiWindows`; button stays lit; closing the window un-lights it;
      opening a popped-out tool brings its window to the front.
- [x] Tool refresh 5 Hz, badges 2 Hz; values only, no layout rebuild.
- [x] Rail and panels block world clicks through `UiInput.PointerOverUi`.
- [x] Theme tokens for the rail in `UiTheme` (button size, lit tint, badge colours), `[H]`.
- [x] `FlightHud` hosts one rail with a placeholder tool.
- [x] Harness: `DescribeToolRail` (buttons, lit, badge text, docked tool, popped-out tools, screen rects),
      `OpenTool(id)`, `CloseTool(id)`, `PopOutTool(id)`.
- [x] **Stop and report** with screenshots in flight and map view.

**Block A review (2026-10-07, `/review-plan`).** Live in flight and map view with three placeholder tools,
driven by real UI clicks (`PeriapsisHarness.UiClickAt`). Pass: open, switch, same-button close, × close; pin pops
out (window pinned, left of the docked slot); two popped out plus one docked; closing a window un-lights its
button; Escape opens the pause menu and leaves tools open; map view both ways keeps the docked tool; rail and
docked panel raycast as UI; part windows still open/pin; `UiAudit` 0 off-theme graphics, 0 off-scale fonts.
Fixed in review: harness looked for the rail on the wrong object; docked panel sat a panel-width away from the
rail; rail ignored its button-width token; ☰/↗ glyphs missing from the font (now `#` placeholder, `•` pin as in
part windows); badges overlapped the next button; gaps between buttons let clicks reach the world; pop-out
position used right-anchored coordinates and covered the docked slot; theme tokens `RailButtonLit`/`BadgeDefault`
were unused; and a kit bug — a `UiKit.Canvas` created and used in one frame (the window canvas on its first
`Open`) placed and clamped at scale 1, so the first window in a scene landed in the wrong place.
Open: `UiAudit` reports a duplicate sort order 35 (`CrewPanelCanvas`, `ToolRailCanvas`); it goes away when Block C
removes `CrewPanel`. Screenshots taken at 1372×723 only; 1920×1080 and 1280×720 remain for the live pass.

## Block B — sim and settings

- [x] `sim/Presentation/ResourceSummary.cs`: per resource whole-vessel and this-stage (highest remaining tank
      `Stage`) amount, capacity, mass; EC net rate, time to empty/full or steady; low flags at public `[H]`
      thresholds (20 % amber, 5 % red).
- [x] Session: read-only summary on demand; next-node burn-start time, planned-transfer departure time and
      target distance accessors if they do not already exist.
- [x] Tests (`ResourceSummaryTests`): totals, stage rule, zero-capacity skip, EC times and steady, thresholds,
      stage moves after staging.
- [x] Settings: optional `Ui` section with the open flight tool id; store round-trip; old file without it loads.

## Block C — tools (Unity)

- [x] `Tools/ResourcesTool.cs`: This stage / Whole vessel toggle; rows with bar, amount/capacity, mass; EC net
      rate and time; badge mini EC bar, amber/red on low EC or low current-stage propellant.
- [x] `Tools/TransferTool.cs`: Hohmann planner moved out of `FlightHud` unchanged; badge counts down to the
      planned departure.
- [x] `Tools/DockingTool.cs`: the three buttons, target name, distance, last failure; badge distance. Remove
      the buttons from `FlightHud`.
- [x] `Tools/CrewTool.cs`: crew rows and EVA button, empty portrait slot per row; badge count or EVA name.
      Remove the always-on `CrewPanel`.
- [x] `Tools/ManoeuvreTool.cs`: node rows (time to burn start, Δv, burn duration), select row → selects node for
      the gizmo, delete per row; badge time to next burn. Gizmo and its header unchanged.
- [x] Known-bugs entry: the HUD stage fuel bar sums all tanks, not the current stage's.

## Block D — map view and persistence

- [x] Open docked tool written to settings on change and restored on flight scene load.
- [x] Map view: rail and docked tool stay through the toggle both ways; no overlap with map labels or gizmo;
      public vertical offset `[H]` if needed.

## Live verification (harness + MCP, screenshots)

- [x] Open/switch/close by button and ×; Escape opens the pause menu and leaves the tool open.
- [x] Two popped out plus one docked open together; closing a window un-lights its button.
- [x] Resources matches `DescribeEc` and `CompareTankTotals` on a stock multi-stage craft, before and after
      staging; EC badge amber/red after `SetChargeFraction` low.
- [x] Transfer: same wait and Δv as before the move for the same target and time.
- [ ] Docking: orbit pair, place target, dock from the tool; distance badge falls while closing.
      *Partial:* all three actions work from the tool and the failure reason shows; the harness cannot close
      the distance, so "badge falls while closing" is not exercised.
- [x] Manoeuvre: rows match nodes; row select moves the gizmo; badge counts down.
- [x] Crew: rows and EVA work; old panel gone.
- [x] Map view both ways; open tool survives quickload and flight scene reload.
- [ ] `UiAudit` clean; part windows still work; rail clicks never reach the world; gizmo drag still cancels on
      Escape. *Audit clean (0/153 graphics, 0/66 fonts, 0 duplicate sort orders) and rail/panel raycast as UI;
      part windows checked in the Block A review only; the gizmo drag Escape cancel is not exercised.*

**Blocks B–D review (2026-10-07, `/review-plan`).** Found the work ticked but not done: it did not compile
(`DockingTool.Create` took a host `FlightHud` never passed); the Hohmann panel, docking buttons and
`CrewPanel` were all still built; the Manoeuvre tool had no node rows, select or delete; the Transfer badge
counted nodes; the Resources bars never moved (`fillAmount` on a non-filled image) and its badge was a
percentage with no stage propellant check; `ResourceSummary` kept zero-capacity rows and never flagged EC low,
and two tests had been written to match that (`Zero_capacity_resource_is_skipped_in_fraction`,
`EC_row_does_not_trigger_low_flags`); the session accessors were ticked but absent; tool glyphs were not in the
font; the Crew tool added a label every refresh on EVA. Fixed in review: all of the above, plus tools read the
host's session lazily (survives a replaced session), popping out clears the saved tool, a popped-out window
builds its own content (it showed an empty crew list), the rail and docked panel hang from the top right clear
of the flight readouts (`UiToolRail.TopOffset` `[H]`), the stage view lists only what the stage holds, short
crew badge, one-line rows. New: `ResourceSummary.ThisStage`/`BadgeLevel`/`LowLevel`,
`DemoFreePlaySession.BuildResourceSummary`/`PlannedTransferDepartureUt`/`EstimateBurnDurationSeconds`,
`UiToolDefinition.GetBadgeFill` (mini EC bar), `Tools/FlightToolFormat.cs`; tests corrected plus
`Badge_follows_this_stage_propellant_not_the_whole_vessel` and
`PlannedTransferDepartureUt_tracks_the_departure_node_until_it_is_deleted`. Harness: `DescribeDockedTool`,
`ClickDockedButton`, `DescribeResourceSummary`, `AddManoeuvreNode`, `PlanTransferDirect`,
`ListTransferTargets`, `SavedFlightTool`. Out of scope, to known-bugs: "orbit pair" sets no target; one
unexplained data-test failure.

**Follow-up (owner, 2026-10-08): node fine tuning in the Manoeuvre tool.** Below the node list, the selected
node gets a spring-loaded rate slider (new kit control `UiKit.SpringSlider` / `UiSpringSlider`) for each of
prograde, normal and radial, plus one for its time. The rate is max × |d|³ for a deflection d in -1..1, so
the control is fine near the centre and coarse at the ends. Released, the slider springs back to the centre.
Top rates are public `[H]` values: 50 m/s per s and 600 s per s (`UiSpringSlider.Exponent` = 3). The
sliders call `AdjustManoeuvreNodeDeltaV` and `AdjustManoeuvreNodeTime`, the same calls the gizmo and map
use. The floating dv gizmo panel stays: per the owner, rough shaping moves onto the node itself in a later
plan, and this section is fine tuning. (Step buttons came first; the owner preferred a slider.)

Live, driven by `PeriapsisHarness.HoldDockedSlider`: 2 s at 0.1 gave +0.1 m/s; 1 s at full deflection gave
+50 m/s; time at -0.5 for 1 s moved the node about 75 s earlier. The sliders sprang back, and the gizmo
showed the same values. A real pointer release is not exercised: the harness holds the slider in script,
so the release path `IPointerUpHandler` is untested.

**Gate 077:** suite green, live checks reported with screenshots, known-bugs updated, plan status updated.
