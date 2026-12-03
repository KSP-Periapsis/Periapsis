# 1899: the reference geosphere, and the next Kopernicus blockers (Sun, Moho, Kerbin pass; Eeloo open)

**Status:** on branch `1899-kopernicus-geosphere` (from `1895-kopernicus-bodies`). Code change in `modhost/` and `godot/` build only. Not pushed. **Kopernicus still does not load its bodies through to the end:** its injector stops at the first failed body. In the last run it stopped at `Squad/Eeloo`. The reference geosphere (plan 1895's blocker) is fixed.

## 1. The writer of the reference geosphere (found by IL tokens)

Plan 1895 did not know which code assigns `Kopernicus.Templates.ReferenceGeosphere`. A token scan of `Kopernicus.dll` (a scratch reader over `System.Reflection.Metadata`, outside the repo, deleted at the end; tokens and string literals only, no decompiled source) finds exactly one writer, the static constructor of `Kopernicus.Templates`:

    ReferenceGeosphere = FindBody(StockSystemPrefab.rootBody, "Jool").scaledVersion
                         .GetComponent<MeshFilter>().sharedMesh

The "Jool" node's scaled object had a `MeshFilter` with a null `sharedMesh`, so the reference was null and `ComputeScaledSpaceMesh` (which duplicates it for every body) failed in `CopyMesh`.

Fix (`modhost/Runtime/StockSystemPrefab.cs`, `UnitGeosphere()`): every scaled object's `MeshFilter` carries a unit-radius sphere mesh (the stand-in's own sphere, scaled from diameter 1 to radius 1 [H]). Test: `KopernicusSunBodyTests.Scaled_version_carries_a_unit_geosphere_the_reference_copy_can_read`.

## 2. The blockers after it (each found by the run's first-chance trace)

Each row is one harness run of `-harness launch` (the install read only, `PERIAPSIS_MODHOST_NATIVE=1`, the 60-entry mod list of 1895). "Failed body" is what Kopernicus's injector reports; it stops there.

| run | change in this plan | first failed body after it | cause (IL tokens) | fix |
|---|---|---|---|---|
| 1 | reference geosphere (section 1) | `Squad/Moho` | `Utility.HasMod<PQSROCControl>` violates `T`'s constraint: the stand-in's `PQSROCControl` derives from `MonoBehaviour`, stock from `PQSMod` | `PQSROCControl : PQSMod` (both partial declarations) |
| 2 | (run 1 + above) | `Squad/Moho` | `PQSLoader..ctor` -> `CopyObjectFields` `TargetException` (source null): the prefab's `pqsVersion` was null | the prefab's non-Sun body nodes carry a stand-in `PQS` (`StockSystemPrefab.PqsVersionOf`) |
| 3 | (run 2 + above) | `Squad/Moho` | `PQSLoader.GetInitialSurfaceMaterialLoader`: "Could not determine which shader": `PQS.surfaceMaterial` null, so no shader name | surface material on the stand-in PQS |
| 4 | (run 3 + above, `Terrain/Diffuse`) | `Squad/Moho` | the same: the material type is looked up by shader name (`PQSMainExtras.UsesSameShader` etc.), and `Terrain/Diffuse` matches none | shader `Terrain/PQS/PQS Main - Extras`, a name the wrappers test [H] |
| 5 | (run 4 + above) | `Squad/Kerbin` | `PQSLoader..ctor` NRE on the home-world branch (`HomeWorldName == "Kerbin"`): `FindBody("Kerbin").pqsVersion.gameObject.GetChild("KSC")` returned null, and its `transform` was read | a child `KSC` on the stand-in Kerbin PQS |
| 6 | (run 5 + above) | `Squad/Eeloo` | `Method not found: System.Enum ConfigNode.ParseEnum(System.Type, System.String)`: the stand-in `ConfigNode` had no such static | `ConfigNode.ParseEnum` (name or number, else the first member [H: the stock fallback]) |
| 7 | (run 6 + above) | `Squad/Eeloo` | `Error setting 'fadeStart' on PQSLoader`: NRE in `PQSLoader.set_FadeStart`, which reads `_transform.planetFade.fadeStart`, so `planetFade` is null on the loader's transform | **open**, not diagnosed (see section 4) |

Each run after the first moved the failure one step on, and the first failed body was Moho, Kerbin or Eeloo in turn; the bodies that Kopernicus's injector handles before each failure raised no error.

## 3. Numbers

Harness: `-harness launch`, install `<modtest-install>` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `-mods` and `PERIAPSIS_MODHOST_NATIVE_MODS` the 60-entry list, `--max-fps 30 --audio-driver Dummy`, a fresh `-saves` per run, `--log-file` in each run's folder under `C:/tmp/p1899-run<N>`.

| measure | run 1 | run 2 | run 3 | run 4 | run 5 | run 6 | run 7 |
|---|---|---|---|---|---|---|---|
| first failed body (`Failed to load Body:`) | Moho | Moho | Moho | Moho | Kerbin | Eeloo | Eeloo |
| the failure's cause | constraint on `PQSROCControl` | `TargetException` in `CopyObjectFields` | no shader name | shader name not a wrapper's | NRE on `KSC` | `ParseEnum` missing | `planetFade` null |
| bodies failed by Kopernicus | 1 | 1 | 1 | 1 | 1 | 1 | 1 |
| stock bodies in the body catalogue | 17 | 17 | 17 | 17 | 17 | 17 | 17 |

Kopernicus's injector logs only its failures, not its successes, so **the number of bodies it loaded is not measured**: the failed count is 1 in every run (the injector stops there), and the bodies before the first failure loaded without an error line. The log does not give a count of loaded bodies. Target from the brief (stock and OPM bodies loaded, 0 failed) is **not reached**.

## 4. Next blocker (open): `planetFade` null on the Eeloo loader

`PQSLoader.set_FadeStart` (IL): `_transform.planetFade.fadeStart = value`. The loader's constructor stores `planetFade = new AltitudeFade(...)` on `_transform` (IL 0x0168-0x0172), so `planetFade` is null only if something set it to null afterwards, or `_transform` is a different object. Not established. Candidates to check next: the stand-in `PQSMod_CelestialBodyTransform` (its `planetFade` may be cleared by a field copy, `Utility.CopyObjectFields`, that the Eeloo template runs), and whether Eeloo's PQS path differs from Moho's (its config's `PQS` block). Not investigated further in this plan.

## 5. Build and tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 errors, 0 warnings. The 2 CS0108 warnings of plan 1887's generated stubs are fixed: `PQSCity2.OnUpdateFinished` is `new`, and `RDPlanetListItemContainer.name` is `public new string name` (`modhost/Stubs/Assembly-CSharp/KopernicusBodyMembers.cs`).
- Targeted: `KopernicusSunBodyTests` (the geosphere test and the existing ones), in `modhost/Tests`.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install): see the Outcome.

## 6. Left

- Section 4: the `planetFade` null on Eeloo's loader (the next blocker).
- Kopernicus's own success count: not logged, so not measured. A measurement needs a log line per loaded body (not added here; it would be a change to the stand-in logger for Kopernicus's own lines, not to its code).
- The `Kopernicus.log` file lock (plan 1895, section 2): unchanged.

## Outcome

- Quick tier (`PERIAPSIS_KSP_INSTALL` = the reference install): Data 1335 passed; Sim 6192 passed, 1 skipped; ModHost native (full project) 293 passed, 133 skipped (install-tier), 0 failed. The one failing test of the first run (`StockSystemPrefabTests`, which asserted the stand-in planets have no surface) was updated to the new behaviour, and the ModHost project was run again.
- Build: `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (the 2 CS0108 are fixed).
- Harness: seven `-harness launch` runs (section 2). The reference geosphere is fixed; run 7's injector stops at `Squad/Eeloo` (`planetFade` null, section 4). Loaded bodies are not counted (not logged); failed bodies are 1, the first failure.
- Target (every body loaded, 0 failed) is **not reached**. Next blocker: section 4.
