# Plan 2059: TweakScale solid booster thrust (native mods on)

Owner (original game, TweakScale installed): the RT-5 "Flea" (`solidBooster_sm_v2`, stock 1.25 m, 192 kN) gives 648 kN at 1.875 m, that is 1.5^3 = 3.375 times the stock thrust, so thrust follows the cube of the scale. In Periapsis with the native host, a scaled SRB keeps its stock thrust and only the fuel scales. Plan 2055 wrongly concluded that the install gives the engine no thrust exponent, and left the thrust path inert.

Outcome: the cube is the mod's own behaviour. The Flea's TweakScale module carries the SRB preset's `ModuleEngines` exponents (maxThrust, minFuelFlow, maxFuelFlow = 3). Periapsis's patch database applies them, and the stand-in's TweakScale DLL applies them to `ModuleEnginesFX`, so the host and the sim already deliver 648 kN at 1.875 m (factor 3.375). What was missing was the readers of the thrust that did not take the part's factor: the part window, the engine readouts, the spool weights and the landing weight still read the stock thrust. Those now take it (`StockEngineSpec.Rescaled`). No Flea-specific code.

## Cause (why the original gives cube thrust)

1. **The SRB preset is applied, not commented out.** `TweakScale/patches/Squad/Engines.cfg` (lines 302-310) reads

       @PART[solidBooster_sm_v2]:NEEDS[Squad,TweakScale]
       {
           #@TWEAKSCALEBEHAVIOR[SRB]/MODULE[TweakScale] { }
           %MODULE[TweakScale] { type = stack  defaultScale = 1.25 }
       }

   The `#@` line is a ModuleManager copy operator, not a comment. It copies `TWEAKSCALEBEHAVIOR[SRB]/MODULE[TweakScale]` (`030_ScaleBehaviors.cfg`, lines 33-46) into the part. The copied exponent block is `ModuleEngines { minFuelFlow = 3, maxFuelFlow = 3, maxThrust = 3 }`. The install's own merged cache confirms it: `ModuleManager.ConfigCache` lines 377190-377200 hold the Flea's `MODULE[TweakScale]` with `TWEAKSCALEEXPONENTS { name = ModuleEngines ... maxThrust = 3 }`. The same copy reaches the other SRBs of the install (BACC, RT-10, the ReStock boosters, B9 SRBs).
2. **The mod applies a base-class exponent to the subclass.** The Flea's engine is `ModuleEnginesFX`, a subclass of `ModuleEngines`. The mod's changelog (2.3.6) says TWEAKSCALEEXPONENTS "should now affect not only the mentioned module but also derived modules". So `maxThrust` scales by 1.5^3 and the fuel flows with it.
3. **The `Part` exponents** give the dry mass `mass = 3` (1.5^3), and the resource exponent `!amount = 3` gives the SolidFuel the same cube.

## Measurements

Config (`ConfigDatabase.Build` of `KSP-modtest/GameData`, all folders): the Flea's `MODULE[TweakScale]` is `type = stack`, `defaultScale = 1.25`, and its `TWEAKSCALEEXPONENTS` is `ModuleEngines` with `maxThrust = 3`, `minFuelFlow = 3`, `maxFuelFlow = 3`, `-ignore = ModuleEngineConfigs` (test `TweakScaleSrbPatch2059Tests`).

Stand-in, TweakScale DLLs only (`TweakScaleSrbThrustTests`, install-backed, editor slider through `SetEditorField`, craft part nodes through `CraftModuleMass`):

| Slider (m) | Factor | Module maxThrust kN | Flight thrust kN | Dry mass t |
|---|---|---|---|---|
| 1.25 (stock) | 1.0000 | 192.0 | 192.0 | 0.4500 |
| 1.875 | 3.3750 | 648.0 | 648.0 | 1.5187 |
| 2.5 (probe run, not in the test) | 8.0000 | 1536.0 | 1536.0 | 3.6000 |

The same numbers hold with ReStock and ReStockPlus and TweakScaleCompanion loaded (a subset of the standard list, probe run): factor 3.375 at 1.875 m, 8 at 2.5 m.

Mass reconciliation of plan 2055 (RT-5 1,600 kg to 12,100 kg, x7.56, "not reconciled"): the stock RT-5 is 450 kg dry and 140 SolidFuel at 7.5 kg a unit (0.0075 t, `Squad/Resources/ResourcesGeneric.cfg`), 1,050 kg. That is 1,500 kg, so the 2055 craft held 100 kg that does not scale. At 200 % the cube gives 3,600 kg dry and 8,400 kg fuel, 12,000 kg, plus the 100 kg: 12,100 kg exactly. The x7.56 is x8 on the booster with 100 kg of unscaled mass in that craft. (The craft file is not in the repo, so the 100 kg is inferred, not identified.)

## Changes

- `sim/Craft/StockEngineSpec.cs`: `Rescaled(thrustFactor)`, the spec with its maximum thrust multiplied (1 returns the same object). Propellants and Isp do not change, so fuel flow follows.
- Readers of the engine's thrust that have the part at hand now take `part.EngineThrustFactor`: `DemoFreePlaySession.PartInfo.cs` (part window maximum thrust, and the vessel's total maximum in the shares), `DemoFreePlaySession.cs` (engine readouts, and the rotor and spool weights), `DemoFreePlaySession.Landing.cs` (spool-up weighting).
- Unchanged and already right: `ActiveEngines` (both paths multiply by `EngineThrustFactor`, so the thruster and the flight acceleration burn the rescaled thrust), `CraftModuleMass.EngineThrustFactor`, `ExternalPartScale.EngineMaxThrustKn`, `NativeModuleProvider.EngineMaxThrustOf`.
- Tests: `modhost/Tests/TweakScaleSrbThrustTests.cs` (install-backed, 1 test: 648 kN, factor, flight thrust, dry mass), `tests/Periapsis.Data.Tests/TweakScaleSrbPatch2059Tests.cs` (install-backed, the patch database's exponents), `tests/Periapsis.Sim.Tests/RescaledEngineThrustTests.cs` (+1: `Rescaled` scales thrust, keeps Isp, returns the same object at 1).

## Verification

- `TweakScaleSrbThrustTests`: passes (flight thrust 648.0 kN at 1.875 m, factor 3.375, dry mass 1.5187 t against 0.4500 t).
- `TweakScaleSrbPatch2059Tests`: passes. `RescaledEngineThrustTests`: 4 passed.
- All 19 install-backed `TweakScale*` modhost tests: passed.
- Quick tier: Data 1,389 passed; Sim 6,229 passed, 1 skipped; ModHost.Native 526 passed, 8 skipped. 0 failed.
- `dotnet build Periapsis.sln --no-incremental` and `godot/Periapsis.Godot.csproj --no-incremental`: 0 warnings, 0 errors (built with `-p:OutDir` to a folder of the worktree, because a stuck test host of this session locked the default test output of ModHost.Native.Tests).

## Not verified

- **The full standard mod list.** `TweakScaleSrbThrustTests` with `PERIAPSIS_MODHOST_NATIVE_MODS` set to the 58-folder list (README) did not finish in more than 25 minutes (test host at 750 CPU-seconds, 2.7 GB). It was left running, not killed. So the 2055 reading (192 kN at 200 %, from the harness with the full list) is not reproduced or explained here. The TweakScale-only and the ReStock subset runs both give 648 kN.
- **The harness and the Godot head.** No Godot run (`editor-part-mods`, flight scenario) was made. The flight acceleration is checked through `ActiveEngines.BuildThruster`, not through a flown craft.

## Open

- Thrust by part name is still stock in the editor and in some flight tables: `DemoEngineModule.BuildMaxThrustByPartName` (flight thrust arrow anchor, `DemoFreePlaySession` near line 3101), `EditorCentres` and `EditorScene` (thrust arrows), `DemoEngineModule.ElectricChargeRateAtFullThrust` (EC rate of an electric engine). A rescaled SRB shows the stock arrow in the editor. Same fix shape: `Rescaled` where a part is at hand.
- Plan 2055's item 1 (tech gate) is unchanged.
- Corrections to plan 2055: its "commented out" reading of the `#@TWEAKSCALEBEHAVIOR[SRB]` line is wrong (see Cause 1), and its "inert, stand-in unchanged" reading is not reproduced on this branch (see Not verified).
