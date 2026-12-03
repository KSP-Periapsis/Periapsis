# 1631: modhost native DLL layer, slice 19 (restricted binary formatter, ModuleManager ends cleanly, part effect events, four DLLs whole, Kerbal Actuators)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1631-modhost-slice19`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1631-modhost-slice19-task.md`. **Builds on:** plan 1630 ("Not done (next slice)").

## Goal
1. (a) SCANsat's coverage save without the .NET binary formatter: our own restricted reader and writer of the published stream format.
2. (b) ModuleManager stops cleanly: no exception, no hung thread, no walk of the install.
3. Part effect events from our sim reach SmokeScreen's effect behaviours.
4. Census: the missing members that keep a whole DLL from binding first.
5. An eighth mod with a DLL, run with 0 exceptions in its natural scene.
6. SCANsat's tool-strip title cut to "SCA"; the quick-tier counts in this Outcome.

## Decisions (owner, 2026-11-13; taken, recorded here)
- **(a)** The .NET `BinaryFormatter` stays disabled. A restricted reader and writer of the binary-formatter stream format ([MS-NRBF], publicly documented)
  that accepts only the primitive types and arrays SCANsat actually writes and refuses every other record, supplied through the stand-in so SCANsat's save
  and load call ours.
- **(b)** The GameDatabase root stays GameData. ModuleManager's patching thread is not needed (our sim applies the patches). It must stop cleanly. Chosen:
  give its mod-list step what it needs without a walk of the install (see Design) rather than make the layer report patching as done, because the first is
  the original's own path to the end of the thread (it finishes, logs "Done patching" and its post-patch loader sees it finished), while a reported "done"
  would leave its thread stopped part-way and its state half set [P].

## Provenance (unchanged from 1610)
Mod DLL metadata (`modsigs`, the census), the mods' own config and data files, the engine vendor's public script reference, and [MS-NRBF] for the stream
format. Values were measured by running the mods' own code from the outside: ModuleManager's enum constant by giving the root's child each value in turn,
SmokeScreen's emitter needs by building its emitter by hand with chosen arguments, what SCANsat writes by counting the stand-in's calls. No original or
engine-vendor assembly was opened; no decompiled source was read; no mod's method body was read.

## Design
- **Restricted formatter (a).** `Stubs/Assembly-CSharp/Serialization.cs`: `RestrictedBinaryFormat.Write`/`Read` know the header, `ArraySinglePrimitive`,
  `BinaryArray` (single and rectangular) of primitives, `MemberPrimitiveTyped` and the end record; the primitive codes for bool, byte, sbyte, the integer
  widths, float and double. Every other record (any class record, a library record, strings, object arrays, references) and any other primitive code
  (char, decimal, date, string) is refused with `NotSupportedException` before anything is made; an array longer than the bytes left in the stream is
  refused before it is allocated. A class `System.Runtime.Serialization.Formatters.Binary.BinaryFormatter` (the name a mod binds) in the stand-in calls it.
  `Runtime/ModAssemblyRewriter.cs` points a mod DLL's TypeRef of that type at its `Assembly-CSharp` AssemblyRef when the DLL loads (one coded index; names,
  member references and code unchanged); such a DLL loads from the rewritten bytes (`NativeModLoadContext.LoadMod`), and `GameHooks.AssemblyPaths` keeps
  its file for the loader list (its own `Location` is then empty). Of the 27 corpus DLLs one has the reference (SCANsat.dll) [C: `ModAssemblyRewriter`
  rewrote only it]. What SCANsat writes, measured: one `System.Byte[]` per body per save, read back as `System.Byte[]` [C]; nothing else was asked of it.
- **Scenario persistent fields.** The save took SCANsat's coverage for a pre-19 save and ran its legacy conversion (logged "Version < 19.0 detected"),
  because scenario modules lost their `[KSPField(isPersistant)]` values: the provider called `OnSave`/`OnLoad` only. `ScenarioModule.Fields`/`Load`/`Save`
  now read and write them, as a part module does [P], and the provider calls `Load`/`Save`.
- **ModuleManager (b).** Two measurements by its own thread's exceptions: its mod list takes the database root's first child of `DirectoryType` 3 (a child
  typed 3 passed, 0, 1, 2, 4, 5, 6 did not) [C], and its patch extraction one of that type named "" [C]. `UrlDir.DirectoryType.GameData` is now 3 (the
  other values stay [H]); the root's `children` gets one empty child of that type and name (no files, no folders). ModuleManager lists the loaded DLLs,
  extracts and applies 0 patches through all its passes, saves its cache and its thread ends; its post-patch loader stays on the load screen. The test
  install now has a `Physics.cfg` (ModuleManager reads it; every install has one).
- **Part effect events (goal 3).** A hosted part keeps its EFFECTS node (`Part.PeriapsisDeferEffects`) and builds it on its first effect event or first look
  at its list, so the scene's addons exist first (measured: built with the part, SmokeScreen's emitter was registered with no manager). Each group's child
  node whose name an `[EffectDefinition]` class of a loaded mod gives (`Runtime/EffectTypes.cs`) becomes that class on its own object under the part,
  loaded from its node, then initialised [H: that order]. `Part.Effect(name, power, index)` calls `OnEvent(power, index)` on each, `Part.Effect(name)`
  calls `OnEvent()`. The stand-in `ModuleEnginesFX` raises engage/disengage on an ignition change, flameout when it starts, and every tick running and
  power at the thrust share (direct throttle and spool when named) [H: which value each event carries]; its effect names default to the group names (the
  B9 jet pods' EFFECTS groups are named running, power, engage, disengage, flameout and set no effect name field) [P]. `GameDatabase.GetModel(url)` gives
  the .mu file's object tree (inactive, built once per url); a particle emitter in the file becomes a `KSPParticleEmitter` with the file's settings (its
  five-colour animation too) plus a `ParticleSystem` and its renderer [P: SmokeScreen's emitter took a system, renderer and emitter and threw a null
  reference while the model's object had only the emitter; an empty colour list threw an index error in its per-frame step]. Adding a particle system adds
  its renderer (`RequireComponent`) [P]. The vessel's and each part's `atmDensity` come from the mirrored pressure and the vessel's air temperature [P].
- **Census (goal 4).** `Stubs/Assembly-CSharp/GameMisc.cs`: `ModuleScienceConverter.powerRequirement`, `ModuleScienceLab.processResources`/`IsOperational`
  [H], `ModuleResource.amount`, `DirectionTarget`, `KSPModule`, `MonoUtilities.RefreshContextWindows` (nothing to do: our part window reads the fields each
  frame) [P], `PauseMenu.isOpen` (false: the head does not step the layer while paused) [P], `OrbitDriver.pos` (a field, not mirrored) [H],
  `KSP.UI.Dialogs.FlightResultsDialog.isDisplaying` (false), `KSP.IO.IOUtils.GetFilePathFor`/`File.Exists`/`File.ReadAllBytes` (reads under the DLL's
  folder's `PluginData` [P]; nothing is written). `GameSettings.BRAKES`/`TRANSLATE_UP`/`TRANSLATE_DOWN` (B, I, K [P]) and those `KeyCode` values [P].
  Physics: `ForceMode`, `Rigidbody.AddForce`/`AddForceAtPosition` with a mode, `MeshCollider.convex`, `Collision.collider`, `Joint.connectedBody`,
  `ConfigurableJoint` and `ConfigurableJointMotion` (kept; nothing is simulated). `Rect.Contains(Vector3)`, `RenderTexture.antiAliasing`,
  `GUIContent(Texture, string)`, `GUILayout.RepeatButton(Texture, ...)`.
- **Eighth mod (goal 5): Kerbal Actuators.** Why: it was 33 references short of binding whole, all of them small, and its modules sit on popular corpus
  parts (Near Future Aeronautics' turboprops, propfans, lift fans and VTOL engines: `WBIPropSpinner` 12, `WBIRotationController` 14, `WBIHoverController`
  5 config uses), whose natural scene is a flight.
- **Title (goal 6).** `ExternalGuiLayer`: a window title wider than its window is set smaller to fit, down to 6 px, with 4 px margins, centred.

## Outcome (2026-11-13)
- **Census, 27 of 27 corpus DLLs load.** Game-side references present 9,341 to **9,385 of 10,397**; types **3,307 of 3,348** (unchanged); methods 19,792 to
  **19,812 of 21,172**; distinct missing members 1,056 to **1,012**. Whole now: Dynamic Battery Storage **412 of 412** (399 of 399 methods), Near Future
  Electrical **427 of 427** (233 of 233), SCANsat's MechJeb bridge **69 of 69** references (37 of 40 methods: the rest name MechJeb, not installed),
  Kerbal Actuators **496 of 496** references (341 of 343 methods).
- **(a)** `RestrictedBinaryFormatTests` 5 of 5: round trips (byte[], short[3,4], float[2,2], int, bool[]), a byte array written byte for byte as the
  published single-primitive-array record, refusal of a class record naming `System.Diagnostics.Process` and of record types 1, 5, 6, 12, 16, a non-primitive
  item type, the string code and a length longer than the stream [C]; across the corpus only SCANsat.dll is rewritten, one type reference [C].
  `ScansatFlightTests.Coverage_saved_and_loaded_...`: scan 300 s at 50x, save, a new provider and flight load the text: all **64,800 of 64,800** cells equal
  (135 scanned), 0 exceptions [C]. SCANsat's reported percentages differ after the load (0.2618 saved, 0.3272 loaded for the same cells: its running
  count is refreshed on its own schedule [H]). Before the persistent-field fix the load ran SCANsat's legacy conversion and reset the coverage, so the
  equal cells come from the load, not from memory [C]. The binary formatter's log lines: harness `science -science-script scansat` **0** (7 in slice 18);
  every modhost test that tolerated them now asserts no exception at all.
- **(b)** `ModuleManagerLoaderTests`: the patching thread runs to its end, status "ModuleManager: 0 patches applied (0 %)", its log "Done patching",
  **0** exceptions, the post-patch loader on the load screen [C]. No walk of the install: the GameData child it reads is empty [C by construction].
- **Goal 3.** `SmokeScreenEffectsTests`: the jet pod's running group holds SmokeScreen's `ModelMultiShurikenPersistFX`; 151 effect events in 3 s of burn;
  the emitter is built from the effect's .mu (`smokejet`), registered with SmokeScreen's manager (1), its emission follows the power (minimum 45 idle to
  49 at full power) [C]; 0 exceptions. **Particles: 0 recorded by the mod's own loop** in 3 s; one call of the emitter's per-frame step by hand records
  one, so the stand-in records them and the manager's loop does not reach the emitter here [H why]. Nothing is drawn in the head.
- **Goal 5.** `KerbalActuatorsFromDllTests`: the turboprop's `WBIPropSpinner` (two of them) turns `Propeller01` 190 deg in the first second, 10,052 deg by
  4 s with the engine spooling to 0.59 output, then no further turn of that transform (it switches to its blurred rotor [H]); **0** exceptions [C].
- **Goal 6.** The tool strip's title (the window's name, `SCAN_Toolbar`, in a 47 px window) now shows "SCAN_Toolba" at 6 px (`science-scansat-flight.png`)
  [C by eye]: the last letter is still cut; the window is the mod's size.
- **Harness** `science -science-script scansat` (`PERIAPSIS_MODHOST_NATIVE_MODS=SCANsat`, the corpus copied to `C:/tmp/w1631i`, background, Dummy audio, 30 fps,
  low quality): 8 of 8 checks ok, 0 exceptions and 0 binary-formatter lines in the log.
- **Tests.** Modhost with the corpus **90 of 90** (89 in the full run plus the corpus rewrite test, run on its own). Quick tier (`Tier!=Install&Tier!=Slow`):
  ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped). Builds `--no-incremental`: 0 warnings, 0 errors (sln and Godot).

## Guesses left in
- Every value-only stand-in marked [H] above; the effect event values and build order; the other `DirectoryType` values.

## Not done (next slice)
- SmokeScreen's manager loop does not emit (find which input stops it); drawing recorded particles in the head.
- A title that does not fit even at 6 px (ellipsis or a tooltip).
- Census: 1,012 distinct members still missing (Restock, B9PartSwitch, Firespitter, SystemHeat, Contract Configurator, RasterPropMonitor the largest).
- SCANsat reading a save written by the original game (the reader follows the published format; not tested against such a file) [H].
