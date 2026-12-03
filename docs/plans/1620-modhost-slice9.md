# 1620: modhost native DLL layer, slice 9 (load census, a fourth mod, scenes beyond the flight, scenario modules)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1620-modhost-slice9`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1620-modhost-slice9-task.md`. **Builds on:** plan 1619 ("Not done").

## Goal
1. A broad load census of every mod DLL in the corpus (types that load, methods that compile, stand-in members missing, with denominators), and the
   stand-ins it ranks highest added.
2. A fourth mod's part module from its DLL compared numerically with our port.
3. Toolbar buttons in the editor and the space centre; hover callbacks.
4. Addon start scenes beyond the flight, and scenario module persistence (`OnSave`/`OnLoad` into the save) for at least one mod.

## Provenance (unchanged from 1610)
Mod DLL metadata only (`modsigs`, and the census, which reads the same tables with `System.Reflection.Metadata`; the census also compiles the mods' methods
with `RuntimeHelpers.PrepareMethod`, which runs nothing), the engine vendor's public script reference, our own sim. No original or engine-vendor assembly was
opened, loaded or reflected over; no decompiled source was read. Every stand-in member added is one a corpus DLL references, with that signature.

## Design
- **Census** (`modhost/Runtime/NativeLoadCensus.cs`, `ModLoadCensusTests`). All 27 corpus DLLs load into one context (the original loads all plugins into
  one domain [P]). Per DLL: types loaded of types defined; non-generic methods with a body that the JIT compiles, of those tried; member references into a
  stand-in assembly that our stand-in defines (same declaring type or a base, same name, same printed parameter and return types; fields as fields), of those
  referenced; the DLL's `[KSPAddon]` start values and `[KSPScenario]` classes from the attribute blobs. Missing members are ranked by how many DLLs reference
  them. A reference into an assembly we do not stand in for (`UnityEngine.UI`, `UnityEngine.AssetBundleModule`, ...) is not counted in the denominator.
- **Stand-ins picked from the census** (`Stubs/Assembly-CSharp/Loader.cs`, `UniLinq.cs`, edits elsewhere): the plugin list (`AssemblyLoader.loadedAssemblies`,
  a static **field**: as a property it gave `MissingFieldException`, 12 DLLs), `GameDatabase.GetConfigs`/`GetConfigNodes`/`ExistsConfigNode` with `UrlDir.UrlConfig`
  (from our config database, patches applied; url is the file path without extension plus the type [P]), `KSPUtil.ApplicationRootPath`, `Vector3d` maths and
  mixed operators, `Vector2d`, the `Vector2`-to-`Vector3` conversion declared on `Vector2` (8 DLLs bind it there), `Color32`, `Vector4`, `Sprite`, `Screen`
  (1920 x 1080 [H]), `Random` (fixed seed [H]), `Debug` overloads with a context, `KSPAssembly` with a revision, 21 `GameEvents` fields, `EditorLogic.fetch`/
  `ShipConstruct`, `IPersistenceLoad`/`IPersistenceSave`, the game's own `UniLinq.Enumerable` (forwarding to System.Linq), the rest of `DictionaryValueList`.
  An addon whose constructor or Awake throws is now logged and skipped (SCANsat's settings addon stopped every later addon before).
- **Fourth mod.** Near Future Spacecraft's `ModuleAdvancedColorChanger` (NearFutureUtils.dll), the cabin lights of `command-25-1`. It colours only renderers
  whose material answers `HasProperty(shaderProperty)`; a stand-in material answered only properties it had been given, so it found 0 renderers. Model objects'
  materials now declare the part shaders' colour properties (`_Color`, `_EmissiveColor`, `_BurnColor`, `_TemperatureColor`; `_EmissiveColor` [P] from the
  material blocks our .mu reader decodes, the others [H]), and a material instance copies them.
- **Scenes** (`IExternalModuleProvider.EnterScene`/`SceneStep`, `ExternalScene`). Leaving a scene: `onGameSceneLoadRequested`, its scenario modules save, its
  addons go unless `DontDestroyOnLoad` was called on them (now recorded), the toolbar is torn down (`onGUIApplicationLauncherUnreadifying`, `...Destroyed`,
  buttons' onDisable) [P]. Entering: scene flags, scenario modules made and loaded, addons whose start matches (a "once" addon once per scene), `onLevelWasLoaded`,
  one tick (their Start), the toolbar Ready, `onLevelWasLoadedGUIReady` [P order; interleaving within a frame H]. "Instantly" addons start with the world
  before the main menu's [P]. The flight's first step from another scene enters the flight scene in that step; without any scene named, the old first-step start
  stays. The composite start values are the corpus's compiled constants: **-4** (5 addons in SystemHeat, Dynamic Battery Storage, Kerbal Actuators) = flight
  and editor [P], **-5** (SCANsat's toolbar, SystemHeat's raycast manager) = flight, editor and space centre [H]; -3 (all game scenes) and -6 (flight and
  space centre) occur in no corpus DLL [H]. Plan 1610's 100 to 103 were guesses no DLL used.
- **Scenario modules.** `[KSPScenario]` classes are registered; in each of their target scenes one is made, `OnAwake`, then `OnLoad` with its saved node (an empty
  `SCENARIO` node the first time). `SaveScenarios` writes every saved node as `SCENARIO { name, scene, ... }`; `LoadScenarios` reads them. The head keeps them in
  the game folder's `modscenarios.cfg` (`GameFolder.Read/WriteExternalScenarios`), read when the game starts and written at each scene start [P: the original
  saves on a scene change].
- **Toolbar in other scenes; hover.** `ToolbarHover(key, over)` runs onHover/onHoverOut. Godot: `Ui/ExternalSceneHost` (one in the hub's view, one over the
  editor) ticks the provider at 30 Hz, draws its IMGUI windows and shows its toolbar buttons at the right edge with hover; the flight's rail buttons call hover
  too. `Hub/Boot.ModScenes.cs` enters the space centre on the hub and on the editor's return, the editor on its opening; all of it is idle without a provider.

## Acceptance
- Census test: 27 of 27 DLLs listed; DMagic, Near Future Electrical, Near Future Solar load all types.
- `NearFutureColorChangerFromDllTests`: position and colour within one tick of fade (0.02) and 0.05 of the port.
- `ModScenesTests` (fixture mod, quick tier): an addon of the -5 start runs in space centre, editor and flight, destroyed between; its button in each, hover
  callbacks, its window from the button; a scenario module's node kept across scenes and into another provider.
- `ModScenarioTests` (corpus): DMagic's science scenario round trip; the first flight step enters the flight scene; the space centre and editor toolbar count.
- Harness `editor-part-mods -mods-scene-toolbar`, `science -science-script dmagic`; quick tier three `Passed!` lines; no new warnings.

## Outcome (2026-11-11)
- **Goal 1, census.** Before the new stand-ins: types **3,156 of 3,348**, methods compiled **14,556 of 18,475**, stand-in references present **5,545 of 9,906**,
  2,853 distinct missing. After: types **3,183 of 3,348**, methods **15,331 of 18,885** (the denominator grew: 27 more types load, so their methods are tried),
  references **6,031 of 9,906**, 2,709 missing. Methods that fail to compile: 3,919 before, 3,554 after (-365). DLLs loaded 27 of 27. Largest gains: SCANsat
  549/981 to 1,024/1,278 methods (114 to 129 of 142 types), ModuleManager 236/379 to 288/387, Firespitter 374/539 to 435/606, DMagic 1,056 to 1,068 of 1,111.
  Top of the list now: `ModuleEngines` (10 DLLs), `Camera` (10), `KeyBinding`, `ModuleEnginesFX`, `PhysicsGlobals`, `UISkinDef`, `Object.Instantiate<T>`,
  `RectTransform` (7 each), `ConfigNode.nodes`/`values` lists, popup dialogs (6).
- **Goal 2, fourth mod.** Cabin lights of `command-25-1` switched on from the DLL's own `ToggleEvent`, sampled every 0.2 s for 1.6 s: DLL position and colour
  **equal to the port's to 4 decimals at every sample** (e.g. 0.4 s: position 0.320 both, colour (0.686, 0.320, 0.065) both; full at 1.4 s, (1.000, 1.000, 0.700)
  both); worst difference 0.0000; 0 exceptions. Before the material fix the module found 0 renderers.
- **Goal 3, toolbar in other scenes.** Corpus counts (`ModScenarioTests`): Dynamic Battery Storage in the editor: 3 addons, **1 button** (its systems monitor,
  `DynamicBatteryStorage/UI/toolbar_off`); its press opens no IMGUI window (its window is a prefab UI of `UnityEngine.UI`, not stood in). SystemHeat in the
  editor: 4 addons, 0 buttons (its UI needs `UnityEngine.AssetBundleModule`); SCANsat in the space centre: its toolbar addon starts but throws on missing
  members (0 buttons); Near Future Electrical and Kerbal Actuators: no editor button. Fixture mod: button and window in all three scenes, hover callbacks in order.
  Harness `editor-part-mods -mods-scene-toolbar` (DBS): editor scene, 3 addons, the button inside the window with its picture (`editor-mod-toolbar.png`),
  hover reaches the provider; back in the hub the provider is in the space centre, the editor layer hidden, 0 hub buttons (`hub-mod-toolbar.png`). 0 failures.
- **Goal 4, scenes and scenarios.** DMagic's `DMScienceScenario` (scenes 7, 5, 8, 6 from its blob): a record taken in flight through its own
  `RecordNewScience("Magnetometer Report from orbit", 5, 1, 4, 10)` is written by its `OnSave` on the way to the space centre, carried in the save text, and read by
  its `OnLoad` in a new provider: count 1, base 5, subject value 1, science 4, cap 10; 0 exceptions (3 `DictionaryValueList.Clear` misses before). From the space
  centre, the first flight step enters the flight scene with Near Future Electrical's 2 flight addons and 2 buttons.
- **Harness dmagic** (both mods, layer on): 24 of 24 checks (unchanged). **Modhost tests with the corpus 34 of 34** (27 before).
- Tests added: `ModLoadCensusTests` (1), `NearFutureColorChangerFromDllTests` (1), `ModScenesTests` (2, quick tier), `ModScenarioTests` (3); the task doc's Runs
  table lists every run. Quick tier and warning count were not recorded by this plan (this line used to point at the task doc, which pointed back here);
  plan 1621 records them for the branch that contains this plan.

## Guesses left in
- Composite start -5 = flight, editor and space centre [H]; -3 and -6 [H]. Scene change order within a frame [H]. Scenario save on each scene start [P].
- `Screen` 1920 x 1080 [H]; `Random` fixed seed [H]; `UrlConfig.url`/`name` [P]; `AssemblyLoader` lists only the mods' assemblies [H]; `EditorLogic.fetch` null and
  `ship` empty (the editor's craft is not mirrored) [H]; part-shader colour properties other than `_EmissiveColor` [H].
- The census's member match is by name and printed signature; it does not model the runtime's own resolution rules for every generic case [P].

## Not done (next slice)
- Assemblies we do not stand in for at all (`UnityEngine.UI`, `UnityEngine.AssetBundleModule`, `UnityEngine.UIModule`): Dynamic Battery Storage's and
  SystemHeat's windows need them; the census does not count those references yet.
- `ModuleEngines`/`ModuleEnginesFX`/`ModuleRCS` stand-ins (10, 7 and 3 DLLs; Near Future Propulsion's engines).
- The tracking station and main menu scenes in the head; the editor's craft mirrored into `EditorLogic.ship`.
- Text areas do not wrap; no selection or clipboard (from 1619).
