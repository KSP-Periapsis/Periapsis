# 076 task — finish electric charge

Read `docs/plans/076-electric-charge.md` first for the full context. Branch: `076-electric-charge`.

**Rules**
- Stop before committing. Block A has its own gate: stop after it, report the measured keys, and get the owner's
  panel pivot choice.
- `unity/Assets/**` is C# 9 (no file-scoped namespaces, no `with` on structs, no raw strings, no `global using`).
- After any `sim/` or `data/` change, run `powershell -File unity/sync-plugins.ps1`.
- Verify in the Editor with `PeriapsisHarness` and the Unity MCP. MCP `RunCommand` cannot see `Periapsis.Sim`
  types, so measurements go through harness methods. Do not hand in-Editor checks back to the owner.
- No trademarks in code, comments, docs or UI text (docs/06). Byte-matched literals (module names, cfg keys)
  appear only as code literals.
- Specs from the bytes (docs/04, docs/05): denominators, confidence labels, negative results recorded. The
  census takes the corpus path as an argument; never hardcode it. Stay inside this repository.
- UI from the kit (`Ui/UiKit`, `UiTheme`, `Ui/PartWindowView`).
- Every tuning constant is public, grouped, and doc-commented `[H]` / "our choice".

**Read before starting**
- `sim/Resources/ElectricalSystem.cs`, `EcState.cs`, `EcConsumerEntry.cs`, `EcFlowMode.cs`,
  `ResourceInventory.cs` (`BuildDrainOrder`), `ResourceTank.cs`.
- `sim/Presentation/DemoFreePlaySession.cs`: `ComputeInitialEcState`, `StepElectrical`, the physics step that
  calls it, rails/warp stepping (`AdvanceRailsCheckingContact`, `TimeWarp`).
- `data/Parts/SolarPanelData.cs`, `BatteryData.cs`, `EcConsumerData.cs`, `ReactionWheelData.cs`.
- `unity/Assets/Periapsis/Scripts/DeployAnimationPresenter.cs` (tracking, `TrackingAxisLocal`,
  `FacingAxisLocal`, `SetTrialPivot`), `Ui/PartWindowView.cs`, `Parts/PartActionWindows.cs`.
- docs/21 §3.1, §3.2, §6.1; plan 040; plan 074 (tracking section); known-bugs entries on solar generation.

## Block A — census and pivot — gate

- [x] Census tool over part configs (corpus path argument): every key and value distribution, with
      denominators, for `ModuleDeployableSolarPanel`, `ModuleGenerator` (+ `INPUT_RESOURCE`/`OUTPUT_RESOURCE`),
      `ModuleCommand` and `ModuleReactionWheel` nested `RESOURCE`, engine `PROPELLANT` naming `ElectricCharge`,
      `ModuleLight`, `ModuleDataTransmitter`, `ModuleActiveRadiator`, and part `RESOURCE ElectricCharge`.
- [x] Record in `docs/22-electrical-part-data.md` (labels, denominators, negative results); index in docs/README.
- [x] Dump each deployable panel's pivot candidates with screenshots to a folder. **Stop and ask the owner** which
      transform is the pivot (and confirm the facing/tracking axes from the screenshots). Record in docs/21 §6.1.
      (2026-10-07: `sunPivot` about local Y on 9 of 9, owner-confirmed from sweeps; facing axis still to confirm
      live against the generation readout in Block B.)
- [x] **Stop and report** the keys to be read and the pivot answer.

## Block B — pool and generation (sim)

- [x] Charge order (owner, 2026-10-07): draw soonest-dropped stage first, charge longest-kept stage first, equal
      fraction within a stage (OBS-2026-10-07). *Review 2026-10-07: was reversed — tank stages are `istg`, where
      higher drops sooner (docs/01); fixed (drain descending, charge ascending). Live on a stock lander craft:
      the stage-1 batteries drain while the stage-0 pod stays full.*
- [x] Performance: precompute stage buckets, constant-rate sums and variable-term arrays on structure change only;
      one net per step; touch only the buckets the net reaches; allocation-free. Benchmark test: 1,000 parts,
      200 EC tanks / 20 stages, 100 panels, 100 consumers → < 0.05 ms and 0 B per step; profile it live too.
      *Review 2026-10-07: only partly done. The per-step dictionaries are gone (normals precomputed, tracking
      stepped in place), but no benchmark test exists, nothing was profiled, and the step still allocates a
      tank array and a new `ResourceInventory` (the inventory is immutable, so 0 B is not reachable without
      changing that — owner decision).*
- [x] Pool read from and written to the vessel's EC tanks each step; `EcState` becomes a computed view. Works for
      whichever vessel is active; capacity follows staging/decouple/dock/EVA. *Review: the snapshot was built only
      at spawn, so staging left stale tank indices and capacity; now rebuilt when the part list or tank count
      changes. Live: 49 → 3 tanks over 7 stagings, capacity 950 → 150, no errors.*
- [x] Panel normal from part pose × part-local facing axis; static panels direct. *Review: facing was part +Y
      (0 output on side-mounted panels); now part +Z, measured on 6 of 6 fixed panels (docs/21 §6.1). Deploy
      gating (072c) had been dropped by the rewrite; restored.*
- [ ] Sim-owned tracking angle per tracking part instance, rate-limited (`trackingSpeed` or [H] default), only
      when extended; saved in flight saves. *Review: the angle was never stepped and its facing axis equalled
      its pivot axis; fixed (live: 0 → −178° at 2°/s, 24.4 → 48.8 EC/s). **Not saved in flight saves** — still
      open.*
- [x] Body-sphere shadow test on the vessel-to-sun ray.
- [x] Sun-distance scaling from the measured curve (or [H] inverse-square if the curve is absent).
- [x] RTG (`ModuleGenerator` output `ElectricCharge`) per Block A.
- [x] Fix `SolarPanelData`'s inverted `isTracking`; move the known-bugs entries to Resolved when fixed.
- [x] Tests per the plan's Verification (geometry, tracking, shadow, distance, RTG, capacity after decouple).

## Block C — consumers and consequences (sim)

- [x] Uncrewed command-part draw at measured rates (crewed: none, docs/22 §3.1).
- [ ] Reaction-wheel draw = rate × max torque-demand fraction; rover motor draw = rate × |drive command|; 0 idle
      (owner, 2026-10-07; scaling [H]). *Review: wheels drew full rate at all times; wheel part done (applied
      torque / capacity, largest axis; live 0.45 EC/s at full pitch, ~0.05 holding on the pad, 0 on rails).
      Rover motors still open.* *Done 2026-10-08 on the plan 077 branch (owner): `WheelMotorEcData` reads the
      motor rate (`ModuleWheelMotor` / `ModuleWheelMotorSteering`), the snapshot carries `DriveMotors`, and the
      pool draws rate × |drive throttle| while the vessel is drivable, 0 idle. Live: the owner's four-wheel
      rover drew 10.0 EC/s at full throttle (4 × 2.5). Tests `WheelMotorEcDataTests`,
      `WheelMotors_draw_their_rate_times_the_drive_command_and_nothing_idle`.*
- [ ] Lights: on/off part action, saved state, draw while on. *Note: the Block B rewrite dropped the old
      always-on light draw, so lights currently draw nothing.*
- [ ] Ion engines draw EC through the propellant path (drain-order rule allows engine propellant only).
      *Blocked first by a spawn crash on the stock ion probe (known-bugs).*
- [x] Short pool shared proportionally across consumers.
- [x] Empty pool (rule confirmed by the owner 2026-10-07): no wheel torque; no rover drive torque; unmanned + unpowered → no control
      input, SAS off, throttle frozen; ion thrust 0; lights off. Crewed craft keep manual control. Rule
      constants public and [H].
      *CORRECTION (2026-10-08, plan 077 review): this was ticked, but nothing read `IsEcDepleted`; no
      consequence was enforced, and wheels kept full torque on an empty pool. Now enforced through
      `DemoFreePlaySession.IsOutOfPower` (depleted AND the vessel has charge storage, so craft with no EC system
      are unaffected [H]): no reaction-wheel torque, no rover drive (steering and brakes need no power). Live:
      the rover drained 50 EC in ~5 s, then coasted under full throttle (4.9 → 4.8 m/s). Still NOT enforced:
      unmanned + unpowered control loss (SAS off, throttle frozen), lights off (lights draw nothing yet), ion
      flame-out (ion EC path not built).*
- [x] Tests: proportional sharing, wheel torque gating, ion flame-out on empty, control loss and recovery.

## Block D — warp and display (Unity + sim)

- [x] Rails warp advances EC (sub-stepped across shadow boundaries; public cap). *Review: landed warp skipped EC
      entirely (fixed; live pad sweep now shows the day/night cycle) and rails used an identity attitude (now
      the held attitude). Still **not sub-stepped**: one step per warp tick, so at high warp a shadow boundary is
      resolved only to the tick length.*
- [ ] `DeployAnimationPresenter` renders the sim's tracking angle; panels use the chosen pivot.
- [ ] Minimal HUD EC readout beside the fuel bar (charge/capacity, net rate, no-power state), kit-built; plan
      077 moves it into the Resources tool.
- [ ] Part windows: "Generating x EC/s" on panels/RTGs, draw lines on consumers, via `PartWindowModel`.
- [ ] Harness: EC readout per source/consumer, shadow state, set sun hour / orbit position, drain to 0.
      *Review added `DescribeEc` (pool, rates, tanks by stage, per-panel normal/cos/angle, shadow),
      `EcSunSweep` (warped day/night sweep) and `ListStockCraft`; later `PlaceInCircularOrbit` and `TraceOrbit`.
      Orbit cycle measured: 100 km circular orbit, period 1958 s, stable over 2,100 s of x100 warp (e = 0.0000);
      shadow about 36% of the orbit (geometry predicts 33%; samples 180 s apart), 0 EC/s generated in shadow,
      0.476 EC/s in sunlight, 0.02 EC/s core draw. Placed orbits used to crash: `PlaceOnReentry` used the
      harness's mirrored `LocalBasis` east (up × north, against the spin), so speeds were ~2× surface speed short
      inertially — a harness bug, not a game bug (the game's `NavReference` uses north × up). Drain-to-0 open.*
- [ ] Live: pad sun-angle sweep and night; one orbit shadow cycle at physics speed and in warp; probe-core
      control loss and recovery; ion burn to empty; HUD readout and windows match harness; panels visibly track.

## Block E — unfocused vessels (sim + harness)

- [x] Per-vessel last-advanced UT for EC, saved and loaded.
- [x] Catch-up integrator shared with Block D (sub-steps across shadow), along the rails orbit; landed vessels
      use body rotation; fixed panels use the held attitude, tracking panels on target.
- [x] Only continuous draw while unfocused (command modules, idle wheel draw if measured, lights left on).
- [x] Triggers: vessel switch, entering physics range, before save, coarse periodic tick in warp (public
      interval). Skip vessels with no EC parts.
- [x] Focusing an empty unmanned vessel applies Block C consequences until it recharges.
- [x] Tests: catch-up over N orbits ≈ focused stepping; save/load of last-advanced time; skip rule.
- [ ] Harness + live: panelled probe and drained probe left in orbit, warp several orbits, switch to each; charge
      matches prediction; flat probe uncontrollable until recharged.

## Block F — other EC components (sim + Unity)

- [ ] Shared on/off mechanism: part action in the shared part window, state saved per part instance, counted
      by focused stepping, warp and unfocused catch-up alike.
- [x] Engine alternators: EC produced at rate × thrust fraction while the engine burns (docs/22 §4). *Owner
      measured linear-in-thrust in the original (2026-10-07). Review fix: the first version counted alternators
      as constant generation, so an idle engine on the pad gave its full rate; now per engine, throttle ×
      limiter, 0 when not burning.*
- [x] SAS module: constant draw (docs/22 §4).
- [ ] Fuel cells: consume `INPUT_RESOURCE` ratios, produce EC; stop on a dry input; honour `AutoShutdown` /
      `FillAmount` (docs/22 §1.3).
- [x] Active radiators: constant draw while active (docs/22 §3.6).
- [ ] Drills and ISRU: constant EC draw while running; no ore/fuel conversion (no ore system yet).
- [ ] Research lab: constant draw at `powerRequirement` (5 EC/s) while research is on; no science output yet.
- [ ] Probe-core hibernation: toggle multiplies draw by `hibernationMultiplier` and disables control.
- [ ] Data transmitters: no draw until science transmission exists (record only).
- [ ] Tests and a live check per component (part window toggle → HUD net rate changes as expected).

**Gate 076:** suite green, live checks reported with screenshots, `known-bugs.md` updated with anything
deferred, plan status updated with outcomes.
