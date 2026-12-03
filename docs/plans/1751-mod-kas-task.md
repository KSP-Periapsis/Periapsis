# Task 1751: Kerbal Attachment System on the native mod layer

Plan: `docs/plans/1751-mod-kas.md`.

## Done

1. Installed KAS 1.12 (GitHub release) and its bundled dependencies in `C:\tmp\mod-kas-install` (a copy of the reference install).
2. Load census of `KAS.dll` and `KAS-API-v2.dll` (`KasFromDllTests.Kas_census_of_its_references`).
3. Stand-ins for the names the DLL binds to that stopped its types loading (`modhost/Stubs/UnityEngine.PhysicsModule/Joints.cs`,
   `modhost/Stubs/Assembly-CSharp/Attachments.cs`, `Drawing.cs`, `Objects.cs`, `Science.cs`). Joint stand-ins hold values and join nothing.
4. `KasFromDllTests` (three facts, skipped without `PERIAPSIS_MOD_CORPUS` naming a copy with `GameData/KAS/Plugins`).
5. Compatibility row `KAS` and `CommunityCategoryKit` in `sim/Docs/ModCompatibilityNotes.cs`; the two rows and the totals line in `docs/43`.
6. Known-gap entry in `docs/plans/known-bugs.md` (joints and attach-node set-up).

## Not done

- A joint model in the native layer (the feature the mod is for).
- The attach-node set-up and the telescopic pipe's model prefab (exceptions while the parts are set up).
- Harness runs (editor placement, a flight with a winch, screenshots): no Godot editor on this machine.
- The full `docs/43` regeneration: it needs the owner's copy of the mods.

## Commands

```
PERIAPSIS_MOD_CORPUS=<copy root> dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter KasFromDllTests
dotnet run --project tools/ModdingDoc -- --mods-census <copy root>
```
