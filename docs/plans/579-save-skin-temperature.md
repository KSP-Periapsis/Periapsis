# 579 — Save and load each part's skin temperature

Follows 578 (a part has a skin and an interior temperature; only the interior was saved, so a load mid re-entry restarted every skin at
the interior and the heat jumped).

## Change

- The original's PART key for the skin is `tempExt` (the install's saves carry `temp` for the interior and `tempExt` for the skin on every
  PART). The flight save writes `tempExt` on each PART node that has a skin temperature; `temp` stays in `PERIAPSIS_PART_TEMPERATURES`
  (plan 070). `FlightSave.ExtractPartSkinTemperatures` reads it by `partInstanceId`; a value that is not a positive finite number is ignored.
- `WorldVessel.PartSkinTemperatures` / `FlightVesselSnapshot.PartSkinTemperatures` / `World.SetPartSkinTemperatures`; a decoupler split
  carries each piece's own entries (`KeepForParts`).
- Session: every thermal step keeps the world's skin map equal to the session's (the same dictionary, rewritten in place). A new part list
  or a loaded game seeds each skin from the vessel's stored map and falls back to the part's interior temperature (an old save, a new part,
  `SetPartTemperature`). The rails relaxation clears the stored skins (on rails the part is one temperature, as in 578).
- Not changed: docking merge does not carry skins (it does not carry interior temperatures either).

## Outcome

Tests: `FlightSaveThermalTests` (exact round trip of both temperatures, no `tempExt` and null on an old save, split), and
`ReentryHeatingFit578Tests.Mid_reentry_skin_and_interior_survive_a_save_and_resume_and_start_the_next_step_there` (install-backed: save
text, `FlightResume.Apply` into a new session, the budget reads 1000.25 K skin over 400 K interior, one physics step keeps the skin
between 950 and 1001 K).
