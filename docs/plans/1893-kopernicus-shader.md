# 1893: the Sun's shader-name gap, and what it hid behind it

**Status:** on branch `1893-kopernicus-shader` (from `1891-kopernicus-altitude`). Code change in `modhost/` plus one test. Not pushed, not merged. The Sun still does not load; the failure moved one step on. The 13 blocked methods of plan 1887 are **not** resolved (see section 3).

## 1. The Sun's material loader (fixed; the Sun now gets past it)

The loader is `Kopernicus.Configuration.ScaledVersionLoader.GetScaledMaterialLoader(ConfigNode)`, which calls `MaterialLoader.Create(shaderName, material)`. `Create` throws "Could not determine which shader to load as `shader` was not specified in the material loader" when it has neither a shader name nor a material to read one from. The stand-in Sun's scaled object (`StockSystemPrefab.ScaledVersionOf`) had a `MeshFilter` and no renderer, so the material was null and the name empty.

Change: the scaled object also gets a `MeshRenderer` whose material is `new Material(Shader.Find(name))`. For the Sun the name is `Emissive Multi Ramp Sunspots`, the string the emissive loader's `SHADER_NAME` path uses (user-string literal in `Kopernicus.dll`). Other bodies get `Terrain/Scaled Planet (RimAerial)`. Both names are the stock ones read from the DLL's string heap, **not read off the install's prefab** (the prefab's material was not inspected), so they are marked `[H]` in the code.

Test: `KopernicusSunBodyTests.Sun_scaled_version_has_a_renderer_whose_material_names_the_stock_shader`.

## 2. The next failure (open)

After the fix the Sun's load gets through the material loader and fails in the scaled-version loader's PostApply:

    System.NullReferenceException: Object reference not set to an instance of an object.
       at Kopernicus.Utility.GameObjectWalk(GameObject o, String prefix)
       at Kopernicus.Configuration.ScaledVersionLoader.Kopernicus.ConfigParser.Interfaces.IParserEventSubscriber.PostApply(ConfigNode node)

`GameObjectWalk` IL offset 0x0089 is the faulting site. Which field of the object it walks is null is **not established**: it needs the method's IL operands (the decompiled body is off-limits here). Candidates to check next: the walked object's `transform` or a child's `gameObject`, and a component's shared material or its shader in the stand-in. The harness run (below) confirms the body load still fails and the flight never reaches its 30 s end, so the altitude check could not be made on this branch.

## 3. The 13 blocked methods of plan 1887 (not done)

Not started in this pass. The list is unchanged from plan 1887 section 1: `ScaledSpaceFader.r` (property in the stand-in, field in the mod), `LibNoise.FastNoiseBasis` (enum vs class), `MapSO.GetPixelColor32` return type, `DDSHeader` enum fields, `MapView.max3DlineDrawDist` static vs instance, and `AssemblyLoader.LoadedAssembyList.Contains`. Each needs its IL shape matched and its callers checked, which is a separate change per member.

## 4. Harness runs

Both runs: `-harness launch`, install `<modtest-install>` (read only), the 60-entry mod set of plan 1887, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, fresh `-saves`, `--max-fps 30 --audio-driver Dummy`, `TEMP`/`TMP` under `C:/tmp/p1893-run1` and `C:/tmp/p1893-run2`.

| run | build | Sun | bodies loaded / failed | altitude at end |
|---|---|---|---|---|
| 1 | before the renderer fix | `Could not determine which shader ...` | 0 / 1 | not reached (process hung after the failure, stopped) |
| 2 | with the renderer fix | `Object reference not set ...` in `GameObjectWalk` | 0 / 1 | not reached (stopped at the cap) |

Stock and OPM bodies are not reached in either run: Kopernicus's injector stops at the first failed body, as plan 1887 recorded. So the loaded/failed counts are 0 and 1 for both. Altitude check: not possible on these runs.

## 5. Plan 1887 Outcome

Its altitude line now says the 3,822.7 m difference was environmental (plan 1891: both commits give 4,029.3 m with the same arguments).

## 6. Build and tests

- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors (after the renderer fix).
- Quick tier (`PERIAPSIS_KSP_INSTALL` = the reference install): Data 1335 passed, ModHost native 277 passed, Sim 6192 passed (1 skipped), 0 failed. Three `Passed!` lines.
