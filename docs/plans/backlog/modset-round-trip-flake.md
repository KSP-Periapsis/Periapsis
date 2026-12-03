# ModSet round-trip test flake (main's code)

**Found by:** plan 1636 (experimental branch), from plan 1635's report. **Code:** `data/Content/ModSet.cs` (`Write`, `Read`) and
`tests/Periapsis.Data.Tests/ModSetTests.cs` (`The_list_round_trips_through_text_argument_and_file`), both on `main`.

## Symptom
Plan 1635 saw the test fail once in a full quick-tier run (Data 1,328 of 1,329) and pass alone 10 of 10. Plan 1636 did not reproduce it (see its
Outcome for the runs).

## Diagnosis so far [H]
The test holds no shared state (its folder is a fresh GUID folder, `ModSelection.Loaded` is not touched). The only step that can fail without a code
fault is the file system: `Write` writes `mods.txt.tmp` and at once moves it over `mods.txt` (`File.Move(..., overwrite: true)`), and `Read` turns any
`IOException` into null. A scanner or indexer that opens the new file between the write and the move, or during the read, makes the move throw or the
read return null under load (many test processes on one machine). Not measured.

## To do
Catch the failing assertion's message the next time it fails (which line: the move, or `Read` returning null). If it is the sharing violation, retry the
move a few times in `Write` (a player's save folder can be scanned too), and keep `Read` returning null only after a retry.
