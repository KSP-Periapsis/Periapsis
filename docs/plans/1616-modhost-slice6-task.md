# 1616 task: modhost native DLL layer, slice 6

Plan: `1616-modhost-slice6.md`. Done by one delegated agent on the experimental branch.

## Steps
- [x] Godot harness `-harness science -science-script dmagic` with the layer on (both mods, DMagic only), off, and on an install without Near Future Electrical.
- [x] Measure the thump: local up and ground height logged per ray (removed after); the fixture tipped over, the ground height was the terrain under the deck.
- [x] Ground plane through the lowest point, from the assembly origin; fixture with the hammer on the pod's side; the thump files its result; tests assert it.
- [x] Biome lookup in degrees; the map biome under a facility.
- [x] Editor DLL controls: provider `SuppliesModule`/`EditorFields`/`EditorSetField`, `ModuleSupport.ExternallyKept`, `ExternalPartRequest.CraftModules`,
      `PartWindowModel.BuildEditor`/`ApplyEditor`, writer copies kept nodes, saved nodes matched by name and occurrence.
- [x] Reactor on the dmagic harness craft; its readouts and controls checked.

## Runs
- Harness (`--audio-driver Dummy --max-fps 30`, background, `PERIAPSIS_QUALITY=0`, temp `-saves`/`-content-settings`/`-game-settings`, corpus `KSP-modtest` as `-install`):
  both mods 9 of 9; DMagic only 9 of 9; layer off 6 of 6; without Near Future Electrical (a junction copy of the install) 9 of 9; both mods with the reactor 11 of 11.
- `PERIAPSIS_MOD_CORPUS=<modded copy> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj`: 22 of 22 passed.
- Quick tier `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: ModHost.Native 5 of 5, Data 1,329 of 1,329. Sim: the first run had 14 failures
  of under 10 ms each (chute wobble, moon topple, part window, panel facing, char classes) on a busy machine (18 min); those 5 classes pass alone (20 of 20, 3 skipped)
  and a second Sim quick-tier run passed 6,060 of 6,064 (4 skipped, 0 failed). No test sets the external module provider; read as load or order flakiness [H].
- `dotnet build Periapsis.sln` and `godot/Periapsis.Godot.csproj` with `--no-incremental`: 0 warnings, 0 errors.
