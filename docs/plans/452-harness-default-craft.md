# 452 Harness default craft

**Found by:** plan 451 (`report` run without `-craft` flew an empty craft; plan 450 missed a real crash that way).

**Change:** `godot/Scripts/HarnessDefaults.cs` maps each flight scenario that needs a craft to a stock craft under the install's `Ships` folder (and a start site), applied in `Boot.cs` when `-craft` (and, for the site, `-site`) is absent. A default that is not in the install stops the run with "needs -craft". The table is listed in `godot/README.md`, Harness section.

**Outcome:** `report` (Kerbal X, orbit), `staging` (Kerbal X, pad) and `docking` (Space Station Core, orbit) run without `-craft` and load the same craft as with it. `docking` prints `undocked: FAILED ... not docked` with and without `-craft` (the pair is not spawned: vesselsBefore=1); not caused by this plan.
