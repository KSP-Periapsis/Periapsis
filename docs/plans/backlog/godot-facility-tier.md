# godot-facility-tier — facility tier from the active game

**Goal.** The Godot hub and flight scene build the facility tier of the active game (`GameInfo.ClampedFacilityTier`) instead of the hardcoded 3 in `Boot.cs`, as `SpaceCenterController.ActiveGameFacilityTier` does. Move the read into `sim/Save` first. **Done when.** A tier-1 game shows tier-1 buildings and the pad deck height matches the sim rest point.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
