# 452: the Godot UI check of plan 451, and the repair sounds

**Status:** DONE 2026-10-21 (owner pre-approved, asleep). Godot head only. Stored item mass stays `[H]`, unchanged (owner instruction).

## Problem

Plan 451 (pick up and place, the EVA Science button, repair kits) was built and unit-tested in the sim but its Godot UI was never run, and its "Not done" list said the head did not play `repair1`/`repair2`.

## Outcome

- **Harness script.** `-harness science -science-script kits` (`Scripts/ScienceCheck.Kits.cs`, the Aeris 4A on the pad) drives the whole flow through the handlers a click runs, 27 steps, all pass: an engineer carries an EVA science kit and two repair kits out of the roster (the person's two slots start with the chute and the jetpack; the script replaces them); two gear parts are broken; the crew window (rail Crew button) shows **EVA Science** enabled; a click on the kit's cell of the person's own window puts it on the ground (one world item, none carried, the button **disabled at once** with "needs an EVA science kit" as its tooltip); the lying item's window offers **Take** and pressing it restores the slot and the button; **EVA Science** gives 25 Mits (`[C]`) and keeps the kit (`[H]`); the broken part's window offers **Repair**, pressing it repairs the part and uses one kit (`LastRepairEffect` `repair1`); the last kit is put down, the second part's button reads "Repair (needs 1 repair kit, carrying 0)" and pressing it changes nothing; taking the kit back lets the repair go through (`repair2`, kits 0, the emptied slot free). Pictures `science-kits-crew/placed/science/repaired.png`.
- **No UI bug was found:** every step passed once the script itself was right. The two failures on the way were the script's (the person's slots were full of the chute and the jetpack, and the person has to stand within the 1.5 m reach, which a player does by walking).
- **Harness seam** `DemoFreePlaySession.PlaceEvaNearPart(vessel, part, gap)`: puts the person on the ground beside a part of another craft, at the asked straight-line gap (the part's centre may sit above the person's level), as `PlaceEvaNearLadder` does for ladders. Not a game action. `EvaGapToPart` now shares `PartSphere` with it.
- **Repair sounds.** The head plays the install's repair clips when a kit repair is done: `PartSoundData.TryEffectVoice(part, group)` reads the first `AUDIO` voice of a named `EFFECTS` group (the repair kit's `repair1` and `repair2`, clips `Squad/Sounds/repairKit_repair1.wav` and `_repair2.wav`, read from the install's cfg at run time), `FlightSoundDirector.EffectShot(voice)` gives the shot at **plan 434's level for a non-engine effect**: master times the effects slider, no engine trim (the engine trim and the ensemble gain are for the engine loops; the staging clip is played the same way), the voice's own volume and pitch (1 and 1 here); `FlightSound.PlayRepair` plays it once per repair done (`session.RepairsDone` rises; the first frame only records, so a loaded flight is silent), non-positional (the person is within reach of the part, inside its 150 m full-volume distance), preloaded with the other clips. The harness counts shots by clip (`FlightSound.ShotsWithClip`; a button click is a shot too): one `repairKit_repair` shot per repair, two in all.

## Tests

`SoundRulesTests` (the named effect is read from the group and plays at master x effects with no trim, silent at master 0), `InventoryKits451Tests` (the seam: out of reach after a walk, 0.4 m after it, then the kit refusal; an unknown part is refused). The harness script above (`science -science-script kits`, silent: `--audio-driver Dummy`, temp saves and settings, `PERIAPSIS_QUALITY=0`).

## Not done

Listening to the clips (the harness is silent); the clips' pitch or level against the original (the data holds neither beyond the voice's own keys); a positional repair sound.
