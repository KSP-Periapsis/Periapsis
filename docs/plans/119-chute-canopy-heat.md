# 119-chute-canopy-heat.md — A canopy opened too fast or too hot burns away

**Status:** DONE (2026-10-10). Open canopies heat on their own and burn away above `chuteMaxTemp`. A staged chute
waits until opening is safe; a manual deploy is the player's risk. Opening-shock loads are not modelled.
**Branch:** `119-chute-canopy-heat`
**Picks up:** the rest of backlog `heat-shields-and-ablation.md` (canopy heat limits); with plan 118 the stub is
done.

## Goal

A deployed parachute canopy has its own temperature. Opened at a sensible speed it stays cool; opened too fast, too
high or too hot, it heats past its limit and is cut away, while the part itself stays on the vessel. The player sees
the canopy's heat and a message when it burns.

## Problem

Plan 070 heats each chute *part* against its own `maxTemp` (`parachuteSingle`: 2500 K), so a canopy opened at any
speed survives. Plan 050 left the canopy keys unread.

Census (plan 119, `ModuleParachute`, 5 of 5 stock chutes):

| Part | `chuteMaxTemp` | `machHeatMultBase` | `chuteThermalMassPerArea` |
|---|---|---|---|
| Mk16 (`parachuteSingle`), Mk16-XL, Mk2-R | 650 | — | — |
| Mk12-R drogue (`radialDrogue`) | 1100 | 0.5 | 0.08 |
| Mk25 drogue (`parachuteDrogue`) | 1600 | 0.25 | 0.09 |

## Solution (engineering model, [H])

1. **Data.** `ParachuteEntry` gains `CanopyMaxTempKelvin`, `MachHeatMultBase` (absent: 1.0 [H]) and
   `CanopyThermalMassPerArea` (t/m²; absent: the drogues' mean, 0.085 [H]). Corpus test: the table above.
2. **Canopy temperature.** A chute in a semi-deployed or deployed phase has a canopy temperature, seeded from the
   part's temperature when it starts to open. Each thermal step it moves by:
   - convective heating toward plan 070's recovery temperature, with plan 070's convective coefficient
     × `MachHeatMultBase`, over the canopy's exposed area. That is the deployed drag cube's area facing the flow,
     scaled by the deploy fraction, as the drag already samples it.
   - radiative cooling, as 070, over the same area;
   - heat capacity `CanopyThermalMassPerArea × 1000 × area × 070's specific heat`.

   Integrated with the same implicit/substep scheme as the parts.
3. **Burn.** Above `CanopyMaxTempKelvin` the canopy is cut (`ParachutePhase.Cut`), with a message "<part title>
   canopy burned". The part survives, and the cut uses the existing path (packed cube, icon state). A cut or stowed
   chute has no canopy temperature.
4. **Readout.** Thermal readouts list an open canopy as its own line ("<title> canopy", T / limit), so the HUD heat
   indicator and the harness see it.
5. **Persistence.** The canopy temperature is saved with the chute state when a chute is open (or reset to ambient
   on load, if simpler; say which).

6. **Safe-open gate (live review).** Found live: stock Science Jr, staged down to its capsule, so the Mk16 was
   *armed* by staging. A normal re-entry (70 km, 2300 m/s, -3 deg, retrograde) opened it as soon as the air pressure
   allowed, still at re-entry speed. The canopy reached 99.9 % and was cut, and the capsule crashed at 191 m/s. Players
   stage chutes during re-entry all the time, so an armed chute must not open itself into a burn.
   - An automatic open from Armed (staging, then the pressure gate) also waits until it is safe: the flow's recovery
     temperature at the current speed and altitude (plan 070's, which bounds what the canopy can reach) is below
     `CanopyMaxTempKelvin x SafeOpenMargin`, `SafeOpenMargin` = 0.9 [H]. Until then it stays Armed.
   - `ParachuteState.Step` takes `safeToOpen` (default true) and the `ParachuteState.Forced` flag. The session computes
     `safeToOpen` per chute in `StepParachutes`; `DemoFreePlaySession.ChutesWaitingForSafeOpen` lists armed chutes that
     have the pressure but are waiting, for the readout and harness ("armed - waiting for safe").
   - A **manual** deploy (the part action, harness `DeployChutesNow`) sets the chute Armed and Forced and opens at once
     whatever the flow: the player's risk, and it can burn. The Deploy action is also enabled for an armed chute that is
     waiting. Forced is not saved; a loaded armed chute is treated as staged.
   - Tests (`CanopyHeatTests`): a staged chute at 20 km and 1400 m/s waits Armed, opens after 4.6 s at 648 m/s, never burns
     and lands; a manual deploy at the same speed opens at once and burns; a waiting chute forced by hand opens.

Out of scope: opening-shock forces; char or burn visuals.

## Verification

- Sim tests:
  - a canopy opened at 250 m/s near sea level stays below 650 K;
  - the same opened at a speed where the recovery temperature far exceeds 650 K is cut within seconds;
  - `MachHeatMultBase` slows the heating;
  - the part survives a cut;
  - stowed and cut chutes have no canopy line.
- Live (capsule with a Mk16 and drogues, `PlaceOnReentry`):
  - after a normal re-entry, the chute opened below 250 m/s lands the craft;
  - the same chute forced open at high speed (harness: deploy at 20 km and 600+ m/s) burns, with the message.

  Record the speed and altitude envelope where the Mk16 burns, for tuning.

## Outcome

- `ParachuteEntry` gains the three canopy keys (corpus test: 5 of 5 chutes match the census).
  - `CanopyThermalModel` reuses plan 070's lump step with the canopy's windward deploy-cube area. Capacity is
    `CanopyThermalMassPerArea × 1000 × area × 800`, emissivity 0.8 [H].
  - Above its limit the canopy is cut through `ManualCut`, with a "<title> canopy burned" message through
    `LastOverheat`. The part stays.
  - Readout lines are `<id>#canopy`.
  - Persistence: reset on load. An open chute re-seeds its canopy from its part's temperature.
- **Safe-open gate (§6).** It came out of the live review: a staged chute burned on a normal re-entry.
- `dotnet test`: Data 710, Sim 1903.
- **Live, stock Science Jr capsule** (5 stages on the pad, chute staged in flight):

  | Case | Result |
  |---|---|
  | Staged at 70 km, 2300 m/s, −3° | Armed and waiting; opened itself at **32.6 km, 580 m/s**; canopy peak 373 K (57 %); landed at 7.3 m/s; ablator 37.7 % used |
  | Manual deploy at 40 km, 1800 m/s, −5° | Held by the air-pressure minimum until 32.6 km (568 m/s); peak 323 K; landed |
  | Manual deploy at 30 km, 1500 m/s, −10° | Opened at once; **burned after 0.4 s** (641 K by the reading before the cut); the capsule, with no chute, crashed |

- **Noted, not changed.** Opening at 570–580 m/s gives a 33–34 g peak deceleration. There is no opening-shock
  model, so nothing breaks; the reference behaviour is unknown.
