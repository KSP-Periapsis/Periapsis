# 2011 — KSPe Hierarchy type initializer throws on a normal start

**Status:** fix in the branch `2011-kspe-hierarchy`, not committed. Issues: KSP-Periapsis/Periapsis#16 and #17.

## Problem

On the owner's other PC, with the same mods from the same CKAN file, a normal start (no `-harness`, no `-install`) shows two
dialogs in the space centre:

- KSPe's "Show Stopper";
- TweakScale's "didn't found needed DLLs ... Missing Class: The type initializer for 'KSPe.IO.Hierarchy`1' threw an exception".

The Show Stopper names `E:\Steam\Library\steamapps\common\Kerbal Space Program Modded\` as the install root.

## Cause

KSPe's `Path.Origin` finds the install's `GameData` by walking up from the location of the game assembly
(`typeof(KSPUtil).Assembly.Location`). The stand-in returns that location from `GameHooks.InstallRoot`
(`StandInAssemblyLocation.Location`). `GameHooks.InstallRoot` was set only in `NativeModuleProvider.EnsureWorld`, which runs when
the first world is made, after the loader and any mod static initialiser or addon may already have run.

When the first KSPe touch comes before that, the stand-in's location is the host's own folder, which has no `GameData` above it.
`Origin` calls `NoGameDataFound.Show()` (the Show Stopper) and then fails with a null reference. `Path.Origin` caches its result for
the process, so every later `KSPe.IO.Hierarchy` initialiser fails too (`Hierarchy` then `Hierarchy`1). The Show Stopper text reads
`KSPUtil.ApplicationRootPath` when it is shown, which by then is the install, so the dialog names the install.

The harness runs do not show this because `-install` / `-harness` set the root earlier.

This is the cause as far as the code shows. The owner's log was not available, so the exact first touch on their PC is inferred, not seen.

## Ruled out (measured, `modhost/Tests/KspeHierarchyTests.cs`)

- An install root and an overlay root in different trees (overlay root set by `ProtectHarnessInstall` + `ModsRootFor`): both
  initialisers succeed (Case 2). Only one drive exists on this machine, so a true cross-drive case was not run.
- `ApplicationRootPath` and the stand-in location disagree under the same `InstallRoot`: they cannot, both read
  `ModsRootOr(InstallRoot)`. Case 1 (normal layout) and Case 5 (root set after the loader ran) succeed.
- The loader's own load does not trigger the KSPe initialisers (Case 5).
- The `AddOnVersionChecker+Versioning` error is not a stand-in defect (see below).

## Change

- `NativeModuleProvider` constructor: sets `GameHooks.InstallRoot` to the install (the same value `EnsureWorld` sets) from the
  moment the provider exists. Fixed in general, not for KSPe alone: any mod that reads the game assembly location before the first
  world now sees the install.
- With `PERIAPSIS_MOD_LOG=info` (`-mod-log info`), the first mod load logs once `native host roots: install <root>, mods see <root>,
  game assembly <path>`. The location is read only then, so the constructor does no file work (a protected install copies
  Assembly-CSharp into the overlay on the first read).
- Writes still go through `ModWriteOverlay`; nothing about the overlay changed.

## Versioning error (second KSPe failure)

`Cannot dynamically create an instance of type 'KSPe.Util.AddOnVersionChecker+Versioning'. Reason: No parameterless constructor
defined.` comes from `Tiny.DefaultDecoder`'s `System.Activator.CreateInstance(type, true)` while `Tiny.Json.Decode` reads the
`TweakScale.version` file (`VERSION` object). `Versioning` has only a four-argument constructor (IL: `ctor(int,int,int,int)`), so
there is no constructor of any visibility to find. This is the .NET runtime's own answer, not a stand-in API: the stand-in
`Activator` is not involved. It is not the non-public-constructor case the brief asked about. KSPe catches it as a version-check
error; no dialog is involved. Nothing changed for it (Case 6 records it).

## Outcome

- Reproduction: `KspeHierarchyTests` Case 3 (no root known, Hierarchy`1 threw with the Show Stopper path and a null reference) and Case 4 (an install with no `GameData`, same signature).
- Fix verified: Case 7 (provider made first, no root set before) passes: root and game assembly agree, Hierarchy and Hierarchy`1 succeed.
- Tests: targeted (KspeHierarchyTests, ModWriteOverlay*, TweakScaleFromDllTests, ModInfoLogTests): 33 passed, 0 failed.
- Harness: `-harness boot` with the full `PERIAPSIS_MODHOST_NATIVE_MODS` list (`PERIAPSIS_MOD_LOG=info`), picker on the read-only
  KSP-modtest install, fresh temp saves and settings. The run passed. Its log has `native host roots: install ..., mods see ...` and no
  Hierarchy or Show Stopper error. The flight screenshot shows the space centre with no KSPe or TweakScale dialog. The one logged
  error left is the Versioning message above (KSPe catches it; no dialog). The harness does not reproduce the owner's start order, so
  the cause rests on the Case 3/4 probes and the fix on Case 7, not on the owner's PC.
- Warnings: `dotnet build Periapsis.sln --no-incremental` 0 warnings, 0 errors; `godot/Periapsis.Godot.csproj --no-incremental` 0 warnings, 0 errors.
- Tests: quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1377 passed, ModHost.Native 426 passed
  (7 skipped), Sim 6210 passed (1 skipped), 0 failed. Full `modhost/Tests` run: 601 passed, 8 skipped, 0 failed.
