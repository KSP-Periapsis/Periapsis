# 1895: the Sun's scaled-space mesh and the GameObjectWalk null (Kopernicus bodies, next blockers)

**Status:** on branch `1895-kopernicus-bodies` (from `1893-kopernicus-shader`). Code change in `modhost/` plus one test. Not pushed, not merged. **Kopernicus still loads no body:** the Sun fails one step further on, at `ComputeScaledSpaceMesh`, and Kopernicus's injector stops there as before. The 1893 blocker is fixed.

## 1. The GameObjectWalk null (fixed)

Plan 1893's trace: `NullReferenceException` at `Kopernicus.Utility.GameObjectWalk` IL 0x0089, called from `ScaledVersionLoader.PostApply`.

The IL tokens of `GameObjectWalk` (read by `NativeLoadCensus.MembersUsedWithOffsets`, tokens only) show it logs the object's components, iterates `o.GetComponents(typeof(Component))` and then walks the child transforms. `GameObject.GetComponents(System.Type)` was a neutral stub from plan 1887's generator (`modhost/Stubs/UnityEngine.CoreModule/KopernicusEngineMembers.cs`: `{ return default; }`), so it returned a **null array**, and the loop threw.

Change:
- `GameObject.GetComponents(Type)` is implemented in `modhost/Stubs/UnityEngine.CoreModule/Objects.cs`: every component whose type is the argument's (the same walk as `GetComponents<T>`), never null. The stub line is removed.
- The other array and list stubs that return `default` (a null for a reference type, which a mod's loop then iterates) return empty collections instead: `Light.get_layerShadowCullDistances`, `Mesh.get_colors`, `Mesh.get_uv2`, `Texture2D.GetPixels32`, `PQS.get_ChildSpheres`, `PSystemSetup.get_SpaceCenterFacilities`, `KbApp_PlanetParameters.CreatePhysicalCharacteristics`. These are the 1887 generator's neutral bodies, and the same class of bug as this one: a `return default` on an array or list is a null that a loop dereferences.

Test: `KopernicusSunBodyTests.Sun_scaled_version_lists_its_components_by_type_and_never_as_null` (the Sun's scaled object lists its components and its type-filtered components, never null).

## 2. The next blocker (open): the reference geosphere is null

Run 7's trace (the first four frames, with the IL tokens of each):

    System.NullReferenceException
       at Kopernicus.Utility.CopyMesh(Mesh source, Mesh dest)          IL 0x0001
       at Kopernicus.Utility.DuplicateMesh(Mesh source)                 IL 0x0007 near Mesh::.ctor
       at Kopernicus.Utility.ComputeScaledSpaceMesh(CelestialBody body, PQS pqs)   IL 0x0014 near (own field) ReferenceGeosphere
       at Kopernicus.Utility.UpdateScaledMesh(...)                      IL 0x019F near (own) Log
       at Kopernicus.Configuration.ScaledVersionLoader.RebuildScaledSpace(String hash)

`ComputeScaledSpaceMesh` reads the static field `ReferenceGeosphere` and passes it to `DuplicateMesh`, which passes it to `CopyMesh` (its first instruction reads the source's index format). The field is null. Its reader in the type (`GetReferenceGeosphere`, the maker of the static, found by name in `Kopernicus.Utility`) also reads the field, then duplicates and scales it: the field is a base mesh that something else must assign. The names in `Kopernicus.dll`'s metadata are `GetReferenceGeosphere`, `IsReferenceGeosphere`, `get_UnitReferenceGeosphere` and `_unitReferenceGeosphere`.

**Not established:** which code assigns the base mesh. The type has no static constructor (`TypeInitializer` is null), and the frames of the trace do not assign it. The install has no geosphere asset (the `Kopernicus/Shaders` bundle holds shaders only, checked by name), and the stand-in `Resources.Load` returns null for every path, so a load of a built-in or bundled geosphere would also come back null. The next step is to find the assigner: the tokens of the other `Kopernicus.Utility` and `Injector` methods (not just the frames of the trace), starting with the callers of `GetReferenceGeosphere` and the `UnitReferenceGeosphere` setter.

Also seen in run 7 (not blocking): `System.IO.IOException: The process cannot access the file 'Kopernicus.log' because it is being used by another process.` Kopernicus's own log file is locked when the run starts. It is logged, and the load goes on; it is not investigated here.

## 3. Diagnostics added (kept)

A first-chance exception that a wrapper hides now names, per frame of the trace, the member its method's IL reads before the faulting offset (`near ...`) and the method's tokens in IL order (`tokens: ...`). For the frames' type it also prints the tokens of its methods named `*Geosphere*` (`maker ...`) and of its static initializer (`maker .cctor: ...`, absent when the type has none). The hook: `WrappedExceptions.NearMember`/`Tokens` (stub side, `modhost/Stubs/UnityEngine.CoreModule/WrappedExceptions.cs`) set by `NativeModuleProvider`'s constructor to `NativeLoadCensus.MemberBefore`/`MembersUsedWithOffsets` (`modhost/Runtime/NativeModuleProvider.cs`). Only the log of a wrapper exception carries them; no mod runs differently.

The Kopernicus source was not available to read: `git clone` of the Kopernicus repository on GitHub failed (no access from this machine, both names tried), so the method shapes come from the IL tokens above, not from source.

## 4. Numbers

Harness: `-harness launch`, install `<modtest-install>` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the 60-entry list of this plan's brief, `-mod-log info`, fresh `-saves`, `--max-fps 30 --audio-driver Dummy`, `--log-file` in each run's folder.

| measure | before (run 2: plan 1893 + diagnostics) | after (run 7: this branch) |
|---|---|---|
| Sun's body failure (`Failed to load Body: Squad/Sun`) | `GameObjectWalk` IL 0x0089, NRE | `ComputeScaledSpaceMesh` -> `CopyMesh`, NRE (reference geosphere null) |
| bodies loaded by Kopernicus | 0 | 0 |
| bodies failed by Kopernicus | 1 (Sun) | 1 (Sun) |
| stock bodies in the body catalogue | 17 | 17 |
| body list (planet pack from the system node, OPM's 15 bodies) | 32 bodies, 15 new | 32 bodies, 15 new |
| modhost warning sites, distinct, all kinds | 42 | 43 (+1: the `Kopernicus.log` IOException, section 2) |
| modhost warning sites, distinct, without the per-frame MechJeb error | 41 | 42 |
| `KeyNotFoundException` lines (MechJeb `DrawGUI`, per frame) | 869 (run 1), 836 (run 2) | 317 |

The per-frame `KeyNotFoundException` count depends on how long the run lasted, so the raw exception totals (892 run 2, 326 run 7) are not comparable and the distinct-site counts are the measure. The 17 stock and 15 OPM bodies come from the native reader (`IBodySystemSource`, plan 1641/1730), not from Kopernicus's injector: they were in the body list before this plan and are still there. Kopernicus's own bodies (the ones its injector loads) are 0 in both runs.

## 5. Build and tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 errors, 2 warnings, both CS0108 in `modhost/Stubs/Assembly-CSharp/KopernicusBodyMembers.cs` (`PQSCity2.OnUpdateFinished` and `RDPlanetListItemContainer.name` hide inherited members). They come from plan 1887's generated stubs, not from this branch: the same 2 warnings are in the base. Not fixed here (it would be a `new` on generated members); the count is unchanged, so no warning is added.
- Targeted: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter "FullyQualifiedName~KopernicusSunBodyTests|FullyQualifiedName~WrappedExceptionsTests"`: 11 passed, 0 failed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install): see the Outcome below.

## 6. Left

- The assigner of the reference geosphere (section 2). Until it is found, the Sun fails at `ComputeScaledSpaceMesh`, and no stock or OPM body is reached (Kopernicus's injector stops at the first failed body, as plans 1887 and 1893 recorded).
- The `Kopernicus.log` file lock (section 2).
- The 2 CS0108 warnings of plan 1887's generated stubs (section 5).
- The altitude check of plan 1891 cannot run on this branch while the Sun fails.

## Outcome

Quick tier (`PERIAPSIS_KSP_INSTALL` = the reference install): Data 1335 passed; ModHost native 278 passed; Sim 6192 passed, 1 skipped; 0 failed. Three `Passed!` lines. Targeted run (section 5): 11 passed.

Harness: the Sun's load moved from the `GameObjectWalk` null (plan 1893) to the reference geosphere null (section 2). Kopernicus bodies loaded 0, failed 1, in both before and after runs. The fix is the empty-collection and `GetComponents` stubs (section 1); the next step is the assigner of `ReferenceGeosphere`, not yet found.
