# godot-flight-readouts — Ap/Pe, TWR, attitude and total delta-v readouts

**Goal.** Add to the Godot flight HUD what `FlightHud.cs` shows: apoapsis and periapsis lines, TWR, pitch/heading/roll text, the stage stack total delta-v and the fuel bar beside the next-drop row (`StageStack.FuelBarRowIndex`). Text formats stay in `HudText`. **Done when.** Each value equals the snapshot field in a harness check; the look follows the kit theme.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
