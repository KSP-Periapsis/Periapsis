# 1891: the 3,822.7 m launch altitude of plan 1887 was not a code change

**Status:** on branch `1891-kopernicus-altitude` (from `36b84187`, plan 1887). No code changed. This commit holds only this doc. Not pushed, not merged.

## Question

Plan 1887 reported `-harness launch` with the full mod set ending at 3,822.7 m after 30 s, where plans 1875, 1878, 1880 and 1884 gave 4,029.3 m. Did the 1887 stand-in sweep change the flight?

## Measurement

Two runs, back to back, identical arguments: the 60-entry mod set of plan 1887 (the list below), `PERIAPSIS_MODHOST_NATIVE=1`, `-mod-log info`, `-harness launch`, install `<modtest-install>` (read only), fresh `-saves` and `-content-settings` per run, `--max-fps 30 --audio-driver Dummy`.

| run | commit | altitude at the end (UT 11,703.3068 s) | vertical | first body failure |
|---|---|---|---|---|
| A | `b0e30e44` (plan 1884) | 4,029.3074 m | 279.4725 m/s | `Squad/Sun`: shader not specified |
| B | `36b84187` (plan 1887) | 4,029.3175 m | 279.4729 m/s | `Squad/Sun`: shader not specified |

Both builds were built with `dotnet build godot/Periapsis.Godot.csproj` (exit 0) in their own worktree.

The 1887 figure of 3,822.7 m did not reproduce on either commit with the same arguments. The difference between A and B is 0.01 m, inside noise.

## Conclusion

The change is environmental, not in the code. Both commits fly the same trajectory with the same inputs, so the 1887 stand-in sweep (about 130 `partial` declarations, the `PhysicsGlobals` and `GameUi` setters, the PQS statics) does not move the flight. The 3,822.7 m run's inputs (install contents, mod folder set, or harness timing) differed from this one. This doc does not establish which, because the 1887 run's install state is not recorded.

No bisect was needed, and no fix branch code was written: there is no regression to fix.

Census gains of plan 1887 (Kopernicus blocked methods 1819 to 13) are unaffected by this result and stay on `1887-kopernicus-body-sweep`.

## Mod list used

`000_ClickThroughBlocker,000_Harmony,000_KSPBurst,001_ToolbarControl,999_KSP-Recall,999_Scale_Redist.dll,B9AnimationModules,B9PartSwitch,B9_Aerospace,B9_Aerospace_HX,BoulderCo,CTTP,CommunityResourcePack,CommunityTechTree,ContractConfigurator,CustomBarnKit,Custom_FARAeroData.cfg,DMagicOrbitalScience,DeployableEngines,DynamicBatteryStorage,EnvironmentalVisualEnhancements,FerramAerospaceResearch,Firespitter,FuelTanksPlus,JSI,KSPCommunityFixes,KSPTextureLoader,KerbalEngineer,Kopernicus,MechJeb2,MechJebForAll,Mk2Expansion,ModularFlightIntegrator,ModuleManager.4.2.3.dll,NearFutureAeronautics,NearFutureConstruction,NearFutureElectrical,NearFutureLaunchVehicles,NearFutureProps,NearFuturePropulsion,NearFutureSolar,NearFutureSpacecraft,OPM,ReStock,ReStockPlus,SCANsat,SmokeScreen,SquadExpansion,StockAlarmClockDisabler,SystemHeat,TriggerTech,TweakScale,TweakScaleCompanion,WildBlueIndustries,XenonHallThrusters`

## Open

- The Sun still does not load on either commit (plan 1887 section 2, shader not specified). Both runs stop there, so bodies loaded is 0 for both.
- Plan 1887's Outcome still says "possible regression, not investigated". It should be updated on its own branch to point here.
