# 1916: OPM's shader strip (Neidon, Sarnus, Urlum) and the on-demand map failures

**Status:** on branch `1916-opm-maps-shader-strip` (from `origin/experimental-native-modssupport` at `012c0f89`). Code change in `modhost/` only (a stand-in's contents and one test). Committed on the branch, not pushed.

## 1. Question

Plan 1904 measured Kopernicus with Outer Planets Mod (OPM) in the native host: 32 of 32 bodies load. The same run logged 21 `[OD] ERROR: Failed to load map ... PluginData/<body>_color.dds` / `_height.dds` lines and 3 `[Kopernicus] Error stripping shaders!` lines. The brief asks why each fails and for both counts at 0.

## 2. Measurement

`-harness launch`, install `<modtest-install>` (read only), `PERIAPSIS_MODHOST_NATIVE=1`, `PERIAPSIS_MODHOST_NATIVE_MODS` and `-mods` the 60-entry list of plan 1891, `-mod-log info`, `--audio-driver Dummy --max-fps 30`, fresh `-saves` and `-content-settings` per run, `--log-file` in the run folder. Counts are over the whole `godot.log` after the run ended (`harness-launch.json` written).

| run | commit | bodies loaded (of 32) | `[OD] ERROR: Failed to load map` | `Error stripping shaders!` |
|---|---|---|---|---|
| A | `b31c13c4` (plan 1904) | 32 | **0** | **3** |
| B | `012c0f89` (origin head, before this plan) | 32 | **0** | **3** |
| C | `012c0f89` + this plan's change | 32 | **0** | **0** |

Run B is the state this branch starts from; run C is the fix. The brief's "21" was not reproduced in any run here (A, B or C). The on-demand loader does log its `[OD] Adding for sphere <body> map named ...` line for 24 maps in every run (one per map of the 15 OPM bodies), but no `Load` is attempted in a launch scenario (section 3). The local checkout the brief was written against (`7fa43af9`) is an ancestor of origin and does not load any body (it predates plan 1904), so it cannot be the source of the 21 either. Section 5 asks for the log the 21 came from.

## 3. The on-demand map failures (not reproduced)

Read from `Kopernicus.dll`'s IL (`System.Reflection.Metadata` scan, not decompiled source):

- The error text is `Kopernicus.OnDemand.MapSODemand.Load`: it calls `KSPTextureLoader.TextureLoader.LoadCPUTexture` for the map path (`OPM/OPM_Textures/PluginData/<body>_color.dds`), waits on the handle, and on a throw logs `[OD] ERROR: Failed to load map ... at path ...` and then `Debug.LogException`.
- The texture comes from the bundle `OPM/OPM_Textures/opm_textures.unity3d` (the texture loader's `AssetBundle` config). `KSPTextureLoader`'s own bundle reader does the work (`BundleIndex.LoadTextureAsync`, `Lz4`, `VfsReader`), and the Periapsis side reads the same bundle with its own reader (15 colour maps in the launch log), so the file is readable.
- `MapSODemand.Load` runs only when a PQS sphere reaches `PQSMod_OnDemandHandler` (`OnSphereStartedPreInit`, `OnSphereActive`, `OnQuadPreBuild`, `OnVertexBuildHeight`) or when `OnDemandStorage.EnableBody` runs. The launch scenario reaches none of these for the OPM bodies (the log shows the `Adding` lines and no `[OD] --> EnableBody` line), which is why no failure is logged here.
- So the failing stand-in call is the `KSPTextureLoader` bundle path; its exception text (the `LogException` after the error line) is not in any log this plan could produce. Not changed here: a fix without the exception would be a guess. The census's open `Kopernicus` gaps that sit on the map path (plan 1887 section 1, items 3 and 4: `MapSO.GetPixelColor32` return type, `DDSHeader.dwCaps`/`dxgiFormat`) are on `MapSODemand.GetPixelByte` and `OnDemandStorage.LoadTexture` (DDS files on disk), not on the bundle path that calls `Load`.

## 4. The shader strip (fixed)

`Kopernicus.Configuration.Body.Apply` strips the shader of a body whose template is Jool (`OriginalBody.scaledVersion.name == "Jool"`, version minor > 9, body name not Jool). It then calls, inside a try:

- `GasGiantMaterialControls(GeneratedBody)`: `GeneratedBody.scaledVersion.GetComponents<MonoBehaviour>()`, takes entry **3**, and requires its name to equal the object's name, else throws;
- `MaterialBasedOnGraphicsSetting(GeneratedBody)`: the same array, entry **2**;
- `DestroyImmediate` on both; `Debug.Log("New Jool detected, shaders stripped!")`.

Any exception is caught and logged as `Error stripping shaders!`. The stand-in's Jool scaled object (`StockSystemPrefab.ScaledVersionOf`) had three components (`Transform`, `MeshFilter`, `MeshRenderer`) and no `MonoBehaviour`, so the array was empty and entry 2 threw. The three bodies built from Jool are Neidon, Sarnus and Urlum (`OuterPlanets/*.cfg`, `Template { name = Jool }`); the three log lines come before their `Kopernicus body loaded` lines.

**Change** (`modhost/Runtime/StockSystemPrefab.cs`, `ScaledVersionOf`): the Jool object carries four `ScaledSpaceFader` components. The fader draws nothing without a colour map (`ScaledSpaceFader.r` makes a renderer only when `PeriapsisMainTexture` is set, and Jool's is not), so the four are inert. The stock count of behaviours on a gas giant's scaled object is not read off the install [H]; four is the least that the mod's reads need.

## 5. Test

`modhost/Tests/StockSystemPrefabTests.cs`: `Jool_scaled_version_and_its_clone_carry_four_behaviours_named_as_the_object`. It asserts `GetComponents<MonoBehaviour>()` has at least four entries with entry 3 named as the object, on the Jool object and on a `UnityEngine.Object.Instantiate` clone of it (the clone Kopernicus makes for a body built from Jool). It fails on the plan 1916 base (three components, zero behaviours).

## 6. Results

- Targeted: `modhost` `StockSystemPrefab*` and `KopernicusStandIn*` filters: 77 passed, 0 failed.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`, `PERIAPSIS_KSP_INSTALL` = the reference install), last run on the final tree: Data 1335 passed; ModHost native 330 passed, 7 skipped; Sim 6196 passed, 1 skipped; 0 failed; three `Passed!` lines; 0 `warning CS` lines.
- `dotnet build godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors.
- Harness run C: 32 bodies loaded, 0 stripping errors, 0 on-demand failures, flight at 4,029.302 m (the same altitude as plan 1891's runs).

## 7. Open (and what the brief asked, against it)

- Brief's targets: "both counts to 0". Shader strip: 3 to 0 (run C). On-demand failures: 0 before and after in every run here, because the failure did not occur in this environment (section 2), so no on-demand fix was made.

- **The 21 on-demand failures.** Not reproduced at `012c0f89` or `b31c13c4` with the launch scenario. To close this: the `[OD] ERROR: Failed to load map` line of the run that logged them, and the `LogException` text after it (the exception type and message). With those, the stand-in call is named and the fix is a stand-in change on the bundle path.
- The Kopernicus log file lock (plan 1895): `Kopernicus.log` is in use by another process during the run (one `IOException` at start-up). It does not affect the counts above.
