# Behavioural Observation — Method

**Status:** standing method for Phase 6 of the project plan (cross-cutting). No observation *results*
are recorded in this file; results live under `observations/` as dated records.
**Derived from:** project provenance rules (`CONTRIBUTING.md` §2, `04` §4, plan §6) and the open-question
lists already published in `01`, `09`, and `10`.
**Deliberately not consulted:** decompiled or reconstructed program text of the original game. Observation
measures **external behaviour** of a running reference install (or of Periapsis under test), never internal
call graphs.

---

## 1. Why this channel exists

Two audited ways knowledge enters Periapsis:

| Channel | When to use | Artefact |
|---|---|---|
| **Format / requirements spec** | Structure is in shipped bytes or is textbook maths | `01`–`03`, `08`–`10`, … |
| **Behavioural observation** | Only a running system exhibits the answer | dated file under `observations/` |

If neither channel can support a claim, the claim does not ship. Guessing from “what the original must do”
is not a third channel.

Observations are **not** specifications. Specs may *cite* an observation id; implementation cites the
spec. That keeps provenance auditable when a later measurement overturns an earlier one.

---

## 2. Standing procedure

Every observation follows the same six steps. Skip none.

### Step 1 — Question

One sentence. Falsifiable. Examples:

- “When a single-valued config key appears twice, which value does the reference install use?”
- “What is the home body’s gravitational parameter \(\mu\) as used in flight?”

Bad: “How does staging work?” (unbounded).

### Step 2 — Hypothesis (optional but preferred)

State the expected answer and what would refute it. If the work is pure measurement with no prediction,
write “exploratory — no prior hypothesis.”

### Step 3 — Procedure

Write the procedure **before** running it, in enough detail that someone else can repeat it on another
machine:

1. Reference install identity (build / version string from the game, OS).
2. Starting mode (sandbox, scenario name, editor VAB/SPH, flight).
3. Exact inputs (part names as **data literals**, craft steps, config edits, paths relative to the install).
4. What is measured (UI readout, log line, save file field, stopwatch, screenshot description).
5. Controls / isolation (stock-only GameData, mods disabled, difficulty preset).

**Config-edit observations** use a disposable overlay (see §4). Never commit GameData edits; never modify
the user’s only install copy without a backup path.

### Step 4 — Run

Execute the procedure once as written. If the procedure was wrong mid-run, **stop**, amend the procedure,
and re-run from a clean state. Do not patch the write-up to match a messy run.

### Step 5 — Record

Create `observations/YYYY-MM-DD-short-slug.md` from `_TEMPLATE.md`. Fill every section. Include:

- raw numbers with units and denominators (“3 of 3 trials”, not “always”);
- verbatim UI strings or save excerpts as **quoted data** where needed;
- build identity;
- pass / fail / inconclusive against the hypothesis.

### Step 6 — Promote

| Outcome | Action |
|---|---|
| Settles a spec open question | Update the spec in place with confidence label and **citation** `observations/…`; note why earlier “unknown” held |
| Design decision (free choice) | Record decision in `07` or the relevant requirements doc; observation may still document what the reference does for *compatibility* mode |
| Inconclusive | Leave queue item open; record what blocked measurement |
| Contradicts a published `[C]` | Spec correction in place (`04` §5) with failure mode |

Code may only depend on behaviour that has been **promoted into a spec or requirements document**. Linking
implementation directly to an observation file is allowed temporarily during a PR, but the merge should
move the contract into a spec.

---

## 3. What counts as a valid measurement

| Valid | Invalid |
|---|---|
| UI values a player can read | Decompiled method bodies |
| Bytes written to `.sfs` / `.craft` / logs by the reference install | “I remember from playing years ago” |
| Timing with stated method (in-game UT, wall clock) | Undocumented single trial presented as law |
| Screenshots described in text (optional attach outside repo) | Shipping game assets or screenshots of copyrighted art into the repo |
| Multiple trials with the same procedure | Changing two variables at once |

**Trademark rule still applies** in observation prose: use role names (`06`). Data literals (`Kerbin` as a
save value, part `name = mk1pod.v2`) stay quoted as data.

**No game content in git:** do not commit modified `GameData`, craft that embed restricted assets beyond
text configs you authored, or binary dumps from the install. Text configs used as fixtures may live under
`observations/fixtures/` **only if** they are project-authored and contain no redistributed art.

---

## 4. Disposable config overlay (for GameData questions)

Many `01` §9 questions need a part or key the stock corpus does not exercise (duplicate keys, unknown keys,
case variants). Procedure:

1. Copy one small stock part `.cfg` to a **working directory outside the install** (or a dedicated
   `GameData/PeriapsisObs/` folder the user can delete).
2. Edit only the fields under test; keep `name` unique (`name = periapsisObsPodA`).
3. Launch the reference install with that overlay present; perform the editor/flight check.
4. Remove the overlay when finished.
5. In the observation record, paste the **minimal diff** (the few lines that matter), not the whole part.

Prefer ModuleManager-style mental patches described as diffs in the observation file over permanent forks
of stock files.

---

## 5. Confidence after observation

Observations do not use `[C]/`/`[P]`/`[H]` on their own title; those labels belong in **specs** after
promotion.

When promoting:

| Spec label | Bar after observation |
|---|---|
| `[C]` | Procedure repeated (or single decisive trial with no plausible alternative reading); result recorded; falsifier was specified and failed |
| `[P]` | One clean trial; consistent with data; worth implementing against but retest before freezing mod-compat |
| `[H]` | Incomplete run or ambiguous UI; do not implement as law |

---

## 6. Directory layout

```
format-docs/
  11-behavioural-observation.md    ← this method
  observations/
    README.md                      ← index of completed records
    _TEMPLATE.md                   ← copy for each new record
    QUEUE.md                       ← prioritised unrun / in-progress items
    YYYY-MM-DD-slug.md             ← one completed observation
    fixtures/                      ← optional project-authored text only
```

Naming: `YYYY-MM-DD` = date of the **run** (UTC or local, stated in the file), `slug` = short kebab-case
question id (`dup-key-precedence`, `attach-rules-stack`).

---

## 7. Relationship to other documents

| Document | Role |
|---|---|
| `CONTRIBUTING.md` §2 | Provenance law this method implements |
| `04` | How specs cite open questions and corrections |
| `05` | Byte-level RE method — complementary, not a substitute |
| `01` §9, `09` §5, `10` §5, `01` §12.8 | Primary queues of questions that need this channel |
| `00` §6 | Plan checklist |

---

## 8. Anti-patterns

1. **Reading decompiled code “just to see what to measure.”** The measurement may be fine; the risk is
   laundering implementation knowledge into the write-up. If you have read the decompilation of a
   subsystem, you may still **run** observations for it, but you must not **author** the Periapsis
   implementation of that subsystem (`CONTRIBUTING.md`).
2. **Silent promotion.** Changing a spec without citing the observation id.
3. **Over-fitting one version.** Always record build identity; behaviour can change between patches.
4. **Scope creep mid-run.** New questions become new queue items, not footnotes on a messy procedure.
