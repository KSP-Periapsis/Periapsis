# 228-stock-wheel-steering-fields.md — Wheel steering uses the craft's own steering fields

**Status:** DONE (2026-10-14). Steering reads and writes `steeringEnabled` / `steeringInvert` / `autoSteeringAdjust`; two toggles in the editor and flight windows. The auto-adjust reading stays [P].
**Branch:** `228-stock-wheel-steering-fields`
**Fixes:** plan 227's project-chosen `steeringMode` key and four-way mode; the stock `Aeris 4A` steering all three gear.

## Goal

Wheel steering reads and writes the fields saved craft already carry, and the right-click window offers the same two
toggles the reference does: **Steering: Enabled/Disabled** and **Direction: Normal/Inverted**. A stock craft drives
the way it was built.

## Evidence (2026-10-14)

Owner-made saves in the reference game (`saves/Test/Ships/SPH`), and the 36 stock craft in the reference install's `Ships/`:

| Source | `ModuleWheelSteering` fields written |
|---|---|
| Fresh `Steer fresh` (LY-10 gear + M1 rover wheel, menu never opened) | `autoSteeringAdjust = True`, `steeringEnabled = True`, `steeringInvert = False`, `angleTweakable` (30 gear / 25 wheel), `responseTweakable = 2` |
| `Aeris test` (owner set rear gear enabled + inverted) | rear: `steeringEnabled = True`, `steeringInvert = True`, `autoSteeringAdjust = True` |
| Stock `Aeris 4A` | nose `steeringEnabled = True`; both mains `steeringEnabled = False`; no `autoSteeringAdjust` key |
| Stock `Prospector Rover` | front pair enabled, rear pair `steeringEnabled = False` |
| Stock `Rover + Skycrane` | front and rear pairs enabled **and** `steeringInvert = True`; middle pair disabled |
| All stock craft | 111 steering modules: 62 enabled / 49 disabled; 4 inverted (all in `Rover + Skycrane`) |

- **[C]** Keys `steeringEnabled`, `steeringInvert` (bools), plus `autoSteeringAdjust`, `angleTweakable`, `responseTweakable`
  on newer saves. The owner reports the window shows only the two toggles (no auto-adjust control).
- **[C]** A freshly placed part saves `autoSteeringAdjust = True` even where the part config lacks the key (LY-10), so it
  defaults on.
- **[P]** Steering sign = 0 when disabled; otherwise (Inverted ? −1 : +1), flipped once more when `autoSteeringAdjust` is on
  and the wheel is behind the centre. Only this reading makes `Rover + Skycrane` (front and rear both Inverted) turn
  instead of crab; the craft is built nose-reversed relative to its control frame. Plan 068's note that the
  Prospector's rear pair "flips" is refuted: its rear pair is saved disabled.
- "Behind" keeps plan 227's wheelbase-midpoint reference (`[H]`, stable as fuel burns).
- Owner observation: the stock `Aeris 4A` in the reference steers only its nose wheel, consistent with the disabled mains.

## Solution

1. **Model.** Replace `WheelSteerMode` (Auto/Normal/Inverted/Off) with per-part `SteeringEnabled` (bool) and
   `SteeringInvert` (bool) everywhere plan 227 carried the mode: `PartLaunchSettings`, `WorldVessel`, the flight save, and
   the launch readers. Also carry `autoSteeringAdjust` per part when a craft states it. The default comes from the part
   config, else True. Defaults when a craft states nothing: enabled True, invert False.
2. **Rule** as in Evidence, in the one place plan 227 resolves the sign.
3. **Craft I/O.** Read `steeringEnabled` / `steeringInvert` / `autoSteeringAdjust` from `ModuleWheelSteering`; write them on
   every steerable wheel (as the reference does). Drop the `steeringMode` key from writer and loader. No migration is
   needed: craft saved since plan 227 merged today with `steeringMode` are test files only. Keep `angleTweakable` /
   `responseTweakable` round-tripping only if the writer already preserves unknown module fields; otherwise list them in
   Future.
4. **Flight save.** Replace `PERIAPSIS_WHEEL_STEER` with two per-part bool maps, `PERIAPSIS_WHEEL_STEER_ENABLED` and
   `PERIAPSIS_WHEEL_STEER_INVERT`, in the existing bool-map style.
5. **Menus** (editor and flight): two buttons, `Steering: Enabled` / `Steering: Disabled` and
   `Direction: Normal` / `Direction: Inverted`, written through the same paths as plan 227 (symmetry fan-out in the editor).
6. **Harness.**
   - `DescribeWheelSteering` prints enabled / invert / auto-adjust / resolved sign.
   - `SetWheelSteering(partNameOrId, enabled, inverted)` replaces the mode string.
   - `TESTING.md` is updated to match.
7. **Docs.** The plan 068 note and plan 227's outcome get a one-line pointer to this correction. In both, say why the
   earlier reading failed: a project-chosen key, with no evidence the reference saves a mode.

## Verification

| Case | Expected |
|---|---|
| Unit: rule table (disabled; normal/inverted × auto on/off × ahead/behind) | 0; ±1 as specified |
| Unit: stock `Aeris 4A` craft text → nose enabled, mains disabled | signs +1, 0, 0 |
| Unit: `Rover + Skycrane`-style layout, front + rear inverted, auto on | front and rear opposite signs |
| Unit: craft write → read; flight save round trip | fields kept |
| Live: stock `Aeris 4A` `TaxiTurnReport(0.12, 1, 20)` | nose steers, mains 0, turns right, crab < 1° |
| Live: `Prospector Rover` | front steers, rear 0 |
| Live editor: toggle a main gear enabled; save; reload | `steeringEnabled = True` written for the pair, kept on reload |
| `dotnet test`, Unity console | green, 0 errors |

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The auto-adjust reading is `[P]` | Medium | One reference behaviour check: `Aeris test` taxi (rear enabled + inverted + auto) should crab like the nose-only-normal case |
| Old plan-227 saves lose their `steeringMode` | Low | Same-day feature; test files only |

## Outcome

Implemented by Sonnet, reviewed. `dotnet test`: Data 811, Sim 2351. Live (2026-10-14):
- Stock `Aeris 4A`: the nose resolves +1 and the mains read disabled from the craft (0). `TaxiTurnReport(0.12, 1, 20)` gives +162°,
  a radius of 63 m and 0.3° of crab.
- `Prospector Rover`: front +1, rear disabled; `Drive(0.6, 1, 10)` turns right.
- Editor, `Aeris 4A`: enabling one main gear and inverting it flips both gear (symmetry). Saving writes
  `steeringEnabled = True`, `steeringInvert = True`, `autoSteeringAdjust = True`, the same field set as the owner's
  reference-game `Aeris test`.
- Unity console: 0 errors.

Not checked: the reference's behaviour with auto-adjust plus Inverted behind the centre (Risk row 1).
