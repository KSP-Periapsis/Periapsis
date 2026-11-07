# Task 1545

- [x] `SasModeLevels`: Up needs level 3 (`SasModeLevelTests`).
- [x] Up button: arrow glyph + localised tooltip (`FlightReadouts`, `NavballSymbols.GetUp`, `data/Strings/*`).
- [x] `CycleViewMode` lists each shown mode once (`DemoFreePlaySessionFlightTests`, `RoverDrivingTests`).
- [x] Measure EVA alignment pod vs rescue cabin in the sim (test): both within 1 degree, with and without a carried hold mode.
- [ ] Item 3 root cause: not found in the sim. Untested suspects: the ladder start (default on; a person on a ladder faces the rungs and is aligned to the camera only when they let go, `ReleaseLadder`), and the head's camera frame after a switch to a stranded craft. Needs a harness run with the install (`-harness eva` with a stranded cabin).
