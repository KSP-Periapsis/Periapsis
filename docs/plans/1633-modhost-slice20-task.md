# 1633 task: modhost slice 20

Plan: `1633-modhost-slice20.md`. Branch `1633-modhost-slice20` from `origin/experimental-native-modssupport`.

## Steps
- [x] SmokeScreen from its own loop: find what stopped it (measured: no particle call at all; the effect steps its emitters only when its part has a
      `Rigidbody`), give flight parts one (`NativePartHost.Create`), send `LateUpdate` (`EngineRuntime.Tick`), age and move particles in the stand-in
      system (`ParticleSystem.EngineTick`), put a .mu file's root at the part's origin (`BuildModel`). Test: `SmokeScreenEffectsTests`.
- [x] Particles to the head: `IExternalModuleProvider.Particles` / `ExternalParticleCloud` (`sim/World/ExternalModules.cs`), the provider's read-out
      (`NativeModuleProvider.Particles`, cap 512 a cloud, one list per step), the Godot `ModParticleNodes` (one multimesh per cloud under its part's holder,
      written only on a new list; `PerfLog` scope `mod-particles`), `GlowCheck` reports `modParticlesMax`/`modParticleCloudsMax`.
- [x] Kerbal Actuators' blurred rotor: measured in `KerbalActuatorsFromDllTests` (the blur shows, the blades hide, the rotor turns on); the head's port
      (`PartSpinNodes`) shows it with the DLL running (harness `glow`, `spinBlurredMax`).
- [x] Title ellipsis: `ExternalGuiLayer.FitTitle` (cached per title and width).
- [x] Census: `Stubs/Assembly-CSharp/PartVariants.cs` (new), members in `PartModule.cs`, `ConfigNodeText.cs`, `Calendar.cs`, `Events.cs`, `GameLoading.cs`,
      `GameUi.cs`, `Loader.cs`, `Science.cs`; engine members in `Rendering.cs`, `Camera.cs`, `Objects.cs`. B9PartSwitch.dll and Restock.dll bind whole.
- [x] Ninth mod, B9PartSwitch: part prefabs (`NativePartHost.PrefabOf`), the instance copy (`Runtime/SerializedCopy.cs`), `ModuleManagerPostLoad`
      (`NativeModuleProvider.RunPostLoadHooks`), `BaseEventList`/`BaseActionList` as lists, static `EditorLogic.RootPart`, `AssetBase.GetPrefab<T>`.
      Test: `B9PartSwitchFromDllTests`.

## Runs
See the plan's Outcome.

Harness: background, `--audio-driver Dummy --max-fps 30`, `PERIAPSIS_QUALITY=0`, the corpus copied to `C:/tmp/w1633i` (never the corpus itself), temporary
saves and settings under `C:/tmp/w1633h` (both removed afterwards); no owner game touched.
