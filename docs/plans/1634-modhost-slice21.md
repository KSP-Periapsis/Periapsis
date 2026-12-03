# 1634: modhost native DLL layer, slice 21 (census blind spots closed; Firespitter from its DLL; SystemHeat, RasterPropMonitor and DMagic bind whole)

**Status:** done on the experimental branch `experimental-native-modssupport` (never merged to `main`).
**Branch:** `1634-modhost-slice21`, squashed onto `experimental-native-modssupport`.
**ADR:** ADR-020 (branch scope). **Task doc:** `1634-modhost-slice21-task.md`. **Builds on:** plan 1633 ("Not done (next slice)").

## Goal
1. The census's blind spots of slice 20: static-vs-instance mismatches, and calls on stand-in types to members inherited from core-library base types. Fix
   what it newly finds.
2. Firespitter: a `UnityEngine.VehiclesModule` stand-in and its other missing members; its DLL modules on a corpus part running with 0 exceptions in flight.
3. SystemHeat, Contract Configurator, RasterPropMonitor: as many members as possible; at least one more of them whole and running in its scene.
4. B9PartSwitch: its tooltip prefab; its variant switch in the editor reaching the layer.
5. On down the census by mod; every corpus DLL reported (binds whole, runs with 0 exceptions).

## Provenance (unchanged from 1610, one addition)
Mod DLL metadata (`modsigs`, the census), the mods' own config and data files, the engine vendor's public script reference, ModuleManager's published
post-load contract. Values were measured by running the mods' own code from the outside (counters and listeners in the stand-ins, one input at a time).
No original or engine-vendor assembly was opened; no decompiled source was read. **Addition:** the census's IL pass walks the mods' method bodies
mechanically for opcodes and tokens only (which game member an instruction names, whether a field access is static, the receiver's declared type); it
prints member names, never an instruction sequence, and no body was read by a person. `modsigs` now also prints the MethodSpec table (generic method
instantiations) and the user-string heap (literals), both metadata.

## Design and findings
- **Census blind spots (goal 1).** A method reference carries its static flag (signature header); a field's comes from the IL (`ldsfld` family or `ldfld`
  family). A call into a core-library type whose receiver is a plainly loaded value of a game-side type (a call result, a field or a local just before the
  call's simple arguments) is a base-type reference: the stand-in must derive from or implement that type [P: a receiver built by a longer expression is
  missed, never misattributed]. Measured on B9PartSwitch: `BaseEventList : base List`1` is seen and present; `EditorLogic.get_RootPart` is seen static [C].
  Three more blind spots turned up while fixing and were closed the same way: a type's kind (class or value type, as signatures name it: `FlightEvents` was a
  class, Firespitter's signatures say value type); attribute named arguments by name, kind and type (a missing `KSPEvent.groupStartCollapsed` made reading
  the attribute throw and lost all of SystemHeat's reactor events; `UI_Control.affectSymCounterparts` is a `UI_Scene`, not a bool); a field reference resolves
  on the named class only (SystemHeat's harvesters threw "field not found" for `impactTransformCache` declared on a base) [C]. The census now names each
  uncompiled method and type-load reason (`UNCOMPILED` lines): that is how an override that reduced access (`GetMessageComplete`, public in the stand-in,
  protected in Contract Configurator) was found, which had stopped 33 of its types loading [C].
- **Fixed from them.** Seven static/instance flips (`Funding.CanAfford`, `DiscoveryInfo.GetSignalStrengthCaption`, `EditorLogic.SortedShipList`,
  `InternalProp.FindHeirarchyTransform` static; `FlightGlobals.SetVesselTarget`/`vesselTargetDirection`, `PhysicsGlobals.LoadDatabase` instance), kinds
  and attribute members above, `KSPAction.guiName` a field, `CustomParameterUI.title`/`toolTip` properties, `stepCount` an int. **`UI_Scene` was wrong:**
  Editor is 1 and Flight 2 (B9PartSwitch's editor-only selector sets scene 1) [P].
- **Firespitter (goal 2).** `UnityEngine.VehiclesModule` stand-in (`WheelCollider`: kept values, `isGrounded` and `GetGroundHit` from the host's ground cast
  [P]), `JointSpring`, `WheelFrictionCurve`, rigid body and engine value members, `AeroAndWheels.cs`. Firespitter.dll binds whole (786/786, 122/122 types,
  775/775 methods). Running its biplane engine (`FSengineSounds`, `FSengine`, `FSplanePropellerSpinner`, `FSalternator`) needed three layer changes, each
  measured: its sound module threw in `OnStart` on never-assigned `FXGroup` fields, so the prefab copy now makes a null serializable class, array or list
  empty (the engine's documented "no null" rule [P]; filled two levels deep only [H], since ten levels of a self-nesting class hung a test run at 3 GB);
  `FSengine` stayed off, so staging (our sim lighting the part) sends `OnActive` to every non-stock-engine DLL module once [P]; the player's throttle is the
  active vessel's (`FlightInputHandler.state`). After: ignited, RPM 200.8 after 5 s, **0 exceptions** [C]. Its `requestedThrottle` reads 0 [H: not found].
- **SystemHeat (goal 3).** New stand-in `Assembly-CSharp-firstpass` (the line library its overlay uses, kept not drawn), `Jobs.cs` (native arrays, job
  handles, transform jobs and batched ray casts run at once [P]), drills, thermal record, vessel values. Binds whole (911/911, 846/846 methods). On Near Future
  Electrical's small reactor: 509 exceptions before the attribute fix, **2** after, both in the fuel container's `ChangeTransferMode` (a null reference once
  per start). Ruled out by measurement: its part window (made non-null: same), name lookups of fields/events/actions (`PeriapsisMiss`: none missed),
  resource lookups by id and definitions by name (none missed). Cause not found [H].
- **RasterPropMonitor and Contract Configurator (goal 3).** RPM binds whole (1,588/1,588, 234/234 types, 1,747/1,747 methods): `IvaAndFlightInfo.cs` (orbit
  directions, anomalies and node angles from the elements [P], the rest kept or "none"), a `WWW` stand-in for its local shader bundle, font glyphs [H],
  mesh ranges, materials by id. Not run: it needs an IVA scene the layer does not build. Contract Configurator: `CareerContracts.cs` (crew enums and roster,
  contract and parameter state, launch sites, progress nodes, tech states); types 721 to **736 of 737**, methods 3,923 of 4,469 to **4,472 of 4,653**, refs
  1,073 of 1,521 to **1,429 of 1,740** (new measure). Not run (its space-centre scene needs the contract system the layer lacks).
- **B9PartSwitch (goal 4).** Its tooltip prefab is built (the title-and-text prefab has the "Title" and "Text" labels its literals name); its editor scene
  threw "Could not find FieldVariantSelector prefab" until `UIPartActionController.fieldPrefabs` held a variant selector prefab (now a field item). Its
  subtype index (its own selector control) is an editor slider: a mod's own control on an int field takes the count from an int member named after the field
  (`currentSubtypeIndex` and `SubtypesCount`) [H: a naming rule]; `UI_ChooseOption` gives its options. Test: set to 2, the DLL holds 2. Harness
  `editor-part-mods -mods-dll-slider` (B9 variables): the window shows 2, the saved craft carries `currentSubtype = LFO`, it loads back; passed, 0 exceptions
  from the mod. The saved module node lists `currentSubtype` twice [H: likely B9's own save plus the layer's field save; not checked].
- **DMagic and MechJebRPM (goal 5).** DMagic binds whole (940/940, 1,111/1,111). MechJebRPM's refs are whole (146/146) but it needs MechJeb, which the corpus
  lacks.

## Outcome (2026-11-13)
- **Census, 27 of 27 DLLs load.** The measure now counts more reference kinds (kinds, base types, named arguments), so its denominator grew. Slice 20: refs
  9,483 of 10,397, types 3,316 of 3,348, methods 20,070 of 21,306, missing 914. This slice, same corpus: **game refs 11,943 of 12,300; types 3,341 of 3,348;
  methods 21,155 of 21,646; distinct missing 357.** The new checks found 7 static mismatches, 1 kind mismatch, 9 named-argument faults and 1 access fault before fixing.
- **Per corpus DLL** (binds whole = every game reference present and every type loads; runs = 0 exceptions from the mod's code in a test or harness):

| DLL | binds whole | runs, 0 exceptions |
|---|---|---|
| 0Harmony | yes (no game refs) | untested |
| HarmonyInstallChecker | yes | untested |
| B9AnimationModules | yes | yes |
| B9PartSwitch | yes | yes (flight and editor; it logs its own duplicate-tank-type errors) |
| CC_RemoteTech | no (needs RemoteTech, absent) | untested |
| ContractConfigurator | no (1,429/1,740 refs) | untested |
| KerKonConConExt | no (refs whole; 13 methods need Contract Configurator) | untested |
| DeployableEngines | yes | yes |
| DMagic | yes | yes |
| DynamicBatteryStorage | yes | yes |
| Firespitter | yes | yes (new) |
| MechJebRPM | no (needs MechJeb, absent) | untested |
| RasterPropMonitor | yes (new) | untested (no IVA scene) |
| ModuleManager | yes | yes |
| NearFutureElectrical | yes | yes |
| NFPropUtils | yes | untested |
| NearFuturePropulsion | yes | yes |
| NearFutureSolar | yes | yes |
| NearFutureUtils | yes | yes |
| Restock | yes (168/169 methods) | untested |
| SCANmechjeb | refs whole, 37/40 methods (needs MechJeb) | untested |
| SCANsat, SCANsat.Unity | yes | yes |
| SmokeScreen | yes | yes |
| KSPSteamCtrlr | no (Steam API) | untested |
| SystemHeat | yes (new) | no (2, see above) |
| KerbalActuators | yes | yes |

- **Tests.** Modhost with the corpus: **95 passed, 0 failed** (new: `FirespitterFromDllTests`, `SystemHeatFromDllTests`, B9 editor, census blind spots).
  Quick tier: ModHost **35 of 35**, Data **1,329 of 1,329**, Sim **6,067 of 6,068** (1 skipped). Builds `--no-incremental`: 0 warnings, 0 errors (sln
  and Godot). Harness (background, Dummy audio, 30 fps, quality 0, temp copy of the corpus): `glow` with Firespitter's DLL on the biplane engine craft, 61 s,
  0 mod exceptions; `editor-part-mods -mods-dll-slider` with B9PartSwitch, passed.

## Guesses left in
The [H] items above: fill depth, the choice naming rule, unbound IVA keys, font metrics, enum orders of new types, `UI_Scene` [P].

## Not done (next slice)
- SystemHeat's fuel container fault. Firespitter's throttle reading 0. B9's doubled `currentSubtype` line.
- Contract Configurator: 311 references missing (mission-control UI, flight log, vessel creation) and a contract system to run it in the space centre.
- RasterPropMonitor in IVA (the layer has no IVA scene; its screen texture is not recorded).
- The census does not yet flag an override whose access or virtual flag differs from the stand-in's before it fails a type load (it now reports the load reason).
