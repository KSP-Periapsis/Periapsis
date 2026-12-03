# 1759: KPBS power and corridors: the fuel cell's converter, the corridor's front mesh, and a harness check

**Status:** partly done on branch `mod-kpbs-5` (squashed into `experimental-native-modssupport`, never `main`; see the Outcome for the hash). The corridor part is not done.
**Builds on:** plan 1752 (`1752-mod-kpbs.md`) and plan 1756 (`1756-mod-kpbs-3.md`).

## Goal
Three items left open by 1756: why the fuel cell says "Missing resources or no room" with charge and propellant on the craft; whether the corridor's adaptive front mesh can follow what is attached at its front node; and a harness picture of both.

## Outcome

1. **Fuel cell (`KKAOSS_Fuelcell_Tank`): the converter sees the craft's resources; the status came from two rules, and one of them was a host bug.**
   - Visibility is fine. Stacked under a stock `fuelTank` (LiquidFuel 180, Oxidizer 220), the converter (`ModuleKPBSConverter`, a `ModuleResourceConverter` stand-in, `inputList` 2, `outputList` 1) reads the craft's totals through `Part.GetConnectedResourceTotals`: LiquidFuel 180 of 180, Oxidizer 220 of 220, the craft's charge 300 of 300 (`KpbsConverterTests`).
   - Rule 1, stock: an output is limited to `FillAmount` (0.95 in the config) of the craft's capacity. The sweep's craft starts full (pod 50 of 50, fuel cell 250 of 250), so "no room" is the right answer there. The measured run at 242 of 250 in the fuel cell has the craft at 292 of 300 (97 %), over the 95 % line.
   - Rule 2, the bug: `GameHooks.RequestPartResource` answered a request from the part's **own** tank only when the part held that resource. The fuel cell holds charge, so its output went into its own tank: full at 250, it took nothing, while the pod had room. With the pod drained (250 of 300), the cell still made nothing. The host now takes what the part holds first and sends the rest to the vessel's pool (tanks of that resource in tank order); a NO_FLOW request stays in the part. The flow mode reaches the host (`Part.RequestResource(name, demand, flowMode)` passes it; the two-argument call is `ALL_VESSEL`). The session applies the own move and the pool move in the order recorded (`NativeModuleProvider.RequestPartResource`, `Clamped`).
   - Tests (`modhost/Tests/KpbsConverterTests.cs`, install tier, `PERIAPSIS_MOD_CORPUS` on a KPBS copy): no room above the fill (LF, Ox unchanged, no charge made); with room the cell draws 0.02025 LF and 0.02475 Ox a second and makes 18 charge a second, status "100% load" (within 1 %); with its own tank full and the pod drained, one second makes 18 charge in the pod's tank and the cell's stays at 250. The last test was written after the fix and not run against the old code; by the old code path (own tank only, full at 250) it moves nothing, which is what the sweep showed.

2. **Corridor front mesh: not done. The cause is a missing channel, not one bug.**
   - `ModuleKPBSCorridorNodes` (`KKAOSS_corridor_6`: `nodeNames = top,bottom,left,right,front,back`, `showAllWithNoAttachment` true by default; `KKAOSS_CrossSection_g` and `KKAOSS_drill` name `front`) keeps every model transform active (`Top`, `Front`, ... `activeSelf` true) with nothing attached and with a fuel tank on its `front` node.
   - The node's `attachedPart` is null in both cases. The host links attachment nodes only between parts it mirrors (parts with a DLL module); a plain stock neighbour has no part object there. The craft's stack links are not fed to the host's nodes.
   - Even with a link, `GameObject.SetActive` on a model transform does not reach the drawn mesh: the head draws the part's model from the sim's render snapshot, and no channel carries a module's hidden model objects to it (the variant, shroud and broken-wheel rules in `PartVisibility` are the only hide paths).
   - What it needs (the three layers): the sim's stack links by node, fed to the host for every part; a per-part list of model objects a module turned off, in `ExternalVesselState` and the render snapshot; `PartVisibility` hides them by name on the head. Recorded in `docs/plans/known-bugs.md`. Not started here: it touches the sim snapshot, the provider and the head, and needs a harness picture of its own.

3. **Harness (`-mods-kpbs-power`, plan 1756's flag): the craft's charge rises with the fuel cell on, and stops at the fill line.** The sweep's craft starts full, so the sampler now drains the pod's charge first and keeps the fuel cell's own tank as it is (`EditorCheck.ModParts.cs`). Samples in `harness-editor-part-mods.json` (`electricCharge`): at 0 s the craft holds 243.50 of 260.00 ElectricCharge and the cell reads "Status=100% load"; at 2 s 247.00 of 260.00, "1% load"; at 4 s still 247.00, "1% load". 247.00 is 95 % of 260, the recipe's fill: the cell makes charge until the craft reaches it and then stops, as the stock rule does. The window (`kpbs-fuelcell-window.png`) shows the cell at 247.0 of 250.0, "Status: 1% load", "Stop Fuel Cell". The sweep's own checks passed (`passed: true`, 4 parts launched, 0 exceptions at launch).

## Changes
- `modhost/Runtime/NativeModuleProvider.cs`: `RequestPartResource` (own part first, then the vessel pool; NO_FLOW stays in the part) and `Clamped`.
- `modhost/Stubs/Assembly-CSharp/Science.cs`: `GameHooks.RequestPartResource` takes the flow mode.
- `modhost/Stubs/Assembly-CSharp/World.cs`: `Part.RequestResource` passes the flow mode to the hook; the two-argument call is `ALL_VESSEL`.
- `modhost/Stubs/Assembly-CSharp/Resources.cs`: the `ResourceFlowMode` comment (the host honours NO_FLOW only).
- `modhost/Tests/KpbsConverterTests.cs` (new): three install-tier tests of the fuel cell.
- `modhost/Tests/DMagicFromDllTests.cs`: `ModRoot()` also accepts a corpus with only `PlanetaryBaseInc`, so a KPBS-only copy of the install can host the KPBS tests.
- `godot/Scripts/Harness/Editor/EditorCheck.ModParts.cs`: `-mods-kpbs-power` drains the craft's charge other than the fuel cell's before it samples.
- `sim/Docs/ModCompatibilityNotes.cs`: the PlanetaryBaseInc row (converter runs; corridor front not hidden).
- `docs/plans/known-bugs.md`: the fuel cell entry is deleted (solved); the corridor entry is rewritten with the measured causes.

## Runs
- Test copy: `C:\tmp\kpbs5-install` (the reference install, KPBS 1.6.16 from the release zip whose SHA-256 matches plan 1752, CCK and CRP from the same archives, ModuleManager 4.2.3). The reference install has no Near Future, so the Near Future reactor test (`NearFutureReactorTests`) could not run on this copy; its stock-cell test passed.
- `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~KpbsConverterTests` with `PERIAPSIS_MOD_CORPUS` and `PERIAPSIS_KSP_INSTALL` on the copy: 3 of 3 pass (before the fix the third failed: charge made 0).
- Harness: `godot.windows.editor.double.x86_64.llvm.mono.exe --path godot --audio-driver Dummy --max-fps 30 -- -harness editor-part-mods -install C:/tmp/kpbs5-install -mods ModuleManager,CommunityCategoryKit,CommunityResourcePack,PlanetaryBaseInc -mods-part-sweep -mods-kpbs-power -mods-part-list KKAOSS_Fuelcell_Tank,KKAOSS_Landing_Leg_g` with `PERIAPSIS_MODHOST_NATIVE=1 PERIAPSIS_MODHOST_NATIVE_MODS=PlanetaryBaseInc PERIAPSIS_QUALITY=0`, temp saves and settings in `C:\tmp\kpbs5-run`. Scenario passed; JSON `C:/tmp/kpbs5-run/out/harness-editor-part-mods.json`. Pictures copied to `C:\tmp\kpbs5-shots`: `kpbs-fuelcell-window.png` (the cell's window: 247.0 of 250.0 charge, "Status: 1% load", "Stop Fuel Cell"), `kpbs-leg-window.png` (the leg's window: "Retract leg" under DEPLOY, skin and interior at 288 K), `partsweep-flight.png` (the sweep craft on the pad).
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: `Passed!` for Data (1311), Sim (6180, 1 skipped) and ModHost (68).
- Install tier, converter: `dotnet test modhost/Tests/Periapsis.ModHost.Native.Tests.csproj --filter FullyQualifiedName~KpbsConverterTests` on the copy: 3 of 3 pass.
- Warnings: `dotnet build godot/Periapsis.Godot.csproj -t:Rebuild`: 0 warnings, 0 errors.

## Not done
- The corridor's front mesh (item 2): needs the channel described above.
- The corridor screenshots with and without an attachment: they would show the same picture until item 2 lands, so they were not taken.
- Converters on a powered base beyond the fuel cell, and the corridor's module on a stock neighbour.
