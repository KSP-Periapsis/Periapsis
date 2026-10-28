# CLAUDE.md — Periapsis (engine implementation)

This is the **product repo**: a clean-room, independently-implemented KSP-like engine, in its own git
repository. Everything you need is inside it; do not look outside it (see Docs below). Read `README.md`
first for layout, build, and test commands; this file is rules and workflow, not setup.

> **Unity head frozen as of 2026-10-16 (ADR-017, owner decision: "we are not touching the unity implementation anymore").**
> No edits under `unity/`; no Unity compile checks, parity runs or MCP verification; no `unity/sync-plugins` duty.
> Godot is the only head developed. Shared rules may stay in `sim/`/`data/` but need not be kept in sync with Unity,
> and Godot may diverge from and improve on Unity's look and behaviour. The Unity sections below (and the
> "Unity is primary" wording anywhere in these docs) are **historical**.

## Hard rules

- **Always work on a feature branch, never on `main`.** Create the branch before any edit — plan
  docs, code, config, anything. No exceptions. `main` is always clean and merge-ready.
  **Before any `git commit`, run `git branch --show-current` and report the result.** If it prints
  `main`, stop and create the branch first — do not commit and fix it up afterwards. This is a
  procedure, not a preference: the rule above was already violated once by an agent committing fixes
  straight to `main`, which cost a second 039 branch to untangle. Prose did not prevent it, so
  `.githooks/pre-commit` now blocks it mechanically (enable with `git config core.hooksPath
  .githooks`; see `README.md` → "Git hooks").
- **Never use `--no-verify`, and never delete or edit a hook to get a commit through.** The hooks
  encode rules that were learned the hard way. If a hook is blocking something legitimate, fix the
  hook (or use its documented `PERIAPSIS_ALLOW_*` override) in a visible commit — do not route
  around it. `.githooks/pre-push` likewise blocks force-pushing or deleting `main`.
- Never modify anything under `Kerbal Space Program/` (the reference install). Read-only corpus.
- Never redistribute game content — no texture, icon, or asset in any commit or release artifact.
- `sim/` has **zero references to `UnityEngine`** (ADR-002). Presentation-only in `unity/`.
- (Historical, Unity frozen: do not edit `unity/`.) Unity scripts (`unity/Assets/**/*.cs`) compile as **C# 9**. Do not use C# 10+ syntax
  there (`with` on structs, file-scoped namespaces, `global using`, raw string
  literals, …). `sim/` and `data/` use `<LangVersion>latest</LangVersion>` and ship
  into Unity as **netstandard2.1** plugins (`unity/sync-plugins.ps1`); that is an API
  surface, not a language version — modern C# in those projects is fine.
- No decompiled or reverse-engineered source anywhere in this repo, in any form.
- No trademarks (game title, abbreviation, crew species, celestial body names) in project-authored
  text — prose, identifiers, UI strings, file names. Substitutes: `docs/06-terminology.md`. Exception:
  strings a loader must byte-match (shader names, `.mbm` magic bytes, asset paths) are quoted data
  literals, not prose.
- **Every new project-authored source file starts with the licence header**, matching `NOTICE` exactly:
  `SPDX-License-Identifier: Apache-2.0` then `Copyright 2026 Onack and the Periapsis contributors`, one comment
  line each (`//` in `.cs`/`.shader`/`.cginc`/`.hlsl`, `#` in `.py`/`.ps1`/`.sh`). It goes on line 1, after any BOM
  and below a `#!` shebang, and above any existing top comment or `#pragma`. Never put it on third-party content
  (`unity/Assets/TextMesh Pro/**`), and never remove or change another project's notices. Not needed in
  `docs/analysis-tools/` (temporary instruments) or in files without comment syntax (`.meta`, `.asset`, `.json`,
  `.csproj`, `.md`, …). Existing files get it in one pass: `docs/plans/backlog/source-file-headers.md`.
- **Windows, macOS and Linux are all supported (ADR-015).** Platform-specific code (`#if UNITY_STANDALONE_*`,
  P/Invoke, `.ps1`) needs a working counterpart for each platform, never a silent gap. Paths go through
  `Path.Combine`; scripts come in `.ps1` + `.sh` pairs. Compile-check a platform branch against **netstandard2.1**,
  not net8.0: the Editor never compiles another platform's branch, and net8.0 has APIs Unity lacks (plan 188:
  `ProcessStartInfo.ArgumentList`).
- **The install's own compiled part shaders are not found by name and not in the build** (plan 216, `docs/27`). They come
  from `PartShaderLibrary.TryGet`, which loads a per-user cached bundle built by `data/Shaders/`. Never `Shader.Find`
  them, never commit the bundle or its bytes, and keep the `Standard` path as the per-material fallback (Metal and Vulkan
  have no programs). The AssetBundle module (`com.unity.modules.assetbundle`) must stay enabled.
- **Every shader that code finds by name must be in `m_AlwaysIncludedShaders`** (`unity/ProjectSettings/GraphicsSettings.asset`).
  The Editor finds any shader; a built player only has shaders a build scene uses or that list names, so
  `Shader.Find` returns null there and `new Material(null)` throws (plan 189: players crashed on load).
  `AlwaysIncludedShadersTests` enforces it; add new shaders to the list in the same change.
- No hardcoded install path in tooling — always a runtime argument/setting.
- **The install is always present at runtime. Do not write no-install fallbacks.** Periapsis ships
  no game content, so it cannot run without the player's install; a configured install path is a
  hard requirement, not an optional enhancement. Do not add "if the install/atlas/texture catalogue
  is missing, show text instead" branches to UI or presentation code. Plan 052 added one (text
  stage rows beside the icon tiles) and it was removed as clutter. A missing *individual* asset
  (one texture name not found) is still logged; a missing install is not a mode to support. Tests
  keep their `KspCorpus.InstallRoot == null` early return, which is about CI machines, not the game.
- **Never compare floats/doubles with `==`.** Always use epsilon comparison: `Math.Abs(a - b) < epsilon`
  or a helper like `Numeric.EpsilonEquals`. Floating-point arithmetic accumulates rounding errors,
  so exact equality checks fail unpredictably. Choose epsilon based on context (e.g., 1e-9 for angles,
  1e-6 for orbital elements).
- **Harness runs never touch the owner's real saves or settings.** Before any run that launches, resumes or saves a game
  (Unity play mode via MCP, or the Godot harness), point both heads at a temp folder: Unity
  `PeriapsisHarness.UseSavesRoot(<temp>)`, Godot `-saves <temp> -content-settings <temp>` (or `PERIAPSIS_SAVES_ROOT`).
  On 2026-10-15 a plan-270 parity run launched into the owner's game `sandbox-63` and Unity's autosave overwrote its
  `persistent.sfs`; there was no backup. Never call `UseGame` on an existing game name.

## Docs

- `docs/` — implementer-facing specs (numbered `01`–`20`), observations and `docs/analysis-tools/`
  (the census and probe instruments the specs cite, referred to as `analysis-tools/<name>`). Read before
  touching a format this repo already parses; cite rather than duplicate. Spec work a plan asks for is done
  here, in `docs/`, and nowhere else.
- **Never read, list, search or write anything outside this repository** — not the parent folder, not any
  sibling of this repo, no `../` paths at all. If a plan, task doc or older note points outside the repo,
  do the work in `docs/` and say in the report that the plan pointed elsewhere; keeping any other copy in
  step is not this repo's job. The only exceptions are the game's own save folder that the running game
  writes to (`Saves/<game>/` under the per-OS saves root in `README.md`, `%LOCALAPPDATA%\Periapsis` on Windows) and the reference install path the game is
  configured with, used through the game and the harness: name which game's saves a harness run
  overwrote.
- `docs/00-project-plan.md` — the standing plan. **Update it when you finish something** — check the
  box, record the number and denominator, not just a checkmark.
- `docs/plans/` — one plan (`NNN-<slug>.md`) + task doc (`NNN-<slug>-task.md`) per non-trivial
  feature.
- `docs/plans/known-bugs.md` — running list of deferred bugs and performance issues collected
  during implementation. Check before investigating a symptom that may already be diagnosed;
  add to it when deferring a known issue rather than fixing it in the current branch.
  **It holds open problems only. Delete what is solved; never mark it solved.** This applies at every
  level: a whole entry, one bullet, one sentence or one table row inside an entry that is otherwise
  still open. Do not write "fixed by plan NNN", "closed", "resolved" or "~~struck~~" into the list.
  Delete the text and name what you removed on the fixing plan's `**Fixes:**` line. The evidence (numbers, before/after)
  goes in that plan's Outcome, not here. When you edit the file for any reason, also delete any solved
  leftovers you notice. (2026-10-12: plan 177 rewrote a fixed bullet as "fixed by plan 176" instead of
  deleting it, because the rule was read as applying only to whole entries.)
  When a symptom looks familiar, search `docs/plans/` — the fixing plan's Problem/Outcome has it.
  **Within 10 % of a reference reading is a match** (owner, 2026-10-13). Do not open or keep an entry for a smaller
  gap, and accept a fix that lands inside it. For a part that carries a small share of the whole (an RCS block on a
  plane), judge the whole-craft number, not the part's own.
- `docs/plans/backlog/` — features and design gaps as plan stubs (goal + diagnosis so far), indexed in its
  `README.md`. A stub picked up gets the next plan number and a full plan. A known-bugs entry that turns out
  to be a missing feature moves here.
- `docs/plans/how-to-implement-a-plan.md` — **follow this for any non-trivial change** (>1 file, or
  any new file): branch → investigate → write plan+task doc, stop for approval → delegate
  implementation, stop before commit → review diff → commit only on explicit instruction. Check its
  "When to Skip Stages" table for trivial fixes. Standing override baked into that doc already: Stage
  5c is squash-merge into `main`, not `--no-ff`.
  **Approval means an explicit go-ahead to implement** ("go", "implement it", "approved"). The owner
  answering the plan's open questions or decisions is *not* approval: fold the answers into the plan,
  report what changed, and stop again. When a reply could mean "don't implement yet", read it that way
  and ask; do not pick the reading that lets work continue. (2026-10-08: "5: correct, dont implement"
  was read as being about one decision, and plan 078 was delegated without approval.)

## Build & test

```
dotnet test Periapsis.sln
powershell -File unity/sync-plugins.ps1
```

Full command list in `README.md`. Always run `dotnet test` after touching `sim/`/`data/` before
declaring anything done.

**Install-backed tests (plan 292).** About 200 tests read the reference install (`KspCorpus`). They find it
through `PERIAPSIS_KSP_INSTALL` or by walking up from the test binary to an install folder sitting next to
this repository. A worktree outside the KSP workshop folder (a scratchpad or temp worktree) finds nothing and
those tests **return early and report passed**, so a green run proves less than it looks. Before `dotnet test`
in such a worktree, set `PERIAPSIS_KSP_INSTALL` to the install root (the folder holding `KSP_x64_Data`,
`GameData` and `Physics.cfg`; e.g. `export PERIAPSIS_KSP_INSTALL="<workshop>/Kerbal Space Program"`). When no
install is found the run prints `[Periapsis] NOTE: no reference install found ...` at the start
(`tests/Directory.Build.targets`); treat that line as "install-backed tests did not run". Note too that with the
variable set `DemoFreePlaySession.Create` loads the install's `Physics.cfg` when none is passed; a fixture that
wants no physics config passes `allowInstallPhysicsFallback: false`.

### Second head: Godot (`godot/`, ADR-016)

- `godot/` is an experimental second presentation head next to `unity/`. Unity is frozen (2026-10-16, ADR-017); Godot is the head. Setup,
  run arguments and the harness are in `godot/README.md`.
- It references `sim/` and `data/` as project references (`net8.0`), so there is **no sync step**, and
  modern C# is allowed there. The Unity C# 9 rule does not apply under `godot/`, and vice versa.
- **New map or flight toggles go into the right-hand menu (the tool rail), not as new standalone buttons** (owner, 2026-10-27, plan 689). A map overlay is one `OverlayRegistry.Register` call (`MapView.Overlays`, listed by the rail's Overlays tool).
- It needs the **double-precision** Godot build from `godot/build-engine.ps1`/`.sh`, whose packages land in
  `godot/.nuget-local/`. Never let it restore Godot packages from nuget.org: those are single-precision
  builds under the same version number. `godot/nuget.config` enforces this; do not loosen it.
- Axes differ from Unity: sim → Godot is a rotation, not a mirror, and `.mu` meshes need one reflection on
  import. Read `docs/23` §1 before touching `godot/Scripts/GodotFrames.cs` or `VesselNodes.cs`.
- A change to the `sim/Presentation` contract (snapshots, `FlightSessionBootstrap`) now has two consumers:
  build `godot/` too (`dotnet build godot/Periapsis.Godot.csproj`).
- Session assembly lives in `sim/Presentation/FlightSessionBootstrap.cs`. Do not add new session-setup logic
  to `DemoFreePlayHost` or to the Godot `Boot.cs`; put it in the bootstrap so both heads get it.
- **A Radial twin is a flipped part (plan 638).** The Radial 2x copy is the true reflection of the primary, not a turned copy: its entry/part carries `MirrorAxis` (the part's own axis 0 to 2 its geometry is negated along, -1 = none; the craft file's `mir`, a flight save's `mirrorAxis`), the pose beside it is `S·R·D` (a rotation), and both heads draw the holder with a negative-determinant basis (`GodotFrames.FlippedPartTransform`: the model's X, Y, Z are the holder's X, Z, Y). Mirror and Radial 3+ are still turned copies. Code that carries a point of a part's own geometry to the assembly frame (a hull corner, a box centre, the mass offset) applies `CraftAssemblyPart.Flipped` first; code that reads a part's own vectors (wheel down, spin axle, thrust) keeps the rotation as the pose gives it. A world-referenced rotation of a node under a flipped holder (steer, spin, gimbal, control surface) goes through `PartPoseNodes.Rotated` (`GodotFrames.FlipConjugate`), or both wheels of a pair would steer opposite ways. `-harness editor-fixes -sym638 sph|vab|shot|wing` measures the drawn vertices of the twin against the reflected primary (strict, no tolerance); use it, not the axes, when you change anything here. **Plan 653:** what the player does to one member afterwards (gizmo move, ring turn) reaches the twin through `EditorAssemblyDraft.TwinLocalDelta` (the pose-frame delta conjugated by the flip: position along the flip axis negated, a turn keeps the part of its axis along it), so the twin stays the exact reflection (`-sym638 nudge`); the aero reads every part's own numbers (cube flow/force/torque, centres of pressure and lift, node directions) through `CraftAssemblyPart.Flipped`, never raw.
- **Career UI (plan 427).** A career screen takes its numbers from `CareerFormat` (funds and reputation whole, science one decimal, a change with its sign; `UiTheme.Gain` and `Loss` for the tone) and its top bar from `CareerBar` (one per scene, fed by `CareerSummary`, which decides by mode what shows: sandbox nothing). A new building window uses `UiKit.TitleBar`, `UiKit.WindowStyle`, `DraggablePanel.FitToScreen` (below the career bar, `UiTheme.WindowTopInset`) and `CloseOnEscape`; hand-built title bars and sizes are what plan 427 removed. A career reward or penalty the player should not miss is posted with `PostMessage(..., toast: true)` (the head shows it as a toast in every scene; `CareerToasts.Qualifies` lists what toasts without the flag). `-harness career-ui` photographs every career window at the sizes it is run at.
- **Performance work starts with the numbers (plan 391).** `PERIAPSIS_FRAME_PROF=1` (or `=alloc`) with `-harness pad-idle`/`launch` and `PERIAPSIS_QUALITY=0` writes per-scope ms per frame (mean and worst frame) into the harness JSON; add `FrameProfiler.Begin`/`Lap` scopes to find the cost, do not guess. `tools/gen-big-craft.py` makes a 600-part craft. `sim/`, `data/` and the Godot head are compiled optimised even in Debug (the editor binary runs Debug); a per-part cost measured on an unoptimised build is not the cost. Per-part work must not run every frame unless the part changed: cache what depends on the part list (`ReferenceEquals` on the list, which is replaced, never edited, when the craft changes) or write to a Godot node only when the value changed (a write notifies the node's whole subtree). Other agents' runs share the machine: repeat a measurement and compare ratios.
  **Plan 401 (hitches, JIT, allocation):** `PERIAPSIS_HITCH_MS=<ms>` (default 50) lists every frame after the warm-up that took that long with its 34 largest scopes in the harness JSON (`profileHitches`), `frameTimeMaxAfterWarmupMs`/`framesOver50msAfterWarmup` say how bad the worst frame of our own work was, `jit.*`, `gc.*` and `workingSetMiB` are in `profileTotalMs`/the report, and a baseline is a worktree of `origin/main` with only the profiler files copied in, run alternately with the branch. A cache keyed by a part list must use `PartListLineage.RootOf(list)` when it does not read masses (a live-mass refresh makes a new list every few frames of a burn); one that does read them is rebuilt then and must be cheap. A method a game calls a few times runs as unoptimised tier-0 code for its first 30 calls: `[MethodImpl((MethodImplOptions)512)]` (AggressiveOptimization, not named in netstandard2.1) on the heavy ones. A loop over every part that searches a list for every record is the stage press's cost: build a map once. Never do file or decode work on the main thread in a frame the player can see (the sound clips of a craft are decoded by a worker from the first frame; `JitWarmup` compiles the sim, the data layer and the head, and the generics their bodies call, in the background).
  **Plan 456:** `PERIAPSIS_JIT_LOG=1` lists what the main thread still compiled after the warm-up (`jitMethods`, `jit-types.txt`); the types go into `godot/Data/jit-warm-types.txt` (remake it when a hot path gets new collections of structs; do not scan for every closed generic type, it is a minute of compiling). A config parse that a part definition always answers the same way is read once per definition (`ConditionalWeakTable`), not per call: an engine's modules were parsed for every activated engine on every thruster-group build. Never ask the engine for what a node cache can say (a node's children, its parent) in a loop over the parts, and never re-apply a visibility or pose that was applied unchanged.
  **Plan 468 (the stage press costs what changes):** `PERIAPSIS_FRAME_PROF=1` also writes `profilePresses` into the harness JSON: one line for every frame that fired a stage (the wall time and the press scopes in a fixed order), the table to compare a branch with a baseline worktree press by press. A staging that only takes parts away leaves the primary vessel's built parts in place (`VesselNodes.TryShrinkInPlace`: the lists are reordered to the new part list, only the parts that left go to a handover stash, and a kept part gets its shroud or link call only when its snapshot changed); anything else (more parts, a new name or variant, a person or flag) takes the stash-everything path. What a part definition says is read once per definition (`DragOcclusion` facts, `PartDefinition.GetAttachmentNodes`, `ActionCatalogue.For`, `PartStagingEligibility`'s module flags, `StageIconClassifier.Classify`, a cargo bay's spec; the shared lists are never edited), and `ActiveEngines.TanksByOwner` is built once per tank list. A dictionary that a hot loop builds per call keyed by two ids joined into text is keyed by the two list indices; a new key or value type is a new generic instantiation for the JIT list (`godot/Data/jit-warm-types.txt`).
  **Plan 474 (a pose change is local):** a servo that moves a subtree replaces the part list (`CommitFreshPrimaryParts(..., posesChanged: true)`); a cache that reads poses must follow it by changing the entries of the parts that moved (`FollowPoseChange`: `DragOcclusion.Update`, `SupportPointCache.Update`, `EcPoolSnapshot.WithPartPoses`), never be keyed by the list and rebuilt whole. A cache that reads no pose or mass is keyed by `PartListLineage.RootOf`. What a follow path gives must equal a rebuild to the bit (a resumed flight builds from scratch): a sum or an argmax kept across updates uses an order that depends only on the poses (fixed blocks, first index on a tie), and `VerifyPoseCaches` is the check a new follow path joins (`RoboticsPerf469Tests`).
  **Plan 476 (the list itself, the sums, the clearance):** a part list a step makes from another is a `PartBlockList` (blocks of 32 parts, `PartBlockList.Builder`: the blocks no change touched are shared; one array of 600 parts is 170 KiB on the large object heap). The centre of mass and the inertia are defined as sums per block of 32 parts added in block order (`MassBlocks`; `CraftAssembly.ComputeCom` and `MomentOfInertia.Compute` are those sums from scratch), the session holds them per primary list (`MassOf`) and a servo's move derives them from the old ones; read them through `MassOf` for the primary list, never sum the list again in a per-step path. `BoxClearanceBelowCentre` takes the exact term only of the parts whose position bound can still reach the lowest (the maximum of the same doubles, so equal to the all-parts scan to the bit).
  **Plan 618 (what a press rebuilds, and the profile's own cost):** a part list of another lineage (a staging, a decoupling) must not scan every part again: `SupportPointCache` takes the per-part best corners of a part that is still there, bit for bit the same pose (`new SupportPointCache(..., previous)`; the mesh points of plan 541 are hundreds a part, and the scan was 36 to 82 ms of each press). A pair loop over the parts reads each part's numbers into arrays first (`WakeShadow`). A node an idle part owns is not read back every frame: a nozzle that draws nothing works out its exit when somebody reads it (`PlumeNodes.RefreshExit`), a packed chute and a hidden tube write only a change. A `FrameProfiler.Lap` by name is six dictionary updates and a clock read: in a loop of 600 parts use a `LapSet` (flushed once a frame) and keep the laps behind `PERIAPSIS_PART_LAPS=1`, or the profile measures itself (13 laps of 600 parts were 1 to 2 ms of a 12 ms frame). A press's frames are in `profileHitches`/`profilePresses`: read them before guessing, the entry that said "0.3 to 1.2 ms" for the contact classification was 36 to 82 ms after a plan that changed what the hull is made of.
- **Self-updater (plan 718, ADR-018).** Logic lives in `sim/Updates` (pure: version, selection, checksums, client, stage, swap, apply) and is unit-tested; the head only wires it (`godot/Scripts/Updates`). The build's read-only repository token (`BuildInfo.UpdateToken`, from the CI secret `UPDATE_READ_TOKEN`, never committed) goes only to `UpdateClient` and only on the API host: never log it, store it in settings or print it; `BugReport.ScrubPaths` removes anything shaped like one. A scripted run never checks or installs unless it names a fake server (`-update-api`), and the `update` scenario swaps only a fake install under its own folders. Never `ExternalOpen` or start the apply process in a harness run (`UpdateEnvironment.Scripted`).
- **Never read a big install file whole and keep it (plan 461).** `sharedassets9.assets` is 526 MB, `sharedassets0.assets` 201 MB: five readers each `File.ReadAllBytes`-ed the first within two seconds (managed heap peak 2.4 GB) and the texture catalogue kept two whole files for the life of the process (730 MB). Open the file (`SerializedFile.Open`, file-backed, reads an object when asked) or take the shared copy (`SharedAssetBytes.Read`: kept six seconds after its last use). The `tour` harness rows report `managedLiveMB` (the heap after a full collection) beside the working set.
- Godot harness runs are always in background mode (plan 311): `-harness` implies `-background` (no focus; on Windows the window is moved far off-screen, bottom of the z-order, no taskbar button, still rendering exactly like a foreground window, plans 314 and 516; elsewhere minimised), so an agent's run never steals the owner's desktop focus. Never pass `-foreground` in an agent run.
- There is no MCP bridge for Godot. Verify with the harness: `-harness <scenario>` writes JSON and a PNG.
- **Version and bug reports (plan 641).** The build's version (`2026.10.25.3 (a1b2c3d)`, `-dirty` for uncommitted changes, `dev` without git) is generated by `eng/BuildVersion.targets` and read as `Periapsis.Sim.Diagnostics.BuildInfo.Display`. A harness scenario writes its report with `HarnessJson.Serialize(report, options)`, never `JsonSerializer.Serialize`, so the JSON carries `"version"`. A scripted run never opens a browser or folder (`ExternalOpen.Stub`); the pause menu's Report bug (`BugReporter`) goes through it. Anything that leaves the machine in a report passes `BugReport.ScrubPaths` first. New screens need nothing for the version label (one layer over all), but keep the strip below the panels (20 px above the window's bottom edge) free: `-harness version` fails when a button or readout covers the label.
**`dotnet test Periapsis.sln` must print two `Passed!` lines (Data and Sim).** A test project that fails to compile
prints no result line at all, and the other line then reads as "all green". Plan 193 nearly merged a Data test file
that did not compile; the delegate reported "no failures" from the Sim line alone. Count the lines. For manual testing in the Unity Editor (MCP probes, the flight harness,
console pitfalls), see `docs/TESTING.md`.

Unity-side (`unity/Assets/**/*.cs`) has no equivalent automated check — `dotnet build` doesn't cover
it, and headless `Unity.exe -batchmode` typically can't be driven from an agent shell (licensing IPC
handshake fails even when the install is fine). Don't burn time retrying that; ask the user to verify
in the Editor themselves — this project already treats visual/Editor verification as something that
can't be delegated. Two caveats, both with recipes in "Verifying Unity-side changes" below:
`unity/Assets/**/*.cs` **can** be compile-checked against the real Unity DLLs, and frame cost **can**
be measured live over MCP. It is rendering/layout correctness that genuinely needs a human.

**(Historical, Unity frozen 2026-10-16: the sync-plugins duty no longer applies.) Unity never sees `sim/`/`data/` source directly** — it references the precompiled
`Periapsis.Sim.dll`/`Periapsis.Data.dll` sitting in `unity/Assets/Periapsis/Plugins/` (gitignored,
per-checkout build output). `dotnet build`/`dotnet test` passing against the `net8.0` target does
**not** refresh those — a new type or method added to `sim/`/`data/` will compile and test clean on
the .NET side while Unity still throws `CS0246: The type or namespace name '...' could not be found`
against the stale DLL. Whenever a change to `sim/`/`data/` is about to be verified in the Unity
Editor, run `unity/sync-plugins.ps1` (or `.sh`) first — it rebuilds both projects for `netstandard2.1`
and copies the DLLs into `Plugins/`. Do this before telling the user to test in Unity, not after they
report a missing-type error.

**A Unity compile error can be silent over MCP** (plan 150). After `AssetDatabase.Refresh`, a script that fails to
compile leaves the old `unity/Library/ScriptAssemblies/Assembly-CSharp.dll` in place, `Unity_ReadConsole` may show
nothing, and play mode keeps running the old code (a new harness method is then "not found"). Check the DLL's
timestamp against your edit, and grep `%LOCALAPPDATA%/Unity/Editor/Editor.log` for `error CS`. Refresh while
stopped: a recompile that lands after you press Play throws you back out of play mode.
Git counts as editing: a `git checkout`, merge or squash that changes any file under `unity/Assets` while the Editor
is in play mode triggers a recompile and domain reload mid-play, and the host's session is gone ("no session",
`IsFlightReady` false, with no error logged). Stop play before branch work, or restart play after it.

### Writing a flight test

Three fixture facts, each of which has silently invalidated a test:

- **Pass a `physicsConfig`.** Without one, `DemoFreePlaySession` never engages attitude dynamics
  (`AttitudeDynamicsAvailable`) and falls back to the kinematic attitude integrator, which rotates
  the craft from the commanded rate **regardless of whether it has any torque authority at all**. A
  torque assertion on such a fixture passes while measuring nothing. Assert
  `session.AttitudeDynamicsActive` if the test is about torque.
- **Use `spawnOnPad: true` for anything powered.** An orbital fixture hands the vessel back to rails
  as soon as the session judges the step a coast, and the rails path runs no attitude dynamics.
- **Give tanks real fuel mass.** `TestCraftHelper.TestResourcesText` densities are 0.000005 t/unit
  (5 g/unit, what the toy craft were tuned against), so `amount = 800` is **4 kg**: the engine burns
  dry in a fraction of a second and the craft never leaves the pad. Stock densities (0.005 t/unit =
  5 kg/unit) are 1,000x heavier. This presents as a physics bug and is a fixture bug.

- **Landed attitude needs a spinning body.** `TestCraftHelper.TestBodiesText`'s body has no rotation period, so
  `CarryAttitude` (the landed co-rotation) never runs and a landed-attitude test passes on broken code (plan 096).
  Give such a test its own body with `rotPeriod` set.

- **Stability assist is on by default, so a "stick centred" flight test with assist off measures the airframe, not what the player sees.**
  A plane hands off settles where its pitch moment is zero (the stock `Aeris 4A`: AoA -1.2 degrees, level at 300 m/s needs 4.1); with assist on the
  trim integrator holds it level (plan 355). Set `StabilityAssistEnabled` explicitly and say which in the test's name. `Plane355` (the `Aeris 4A` at
  altitude, gear up) and `PlaneHandling355Tests` are the fixture to copy.

`tests/Periapsis.Sim.Tests/GimbalEndToEndTests.cs` documents the first two at their point of use;
read it before writing a new flight fixture.

## Mass units: tonnes vs kg

Every mass-carrying property holds exactly one unit, and its name says which. A reader who sees
`entry.MassTonnes * densityKgPerUnit` can tell it is wrong without opening another file.

| Property / parameter | Unit | Notes |
|---|---|---|
| `PartDefinition.MassTonnes` | t | Always the config value. Never converted in place |
| `EditorAssemblyDraftEntry.MassTonnes` | t | Editor-side, mirrors the config and `.craft` |
| `CraftDryMassEstimate.TotalMassTonnes` | t | Data layer sums config values |
| `CraftWetMassEstimate.DryMassTonnes` / `ResourceMassKg` | t / kg | Split by name; no total (it summed t + kg before 053) |
| `CraftAssemblyPart.MassKg` | kg | Sim-side. `CraftAssembly.Build` converts |
| `ResourceInventory.DryMassKg` / `TotalMassKg` | kg | |
| `ResourceTank.ContentsMassKg` | kg | |
| `ResourceDefinition.DensityKgPerUnit` | kg/unit | `ResourceDefinitionConfig.FromNode` converts the config's t/unit |
| `ResourceDefinitionConfig.DensitiesKgPerUnitFromDirectory(dir)` | kg/unit | No unit argument |
| `CraftInventoryBuild.DryMassKg` / `PropellantMassKg` / `WetMassKg` | kg | |
| `CraftSpawnResult.DryMassKg` / `WetMassKg` / `PropellantMassKg` | kg | |
| Physics state `Mass` (`PhysicsState`, `FlightSession`) | kg | Out of scope — already SI |

**Rule:** config-facing values stay in the config's unit (tonnes) and are named so. Sim-facing values
are kg and named so. Conversion happens once, at `sim/Units/MassUnits.TonnesToKg` (masses and densities alike), never by
rebuilding a catalogue in place. `grep` for `* 1000` on masses should find only `MassUnits.cs`.

Past incidents, for recognising the symptom:
- A flight test fixture tank with `amount = 800` held 4 kg, and the engine burned dry instantly
  (see "Give tanks real fuel mass" above).
- Plan 052 editor Δv read `EditorAssemblyDraftEntry.Mass` as kg. The pod weighed 0.8 kg instead of
  800 kg, so the craft looked almost entirely fuel, and a ~1,700 m/s stage showed 10,906 m/s.
- `CraftResourceBuilder` with the raw catalogue produced dry 1.465 + fuel 1,040 = 1,041.5 "kg" for a
  2,505 kg craft — tonnes + kg mixed. Fixed by converting at the boundary (plan 053).

## Unity runtime gotchas (historical, Unity frozen 2026-10-16)

Each of these cost a diagnosis round-trip at least once. Details in `docs/10-presentation-layer.md`.

- **`LineRenderer.useWorldSpace` defaults to `true`.** Vessel-local `SetPosition` values are then
  read as world coordinates and the line draws from the scene origin — parenting the object under
  the vessel root has no effect on the line at all.
- **Anything that must be visible inside solid part geometry uses the `Periapsis/DebugMarker`
  shader** (`ZWrite Off`, `ZTest Always`) — CoM/CoT markers and the 025 force arrows both do. Do not
  write a second always-on-top shader. **Its fragment returns `_Color` and ignores vertex colour**,
  so `LineRenderer.startColor`/`endColor` cannot tint it; the colour must be set on the material, or
  a whole colour-coded palette silently collapses to one colour.
- **TMP world-space text has its own depth test.** To make a label ignore depth, set `_ZTestMode` on
  `fontMaterial` (an instance) — never `fontSharedMaterial`, which leaks onto every other piece of
  text in the game.
- **`Camera.rect` is clamped to the screen.** A negative or oversized rect shrinks the rendered view
  instead of cropping it, so "crop the bottom off" needs rect, orthographic size and content offset
  moved together.
- **A new `[SerializeField]` field takes its C# initializer**, but changing the default of a field
  that already exists in a committed scene does nothing until `Periapsis/Build Scenes` regenerates it
  (see the scene rule below). A component absent from a scene entirely is the other half of this: it
  presents as a key that does nothing, indistinguishable from a broken binding — check the scene's
  GUID references, not the class name, since scenes reference scripts by GUID.

## Presentation performance

The sim is cheap; **drawing predictions of the sim is what costs frames.** Nearly every FPS
regression in this repo has been orbit sampling, chain propagation, or basis evaluation running at
framerate when it did not need to.

- **Throttle to ~20 Hz, and prefer a background thread.** Previews, orbit sampling, chained-state
  evaluation and basis computation do not need framerate — the difference between 60 Hz and 20 Hz is
  imperceptible for an orbit line or a node marker. Only the final display projection
  (`SimToDisplay`, `LineRenderer` upload, transform assignment) must be per-frame. Cache the
  expensive result and reuse it across frames.
- **Fidelity tracks *stability*, not a single global constant.** Approximations and lower resolution
  are correct while state is changing; do the proper high-fidelity work once it settles. Expose both
  levels as fields rather than hardcoding one number.
  The measured case: a burning vessel's orbital elements change every tick, so its predicted path can
  never be served from cache — it re-ran a full 2048-sample `ForwardOrbitPath.Sample` ~20×/sec at
  **~22 ms each**, halving the frame rate (267→150 FPS). Sampling at 256 points while burning
  recovered 253 FPS with no visible difference, because the orbit is a moving target mid-burn anyway.
  Coasting still uses 2048 — the path is cached there, so full resolution is free. See
  `OrbitLineRenderer.samplesPerOrbitWhileBurning` and `DemoFreePlaySession.IsThrusting`.
- **When a cost appears in only one regime, fix the regime.** Burning vs coasting, map view vs
  flight view, landed vs orbital — a cache that is free in one regime is a per-frame rebuild in
  another. Do not lower the global quality knob to pay for the expensive regime.
- **Suspect per-frame recomputation inside loops first.** `GetNodeBasisAtEpoch` folded the entire
  chained trajectory once *per node per frame* — O(N²). A batch method that folds once and returns
  every basis made it O(N).

## Verifying Unity-side changes (historical, Unity frozen 2026-10-16)

Two things the "no automated check" note above does *not* rule out. Both have saved a diagnosis
round-trip.

### Compile-checking without the Editor (historical, Unity frozen 2026-10-16)

`unity/Assets/**/*.cs` can be compiled for real, with genuine references, without launching Unity —
because the Editor has already been opened on this checkout, so `unity/Library/ScriptAssemblies/`
holds built package DLLs and the Editor install holds the engine DLLs.

Create the csproj **outside the repo** (e.g. `%TEMP%`) so `Periapsis.sln` cannot pick it up:

- `TargetFramework` net8.0, `LangVersion` **9** — this is what actually enforces the C# 9 rule
- `EnableDefaultCompileItems` false, `Nullable`/`ImplicitUsings` disable
- `DefineConstants`: `UNITY_EDITOR;UNITY_STANDALONE_WIN`, so `#if UNITY_EDITOR` branches compile too
- `Compile Include` the repo's `unity/Assets/Periapsis/Scripts/**/*.cs` and `.../Editor/**/*.cs` by
  absolute path
- References: `<UnityInstall>\Managed\UnityEngine\*.dll`; from `unity\Library\ScriptAssemblies\`:
  `UnityEngine.UI.dll`, `Unity.TextMeshPro.dll`, `Unity.InputSystem.dll`,
  `Unity.InputSystem.ForUI.dll`; Newtonsoft from
  `unity\Library\PackageCache\com.unity.nuget.newtonsoft-json@<hash>\Runtime\`; and
  `unity\Assets\Periapsis\Plugins\Periapsis.Data.dll` + `Periapsis.Sim.dll`

Two traps:

- **Do not reference both `Managed\UnityEditor.dll` and `Managed\UnityEditor\*.dll`.** They forward
  the same types and every editor attribute becomes ambiguous (`CS0433`). In Unity 6.3 the modular
  editor DLLs live *inside* `Managed\UnityEngine\`, so one glob picks up both.
- **Referencing `Plugins\Periapsis.*.dll` makes the harness a stale-DLL detector.** Run
  `unity/sync-plugins.ps1` after any `sim/`/`data/` change or the harness reports `CS0246` for types
  that exist in source — the trap described above, surfaced as a build error instead of a mystery in
  the Editor.

It catches compilation only. Layout, rendering and runtime behaviour still need a human.

### A clean console is not a compile check

**Zero errors in the Unity console does not mean the scripts compiled.** In plan 082, `PeriapsisHarness.cs` did not
compile at all. The console showed no errors, and the Editor kept running the previous assembly. A delegated
implementer reported "compile check passed" on exactly that.

After any change under `unity/Assets/`, and **always** when reviewing a subagent's claim:

1. **Positive check.** From `Unity_RunCommand`, call something the change added (a new harness method, a new
   field). `CS0117 ... does not contain a definition` means the Editor is on the stale assembly, whatever the
   console says.
2. **Get the real errors from the offline compile above.** A stale assembly or a quiet console is not an
   answer.
3. **Grep the changed files for broken string literals:** a line that starts with `"` or `'`. Sonnet
   implementers wrote raw newlines inside string literals twice in one session (plans 081 and 082), once in tests
   and once in the harness. `dotnet test` catches the test case; only the steps above catch it under
   `unity/Assets/`.

When delegating Unity-side work, put step 1 in the task's acceptance list.

### Measuring frame cost (historical, Unity frozen 2026-10-16)

The obvious tools do not work:

- The Unity profiler MCP tools are **broken against Unity 6.3** — `HierarchyFrameDataView` columns
  are ints now (not strings), there is no `GetSampleName`, and `ProfilerDriver.GetFrameTime` is gone.
  They fail with a bare "Exception has been thrown by the target of an invocation".
- `Unity_RunCommand` **cannot reference `Periapsis.Sim.dll`** (`CS0234`), so you cannot call sim
  types directly to time them. `System.Reflection` is also blocked, and `System.Diagnostics.Stopwatch`
  is unavailable.

What works — **bisect by toggling one serialized field at a time during the live repro**:

1. Find the component without reflection: `Object.FindObjectsByType<MonoBehaviour>(...)` then match
   `mb.GetType().Name == "OrbitLineRenderer"`.
2. Read/write its fields through `UnityEditor.SerializedObject` + `FindProperty(...)` +
   `ApplyModifiedPropertiesWithoutUndo()`. This needs no assembly reference, and being runtime-only it
   never touches the committed `.unity` file.
3. Read frame cost from `Time.smoothDeltaTime` (not `unscaledDeltaTime`, which is a single noisy
   frame). Take the reading in a *separate* command call — `smoothDeltaTime` lags, so measuring in the
   same call that changed the field reports the old value.
4. If you do want profiler frames, get a valid range from `ProfilerDriver.firstFrameIndex` /
   `lastFrameIndex` — it is a rolling window of absolute indices (e.g. `87105..89104`), **not**
   zero-based. Enable capture first with `Profiler.enabled = true`; opening
   `Window/Analysis/Profiler` alone is not enough.

Recompiling exits play mode, so any runtime field override is lost — which is what you want, since it
means the user then tests the real code path rather than your temporary tweak.

## Workflow notes

- **Run the full test suite and the regression scenario list once per task, at completion** (owner, 2026-10-16). While working, run
  only targeted tests (`dotnet test --filter ...`) and the harness scenario that exercises the change. Reviewers do not rerun a full
  suite the implementer already ran; rerun only after a merge combines branches.

- **Agent working rules** (owner, 2026-10-16 to 2026-10-20). Several agents work in parallel while the owner tests in the main checkout:
  - Work only in your own git worktree under the session scratchpad (`git -C <repo> worktree add <absolute path>`); never edit, build
    or `cd` into the main checkout. Copy `godot/.nuget-local` into the worktree. The hook `.claude/hooks/guard-main-checkout.ps1`
    refuses Edit/Write/NotebookEdit on any path inside the main checkout (the owner can set `PERIAPSIS_ALLOW_MAIN_EDITS=1` to
    lift it for a session); `.claude/hooks/guard-shell.ps1` refuses in-place patch commands and recursive deletes.
  - Merge by squash from a fresh worktree on `origin/main`. Before commit and push, `git diff --stat origin/main` must list only the
    files in the branch's own diff; anything else takes `origin/main`'s version. On a rejected push, rebuild the squash from scratch.
    Build `sim/` for every target (net8.0 and netstandard2.1) and `godot/` before pushing.
  - Shell commands: short and single-purpose, with absolute paths. No `rm -rf` (use a fresh, uniquely named output folder per run),
    no helper run scripts or loops (launch Godot directly, one launch at a time, and make sure it exits), no Python patch scripts on
    source files (use an editor tool), no long `cd … &&` chains. These trigger permission prompts that stop the work.
  - Harness runs are silent: launch Godot with `--audio-driver Dummy` (the owner may be in a meeting). The `sound` scenario reads
    player state, not the audio device, so it works the same.
  - Every Godot launch is in the background (`-harness`, or `-background` outside a harness run), including an exported build
    or an updater relaunch; plain launches put windows on the owner's desktop (plan 718's spike did, 2026-10-28). A short path
    for long-path problems may go under `C:\tmp\<unique name>` (owner, 2026-10-28) if the agent deletes it, and any drive
    mapping it made, before it reports. The shell guard allows exactly that delete: one command,
    `Remove-Item C:\tmp\<name> -Recurse -Force` (or `rm -rf /c/tmp/<name>`), nothing else in it, no wildcards.
  - Harness runs use temporary `-saves`, `-content-settings`, `-game-settings` and `PERIAPSIS_GAME_SETTINGS`, a fresh `-saves`
    folder each run, and low graphics quality unless the check is about visuals. Never touch the owner's real saves or settings.
  - No personal paths in committed files: write `<repo>`, `<scratchpad>` and the install as
    `C:/Program Files (x86)/Steam/steamapps/common/Kerbal Space Program` (or `<install>`), never a home folder or user name.
    The repo goes public.
  - Unity is frozen: no `unity/` edits. Install content is read at runtime only and never committed.
  - Open design choices default to the original game's behaviour. Values come from install data or owner observations (labelled);
    owner design choices that improve on the original are recorded as such.

- Never push without being asked, even after a commit/merge lands.
- After a squash merge, `git branch -d <feature-branch>` will always fail ("not fully merged") — that
  is expected, not an error. Confirm with the user before `-D`.
- If a "finish"/"ship it" signal arrives alongside a report that something in the plan's acceptance
  criteria doesn't work, ask which they mean rather than assuming.
- Never hand-edit a `.unity` scene file. Scenes under `unity/Assets/Periapsis/Scenes/` are generated
  by `unity/Assets/Periapsis/Editor/SceneBuilder.cs` (menu item `Periapsis/Build Scenes`) — a
  serialized field value baked into a committed scene does not update just because a MonoBehaviour's
  C# default changed. If a change requires the scene to be regenerated to take effect, say so and let
  the user run the rebuild themselves; don't touch the `.unity` file directly.
