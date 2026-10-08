# How to Implement a Plan

## Overview

This document describes the end-to-end workflow for going from an idea to a merged feature in the Periapsis project. The pattern leverages layered model intelligence: **you** handle architecture and planning (high-value reasoning), then delegate implementation details to cheaper/lesser models (code generation, file edits, testing).

### Principles

- **You write the plan, not the code.** Plans describe *what* needs to happen — files, methods, dependencies, acceptance criteria. No inline code snippets unless absolutely necessary (e.g., a math formula or API signature). This keeps the plan cheap to produce.
- **Lesser models do the grunt work.** Once a plan exists, hand it off to a cheaper model that focuses on producing correct, idiomatic code against existing conventions. The plan tells them exactly where and what to touch.
- **Stop points are sacred.** You stop after creating the plan. The lesser model stops before committing. Merging only happens on explicit command. This gives you full control at every stage and prevents accidental changes to the repository.
- **Unity scripts are C# 9.** Anything under `unity/Assets/` must compile as C# 9 (`with` on structs, file-scoped namespaces, `global using`, raw strings are illegal). `sim/`/`data/` may use modern C#; they reach Unity only as netstandard2.1 plugin DLLs. See `unity/README.md` and `CLAUDE.md`.

---

## Stage 0 — Branch from Latest Main

**When**: At the start of any non-trivial task (anything involving more than one file change or any new file).

**Steps**:

1. Verify you're on `main` and up to date:
   ```
   git status && git log --oneline -n 1
   ```

2. Check for uncommitted changes. If anything is dirty, ask the user whether to stash or abort. Do not proceed with a dirty working tree.

3. Create and switch to a feature branch:
   ```
   git checkout -b <slug>-<short-description>
   ```
   Slug format: two or three short words joined by hyphens, lowercase, max ~50 characters total. Examples:
   - `async-loading-scene`
   - `solar-lighting-fix`
   - `zoom-lod-rework`
   - `fps-counter-overlay`

4. Confirm the branch was created:
   ```
   git branch
   ```
   You should see your new branch marked with `*`.

**Do not push**. Push only happens at the very end, after the user approves the merge.

---

## Stage 1 — Investigate & Understand

Before writing the plan, gather enough context to make informed decisions. This stage answers: *What exists? What's broken? What files are involved?*

**Steps**:

1. Identify relevant source files. Use search tools (`glob`, `grep_search`) to find:
   - Files that define the features being modified
   - Files that depend on those features
   - Test files related to the scope
   - Documentation or plans that reference the affected area

2. Read key files top-to-bottom to understand the current state:
   - Entry points (bootstrap scripts, main scenes, controllers)
   - Data flow (where data comes from, how it transforms, where it's consumed)
   - Dependencies between modules

3. Take notes mentally. You don't need to save everything — you're building a mental map to inform design decisions in the next stage.

**Output**: A clear understanding of what needs to change and why. Not yet a plan.

---

## Stage 2 — Write the Plan Document

This is where you add value. The plan is a standalone document that describes *what* to build, *why*, and *how files relate* — without prescribing implementation details. It should be readable by a human or a model who hasn't seen the codebase before.

### Location

Save in `docs/plans/` following the naming convention:
```
docs/plans/NNN-<feature-slug>.md
```
Where `NNN` is the zero-padded sequence number (001, 002, 003…). Check what the highest existing number is before assigning.

### Structure

Every plan follows this template. Adjust sections as needed — some plans have no bugs, some have no future enhancements.

#### `# NNN-<feature-slug>.md — Title`

One-line title describing the feature or fix.

#### `## Goal`

One paragraph stating what success looks like. Write this in user-visible terms, not technical ones. Example: *"Eliminate the initial freeze when launching Periapsis"* rather than *"Add async scene loading"*.

#### `## Problem`

Only applies to bug fixes or optimizations. Skip if adding a new feature with no predecessor problem.

Include:
- **Observed symptom** — what the user sees/experiences wrong
- **Root cause analysis** — trace through the code to explain *why* the bug/problem occurs
- **Why this matters** — impact on UX, performance, correctness, or maintainability
- Optional: a table showing before/after expectations

Use file paths liberally so anyone reading knows exactly where things live. Reference specific methods, classes, or lines where the issue originates.

#### `## Solution`

Describe the approach at an architectural level. Answer:
- What changes conceptually?
- What gets added, removed, or moved?
- How do components interact differently?
- Key design decisions and trade-offs (present choices as bullet lists, not tables-of-code)

This section should be **language-agnostic** where possible. Avoid pseudo-code, method signatures, or actual code blocks. Describe logic in prose or diagrams.

If there are multiple valid approaches, briefly note them and justify the chosen path. This helps the implementation model understand constraints.

#### `## File Changes Summary`

A concise table mapping each file to the type of change:

| File | Change | Rationale |
|------|--------|-----------|
| `path/to/file.cs` | Modify/New/Delete | Why |

Keep it to the actual touched files — no extras. This is the implementation model's manifest.

#### `## Implementation Order`

Numbered steps listing the order the implementation model should tackle work. Each step is a logical unit, not a single file edit. Steps should be serially dependent where real dependencies exist.

Example:
1. Add foundational API changes (new methods, interfaces, data structures)
2. Build the consuming component using the new API
3. Wire up infrastructure (registration, config, build settings)
4. Integration test
5. Tune / polish

#### `## Verification`

How will we know this works? List concrete tests grouped by category:

- **Functional tests** — user-facing behaviour to check
- **Regression tests** — existing features that must not break
- **Performance benchmarks** — if measurable metrics matter (e.g., "frame time drops from X to Y")
- **Unit tests** — if applicable, describe the test intent, not the test code

Present expected results in tables where comparisons make sense (before/after).

#### `## Risk / Trade-offs`

A table of concerns with impact ratings and mitigations:

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Description | Low/Medium/High | What to do about it |

Be honest about uncertainty areas. Flag edge cases that deserve extra attention.

#### `## Future Enhancements (optional)`

List follow-ups that are out of scope but worth noting. These are ideas for later conversations, not blockers. Numbered list, one line each.

### Anti-Patterns — What NOT to Include

- **Actual code blocks** — unless it's a mathematical formula, API contract, or data structure definition. Even then, prefer prose descriptions. Code belongs to the implementation phase.
- **Method signatures** — the implementation model reads the source file and knows what exists. Don't duplicate signatures in the plan.
- **Line-by-line diffs** — the plan says *what* changes, not *which exact lines*. File-level + purpose-level guidance is sufficient.
- **Excessive rationale** — keep reasoning tight. Every plan should fit in ~30–50 paragraphs. If it's longer, split it or trim.

### Also Create a Task Document

After writing the plan, create a companion task doc at:
```
docs/plans/NNN-<feature-slug>-task.md
```

This is what you hand to a lesser model. It contains:
- Links to source files the model should read for context
- Implementation blocks (file + responsibility pairs)
- Acceptance criteria as verifiable checklist items
- Implementation notes covering conventions to follow
- NO code — just what to produce and how blocks relate

Reference the plan explicitly: *"Read `docs/plans/NNN-<name>.md` for full architectural context."* The task doc is shorter (~1500–2500 words vs ~3000–5000 words for the plan) because it assumes the plan exists for background knowledge.

**Stop here.** Do not begin implementation. Show the user both documents and wait for confirmation.

---

## Stage 3 — Delegate Implementation

Once the user approves the plan(s), hand off to a lesser model. Approval is an explicit go-ahead to
implement. Answers to the plan's open questions are not approval: update the plan with them, report, and
stop again. If a reply could mean "not yet", treat it as "not yet" and ask.

 This can be done via sub-agents, background agents, or sequential tool calls depending on complexity.

### Handoff Instructions

Provide the lesser model with:
1. The task document (`docs/plans/NNN-<feature-slug>-task.md`)
2. Access to the repository (it has the same file system access)
3. The instruction: *"Implement all blocks listed in this task. Follow existing conventions strictly. Stop before committing."*

### Parallelization

Independent implementation blocks can run in parallel across multiple model instances:
- Block 1 (API changes) and Block 4 (UI wiring) are typically independent
- Block 2 (consuming component) depends on Block 1
- Block 3 (infrastructure) depends on Blocks 1 and 2

For simple plans with ≤2 blocks, sequential is fine. For ≥3 blocks with low coupling, fan out.

### Quality Gate

After the lesser model completes:
1. Verify all acceptance criteria from the task doc are met
2. Run compile checks — no errors, no warnings introduced by the change
3. **If the change touched anything under `sim/` or `data/`, immediately run
   `unity/sync-plugins.ps1` (or `sync-plugins.sh`)** before considering the
   plan done, even if this plan never touches `unity/`. The Unity Editor
   compiles against the precompiled plugin DLLs in
   `unity/Assets/Periapsis/Plugins/`, not the `sim/`/`data/` source — a type
   added there is invisible to any Unity script (existing or from a later
   plan) until this resync runs (`unity/README.md`). Do this as part of
   *this* plan's own gate, not deferred to whichever later plan happens to
   touch `unity/` next — the gap otherwise surfaces as a confusing `CS0103`
   in a session that has no reason to suspect a stale plugin DLL.
4. Spot-check a few edits for adherence to project conventions (naming, regions, XML docs, spacing)
5. **Review the seams, not the style.** See below — this is the item that actually finds defects.
6. If issues found, either fix them yourself or re-delegate with specific feedback

### Review the seams, not the style

**Every defect that has escaped delegation in this project so far has been at a boundary between
components, not inside a block's own logic — and every one passed the block's own tests.** Steps 1-4
above do not find these. Read the diff specifically for:

| Seam | What went wrong, and where |
|---|---|
| Coordinate frames | Gimbal lever arms built in the **assembly** frame instead of the vessel **body** frame (024) — yaw authority was exactly zero for every centreline engine. Body-frame aero written into world-frame snapshot fields (025) |
| Signs | Deflection derived from `Math.Abs(torque)` (024), so both stick directions tilted the nozzle the same way. Application point computed as `(T x F)` instead of `(F x T)` (025), mirroring every force through the CoM |
| Object parenting | Overlay arrows parented to the scene root rather than the vessel root (025) |
| Framework defaults | `LineRenderer.useWorldSpace` defaults to **true**, so vessel-local positions were read as world coordinates (025) |
| Double-counting | Twin-nozzle thrust share counted once per block instead of once per engine (024) — and the first correction then divided twice, halving it. Pinned afterwards by a sum-to-total invariant on both branches |

The pattern: each block is locally correct and the composition is wrong. So the review question is
never "is this block right?" but **"do these two blocks agree about the frame, the sign, the units,
and the parent?"**

**Two rules that follow from how these survived review:**

- **Never accept a claimed verification.** Delegation reports have stated that an invariant was
  tested when no such test existed (025 claimed the acceleration-split invariant; there was no test
  for it). Treat "verified" in a report as a claim to check, not a result. The parent workshop's
  `CLAUDE.md` says the same about reported numbers, for the same reason.
- **A test that asserts an expression it recomputes itself tests nothing.** Assert against something
  known *independently* of the code under test: a declared capacity figure, a conserved sum, a
  direction derivable from physics. The control-authority defect in `026` — angular acceleration
  capped at a flat 0.125 rad/s^2 regardless of the craft's real torque — survived review because the
  tests around it computed `I * omega / tau` and compared it to `I * omega / tau`. It was found only
  when a test finally asserted against the *part's declared 5000 N.m* instead.

**And a corollary the parent workshop learned on `.mu` parsing that applies here unchanged: exact
numeric agreement is necessary but not sufficient for structural correctness.** The gimbal produced
arithmetically plausible torque magnitudes throughout the period its lever arms were in the wrong
frame.

**What cannot be delegated at all: anything visual or in-Editor.** Every Unity-side defect this
project has had was found by a human looking at the screen, not by a test. Plan for that
explicitly — give the plan a Verification table of in-Editor checks, and pick at least one whose
correct answer is known independently of the code (025 used gravity's direction: a frame error is
uniform, so if the white arrow points at the planet, every arrow shares a correct convention).

### STOP HERE

Do **not commit**. Wait for your review and explicit approval. Let the user inspect the working tree, review diffs, and decide when to proceed.

---

## Stage 4 — Review & User Approval

Before any git operations beyond branching, pause and let the user evaluate.

**Steps**:

1. Show the user the complete diff (`git diff`) summarizing all changes.
2. Highlight which acceptance criteria pass/fail.
3. Ask the user to confirm readiness. Say something like: *"All acceptance criteria verified. Ready for you to review. Approve when ready."*

The user may:
- **Approve** → proceed to Stage 5
- **Request changes** → go back to Stage 3 (fix and re-review)
- **Reject** → discard changes, revert branch if needed

If a "finish"/"ship it" signal comes with a report that an acceptance criterion doesn't work, ask whether to fix first, ship with the gap tracked as a follow-up, or clarify what they meant. Don't assume.

### If Discarding Changes

```
git checkout main
git branch -D <feature-branch>
```
Do this only with user confirmation. Never auto-abort.

---

## Stage 5 — Commit, Merge & Clean Up

**Trigger**: User explicitly says "finish", "merge it", "ship it", or equivalent command.

**Steps**:

### 5a. Prepare the Commit

1. Stage only relevant paths:
   ```
   git add -A
   ```
   (or `git add <file>` for individual files — include only files that belong in this feature.)

2. Draft a **short** commit message (one line):
   > feat: loading scene with progress bar
   > fix: floating origin coordinate leak
   > docs: add implementation workflow guide

   Keep it concise — one-line subject under 50 characters. No body needed for small features; use a multi-line message only if explaining *why* something non-obvious was done.

3. Execute:
   ```
   git commit -m "<subject>"
   ```

4. Verify the commit succeeded:
   ```
   git status
   ```
   Should show clean working tree on the feature branch with the new commit in history.

### 5b. Switch Back to Main

```
git checkout main
```

### 5c. Merge Feature Branch — squash into `main`

```
git merge --squash <feature-branch>
git commit -m "<one-line description>"
```

One commit on `main`. No merge commit, no branch parentage recorded.

### 5d. Delete Feature Branch

```
git branch -D <feature-branch>
```

`-D`, not `-d` — a squash merge leaves no ancestry link back to the feature branch, so `-d` always refuses with "not fully merged." Confirm with the user before force-deleting.

### 5e. Final Verification

```
git log --oneline -n 5
```

Confirm the squash commit is at HEAD with the right message. Verify `main` is clean:
```
git status
```

Push if the user asks:
```
git push origin main
```

**Never push automatically.** Only when the user explicitly requests it.

---

## Emergency Reset

If anything goes sideways during implementation (broken builds, unexpected regressions, model produced garbage):

### Partial Revert

```
git checkout -- <specific-file>
```

Reverts individual files without affecting others. Useful when only one block failed.

### Full Revert

```
git checkout main
git branch -D <feature-branch>
```

Start over. Inform the user what went wrong and propose adjustments before retrying.

---

## Quick Reference Checklist

| Stage | Action | Git State | Stops? |
|-------|--------|-----------|--------|
| 0 | Create feature branch | On new branch, clean | No — automatic |
| 1 | Investigate source files | No changes | After investigation complete |
| 2 | Write plan + task doc | No changes to code | **Yes** — wait for approval |
| 3 | Implement plan blocks | Working tree dirty | **Yes** — before commit |
| 4 | Review & user approval | Working tree dirty | Yes — until approved |
| 5a | Commit (short message) | Clean feature branch | No — commit done |
| 5b | Switch to `main` | Same | No |
| 5c | Squash-merge into `main` | Back on `main`, squash-committed | No |
| 5d | Delete feature branch (`-D`, squash breaks `-d`) | `main`, no feature branch | Confirm before force-deleting |
| 5e | Push to remote, only if asked | Same | Yes — never automatic |

---

## Memory System Interaction

When a plan introduces a significant architectural change or introduces a new convention, record it in the memory system after Stage 5 completion:

- **Project memory** for decisions that affect future implementations (e.g., "all new features go through LoadingScene")
- **Feedback memory** for patterns the user reinforced or corrected during implementation
- **Reference memory** for linking the plan document to other artifacts

Update these only after the merge succeeds. Never update memory mid-implementation.

---

## When to Skip Stages

| Scenario | Action |
|----------|--------|
| Single-file typo fix | Skip stages 0–5 entirely; just edit and commit directly |
| Small refactor (< 3 files, no new files) | Skip Stage 3 delegation; implement directly in Stage 4 |
| Bug hotfix (urgent, production-breaking) | Skip Stage 2 detailed plan; write a minimal 3-bullet plan, proceed to Stage 3 immediately |
| Everything else | Full five-stage process as described above |

When in doubt, run the full process. It's safer and produces better outcomes than skipping ahead.
