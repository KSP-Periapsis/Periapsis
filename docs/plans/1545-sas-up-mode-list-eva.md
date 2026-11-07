# 1545: SAS Up behind the manoeuvre level and as an icon, one entry per navball mode, EVA alignment from a rescue vessel

Three owner reports of 2026-11-07.

## 1. SAS "Up"

Owner: the local-vertical hold unlocks with the manoeuvre-node hold (same pilot-level / probe-core gate, level 3). It was always open (`SasModeLevels` level 0). The button was the word "UP"; it is now an up-arrow glyph (`NavballSymbols.GetUp`, not a `Symbol` value, because the ball makes one marker sprite per enum value and Up has no marker) with a tooltip in all seven languages (`#PERI_hud_hold_up` in `data/Strings`).

## 2. Navball mode chip lists Surface twice

`CycleViewMode` stepped Auto, Surface, Orbit, Docking, Rover. When Auto resolves to Surface the first step shows Surface again. Now a step skips any mode whose resolved view equals the one shown, Docking (target view) without a target, and Rover without a drivable craft. Each picture is listed once, as in the original (Orbit, Surface, Target with a target).

## 3. EVA from a rescue vessel not aligned with the camera

Measured (sim test `EvaSwitchAlign741Tests.EvaFromAPodOrARescueCabin_IsAlignedWithTheCamera`): from a normal pod and from a stranded rescue cabin (`SpawnStrandedCabin`, switched to, with a carried-over Prograde or Radial-out hold), the person's forward and up are within 1 degree of the camera's forward and up at the moment of stepping out and 1.2 s later. The hatch-exit path is the same for both. See Outcome for what remains.

## Outcome

Items 1 and 2 done with tests. Item 3: see the task doc.
