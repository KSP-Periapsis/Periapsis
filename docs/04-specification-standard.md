# Specification Standard

How format specifications in this project are written, evidenced, and validated. Every document numbered
`01` and upward follows this standard; this document defines it.

The standard exists for two reasons. The obvious one is quality. The less obvious and more important one is
**provenance**: a specification whose derivation is stated can be audited, and one whose derivation is
unstated cannot. See `CONTRIBUTING.md` §2.

---

## 1. Required header

Every specification opens with three statements, before any content:

```
**Status:** <what is complete, what is partial, what is absent>
**Derived from:** <the exact corpus, with counts and build identity>
**Deliberately not consulted:** <what was available but not used, and why>
```

The third line is the unusual one and it is the point. Stating what was *not* consulted converts an
unfalsifiable claim ("this is clean") into a specific, checkable one. For the existing specs it reads:

> **Deliberately not consulted:** the game's own loader implementation. Everything below is inferred from the
> byte content of the data corpus, so that this document remains an independent description of a data format
> rather than a description of a program.

If a specification cannot honestly make that statement, it does not belong in the project.

Corpus identity must be precise enough to reproduce: file glob, file count, and build identity of the
reference install.

---

## 2. Confidence labels

**Mandatory on every non-obvious claim.** A specification that reads uniformly confident while containing
guesses is worse than no specification, because it launders guesses as facts and the reader has no way to
know which parts to re-derive.

| Label | Meaning | Bar |
|---|---|---|
| **[C]** | Confirmed | Verified across the corpus, or by structural evidence admitting no other reading |
| **[P]** | Probable | Consistent with all observed data, single plausible reading, not exhaustively verified |
| **[H]** | Hypothesis | Fits the samples examined; needs verification |

### Calibration, with real examples

**`[C]` requires more than "I checked several files."** Two claims in the model container spec were published
at `[C]` and were wrong — one asserting that chunk tag numbering shifted between format versions, one
proposing a fixed vertex stride. Both came from reading a handful of files by hand. Both were overturned by
a corpus-wide scan.

The useful test for `[C]`: *what result would falsify this, and did I run it?* Examples that earned the label:

- Magic constant — checked all 702 files, no exceptions.
- Child-object framing — span length exactly 4 bytes in **1055 of 1055** occurrences. Not a tendency; a
  structural certainty.
- Primary UV identification — 99.7% of values inside the unit square across 114,459 sampled vertices.

Examples correctly held at `[P]`: measured chunk sizes where one value dominates but not universally; the
tangent reading of a 4-component array whose `w` statistics do not fit cleanly.

**Prefer under-claiming.** A `[P]` that turns out certain costs a reader nothing. A `[C]` that turns out wrong
costs them a day.

---

## 3. Corpus validation is the acceptance bar

A specification is not finished because it explains the files that were examined. It is finished when a
parser written from it consumes the **entire** shipped corpus with:

- zero parse failures,
- zero unknown constructs,
- zero unconsumed bytes,
- zero unexplained anomalies.

State the result as a claim in the document. The config container spec's is:

> The zero-anomaly result is the main correctness claim of this document: the rules in §2 and §3 are
> sufficient to parse the entire shipped corpus without a single unexplained construct.

**"All 753 files, zero anomalies" is a fundamentally different statement from "the files I opened looked like
this,"** and only the first is worth building on. Where a format is not yet at that bar — as the model
container is not — say so in the status header and name the gap.

---

## 4. Open questions are a required section

Every specification ends with an explicit list of what it does **not** establish. Each entry states:

1. what is unknown,
2. why the available evidence cannot settle it,
3. what *would* settle it — and whether that is data analysis, behavioural observation, or a design decision.

This section is not an apology. It is the highest-value part of the document for whoever picks the work up,
and it doubles as a test plan: the config container spec's nine open questions are the first behavioural
observation programme, expanded with procedures in `observations/QUEUE.md` (method: `11-behavioural-observation.md`).

**Never fill a gap with a plausible guess presented as a finding.** Where a question is genuinely
undecidable from the data, say that explicitly — for example, whether escape sequences are processed by the
container parser or by the localization consumer is observationally equivalent on this corpus, so the choice
is free and should be made deliberately rather than discovered by accident.

---

## 5. Corrections are recorded in place

When a published claim turns out to be wrong, the document says so, at the point where the claim was made,
and states **why the earlier reasoning failed** — not merely what the new answer is.

The model container spec §6 opens:

> An earlier draft of this document claimed, at confidence `[C]`, that chunk tag numbering shifted between
> format versions [...] **That was wrong.** It was an artefact of sampling a handful of files and reading
> whichever tag happened to come first in each.

Rationale: a reader who sees a corrected error learns how much to trust the rest of the document and which
*kind* of mistake this corpus invites. A reader who sees a silently-patched document learns nothing and
trusts too much. Recording the failure mode is what makes the correction useful rather than merely honest.

Do not delete superseded reasoning without replacing it with the reason it was superseded.

---

## 6. Measurements section

Every specification closes with a table of reproducible corpus measurements — file counts, distinct value
counts, anomaly counts, distribution summaries — with the analysis tool committed alongside so every number
can be regenerated against a reference install.

Numbers in prose are assertions. Numbers in a measurements table backed by a committed tool are evidence.

---

## 7. Quoted data literals

Strings the loader must byte-match are reproduced verbatim and always formatted as code literals, never as
prose. This is required by the naming policy (`CONTRIBUTING.md` §3) and it also happens to be good
specification practice: it makes the boundary between *what the format says* and *what we say about the
format* visible on the page.

---

## 8. Checklist

Before a specification is considered ready:

- [ ] Header states status, derivation corpus with counts, and what was deliberately not consulted
- [ ] Every non-obvious claim carries `[C]` / `[P]` / `[H]`
- [ ] Every `[C]` claim has a stated falsification test that was actually run
- [ ] Corpus validation result stated, or the gap named in the status header
- [ ] Open questions section present, each with what would settle it
- [ ] Any corrections recorded in place with the failure mode explained
- [ ] Measurements table present
- [ ] Analysis tooling committed and takes the corpus path as an argument
- [ ] Data literals quoted as code; no marks in project-authored prose
