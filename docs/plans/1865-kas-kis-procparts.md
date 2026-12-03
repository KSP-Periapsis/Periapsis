# 1865: Kerbal Attachment System, Kerbal Inventory System, Procedural Parts and the other new mods on KSP-modtest

**Status:** on branch `1865-kas-kis-procparts` (from `1861-kopernicus-star`). Committed locally, not pushed, not merged. Most of the stand-in gaps the new mods hit are closed; the open items are listed at the end.

## What was asked

The install `KSP-modtest` gained KAS, KIS, ProceduralParts, ROUtils, 000_SerializationFix, CommunityCategoryKit and KerbalChangelog through CKAN. The brief: launch with the full mod list and fix the stand-in causes of the new mods' errors, biggest first; check that a procedural tank's length and diameter change its mass, fuel and drawn shape; check that KAS's parts load and a pipe link can be made; check that a KIS container shows its inventory.

## Per mod

| mod | loads clean | errors left | feature |
|---|---|---|---|
| 000_SerializationFix | yes (launch digest, run 2) | none | n/a |
| ROUtils | yes (launch digest, run 4: no ROUtils row) | none | n/a |
| CommunityCategoryKit | yes (no errors in any run; `CCK.FilterManager` loaded) | none | not tested |
| KerbalChangelog | yes (its "3 mods updated" window opens) | none | not tested |
| ProceduralParts | yes (parts load, `proceduralTankLiquid` places and resizes) | a length and diameter change in the same frame stalls the frame 100 s (open) | length change: works; mass and fuel: see below; drawn shape: not verified |
| KAS | parts load (`KAS.TB60`, `KAS.W1`, `KAS.JS1`: no missing parts, no load errors) | `ToggleVesselsDockModeEvent` not found (open) | a winch link is made (`LinkToTarget` true, 1 session link); pull of a stretched rope: not tested (see below) |
| KIS | launch digest no longer has any KIS row after the stand-ins below (run 4 had only the `Bounds`/`Mathf` path, both now stubbed); the sweep (run 9) showed no KIS field, method or type error | none known; the `Mathf.Max(float[])` path was added after run 9 and is not re-measured in the editor | the container window opens but draws no slots (0 buttons, 0 sliders, no readouts) |

## Digest, measured with `-harness launch`

Same command in every run: `<install>` is `KSP-modtest`, the 60-entry `-mods` list of the brief, `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `--max-fps 30 --audio-driver Dummy --log-file`, fresh `-saves`, temporary `-content-settings`, TEMP and TMP in a run folder.

| run | `modExceptions.total` | what changed |
|---|---|---|
| 1 (brief's list, base) | 33 | - |
| 2 | 27 | `VesselModuleManager.RemoveModuleOfType`, `AssemblyLoader.LoadedAssembly.deps`, `GameEvents.OnEVAConstructionMode`, `KSPUtil.unitIndex`, `Scene.GetRootGameObjects`, `Bounds.IntersectRay`, `KSP.UI.Screens.EditorPartList` and `EditorPartIcon` |
| 3 | 27 | `XKCDColors.LightOrange`, `Periwinkle`, `SeaGreen` (KIS's pointer type initialiser) |
| 4 | 26 | `KSPUtil.prefixMults`, `KSPUtil.shortSIprefixes`, `GameSettings.Editor_*` key bindings, `Part.hasIndirectChild` |

What the digest still lists at run 4 (all pre-existing, not new mods): `KopernicusSunFlare.LateUpdate` NullReferenceException x10 (muted after 10 frames; the Kopernicus line, plan 1861 open), `ShadowMan.FixSunsCoronaRenderQueue` x1, `KopernicusStar.Start` IndexOutOfRange x1, Kopernicus `Logger` cctor `IOException` (the file is in use by another process: environmental, not reproduced in the later runs), the `ConfigParser.PostApply` exception x1, and the TweakScale sanity coroutines x4 (a TweakScale line, not this plan). The KIS `KISAddonPointer.Update` path (10 frames, muted) was removed in run 4 and its last cause (`Resources.UnloadUnusedAssets`) was stubbed after run 6.

The editor shows a `KopernicusFail` warning popup in every run (the custom planetary system does not load). It covers the left side of the editor and the flight view. This is the Kopernicus line's, open since plan 1861.

## Stand-ins added (`modhost/Stubs`)

- `Assembly-CSharp/Loader.cs`: `AssemblyLoader.LoadedAssembly.deps` (the loaded assemblies this one references) [H: the list's order].
- `Assembly-CSharp/FlightIntegrator.cs`: `VesselModuleManager.RemoveModuleOfType`.
- `Assembly-CSharp/Events.cs`: `GameEvents.OnEVAConstructionMode`, `onCrewTransferSelected`, `OnHelmetChanged`; the `CrewTransfer.CrewTransferData` type (`canTransfer`, `destPart`).
- `Assembly-CSharp/Calendar.cs`: `KSPUtil.unitIndex` (0), `prefixMults` and `shortSIprefixes` (the usual SI order) [H].
- `Assembly-CSharp/GameUi.cs`: `GameSettings.Editor_pitchDown`, `pitchUp`, `resetRotation`, `rollLeft`, `rollRight`, `toggleSymMethod`, `yawLeft`, `yawRight` (unbound) [H].
- `Assembly-CSharp/XKCDColors.cs`: `LightOrange`, `Periwinkle`, `SeaGreen` (xkcd survey values) [P].
- `Assembly-CSharp/EditorPartList.cs` (new file): `KSP.UI.Screens.EditorPartList` (`Instance` is null) and `EditorPartIcon`.
- `Assembly-CSharp/World.cs`: `Part.hasIndirectChild(Part)` (walks `children`) [P].
- `Assembly-CSharp/StockModules.cs`: `DockedVesselInfo : IConfigNode` (the identity is not written out) [H]. The config layer refuses a compound field type that is neither persistent nor `IConfigNode`; the KAS joint's `persistedSrcVesselInfo` and `persistedTgtVesselInfo` need this.
- `Assembly-CSharp/CommunityFixes.cs`: `PartGeometryUtil.GetColliderBounds` (empty bounds at the object's position) [H].
- `UnityEngine.CoreModule/AeroGeometry.cs`: `Bounds.IntersectRay(Ray, out float)` (slab test, real) [H: the distance when the origin is inside].
- `UnityEngine.CoreModule/SceneManagement.cs`: `Scene.GetRootGameObjects()` (empty).
- `UnityEngine.CoreModule/Camera.cs`: `Resources.UnloadUnusedAssets()` (done at once).
- `UnityEngine.CoreModule/Values.cs`: `Mathf.Max(float[])`.

All signatures come from `modsigs` on the install's DLLs (member references, no bodies). Behaviour is ours, and each stub says [H] or [P] where it is a guess.

## Step 2: Procedural Parts, the tank in the editor

Harness: `editor-part-mods -mods-procparts` (new, `godot/Scripts/Harness/Editor/EditorCheck.ProceduralParts.cs`). `proceduralTankLiquid` is picked as the root; its window's `length` and `diameter` sliders are set; the window, the draft mass, the resource lines and the drawn mesh bounds are read; the craft is saved, reloaded and launched.

Measured (run 6, length only, `PERIAPSIS_PROCPARTS_DIAMETER=skip`):

- Length slider 0.75 to 0.72 (the slider's range 0.625 to 0.75). The mod changed the diameter itself, 1.01 to 1.03, to keep the volume at 0.6 to 0.8 m3.
- Editor vessel panel (bottom of the editor): mass 1,513 to 1,523 kg; LiquidFuel 46.2 to 47.0 units (231 to 235 kg); Oxidizer 56.5 to 57.5 units (282 to 287 kg). So the fuel follows the length.
- Saved craft: `LiquidFuel` 47.04, `Oxidizer` 57.5; `length` and `diameter` written.
- Launched: physics mass 688.0 kg. Tank dry 65 kg + probe core 100 kg + fuel about 522 kg matches this.

Not right yet:

- The part window's resource lines are empty before and after the change, although the tank holds fuel. The window does not show the procedural tank's resources.
- The draft's `MassTonnes` (0.0653 t) is the dry mass, so the draft ignores the fuel. The editor's own vessel panel does count the fuel.
- The vessel panel's 1,513 kg does not match the launched 688 kg for the same craft (the parts sum to about 680 kg). Not explained.
- The drawn shape is not measured: `BoundsOf` finds no mesh for the procedural tank (size -inf), so the harness cannot compare the drawn length before and after. The before and set pictures do not show the change clearly at this size.

The both-slider stall (run 5, `harness-stalled.txt`): setting length and then diameter in one frame makes the mod re-enter its own dimension handler; 825 changes, then the harness gave up at 103 s without a frame. Recorded in `known-bugs.md`.

## Step 3: KAS and KIS

- KAS parts: `KAS.TB60` (the telescopic pipe, `KASRendererTelescopicPipe`), `KAS.W1`, `KAS.JS1` load with no missing parts. The telescopic pipe's nine errors of plan 1812 came from the KAS 1.12 copy that was missing then; the stand-ins now answer its persisted fields. Not reproduced as an error in any run here.
- Winch link (`-harness kas-cable -site pad`, winch craft `probeCoreCube_200` + `KAS_W1_202` on the pad, port on the ground 4 m away): `LinkToTarget` returned true, one session link. The separation was 4.01 m at 3 s and 4.16 m at 4 s, the rope's rest length 4.22 m. The port starts inside the rest length, so the rope is slack here: this run does not test the stretched-rope pull of plan 1785 / 1812. That item stays open.
- The part sweep (`-mods-part-sweep -mods-part-list KIS_Container1,KIS_Container2,KIS_wrench,KAS.TB60,KAS.W1,KAS.JS1`) did not attach the KAS parts to the probe core: "not on the launched vessel", so their windows were not pressed.
- KIS: `KIS_Container1`, `KIS_Container2` and `KIS_wrench` place, and their windows open with the module's info lines (3) and no buttons, sliders or readouts. The head does not draw the inventory slots. The feature is not met.

## Checks

- Quick tier, `PERIAPSIS_KSP_INSTALL="<install>/Kerbal Space Program"`: `Passed!` 246 (ModHost.Native), 1335 (Data), 6192 (Sim, 1 skipped). Zero failed.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- `dotnet build Periapsis.sln --no-incremental`: 0 warnings, 0 errors.

## Open

- Procedural Parts: the length and diameter stall (`known-bugs.md`); the resource lines empty in the window; the draft mass without fuel; the editor vessel mass versus the launched mass; the drawn shape not measured.
- KAS: `ToggleVesselsDockModeEvent` not found (`known-bugs.md`); the stretched-rope pull not measured; the KAS windows not pressed (parts not attached in the sweep).
- KIS: the inventory slots not drawn (`known-bugs.md`).
- Kopernicus (plan 1861's list): the sun-flare and star errors, the `KopernicusFail` popup.
- KSPBurst: "Burst package not found: UniLinq.Enumerable.Reverse" (a warning; its Burst path is off).
