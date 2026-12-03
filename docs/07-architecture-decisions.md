# Architecture Decision Records

Decisions taken so far, with the reasoning that produced them. Format: context, decision, consequences,
status. The point is that a future reader — including a future us — should not have to re-derive why.

Status values: **accepted** (decided, reasoning settled), **provisional** (decided, but expected to be
retested against evidence), **open** (identified, not decided).

---

## ADR-001 — Authoritative coordinates live in the simulation, in 64-bit

**Status:** accepted

**Context.** The engine has no double-precision transforms and will not get them. The original game solved
this with a floating origin retrofitted onto engine-owned world state, recentring the world on the active
vessel. That retrofit has known costs: it couples gameplay state to rendering state, and it broke terrain
shading in the original in a way that took a long time to diagnose, because world-space shader maths silently
degenerates when the world is continuously recentred near zero.

**Decision.** The simulation core owns authoritative position in float64 or int64 fixed-point. The engine
receives a camera-local float32 projection each tick and owns nothing.

**Consequences.**
- Precision problem is solved deliberately rather than worked around.
- The simulation becomes headless and unit-testable without a renderer.
- The engine choice becomes reversible (ADR-003).
- The projection boundary is a new source of subtle bugs and needs its own precision test suite.

---

## ADR-002 — The engine is a presentation layer only

**Status:** accepted

**Context.** Tying game state to a specific engine's types is what makes an engine migration a rewrite.

**Decision.** `sim/` contains zero references to engine types, enforced by a CI check rather than by
convention. All engine interaction happens through an adapter that consumes simulation state.

**Consequences.**
- An engine change ports a renderer, not a game.
- Simulation tests run in CI with no engine installed.
- Some duplication of vector and quaternion maths, since engine types cannot be used in the core. Accepted
  cost; it is small and it buys the guarantee.

---

## ADR-003 — Unity 6

**Status:** accepted

**Context.** The original runs on a 2019-era engine version. A reimplementation has no reason to inherit
that. The mod ecosystem's entire muscle memory is C#, which makes this engine family the path of least
resistance for contributors and modders. Against it: the vendor has changed licensing terms disruptively in
recent memory.

**Decision.** Unity 6, latest release. Record the exact version; upgrades are a deliberate decision, not
drift.

**Consequences.**
- Modern rendering, 64-bit, current tooling.
- Vendor risk is real but bounded by ADR-002 — the fallback is a renderer port, and an alternative engine
  with C# support is a live option rather than a restart.
- Runtime choice interacts with the mod story (ADR-006): AOT compilation forecloses runtime assembly loading,
  so this is not a free decision downstream.

---

## ADR-004 — C# for the simulation core

**Status:** accepted

**Context.** Alternatives were a systems language for determinism and portability. That buys numerical
control at the cost of interop friction with the engine and with mods.

**Decision.** C#.

**Consequences.**
- One language across core, loaders, presentation, and mods.
- Modding stays coherent with what the existing community already writes.
- Determinism and GC pressure need attention in the physics hot path; this is a known cost to manage, not a
  reason to reverse.

---

## ADR-005 — Apache-2.0

**Status:** accepted

**Context.** The stated intent is unrestricted reuse. Copyleft was the initial instinct, on genre precedent.

Two concrete problems with plain GPLv3 for this project specifically:
1. **It would likely encumber every mod.** Plugins linked against the engine API are generally derivative
   works, so a GPLv3 engine tends to force mods to be GPLv3. For a project whose central value proposition
   is its mod ecosystem, that is self-defeating.
2. **It sits awkwardly with a proprietary engine runtime** and with some distribution platforms' terms.

There is also a plain mismatch: "anyone can do whatever they want with it" describes a permissive licence.
GPLv3 is a restriction.

The usual argument for copyleft — preventing proprietary appropriation — is weak here, because the codebase's
value is bound to content whose rights belong to someone else, making appropriation unattractive and legally
risky for the appropriator.

**Decision.** Apache-2.0. It matches the intent, avoids both problems, and adds an explicit patent grant that
MIT lacks. If copyleft is ever wanted, use GPLv3 *with a linking exception* — never plain GPLv3.

**Consequences.** Closed-source forks are permitted. Judged an acceptable cost against an unencumbered mod
ecosystem.

---

## ADR-006 — Moddability is designed, not emergent

**Status:** accepted

**Context.** The original's mod ecosystem was an accident of implementation: a permissive runtime that allowed
assembly loading and arbitrary method patching, plus text-based content that someone eventually wrote a
patcher for. Nobody specified either. That accident is the single biggest reason the original outlived its
studio — and it cannot be relied upon to recur, because modern engine defaults foreclose it.

**Decision.** Three explicit mechanisms, specified rather than tolerated:
1. Content as data — parts, planets, resources definable with no compilation.
2. A config **patching** mechanism, so mods need not fork data files.
3. A versioned plugin API with a written stability commitment, plus embedded scripting for the long tail.

**Consequences.**
- Beats accidental moddability, and does not depend on the runtime being permissive.
- The C# runtime choice must be made deliberately: assembly-loading mods imply a JIT/Mono commitment.
- API stability becomes a real obligation with real cost. That is the point.

---

## ADR-007 — No binary compatibility with the original's mods

**Status:** accepted (narrowed: **binaries** out; **content portability** is a positive goal)

**Context.** Binary compatibility would be the fastest route to a large mod library on day one. Players
also reasonably want existing *content* mods (parts, patches, configs) to work with as little rework as
possible.

**Decision.**

1. **Not pursued:** load original plugin assemblies, Harmony-style patches, or any API that requires
   cloning the original’s internal type graph. Source-level familiarity only for *code* mods.
2. **Pursued where cheap and clean-room-safe:** maximize **drop-in usefulness of text and asset content**
   that already lives under `GameData` — same container (`01`), same part/model/texture path habits,
   stem texture resolution (`03`), and a patch language whose *capabilities* match common author
   workflows so ports are often mechanical. Optional later: importers or compatibility shims for
   widely used *text* patch dialects if they can be specified from public docs/examples without
   copying foreign implementations.

**Consequences.**

- Achieving binary compatibility would require reproducing the original's internal type shapes — an
  architectural and **provenance** problem. Still rejected.
- Code mods **must be ported** to the Periapsis plugin API.
- Pure or mostly-data mods (new parts, rebalances, many patches) should aim for **best-effort load**
  with documented gaps; “works unchanged” is aspirational, not a v1 guarantee.
- Product messaging: *not* “compatible with existing mods,” rather “reads the same content formats;
  many content mods need little or no change; plugins need a port.”

---

## ADR-008 — Reduced-coordinate multibody structural dynamics

**Status:** provisional — prototype before committing

**Context.** The original models every part as a separate rigid body with joints in a general-purpose solver.
The resulting structural wobble is the single most persistent complaint about it, and it is an artefact of
that choice rather than a modelling decision. A reimplementation that owns its own physics does not have to
inherit it.

**Decision.** Target a reduced-coordinate multibody formulation, with structural flex as a deliberately
modelled property. Prototype and profile at 50 / 150 / 300 / 600 parts **before** committing to it.

**Consequences.**
- Highest-value differentiator available — the one place to be decisively better than the original.
- Highest technical risk in the project. Stability and performance are empirical, not decidable on paper.
- Documented fallback: constrained rigid bodies with stiff joints, i.e. the original's approach done
  carefully. Choosing the fallback is not a failure.

**Owner decision, 2026-10-27: no wobbly rockets.** The owner always flew the original with a joint-reinforcement
mod, because "adding a hundred struts to make it playable is not fun". Whatever structural model is built, a
stack must stay stiff by default, with no struts needed to fly; any flex is cosmetic or off by default. Today the
vessel is one rigid body (servo joints aside, plans 449/503), which meets this. Fun and frame rate come before
realism here (same reasoning as the robotics choice in `plans/backlog/robotics-aero-on-links.md`).

---

## ADR-009 — Trademark-avoidant naming, with a data-identifier exception

**Status:** accepted

**Context.** Genre precedent avoids the original's marks in project naming. The convention of using the
original's initials is unavailable here, since the abbreviation is itself the mark being avoided.

**Decision.** Project name **Periapsis**. No use of the original's title, abbreviation, crew species name, or
celestial body names in project-authored text, identifiers, or user-facing strings. Strings a loader must
byte-match are preserved verbatim and quoted as literals.

**Consequences.**
- Requires role-based internal names for celestial bodies, with the mapping to data values recorded in
  exactly one place (`06-terminology.md`).
- Needs a CI check, because this is the kind of rule that erodes silently.
- The exception is load-bearing: renaming data identifiers would make the specifications wrong. The test is
  whether the project chose the string or must match it.

---

## ADR-010 — Provenance discipline over licence as the primary legal control

**Status:** accepted

**Context.** A decompilation of the original exists and is trivially available. The instinct is to treat
licence choice as the main legal question. The evidence says otherwise: projects derived from decompilation
have been taken down and litigated, while independently-reimplemented projects on the same
player-supplied-assets model have not. The distinguishing variable is authorship provenance.

**Decision.** Two permitted channels for behavioural knowledge — a specification derived from data files, or
a dated behavioural observation record. No decompiled material in the repository in any form. A contributor
who has read the decompilation of a subsystem does not author that subsystem.

**Consequences.**
- Slower than transliteration, by design.
- Every specification must state its derivation and what was deliberately not consulted, making provenance
  auditable rather than merely asserted.
- The existing decompilation remains useful as a **testing** asset and is excluded as an **authorship**
  asset. Contributors must hold that line themselves; it is not externally checkable.

---

## ADR-015 — Windows, macOS and Linux are first-class targets

**Status:** accepted (2026-10-12, owner decision)

**Context.** Players own the reference install on all three desktop platforms, and the engine ships no game
content, so each of them can run it. Until now nothing said so. The install-path Browse button worked only on
Windows and its doc called that a "documented gap".

**Decision.** Game code, tooling and docs must work on Windows, macOS and Linux. Platform-specific code is
allowed only behind a working implementation for each platform, never a silent gap or a "not implemented" stub.

**Consequences.**
- P/Invoke and Windows-only APIs need a counterpart on the other two platforms (or a portable replacement).
- Paths go through `Path.Combine` and `Path.DirectorySeparatorChar`; no hardcoded `\`, drive letters or
  `%LOCALAPPDATA%`-shaped assumptions.
- Scripts come in `.ps1` + `.sh` pairs, as `unity/sync-plugins` already does.
- Live checks on macOS and Linux are the owner's; a change that touches those branches states what was only
  compile-checked.
- Existing Windows-only code is listed in `docs/plans/known-bugs.md` ("Windows-only code paths (ADR-015)").

---

## ADR-016 — Godot as a second, experimental presentation head

**Status:** accepted (2026-10-15, owner decision; plan 258)

**Context.** ADR-002 claims an engine change ports a renderer, not a game, but only one renderer existed, so the
claim was untested. Moddability ranks above looks and performance for this project (owner, 2026-10-15). Unity
constrains it: runtime assembly loading needs a Mono build, plugins cannot be unloaded, and asset mods need the
exact Unity editor (`12` §4, ADR-011). Godot 4 is MIT-licensed, runs C# on .NET 8 with unloadable
`AssemblyLoadContext`s, loads glTF, resource packs and text shaders at runtime, and can be built with 64-bit
positions.

**Decision.** Add a Godot 4 head in `godot/`, side by side with `unity/`, consuming the same `sim/` and `data/`
through the same snapshots and the engine-free `FlightSessionBootstrap`. It uses a **double-precision** Godot
build made from source (`godot/build-engine.ps1`/`.sh`), because official binaries are single-precision and
double is the build we would ship. Unity stays the primary head; ADR-003 is unchanged. The Godot head may lag
Unity in features; it must keep compiling when the `sim/Presentation` contract changes.

**Consequences.**
- `sim/` and `data/` gain a second consumer that references their `net8.0` builds directly; no plugin sync.
- Sim→Godot display is a proper rotation `(x, y, z) → (x, z, −y)`; Unity's is a mirror. Unity-authored `.mu`
  meshes need one reflection on import into Godot (`23` §1).
- Game logic found in Unity scripts while building the second head is listed in plan 258's task doc (seam audit)
  and moves to `sim/`/`data/` over time.
- ADR-011's options get cheaper to test: collectible load contexts make plugin unload (`12` §3.2) possible.

---

## ADR-017 — Unity head frozen; Godot is the head

**Status:** accepted (2026-10-16, owner decision: "we are not touching the unity implementation anymore")

**Context.** ADR-016 added a Godot head as a second, experimental head with Unity primary. Plans 258-315 then ported
flight, map, editors, hub, atmosphere and harness tooling to Godot, and it is now the head the owner tests. Keeping
Unity in step (plugin sync, compile checks, MCP parity runs) costs effort on every change and no longer buys anything.

**Decision.** Unity is frozen as of 2026-10-16: no edits under `unity/`, no Unity verification, no sync-plugins step.
Godot is the only head developed. `sim/` and `data/` stay engine-free (ADR-002) and shared rules stay there, but they
need not be kept compatible with Unity, and Godot may diverge from and improve on Unity's look and behaviour.
ADR-016's "Unity stays the primary head" and ADR-003's primacy are superseded for current work.

**Consequences.**
- Pending Unity spot checks and parity measurements (plans 283, 285, 298, 299, 302, 305 and others) are dropped.
- Unity-side entries in `docs/plans/known-bugs.md` are won't-fix; they are marked "(Unity, frozen)".
- The Unity sections in `AGENTS.md` are kept as historical; `unity/` stays in the tree for reference.
- `sim/` or `data/` changes may break the Unity build; that is accepted.
- **Plan 723 (2026-10-28, owner: main only needs to support Godot, Unity is someone else's problem):** the Unity head is removed from `main` (`unity/`, `sync-plugins`, the netstandard2.1 target of `sim/` and `data/`, Unity-only tests and docs). Last Unity state: branch `unity` / tag `unity-final`.

---

## ADR-018 — The game updates itself from GitHub Releases

**Status:** accepted (2026-10-28, owner decisions; plan 718)

**Context.** Builds are published as GitHub releases (plans 651, 652). Players (a few testers now, the public later) should not have to find and unpack each build by hand.

**Decision.**
- **Source and channels.** The releases of the project's GitHub repository. One release a week is published automatically as a pre-release (the **dev** channel); the owner promotes one to **stable**
  by unticking "pre-release". The player chooses the channel in Settings (stable by default).
- **Asks, never silent.** On start the game checks once (at most every 12 hours, in the background, silently on any failure) and asks Yes/No. No records that version as declined; it is asked again only for a
  newer one, and Settings has an Update button whenever one is known. There is an opt-out in Settings, and `PERIAPSIS_NO_UPDATE_CHECK=1`. A developer (`dev`, `-dirty`) build, the editor and a scripted run never check.
- **Version.** The calendar version of plan 641 (`YYYY.MM.DD.N`), compared as four numbers; the hash is ignored. The release tag is `v<YYYY.MM.DD.N>`.
- **Integrity.** Each release carries `SHA256SUMS`; the download must match it, and each archive carries `update-manifest.json` (version, platform) that must match what was asked for. No signing for now; this
  guards against damage, not against a compromised repository.
- **Replacing the running game.** The game copies its own build to the player's data folder and starts that copy, headless, in an apply mode (`--apply-update <request file>`); the copy waits for the game to exit,
  moves the install aside as the one kept previous build, moves the staged build in, starts it and watches for its start marker (a build that exits without one is rolled back automatically). No second program is
  built or shipped. Windows and Linux replace the install folder, macOS the `.app` bundle (`ditto`, quarantine attribute cleared). A folder the player cannot write is not updated in place: the release page is opened.
- **Rollback.** "Restore previous version" in Settings runs the same swap backwards. Saves and settings live outside the install and are never touched; a newer build may write saves an older one cannot read (a
  warning is a later item, not decided here).
- **While the repository is private** a fine-grained read-only token (Contents: read, this repository only) from the CI secret `UPDATE_READ_TOKEN` is built into the game and sent as `Authorization` on the API request
  only (never on the redirect to the storage host); without it (local builds, a public repository) the request is anonymous. It is never logged, stored or put in a bug report. It expires (at most a year) and anyone
  who extracts it can read the repository's source; the owner accepts both.

**Consequences.** `.github/workflows/release-weekly.yml` and a reusable `distributable-build.yml` make the releases; the first needs the secret while the repository is private. Deleting the secret and making the repository
public changes nothing in the game.

**Addendum (2026-11-10, plan 1602): experimental channels.** Besides Stable and Dev a player can follow a named experimental **channel** (`upscalers`, `pr-1234`), chosen in a picker in Settings, Updates.
- **Release shape.** A pre-release tagged `exp-<id>-<calendar version>` (a tag neither the strict rule `UpdateVersion.TryParseTag` nor the older lenient pattern accepts, so Stable and Dev players are never offered it),
  archives `periapsis-<calendar>-<id>-<os>`, `SHA256SUMS` and a display-only `channel.json` (title, description, engine, notes, ended, successor, listed; English; lengths capped). Only the latest release of a channel is
  kept: CI deletes the previous one and its tag after publishing. Published only by a hand-started `workflow_dispatch` (`channel`, `ref`, `listed` inputs).
- **Which channels the picker lists.** `channel.json` says `"listed": true|false` (false when missing). Only the workflow input `listed` can write true (the plan job refuses it for any run not started by hand); a
  hidden channel is reached by typing its code, looked up in the releases the last check already fetched. Hidden is not protected: the token and the checksums are the protection.
- **Switching replaces the install in place** (one archive download each way), ignoring "newer than installed" (a switch back to Stable can be a downgrade), with the one previous build kept. The staged archive's
  `update-manifest.json` must name the channel that was asked for (an experimental id), or none (Stable, Dev). Same saves folder for every channel; one confirm sentence warns that another channel's build may write
  saves another build cannot read. The build knows its channel (`BuildInfo.Channel`, `PERIAPSIS_CHANNEL` at build time). A channel that ended (`ended: true`) or vanished offers its successor once.
- All logic is in `sim/Updates` (`UpdateChannelId`, `ChannelInfo`, `ChannelRelease`, `ChannelListing`, `ReleaseSelector.ListChannels`/`ForChannel`); the head only draws it (`UpdateChannelPicker`). `channel.json` and the
  archives go through `UpdateClient`, so the token rules are unchanged.

---

## ADR-019 — Mod support lives per mod under `mods/`, registered through one core registry

**Status:** accepted (2026-11-07, owner rule of 2026-11-06 in `AGENTS.md`; plan 1522)

**Context.** Support for other people's mods (Firespitter, DMagic Orbital Science, ReStock, Near Future and others) had grown as module definitions inside `data/Parts/Modules/`, literal mod module names
in `sim/` call sites (plans 1496 and 1513 each fixed a literal-name mistake at about ten places) and mod names in head harness checks. A mod's support was scattered, and a mod written for Periapsis
itself had no place to go.

**Decision.**
- **One folder per mod:** `mods/<ModName>/Sim/` is a project (`Periapsis.Mod.<ModName>.csproj`, assembly `Periapsis.Mod.<ModName>`) that references `data/` (and `sim/` when it needs it) and no engine (ADR-002).
  `mods/<ModName>/Head/` (assembly `Periapsis.Mod.<ModName>.Head`) exists only when the mod draws or checks something. It references the engine-neutral head API (`sim/Presentation/ModHeads`: `IPeriapsisModHead`, the host
  interfaces `IModHarnessHost`, `IModVesselView`, `IModScienceHost`), never an engine; `ModHeads` finds the implementations in the same `Periapsis.Mod.*` assemblies (plan 1532), `mods/Heads.props` is the one list
  of head projects (only the presentation head imports it) and each head implements the host (Godot: `ModHarnessHost`, `ScienceCheck.ModScripts`). The core names no mod there either: a scenario or script is looked up by name.
- **One registry, in the core.** `Periapsis.Data.Mods.IPeriapsisMod` is what a mod implements: its module behaviour definitions (`Modules`) and its alias table (`Aliases`: the mod's module name to the
  stock module whose job it does). The core never names a mod. `ModPlugins.Installed` finds every class implementing it in the assemblies named `Periapsis.Mod.*` that are loaded or sit beside the
  running program, sorted by assembly name, so a third-party mod built separately and dropped beside the game registers the same way. A broken mod assembly throws; it is not skipped.
- **How the programs find the mod projects.** `mods/Mods.props` is the one file that lists the mod projects (`ProjectReference` items); the head, the tools and the test projects import it. Adding a mod is
  one line there. It is the only place outside `mods/` that names one.
- **Stock-job modules are aliases.** A mod module that does a stock module's job is one entry in the mod's `Aliases.cs` (ReStock: `ModuleRestockLaunchClamp` is `LaunchClamp`). Every call site that asks
  "is this a clamp?" goes through `ModuleFamilies` (`Resolve`, `Is`), which maps an alias to its stock name; no call site compares a mod's literal module name.
- **Modules only the mod has** (a Firespitter engine, a DMagic experiment) are `ModuleBehaviourDefinition`s in the mod's `Sim/` project, listed by its `IPeriapsisMod.Modules`. The built-in registry set
  (`ModuleBehaviourRegistry.BuiltInNames`) includes every installed mod's definitions, so the generated modding reference and the unsupported-module report behave as before.

**Consequences.** No behaviour changes. Moving the existing mod code was incremental (plans 1522, 1525, 1531, 1532, 1533) and is finished: every mod with support (DMagic, ReStock, WBI, Animated Intakes, SCANsat, Firespitter,
SystemHeat, Near Future with Deployable Engines) has its project. A mod whose code is entangled with the core first needs those hooks made generic (plan 1531: `EngineRotor`, `WheelModelKeys`, `IPeriapsisMod.ResolvePartModels`;
plan 1533: `ReadsFeed`, `PanelTransformName`, `IsEngine` and `DeploysLike` on `ModuleBehaviourDefinition`, and the session's feed model `IFeedModel`, found by `FeedModels` in the mod assemblies, so a `Periapsis.Mod.*`
project may reference `sim/` for a rule that needs `Vec3` and the model readers). **What stays in the core, on purpose:** (1) the scan coverage layer (`sim/Scanning`, `ScanTypes`, `ScanCoverage`) and the heat loop model
(`HeatLoops`: `HeatSimulation`, `HeatLoopModel`, `IHeatModule`) are generic features the mod modules feed, not mod code; (2) data literals a loader must byte-match (the `SCANsatCoverage` contract parameter and requirement
types, the `SCAN_*`/`SCANsat_*` palette nodes, `B9PartSwitch`'s module names, which is a part-patching feature of the core); (3) provenance prose and doc comments that cite a mod's published source; (4) the compatibility rows of
mod folders that have no support project (`sim/Docs/ModCompatibilityNotes`). A new mod's support goes under `mods/`; a mod name found in `sim/`, `data/` or `godot/` code outside those four is a bug.

## ADR-020 — What a mod-compatibility layer may be written from

**Status:** accepted (owner, 2026-11-11), scoped to the experimental branch `experimental-native-modssupport` where the layer is built
(plan 1610, `modhost/`); proposed 2026-11-11 by plan 1609. On `main` it is not in force until that branch is merged.

**Context.** Plan 1609 measured whether mods' own compiled DLLs could be loaded through a stand-in for the original game's published
modding API and the engine API the mods were compiled against. Whatever is decided about building such a layer, any code that matches
names a compiled mod binds to needs a rule for where those names and their behaviour may come from, consistent with the clean-room rule
that this repo holds no decompiled or reverse-engineered source.

**Decision.**
- **Allowed sources:** (1) the third-party mod DLLs themselves, read as metadata only (the assembly, type and member *references* a mod
  makes, through `System.Reflection.Metadata`), never decompiled into prose or code; (2) the mods' published open-source code under its
  licence; (3) the officially published modder API documentation (the Doxygen reference, cited by URL, an archived copy where the site is
  gone); (4) observations of the running original game, recorded as observations are.
- **Never:** the original game's or the engine vendor's own assemblies, opened, loaded, reflected over or listed in any way; anything
  derived from decompiled source.
- **Names a compiled mod binds to are loader literals** (as `.mbm` magic and shader names are): assembly, namespace, type and member
  names, written as code identifiers only where the binding requires it, and justified by "a mod DLL refers to it" (the census in
  `docs/analysis-tools/modrefcensus` is the evidence). Project-authored prose still uses the substitutes of `docs/06-terminology.md`.

**Consequences.** Plan 1609 measured 3,075 game-API and 1,181 engine names across 25 mod DLLs with no short head (zero DLLs covered by the
200 most used game names) and recommended against building the layer now. The owner accepted building it anyway (size fine, correctness
the concern): plan 1610 started it under `modhost/` (`Stubs/` named as mods bind, `Runtime/`, `Tests/`), off unless
`PERIAPSIS_MODHOST_NATIVE=1`, with `docs/analysis-tools/modsigs` (one DLL's references with signatures, attribute constants) as the
per-name evidence and enum values labelled `[C]`/`[P]`/`[H]` at their definition. Per-mod support under `mods/` (ADR-019) is unaffected and
stays the default.

**Amendment 2026-11-19 (plan 1808, owner decision, option (a)).** A mod's Godot-side `Head` project (`mods/<ModName>/Head`) references
`godot-modapi/` (project `Periapsis.Godot.ModApi`: the UI kit `UiKit`, `UiTheme`, `DraggablePanel` and the mod contribution seams in
`godot-modapi/Mods`), and never the Godot head (`godot/`). The Sim part stays engine-neutral: a `Periapsis.Mod.<ModName>` Sim project references
`data/` and `sim/` and no engine, as before. Why: a mod with a window needs the engine's UI, and the alarm clock is the reference example mod authors
copy. Mechanism: the Godot head references `godot-modapi/` and imports `mods/Heads.props`, which lists the mod Head projects; `godot-modapi/` is a
library both sides share, so no project cycle forms (a mod head that referenced the Godot head would close one, which is why it may not). The
contribution seams (a mod's tool for the flight rail, the hub rail and the station top bar; a request dispatch; a sound hook the head implements) are
in `godot-modapi/Mods`, and the head names no mod. The alarm clock's head is `mods/AlarmClock/Head` (plan 1808 pass A).
Also amended by plan 1808: the core gives a mod session hooks (`IPeriapsisModSession` in `sim/Presentation/Mods`: attach to a game, end-of-step,
warp and step limits, next stop) and save files (`IPeriapsisMod.SaveFiles`, copied beside save points); `IPeriapsisMod` gains `Id` and `DisplayName`
(defaults: `Name`).

---

## Open

| # | Question | Blocking |
|---|---|---|
| ADR-011 | C# runtime: JIT/Mono for assembly-loading mods, or AOT with a designed API only | Options R1–R4 + provisional **R4 hybrid** in `12` §4; still needs formal accept |
| ADR-012 | Save format strategy — compatible with the original's, or native with an importer | stock-compatible **writer rules** now in `01` §12; product choice (always stock-shaped vs native+import) still open |
| ADR-013 | Terrain generation approach. **Narrowed by evidence, not yet formally accepted; one premise below was corrected in place (`04` §5) after further evidence.** "Faithful to the original's system" is foreclosed by provenance regardless of preference — that conclusion stands — but not for the reason first recorded here. `10` §1.3 and `14` §7.7 originally reported no stored heightmap anywhere in the corpus, searched via `Texture2D` references and Unity's built-in `Terrain`/`TerrainData` classes, zero occurrences of either. **That was wrong**, and the way it was wrong matters: the search covered every place a *Unity-native* texture or terrain class could hold elevation data and reported the result as though it covered every mechanism. `14` §7.13–§7.15 (draft 11) found the real one — a game-authored `MonoBehaviour` byte-array container with no Unity texture class involved, invisible to a `Texture2D`-shaped search — validated at zero anomalies across 25 instances corpus-wide, with `_Height` binding each body to its own elevation map on 11 of 11 instances checked. **Stored per-body elevation data does exist.** What is still foreclosed by provenance is not the *data* but the *algorithm*: PQS's actual noise functions, LOD-split thresholds, and mod-stacking behaviour are compiled game code with no public specification, and reproducing PQS's exact behaviour would still require reading them from the decompiled source `07` ADR-010 prohibits — that part of the reasoning is untouched by this correction. The design space is wider than first recorded, though: an independent implementation can consume the real stored elevation maps directly as base geometry rather than authoring a heightmap from nothing, and only needs its own independently-designed noise/LOD system for the close-range procedural detail the stored maps don't cover. The texel→metres scale rule (`14` §8 item 12) remains genuinely open and needs behavioural observation, not further data analysis. The real remaining choice is *which* independent design for the parts data analysis cannot supply, not *whether* stored elevation data exists. | M3 |
| ADR-014 | Localization grammar-agreement implementation scope — which languages get real agreement rules | low priority |
