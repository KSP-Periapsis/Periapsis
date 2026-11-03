# Plan 1457: SAS hold modes by service level

Owner, 2026-11-03: "we are missing SAS hold positions based on pilot / pilot skill".

## Finding
`SasServiceLevel` (plan 408: the best of the pilot aboard's level and the parts' `SASServiceLevel`, 0 to 3) was computed and put in the HUD snapshot, but nothing gated the hold modes on it: every mode was open to every craft that had assist at all.

## The rule
Public source: the wiki's Pilot page (wiki.kerbalspaceprogram.com/wiki/Pilot), with the owner's observation of the original `[P]`:

| Service level | Adds |
|---|---|
| 0 | stability assist (hold the attitude) |
| 1 | prograde, retrograde |
| 2 | normal, anti-normal, radial in, radial out |
| 3 | target, anti-target, manoeuvre |
| 4, 5 | nothing more |

- Only a Pilot-trait kerbal counts toward the level; other crew give none. A probe core gives its `SASServiceLevel`. The best source wins (already so since plan 408).
- Our local-vertical hold (`Up`, plan 386) is not an original mode and stays open at level 0.
- A mode the craft cannot use: its navball button is drawn disabled (`HoldButtonState.Unavailable`), a click is refused with a message naming the level it needs, and `StabilityHoldMode` ignores the assignment. If the active mode becomes unavailable (pilot gone on EVA, probe core staged away) the next step drops it to hold-current (stability assist).
- When the game's crew-experience setting is off the pilot already counts at the top level (plan 408), so a pilot opens every mode. The wiki says every crew member then gets SAS; plan 408's owner observation (a pilot is still needed, non-pilots give nothing) is kept, a difference to resolve if the owner sees otherwise.
- The SAS rule off (`SasRuleEnforced = false`), an EVA kerbal and a session without part data leave every mode open (`SasModesLimited` false).
- Sandbox autopilot limits: the wiki gives no separate sandbox rule; sandbox pilots are top level (experience off), so nothing is limited there beyond needing a pilot or core.

## Change
`sim/Physics/SasModeLevels.cs` (table), `DemoFreePlaySession.CrewExperience.cs` (`SasModesLimited`, `HoldModeAllowed`, `HoldModeRefusal`, fallback), the `StabilityHoldMode` setter, `FlightHudSnapshot.SasModesLimited`, `HudText.HoldButton`, `Hud.cs` (refusal message). Tests: `SasModeLevelTests` (table, refusal, fallback). Harness: `-harness navball -site pad` now also reads the buttons at pilot level 0 and 3 (`navball-sas-level0.png`, `-level3.png`, JSON `sasLevels`).

## Left
The key and action-group paths for a hold mode, if any are added later, must call `HoldModeRefusal` (today the only entry is the navball buttons, which go through the setter).
