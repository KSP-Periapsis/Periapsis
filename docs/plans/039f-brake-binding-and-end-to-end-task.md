# 039f-brake-binding-and-end-to-end — Task

Read `docs/plans/039-rover-driving.md` first in full — this is the final milestone, and it assumes
039a–039e are all complete and merged. This milestone is small: **one new input binding, one wiring
change in the input host, and an end-to-end drive.** No code in this doc is prescriptive — read the
actual files. **Stop before committing.**

## Context to read first

- `data/Settings/InputActionCatalog.cs:165`–`:200` — the existing `flight.*` action ids and their
  default keys. This is where the new `Brake` action id goes, next to the others. **Do not add
  throttle/steer action ids** — 039c already made `PitchRate`/`YawRate` (bound to `flight.pitch_*`/
  `flight.yaw_*`) drive the wheels when grounded and wheeled; this milestone adds no parallel bindings
  for that.
- `unity/Assets/Periapsis/Scripts/InputBindings.cs:301` (`Flight` nested class) — add a `Brake` key
  accessor here, following the existing pattern. **No new nested class** (no `Rover` class) — see
  `039`'s "Control scheme" section for why.
- `unity/Assets/Periapsis/Scripts/Surface/SurfaceModeController.cs:164`–`:171` — read this key-conflict
  reasoning before picking the brake's default key; check it against both `Eva`'s and `Flight`'s
  existing bindings (`InputBindings.cs:301`, `:364`) the same way that code already had to for a
  different key. Stock's own convention is a dedicated brake key, not an overload of an existing one —
  follow that rather than inventing something clever.
- `unity/Assets/Periapsis/Scripts/DemoFreePlayHost.cs:683`–`:800` (`ApplyFlightInput`) — the single
  input-gathering site. Add the brake poll here, feeding `FlightControls.Brake`
  (`sim/Physics/FlightControls.cs:22`, added in 039b). The `PitchRate`/`YawRate` polling already present
  here needs no change — 039c's reinterpretation happens downstream in `DemoFreePlaySession`, not in
  this polling code; confirm that by reading 039c's outcome rather than assuming.
- `sim/Presentation/FlightViewMode.cs` — confirm `Rover` and the HUD case updates (`FlightHud.cs`,
  `DebugOverlay.cs`) already exist from 039c. If any switch over `FlightViewMode` is still missing a
  `Rover` arm, that is a 039c gap to flag, not something to silently patch here without saying so.
- `docs/01-config-container-format.md` — check for stock rover `.craft` filenames it names (e.g. a
  prospector or rover craft) to see whether one is loadable directly from the corpus, or whether a test
  craft needs assembling from the wheel parts 039a identified.
- `docs/plans/how-to-implement-a-plan.md`'s "What cannot be delegated at all" — this milestone's
  acceptance is an in-Editor drive, not a headless test.

## Block 1 — `Brake` action id and binding

Add `flight.brake` (or similarly-named) to `InputActionCatalog.cs` with a default key that doesn't
collide with `Eva` or the rest of `Flight`. Add the `Flight.Brake` accessor to `InputBindings.cs`.

## Block 2 — Wire it into the input host

In `DemoFreePlayHost.ApplyFlightInput`, poll the new key and set `FlightControls.Brake` in the
`SetControls` call alongside the existing fields. No change to how `PitchRate`/`YawRate`/`RollRate` are
gathered here — they're the same poll as always; only their *meaning downstream* changed, in 039c.

## Block 3 — End-to-end drive

In the Unity Editor, load or assemble a rover craft using corpus wheel parts, spawn it grounded, and
drive it using only `W`/`A`/`S`/`D` and the new brake key:

- Accelerate forward, turn through a corner, brake to a controlled stop.
- If the pad or space centre has a ramp or slope nearby, drive up/down it.
- Toggle SAS (`T`) while driving and confirm it does not fight the steering input (039c's control-split
  behaviour — this is where it gets seen end-to-end rather than just asserted in a unit test).
- Confirm the HUD's view-mode readout shows `rover` throughout, and reverts if the vehicle goes
  airborne.
- Confirm the vehicle does not tunnel through terrain, does not spin out in a way that can't be
  recovered by releasing input, and does not explode or launch itself on the first frame of contact.

Record what was actually observed — this is the plan's overall acceptance test, not just this
milestone's.

## Block 4 — Tidy the stale doc comment

`FlightViewMode.cs:4`–`:8`'s XML summary calls `Surface`/`Orbit`/`Docking` a "trio." Update it to
reflect the fourth member added in 039c.

## Done when

- [ ] `Brake` binding exists, doesn't collide with existing keys, and is wired into
  `DemoFreePlayHost`.
- [ ] Block 3's end-to-end drive is done and its outcome (including any rough edges) is recorded in
  `docs/plans/039-rover-driving.md`.
- [ ] The `FlightViewMode` doc comment is updated.
- [ ] `dotnet test` is green across the solution.
- [ ] `docs/plans/039-rover-driving.md` has 039f ticked, and its overall Verification section's
  functional/control-scheme checks are confirmed against what was actually seen, not assumed.

Then **stop and report.** Do not commit — this is the last milestone of the plan, but merging to `main`
still needs the user's explicit approval per `docs/plans/how-to-implement-a-plan.md` Stage 4.
