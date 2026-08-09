# Observation queue

Prioritised list of **unrun or in-progress** behavioural questions. Method: `../11-behavioural-observation.md`.
Completed records are listed in `README.md` and removed from the “Ready” tables (or marked done with a link).

Priority bands:

| Band | Meaning |
|---|---|
| **P0** | Blocks mod-compat or save/craft semantics before M2 |
| **P1** | Blocks stock-like flight / aero / resources (M3–M5) |
| **P2** | Nice for fidelity; design default acceptable short-term |

---

## Ready — config container (`01` §9) — **P0**

These are written so they can be run without further design. Each id maps to `01` §9 numbering.

### Q-01-04 — Duplicate-key precedence

| | |
|---|---|
| **Question** | If a single-valued key appears twice in one node, which value does the reference install use? |
| **Hypothesis** | Last wins **[H]** (common in game config loaders) — must be measured. |
| **Procedure (draft)** | 1. Create overlay part with unique `name`. 2. Set `title = FIRST` then later in the same `PART` node `title = SECOND` (two `title` pairs). 3. Also try the reverse order in a second part. 4. Load editor; read displayed title / description tooltip. 5. Optionally check any export/save of the part name in craft. |
| **Measure** | Which string appears in UI. |
| **Promote to** | `01` §3.4 / §9 item 4; writer notes in `01` §12 if order must be preserved for echo. |

### Q-01-08 — Key case sensitivity

| | |
|---|---|
| **Question** | Does the reference install treat `mass` and `Mass` as the same key? |
| **Hypothesis** | Case-sensitive **[H]** — `06` already shows `Body` vs `body` domains differ in data; consumer may still fold. |
| **Procedure** | 1. Overlay part: only `Mass = 1.5` (capital M), omit `mass`. 2. Second part: only `mass = 1.5`. 3. Third: both with different values. 4. Editor: check mass readout / CoM behaviour. |
| **Measure** | Whether capital-only key is honoured; which wins if both present. |
| **Promote to** | `01` §9 item 8; loader comparison rules. |

### Q-01-09 — Unknown-key policy

| | |
|---|---|
| **Question** | Does an unrecognised key on `PART` prevent load, warn, or ignore? |
| **Hypothesis** | Ignore **[H]**. |
| **Procedure** | 1. Overlay part with `periapsisObsUnknownKey = 123` plus valid required fields. 2. Launch to editor catalogue. 3. Note log spam / missing part / normal load. |
| **Measure** | Load success; log lines if any. |
| **Promote to** | `01` §9 item 9; mod-tolerance requirements. |

### Q-01-02 — `attachRules` field semantics

| | |
|---|---|
| **Question** | What does each of the five `attachRules` booleans gate? |
| **Hypothesis** | Exploratory — map positions by single-bit differences. |
| **Procedure** | 1. From census, pick stock parts that differ in exactly one `attachRules` position (or build five overlay clones of one part flipping one bit each). 2. In editor, attempt: stack attach, surface attach, allow stack on parent, allow surface on parent, allow collision / compound as applicable. 3. Record allow/deny per bit. |
| **Measure** | Matrix: bit index × action → allow/deny. |
| **Promote to** | `01` §9 item 2; editor attach logic. |

### Q-01-01 — Attachment node size-class compatibility

| | |
|---|---|
| **Question** | What happens when stacking nodes whose 7th field (size class) differs? |
| **Hypothesis** | Exploratory (forbid / allow with gap / visual only). |
| **Procedure** | 1. Identify stock size0 vs size1 vs size2 stack nodes (from `bulkheadProfiles` / 7th field). 2. In VAB, try cross-size stacks both directions. 3. Note snap, reject, or offset. |
| **Measure** | Qualitative outcome per pair of classes. |
| **Promote to** | `01` §9 item 1. |

### Q-01-03 — `NODE` vs `node_stack_*`

| | |
|---|---|
| **Question** | If both forms exist on one part, which defines attach points? |
| **Procedure** | Find or overlay a part with both; compare attach point count/positions in editor to each source. |
| **Promote to** | `01` §9 item 3. |

### Q-01-07 — Ordering beyond module index

| | |
|---|---|
| **Question** | Is resource or effect order load-bearing beyond `thrustProviderModuleIndex`-style indices? |
| **Procedure** | Build two crafts differing only in `RESOURCE` / `MODULE` order; compare drain order or FX if observable. |
| **Priority** | P1 — harder; do after Q-01-04. |

### Q-01-05 / Q-01-06 — Escape processing / `\c`

| | |
|---|---|
| **Question** | Are `\n` escapes expanded for display? What does `\c` do? |
| **Procedure** | Display dictionary strings known to contain `\n` in UI; find the single `\c` entry and view in-game. |
| **Priority** | P2 for English; P1 if localization polish. |

---

## Ready — saves / writer (`01` §12.8) — **P0/P1**

| Id | Question | Priority | Notes |
|---|---|---|---|
| Q-12-01 | Does the reference install load a minimal Periapsis-written quicksave with one `VESSEL` + `ORBIT` + few `PART`s? | P1 | Needs working writer (code); procedure once W2 passes |
| Q-12-02 | Which `SCENARIO` blocks are required for space-centre load? | P2 | Career path |
| Q-12-03 | Empty value `key =` vs `key = ` distinction | P2 | Likely none if reader trims |

---

## Ready — simulation / flight (`09`) — **P1**

| Id | Question | Priority | Notes |
|---|---|---|---|
| Q-09-body-mu | Dump or infer \(\mu, R, R_{\mathrm{SOI}}\) for stock bodies | **P0 for stock M3** | Alt: SerializedFile extract; observation = in-game debug / known orbit fit |
| Q-09-flowMode | Reachability for each `flowMode` token on a multi-tank vessel | P1 | `09` Q4 |
| Q-09-drag-layout | Drag-cube 24-float face order vs velocity axes | P1 | wind-tunnel or controlled orientation |
| Q-09-aero-mult | Effective force vs `Physics.cfg` multipliers on a simple shape | P1 | numerical set |
| Q-09-soi | SOI transition hysteresis / exact boundary | P1 | moon flyby |
| Q-09-warp | Rails ↔ physics handoff triggers | P1 | |

### Numerical acceptance set (plan §6)

Run in reference install; record UT, vessel, body, readouts:

| Id | Measurement | Use |
|---|---|---|
| N-dv | Vacuum Δv for a documented stock craft / stage | `09` manoeuvre / resources |
| N-vterm | Terminal velocity at stated altitude on home body | aero |
| N-PeA | Time to apoapsis from known state | orbit prop |
| N-heat | Peak skin temp or heating rate on a stated reentry | thermal / shaders |

Procedures for N-* to be expanded when first flight observation is scheduled (need craft names and UT).

---

## Ready — presentation (`10`) — **P1**

| Id | Question | Priority |
|---|---|---|
| Q-10-uv | Are stock mesh UVs top-left or bottom-left origin vs DDS? | P1 — before shader investment (`10` P1) |
| Q-10-opacity | When does `_Opacity` change in editor? | P2 |

---

## Design decisions (observation optional)

These may be settled without the reference install; observation only needed for *compatibility mode*:

| Topic | Default if undecided |
|---|---|
| Escape processing layer (`01` §9.5) | Expand in localization consumer |
| ADR-012 native vs stock saves | Implement stock-compatible writer (`01` §12); native optional later |
| ADR-013 terrain | Independent mesh until body assets extracted |

---

## In progress

_None._

## Blocked

| Id | Blocked on |
|---|---|
| Q-12-01 | Product config writer implementation |
| N-* flight numbers | Time on reference install + chosen craft |
