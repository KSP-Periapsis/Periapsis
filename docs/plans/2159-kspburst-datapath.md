# 2159: KSPBurst runs no compile, and `Application.dataPath` is a real path

**Status:** on branch `2159-kspburst-datapath` (from `origin/main`). Owner approved implementing ("continue fixing" the mod-support gaps).
**Fixes:** the `known-bugs.md` entry "KSPBurst: the Burst compile stops on an empty Application.dataPath (plan 2017)" (deleted).

## Problem

With the standard mod list KSPBurst's compile stopped every boot with `Burst compiler terminated with an exception` (`UriFormatException`):
`PathUtil.Initialize` takes its folders from `Application.dataPath`, which the host returned as `""` (plan 1789 chose it so that a path built from
it is relative to the working folder, the install root), and `BurstOptions.LoadArgs` gives `new Uri` a relative path. Plan 2017 left it open:
where may KSPBurst write its generated library, and should the host run the toolchain at all?

## What KSPBurst does (read with `docs/analysis-tools/modil`, nothing copied)

`Awake` runs `PathUtil.Initialize` (data folder from `Application.dataPath`; the game folder is that plus `/..`; the generated library is
`<dataPath>/Plugins/lib_burst_generated`; logs in `<game folder>/Logs/KSPBurst`; the Burst package is unpacked into `<game folder>/PluginData`).
`PostLoad` (from the patcher's post-load hook) starts the `BurstCompile` coroutine, which unpacks the package and **starts the package's `bcl.exe`
as a child process** to compile every Burst-using plugin. Its loading-screen step (`BurstLoadingSystem`) holds the load until that finishes.
There is no check for "Burst unavailable": in the original game the compile always runs, because the toolchain is there. No other mod in the corpus
calls a KSPBurst member (KSPTextureLoader, Kopernicus.BurstPQS name it only in dependency attributes).

## Options

- **(a) Only give `dataPath` the original's value** (`<root>/KSP_x64_Data`, root = the one the mods see, the write overlay for a protected
  install). Tried in a boot run: KSPBurst then gets through its path setup and **runs the native `bcl.exe`**, which fails (`Failed to resolve assembly
  UnityEngine.CoreModule`): 4 warnings (`Burst stderr`, `Burst compiler had errors`, `Burst did not generate a library`, exit code 1) instead of one
  exception, and the load waited about 1.5 s on its loading step. It writes the package, logs and a generated library under the overlay. Rejected
  alone: it runs the toolchain, which is the thing the host must not do, and a compile that succeeded would produce a library nothing here loads.
- **(b) A stand-in for a check KSPBurst makes.** There is none to stand in for (above); the only silent path is `NeedsRebuild == false`, which needs
  a generated library, a command-line log and a plugin hash from an earlier real compile. Faking those files is brittle and dishonest.
- **(c) Do not start KSPBurst's addon** (chosen). The host already has this device: `NativeModLoader.PresentNotStartedAssemblies` (plan 1807, owner
  decision 2026-11-18) loads a helper DLL, keeps its API callable and starts none of its addons. A new set `ToolchainAssemblies` (`KSPBurst`) does the
  same for a DLL whose addon runs the native toolchain, and the load's post-load hook step skips it too (its `ModuleManagerPostLoad` reads the addon's
  instance and would throw on none). No process runs, no loading step waits, nothing is written, mods that use Burst jobs keep running their managed
  code (`BurstCompiler.IsEnabled` is already false in the stand-in).

## Decision

(c), plus the engine-faithful `dataPath` of (a) as a separate small change: the empty value is a trap for any mod that builds a URI from it, and with (c)
in place nothing in the corpus reads it, so the change costs nothing and removes the trap. `Application.dataPath` is now
`<ModsRootOr(InstallRoot)>/KSP_x64_Data` with forward slashes (the player's own form): the overlay for the protected corpus, so a write under it never
reaches the install; the install's own folder otherwise; empty only when no install is set. The folder is not created by reading the path.

## Changes

- `modhost/Runtime/NativeModLoader.cs`: `ToolchainAssemblies`; `StartAddons` skips it.
- `modhost/Runtime/NativeModuleProvider.cs`: `RunPostLoadHooks` skips it.
- `modhost/Stubs/UnityEngine.CoreModule/Camera.cs`: `Application.dataPath` from `Application.DataPathSource` (a stand-in member).
- `modhost/Stubs/Assembly-CSharp/ModWriteOverlay.cs`, `Science.cs`: `ModWriteOverlay.DataPath()`, wired in `GameHooks`' static constructor.
- Tests: `ApplicationDataPathTests` (quick), `KspBurstToolchainTests` in `BurstStandInTests.cs` (corpus, install tier: fails without the set, passes with it).
- `sim/Docs/ModCompatibilityNotes.cs` (the `000_KSPBurst` row), `docs/43-mod-compatibility.md` regenerated, `modhost/README.md` line.

## Outcome

See the numbers in the task doc's Verification section.

## Open

- Nothing compiles Burst jobs here, by design; a mod whose managed fallback is much slower than its Burst code is not measured.
