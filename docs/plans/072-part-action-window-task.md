# 072 task — part action window

Read `docs/plans/072-part-action-window.md` first for the full context. Three sub-plans, each on its own
branch with its own gate: **072a → 072b → 072c**. Do not start one before the previous is accepted.

**Rules**
- Stop before committing.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP; MCP `RunCommand` cannot see `Periapsis.Sim`
  types, so measurements go through harness methods. Do not hand in-Editor checks back to the user.
- No trademarks in code, comments or UI text (docs/06). Save keys are our own `PERIAPSIS_*` literals.
- Stay inside this repository. Never read `unity-merged/`, `decompiled/`, `RECONSTRUCTION-NOTES.md`.
- Every tuning constant is public, grouped, doc-commented `[H]` / "our choice".
- Commands return null on success or an error string, like `GoEva`.

**Read before starting**
- `sim/Presentation/DemoFreePlaySession.cs`: `PrimaryVesselIndex`, `SetControls`, the staging block
  (`Staging.ActivateStage`, `World.SetActivatedPartIds`, engine activation by `part.Stage`), thrust and fuel
  flow accounting, solar generation (`ElectricalSystem.BuildSolarGenerators`), wheel/leg contact.
- `sim/Presentation/DemoFreePlaySession.Eva.cs` (`GoEva`), `DemoFreePlaySession.Crew.cs`,
  `DemoFreePlaySession.Thermal.cs`.
- `sim/World/World.cs`: `WorldVessel`, `SetLaunchSite` (pattern for new per-vessel fields), `Undock`,
  `Decouple`, `DecouplerSplit`, `BuildVesselNode`, `FromFlightSave`.
- `sim/Save/FlightSave.cs`, `FlightVesselSnapshot.cs`; `sim/Resources/ResourceTank.cs`, `ResourceInventory.cs`;
  `sim/Craft/ParachuteState.cs`.
- `data/Parts/SolarPanelData.cs`, `WheelPartData.cs`, `EnginePartData.cs`; `data/Settings/InputActionCatalog.cs`.
- `unity/Assets/Periapsis/Scripts/PartVesselRenderer.cs`, `Crew/CrewPanel.cs`, `InputBindings.cs`,
  `PeriapsisHarness.cs`, the flight camera script.

## 072a — picking and read-only window

### Block A1 — info snapshot (sim)
- [x] `PartInfoSnapshot`: display name, part name, owned tanks (resource, amount, max), temperature and limit,
      crew names, engine figures (max thrust, current thrust, limit, active), parachute phase, flags for
      decoupler / docking port / deployable, and an (initially empty) action list.
- [x] Session query by (vessel index, part instance id); null for an unknown part.
- [x] Tests: tank ownership filter; sums equal vessel totals; unknown id → null; non-controlled vessel readable.

### Block A2 — picking (Unity)
- [x] `PartPickMarker` on every rendered part GameObject, kept correct across layout rebuilds.
- [x] Box colliders from render bounds on a dedicated pick layer; raycast tests only that layer.
- [x] Click vs drag threshold (time and pixels); right-drag still orbits the camera.
- [x] Harness: pick at a part's projected screen point returns its (vessel, part id).

### Block A3 — windows (Unity)
- [x] IMGUI windows beside the click, follow the part, draggable, × / part gone closes (Escape stays the pause menu's); a pin button keeps a window open, a click elsewhere closes unpinned ones, cap 4,
      second click on the same part toggles. Data refresh 5 Hz.
- [x] Sections: resources with bars, temperature, crew, engine, parachute.
- [x] Live: windows on pod, tank and engine of the test craft; tank numbers match the HUD.

**Gate 072a:** suite green, live checks measured and reported.

## 072b — actions

### Block B1 — shared per-part activation (sim) — do first
- [x] Refactor staging so a whole stage and a single part use the same per-part activation path. No
      behaviour change: existing staging tests unchanged and green before anything else in 072b.
- [x] "Activate this part": activates one part, `CurrentStage` unchanged.

### Block B2 — remaining actions (sim)
- [x] Action list populated with ids, labels, enabled + reason; commands only on the controlled vessel.
- [x] Decouple here / undock here via `World.Decouple` / `Undock`, same result as staging that part.
- [x] Go outside per crew member via `GoEva`.
- [x] Parachute deploy (arm now) and cut.
- [x] Thrust limit per engine part on `WorldVessel`; applied to thrust and fuel flow; saved as
      `PERIAPSIS_THRUST_LIMITS`, loaded back.
- [x] Tests for each, including 50 % and 0 % limit and save/load.

### Block B3 — UI (Unity)
- [x] Buttons for actions (disabled with reason in label), slider for thrust limit.
- [x] Harness: run an action by id on a picked part; read thrust/acceleration.
- [x] Live: 50 % limit halves acceleration on the pad; undock-here and EVA from the window work.
      Measured 2026-10-05 (stock lander, 4 engines): 240 kN / 15.05 m/s² → 120 kN / 7.53 m/s² at 50 %; one
      engine at 0 % → 90 kN. Window buttons (`ClickPartWindowButton`): 50 % / −5 % / 100 % → 0.50 / 0.45 / 1.00;
      Go EVA from the pod window → 2 vessels; `DockLonePortAt` + Undock here from the port window → 46 parts
      back to 45 + 1. Staging (6 presses) splits booster pairs in one split each.

**Gate 072b:** suite green, staging/docking/EVA harness scenarios unchanged, live checks reported.

## 072c — deployables

### Block C1 — state (sim)
- [x] `DeployState` (retracted / extending / extended / retracting) with a public transition time.
- [x] Per-part states on `WorldVessel`, saved as `PERIAPSIS_DEPLOY_STATES`.
- [x] Defaults at launch: deployable panels retracted, legs extended.
- [x] Panels generate only when extended; legs contact only when extended. Fixed panels unchanged.
- [x] Deploy / retract actions; gear toggle command for all legs.
- [x] Tests: generation gating, contact gating, transition timing, save/load, existing landing tests green.

### Block C2 — UI and key (Unity)
- [x] Buttons in the window; state shown as text (no pose animation — do not guess transforms).
- [x] `flight.gear` (default G) in the catalog, wired through the same command.
- [~] Live: lander with legs retracted then extended before touchdown; panel retracted shows 0 charge rate.
      Measured 2026-10-05 on the pad, not in a descent: legs carry 155.7 of 156.5 kN, 0 N retracted, ~147 kN
      again once re-extended (after the pad-deck "roof" fix). Panels: 0.0000 EC/s retracted, >0 extended, but
      the magnitude is ~0.0001 EC/s from the plan 040 body +Y normal (known-bugs). Descent: legs retracted,
      dropped from 20 m, extended at once: first touch at CoM 3.73 m above contact (leg height; the hull
      alone rests at 1.63 m), but at 15.5 m/s, over the 12 m/s leg tolerance, so it crashed. A soft
      powered touchdown is not yet measured: throttle set through the harness barely slowed the drop.

**Review 2026-10-05 (072b/c), fixed:** G key never reached ToggleGear (empty part id refused first);
"Undock here" ran the decoupler path and always failed; dock merge dropped the captured craft's part tree, so
there was no joint to undock (it now parents the captured port under the host port); leg actions defaulted a
fresh leg to Retracted; deploy transitions only advanced in powered physics (stuck "Extending" in orbit);
splits and docking dropped thrust limits and deploy states; staging split decouplers one at a time instead
of in one split; kind checks on deploy/chute/EVA actions; engine current-thrust shares ignored limits; window
rebuilt buttons mid-click (refresh paused while the button is held); pad deck treated as a roof after the
legacy hold, so re-extended legs never took the load back. Session tests: `PartActionSessionTests` (13).

**Gate 072c:** suite green, live checks reported, `known-bugs.md` updated with anything deferred, plan
status updated with outcomes.
