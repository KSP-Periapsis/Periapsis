# 1551 task

- [x] Model check of the suicide-burn cue; stale countdown found (`AgedBurn` in the HUD snapshot).
- [x] `LandingPrediction.LandingMargins` (stop height, reaction, spool rate); `SuicideBurn` overloads take it.
- [x] `LandingAidSettings` + `GameSettingsFile.Landing`/`WithLanding` + store DTO; `SettingsService.Landing`; `Boot.cs` -> `FlightSessionRequest` -> `SetLandingMargins`.
- [x] `ActiveSpoolUpRate` from the lit engines.
- [x] Flown test (`SuicideBurnFlownTests`): before 29.6 m/s crash, after 7.7 m stop and 1.3 m/s touchdown.
- [x] `VesselNodes` draws nothing for a craft that lost every part (`DestroyedLayout`); `-harness report` counts the stand-ins after Continue.
- [x] Unit tests for the margins ordering, `AgedBurn`, settings round trip.
