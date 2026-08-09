# Contributing to Periapsis

Read this before writing anything. Two of the rules below are hard constraints on *how* knowledge enters the
project, not style preferences, and a contribution that violates either cannot be merged regardless of its
quality.

---

## 1. What Periapsis is

An independently-implemented game engine that loads the data files of a legitimately-owned install of the
original game. Original code; player-supplied assets; no game data redistributed, ever.

The model is OpenMW and OpenTTD: the engine is ours, the content is the player's.

---

## 2. Hard rule one — provenance

A decompilation of the original game exists and is easy to obtain. **It must not enter this project.**

This is the rule most likely to determine whether the project survives contact with a rightsholder. The
difference between projects that were never troubled (OpenMW) and projects that were taken down and
litigated (re3, reVC — decompilation-derived, same "you must own the original" distribution model) is
authorship provenance. Not intent, not licence, not how much was paraphrased.

### Prohibited

- Decompiled or disassembled source in the repository — in code, comments, commit messages, issue text, PR
  descriptions, or test fixtures. Not as reference. Not commented out. Not temporarily.
- Transcribing, translating, paraphrasing, or restructuring decompiled code into a contribution.
- Feeding decompiled source to a tool and contributing the output.
- Specifications written *from* decompiled source rather than from data files or observed behaviour.

### The authorship rule

**If you have read the decompilation of a subsystem, do not author that subsystem.** Review it, test it,
file bugs against it — but the code should come from someone who has not read the original's version.

This is a real constraint, not a formality, and it is the reason the project can accept a contributor who
has previously worked on the decompilation: their knowledge is welcome as *testing* and *review* capacity,
and excluded as *authorship* capacity for the parts they have seen.

### The two permitted channels

All behavioural knowledge enters through exactly one of these, and both leave an audit trail:

1. **A format specification derived from data files.** Read the shipped data, document what the bytes say.
   See `04-specification-standard.md` for the required form and `05-reverse-engineering-method.md` for how.
2. **A dated behavioural observation record.** Construct a scenario in the original game, measure the
   result, record the procedure and the numbers. Specs cite observations; code cites specs. The standing
   method, template, and queue live in `11-behavioural-observation.md` and `observations/`.

If you cannot point at the spec or observation a piece of code came from, it does not go in.

### Why the existing decompilation is still useful

It is a **testing** asset. Comparing observable behaviour is legitimate. Reading it to find out how to write
something is not. Keep that line sharp in your own head, because nobody else can audit it for you.

---

## 3. Hard rule two — naming

The project does not use the original's trademarks in its own naming. This follows the OpenMW convention and
is a cheap, permanent risk reduction.

**Prohibited in project-authored text:** the original game's title, its abbreviation, the species name of its
crew, and the names of its celestial bodies — in prose, documentation, type and member names, log messages,
UI strings, filenames, and directory names.

**Required instead:** "the original game", "the reference install", and role-based body names ("the home
body", "the outer gas giant"). The canonical vocabulary is in `06-terminology.md`.

### The exception that is not a loophole

**Strings a loader must byte-match against the shipped files are preserved verbatim.** Shader names, magic
bytes, asset path prefixes, config keys, and body names *where they appear as data values* are
data-contract identifiers. Renaming them would make the specification wrong and the loader non-functional.

The test is simple: *is this string something we chose, or something we must match?* If we chose it, the
marks must not appear. If we must match it, quote it as a literal and move on.

In documents, such a string should always read as a quoted literal — `KSP/Bumped Specular` — never as prose.

---

## 4. Code standards

### Layering is enforced, not encouraged

- `sim/` — simulation core. **Zero references to engine types.** Headless, unit-testable, float64/int64
  authoritative coordinates. CI enforces this; do not work around it.
- `data/` — format loaders. Depend on specs in `docs/`, not on the engine.
- `unity/` — presentation only. Consumes `sim/` state projected into a camera-local float32 frame.
- `tools/` — analysis and validation harnesses.

The layering exists so the engine choice stays reversible and the simulation stays testable without a
renderer. A pull request that leaks engine types into `sim/` will be rejected even if it works.

### Acceptance bar for a format loader

**Zero anomalies across the whole shipped corpus.** Not "parses the files I tried." The validation harness
walks a reference install and reports files parsed, files failed, unknown constructs, and bytes unconsumed;
all four must be clean. This bar is how the config container specification reached a state worth trusting,
and it is not negotiable for the remaining formats.

### Tools take paths as arguments

No hardcoded install paths, ever — they leak the mark, they break on every other machine, and they imply
the repository knows where copyrighted content lives.

---

## 5. Documentation standards

Every specification carries a header stating **what it was derived from** and **what was deliberately not
consulted**, and labels its claims by confidence. Full requirements in `04-specification-standard.md`.

Two conventions worth stating here because they are unusual and deliberate:

- **Confidence labels are mandatory** on non-obvious claims. `[C]` confirmed, `[P]` probable, `[H]`
  hypothesis. A specification that reads uniformly confident while containing guesses is worse than no
  specification, because it launders guesses as facts.
- **Corrections are recorded in place, not silently patched.** When a published claim turns out to be wrong,
  the document says so and says why the earlier reasoning failed. Two claims in the model container spec
  have been corrected this way. This is not self-flagellation; it is the only way a reader can calibrate how
  much to trust the rest.

---

## 6. Practical workflow

- Small, reviewable changes. One concern per pull request.
- If you touch a format loader, run the validation harness and paste its summary.
- If you resolve an open question from a spec's open-questions section, update the spec in the same change.
- If your change is based on a behavioural observation, land the observation record too.
- Commit messages describe intent, not just mechanics — and contain no decompiled material (§2).

---

## 7. Licence

Apache-2.0. By contributing you agree your contribution is licensed under it, and that it is your own work
subject to §2.
