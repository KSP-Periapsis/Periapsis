# source-file-headers.md — Copyright and licence line in every source file

**Status:** STUB (2026-10-13). Not planned yet. When picked up, give it the next plan number, rename it to
`docs/plans/NNN-source-file-headers.md`, and write the full plan and task doc per `how-to-implement-a-plan.md`.
**Not a licence change.** Apache-2.0 stays (ADR-005). This only makes the existing attribution harder to remove.

## Goal

Every project-authored source file starts with the same two-line header, matching `NOTICE`:

```
// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
```

Third-party files keep their own notices and are never relabelled. A check fails when a new file lacks the header,
so it stays complete without anyone remembering.

## Background

The prompt was a public attribution dispute (Minitap, *"I expected better from Google"*, 2026-09-11). It is one
side's account: an Apache-2.0 project's code turned up in another public repository. The original authors' names
had sat in a single package-metadata file, and one force-push replaced them. Apache-2.0 §4(c) already forbids
removing copyright notices from derived source, so the licence was not the weak point. The weak point was that
the attribution lived in one place.

Today Periapsis is in the same position. Credit lives in `NOTICE` and `README.md` only. A copy that drops those
two files carries no trace of where it came from. With a header in every file, removing the credit takes a
deliberate rewrite of about 800 files, which is easy to see and easy to prove. Copyleft would not have helped here
(the copy was already public), which is why this is a header task and not a licence task.

## Diagnosis so far (measured 2026-10-13, tracked files on `main`)

| Area | Files | Comment syntax |
|---|---|---|
| `sim/` `.cs` | 178 | `//` |
| `data/` `.cs` | 135 | `//` |
| `tests/` `.cs` | 355 | `//` |
| `unity/` `.cs` | 122 | `//` |
| `tools/` `.cs` | 2 | `//` |
| `unity/` own `.shader`/`.cginc`/`.hlsl` (not TextMesh Pro) | 9 | `//` (comments are legal before `Shader "…"`) |
| `docs/analysis-tools/` `.cs`/`.py`/`.ps1`/`.sh` | 130 | `//` or `#` |
| `unity/` `.ps1`/`.sh`, `.githooks/*` | 4 | `#` |

- **Existing headers: none.** A grep for `SPDX`, `Copyright` and `licensed under` across all of the above finds
  0 header lines (the only matches are an identifier, `FlagPlanter`, and a comment in `meshcrosscheck.py`).
- **Byte-order marks:** 8 of 915 `.cs`/shader files start with a UTF-8 BOM. The header goes after the BOM, and
  the BOM must survive.
- **Files that already have a top comment:** 34 `unity/` `.cs` files open with a `// csc warnings: CS8632 …`
  comment and `#pragma`. The header goes above it.
- **Shebangs:** `.sh`, `.githooks/*` and any `.py` with `#!` keep the shebang on line 1, with the header after it.
- **No comment syntax, so excluded:** `.meta`, `.asset`, `.mat`, `.json`, `.shadergraph`, `.csproj`, `.sln`,
  `.cfg`, `.md`. `NOTICE` covers them.
- **Third-party content, never to get our header:** `unity/Assets/TextMesh Pro/**` (Unity's package content: 20
  shader files, assets, Liberation Sans under OFL with `LiberationSans - OFL.txt`, EmojiOne sprites with
  `EmojiOne Attribution.txt`). Putting our line on these would be the same mistake in reverse. `NOTICE` does not
  list them today, and it should.
- **Line-number citations:** 192 `file.cs:NNN` references across 49 docs. Nearly all are in finished plans, which
  record the state at the time and should be left alone. Living docs with citations (`00-project-plan.md` 3,
  `19-camera-and-origin-contracts.md` 3) need their numbers shifted.
- **Not present yet:** `.editorconfig`, `.git-blame-ignore-revs`.

## Decisions for the owner before planning

1. **Copyright-holder name. Settled 2026-10-13:** both author identities in the history (a work address and a
   private address) are the owner's, so "Onack and the Periapsis contributors" stands, matching `NOTICE`. The
   work-address commits are spare-time work done on a work laptop while travelling, and are not part of the
   owner's job. Optional and non-blocking: making future commits from the private identity keeps the history
   unambiguous.
2. **Year. Settled 2026-10-13:** fixed `2026` in every file, with no ranges and no per-file years.
3. **`docs/analysis-tools/`. Settled 2026-10-13: excluded.** The tools there are temporary instruments, so they
   get no header and drop out of the table above. That leaves about 800 files.
4. **How the check is enforced. Settled 2026-10-13:** only agents write code in this repo, so the rule lives in
   `AGENTS.md` (Hard rules, added 2026-10-13) and `.editorconfig` is dropped. **There is also a test**, because the
   rule is prose, and `.githooks/pre-commit` exists because a prose rule was broken once. What the test does:
   - It finds the repo root by walking up to `Periapsis.sln`. It does not shell out to `git`.
   - It checks every file with an extension from the table above, under `sim/`, `data/`, `tests/`, `tools/`,
     `unity/` and `.githooks/`.
   - It skips `bin/`, `obj/`, `unity/Library/`, `unity/Temp/`, `unity/Assets/TextMesh Pro/` and
     `docs/analysis-tools/`.
   - Past any BOM and shebang, it requires the two header lines.
   - A failure lists the offending paths with the count and the total checked (`3 of 812 files lack the
     header: …`).
   - It lands in **the same change as the bulk pass**. On its own it would fail on every existing file.
5. **`NOTICE` third-party section.** Add a short list of bundled third-party content (TextMesh Pro assets, Liberation
   Sans/OFL, EmojiOne). This is good hygiene and separate from the headers, but it belongs in the same change.

## Approach sketch

- A small script, kept out of the product, inserts the header according to the rules above (BOM, shebang,
  existing top comment, exclusions). It is idempotent, so re-running it changes nothing, and it reports how many
  files it changed, how many were already done and how many it skipped, out of the total.
- Make the change as **one commit containing only the headers**, and add its hash to `.git-blame-ignore-revs`.
  That keeps `git blame` pointing at the real authors.
- Acceptance:
  - the build and the whole test suite pass;
  - the new header test passes, and it fails when the header is deleted from one file (check this once by hand);
  - the Unity project compiles. A comment before `Shader "…"` and before `#pragma` is legal, but check it in the
    editor;
  - `git diff --stat` shows only additions of two or three lines per file;
  - zero files under `TextMesh Pro/` are touched.

## Before planning

- Re-measure: the counts above were true on 2026-10-13. Re-run them against current `main` first.
- Read `LICENSE` §4, `NOTICE` and ADR-005 in `docs/07-architecture-decisions.md` before choosing the wording.
