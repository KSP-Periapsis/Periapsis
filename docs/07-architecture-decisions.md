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

## ADR-015 — Content root is the player install (read in place)

**Status:** accepted

**Context.** The engine must load player-owned game data without redistributing it. Two common patterns are
(1) point at the install and read files in place, and (2) copy/extract the install into an engine-managed
tree (import wizard). The corpus is largely loose files under `GameData/`; wholesale copy costs disk,
stales on game updates, and blurs the “player’s files” provenance story. The project already takes the
install path as a runtime argument in tooling and ships synthetic demo content for install-free free-play.

**Decision.**

1. **Canonical stock/mod bytes** are read **in place** from user-selected content root(s); the install is
   **read-only** to Periapsis.
2. **No wholesale copy/extract** of the reference install as the normal product path.
3. **Optional derived cache** (imported meshes, texture GPU variants, indexes) may live under a user data
   directory; it is deletable and rebuildable; it is never committed or redistributed.
4. **Synthetic demo content** in-tree remains available with **no** install configured.
5. A **path picker / settings** UI (Unity first-run or equivalent) stores the path; source code never
   hardcodes a machine-specific install location.
6. Presentation (Unity) remains an adapter over `sim`/`data` (ADR-002–003). Plan and phase checklist:
   `UNITY.md`.

**Consequences.**

- First-run UX is “select game data folder” + “or continue with demo only,” not “import 20 GB.”
- Updates to the player’s install are visible without a re-import step.
- Loaders and Validate keep a single path-shaped contract.
- Cache invalidation and multi-root search order (demo / install / mods) need explicit design as features
  land (see `UNITY.md` U1/U5).

---

## Open

| # | Question | Blocking |
|---|---|---|
| ADR-011 | C# runtime: JIT/Mono for assembly-loading mods, or AOT with a designed API only | Options R1–R4 + provisional **R4 hybrid** in `12` §4; still needs formal accept |
| ADR-012 | Save format strategy — compatible with the original's, or native with an importer | stock-compatible **writer rules** now in `01` §12; product choice (always stock-shaped vs native+import) still open |
| ADR-013 | Terrain generation approach — faithful to the original's system or an independent design | M3 |
| ADR-014 | Localization grammar-agreement implementation scope — which languages get real agreement rules | low priority |
