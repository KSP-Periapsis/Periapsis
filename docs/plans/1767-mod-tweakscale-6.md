# Plan 1767: TweakScale through the native host, round 6 (the stand-in location, the lifecycle, the size)

Status: diagnosis only; no code change. Continues `1764-mod-tweakscale-5.md`. Branch `mod-tweakscale-6` (from
`origin/experimental-native-modssupport` at `a4df3eee`). Target `experimental-native-modssupport`, never `main`.

## Goal

Step 1 of the round-6 brief: the native host loads the stand-in assemblies so that `Assembly.Location` is a real file path, and TweakScale's
`Icons` type initialiser no longer throws. Steps 2 to 4 (lifecycle order, mass and size read-back, harness) follow it.

## What was found (step 1)

The brief's premise (the stand-in's `Location` is empty under the Godot head) is not the whole story. Measured with install-backed unit tests
(`PERIAPSIS_MOD_CORPUS=C:\tmp\ts6-install`, `dotnet test modhost\Tests\Periapsis.ModHost.Native.Tests.csproj`):

- In the test host, `typeof(KSPUtil).Assembly.Location` is a real file: `C:\tmp\ts6\modhost\Tests\bin\Debug\net8.0\Assembly-CSharp.dll` (61 characters).
  So the empty location of plan 1764 (run 5) was measured in the Godot head only, and was not reproduced here (no Godot editor binary was found on
  this machine; `GODOT_BIN` is unset and the build-engine output was not found).
- `TweakScale.GUI.Icons..cctor` fails: `TypeInitializationException` → `KSPe.IO.Hierarchy` → `KSPe.IO.Path.AppRoot()` → `Path.Origin()` returns null, and
  `EnsureTrailingSeparatorOnDir(null)` throws `NullReferenceException`.
- `KSPe.IO.Path.Origin` (IL read with the throwaway `ildump` helper in `C:\tmp\ts5-il`): it takes `GetDirectoryName(typeof(KSPUtil).Assembly.Location)`,
  then one more `GetDirectoryName`, replaces `KSP_x64_Data`, `KSP_Data`, `KSP.app/Contents/Resources/Data` and `Managed` with `.`, and then walks up to
  a folder that holds a `GameData` child. No such folder exists above the stand-in's build folder, so it returns null.

So step 1 is not a location fix alone. KSPe needs the stand-in's folder to sit under a root that has a `GameData` folder. The options, none built yet:

1. Load the stand-ins from a temporary layout `<temp>/<hash>/KSP_x64_Data/Managed/` with an empty `<temp>/<hash>/GameData`. This needs the stand-in
   bytes written out and the already-loaded default-context assemblies to be the file copies (type identity: the native layer binds `typeof(PartModule)`
   directly), so it is a host start-up change, not a loader tweak.
2. Rewrite KSPe's `Origin` call in the mod DLL with `ModAssemblyRewriter` (it already redirects framework references), so `AppRoot` is the install root
   (`GameHooks.InstallRoot`). This changes KSPe's behaviour for every mod that uses it, so it needs a decision.

Option 2 is the cleaner product fix (KSPe then sees the install the mods see); it is a decision about a rewrite, so it is left for the owner.

## Not done

- Step 1 code: no change committed (the probe test was reverted; the branch has this plan doc only).
- Step 2 (lifecycle order and the `currentScale` → `tweakScale` restore on load): not started. Plan 1764 run 6 stands: `tweakScale` stays at the config's
  1.25 after load, which is what keeps a reloaded part from rescaling.
- Step 3 (mass, resources, node positions, model scale into `ExternalPartScale`): not started.
- Step 4 (harness: scaled tank in the editor, reload, launch mass, pictures in `C:\tmp\ts6-shots`): not run. No Godot editor binary is available on
  this machine, and a build-engine run is needed first.
- Copies: the install copy `C:\tmp\ts6-install` (reference install with `GameData/TweakScale` and `999_Scale_Redist.dll` from `C:\tmp\ts5-dl\x`) was
  removed after use; a next round rebuilds it the same way.

## Outcome

Diagnosis recorded (step 1 root cause narrowed to KSPe's `Origin`, not the `Location` alone). No behaviour change. Steps 2 to 4 not done.
