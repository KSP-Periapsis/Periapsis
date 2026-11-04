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

### Q-01-craft-root — Which part is the `.craft` vessel root

| | |
|---|---|
| **Question** | `.craft` records no equivalent of `.sfs`'s `VESSEL/root`. Which part does the reference install treat as the root of a loaded `.craft`? |
| **Hypothesis** | The first `PART` node in the file **[P]** — it satisfies §12.6.2.6's `dstg` root condition in 209 of 220 corpus files, and is the only rooting under which `Ships/SPH/Prospector Rover.craft` (whose `link`-tree root is a decoupler) makes sense. **Revised 2026-11-02 (corpus pass, `01` §12.6.2):** the `link` tree has exactly one parentless part in 220 of 220 files, and the first `PART` is that part in only 213 of 220; `Prospector Rover`'s stored `dstg` (1 on its decoupler, 0 on the children) was written with the **link root** as root, not the first `PART`. With the link root, the `dstg` root condition holds in 212 of 220. Leading hypothesis is now the link root **[P]**; the earlier reading misattributed the rover case. Variants for the test: `R1`–`R3` (link root not first; link root moved first; last block moved first). |
| **Procedure** | 1. Take a stock craft and note which part is first in the file. 2. Launch it; read the root part from the flight scene (right-click / vessel info, or save a quicksave and read `VESSEL/root`, which is an index into the save's own `PART` list). 3. Reorder the `PART` blocks in a copy of the `.craft` so a different part comes first, without changing any `link`/`attN`/`srfN`. 4. Launch the reordered copy and read the root again. |
| **Measure** | Whether the reported root follows file order or is invariant under reordering. |
| **Promote to** | `01` §12.6.2.10 item 1 and §12.8 item 6. Settles whether `dstg`/`sepI` can be derived by a writer at all. |
| **Priority** | **P0** — blocks the `.craft` writer's derivation of `dstg` and `sepI`. |

### Q-01-staging-cache — Are the derived staging fields honoured or recomputed?

| | |
|---|---|
| **Question** | Does the reference install use the stored `dstg` / `sepI` / `sqor` / `sidx` values, or recompute them from the part tree on load? |
| **Hypothesis** | Recomputed **[H]** — §12.6.2.8 shows stored values go stale by a whole-file constant offset after staging edits, which a consumer that trusted them would have to visibly mis-handle. Not decidable from the corpus (2026-11-02). Variants prepared: `C0` control, `C1` all derived fields scrambled, `C2` `sqor = -1`, `C3` `dstg = 0`/`sepI = -1`, `C4` `sidx = 7`. |
| **Procedure** | 1. Copy a stock craft with at least two decouplers. 2. Corrupt only the derived fields: set every `sepI` to `-1` and every `dstg` to `0`, leaving `istg`, `attm`, `link`, `attN`, `srfN` untouched. 3. Load in the editor; inspect the stage list and the parts shown in each stage. 4. Save from the editor and diff the derived fields against the corrupted input. 5. Repeat with `sidx` scrambled and with `sqor` set to `-1` everywhere. |
| **Measure** | Whether the stage list renders correctly from the corrupted file; whether an editor save restores the correct values. |
| **Promote to** | `01` §12.6.2.10 item 5 and §12.8 item 7. If recomputed, W10 relaxes to "self-consistent" and the writer need not match stock. |
| **Priority** | **P0** — decides how strict the `.craft` writer must be. |

### Q-01-stage-order — Activation direction of `istg`

| | |
|---|---|
| **Question** | Confirm that higher `istg` activates earlier and stage `0` activates last. |
| **Hypothesis** | Higher first **[P]** — §12.6.2.5 argues it from 730 of 732 engines sitting at or above their decoupler's stage, but that rests on stock craft being functional, which is behavioural. An independent recount (2026-11-02, engine set `ModuleEngines`/`ModuleEnginesFX`/`MultiModeEngine`) gives 728 of 737. Variant `S1` reverses `istg` 0–2 consistently. |
| **Procedure** | 1. Load a stock craft with at least three stages (e.g. `Ships/VAB/Kerbal X.craft`, max `istg` 7). 2. Note the editor stage list top-to-bottom against the `istg` values in the file. 3. Launch and activate stages one at a time, recording which parts fire in order. |
| **Measure** | The mapping from activation order to `istg` value. |
| **Promote to** | `01` §12.6.2.5, `[P]` → `[C]`. |
| **Priority** | P1 — the `[P]` is strong enough to build on; this closes it. |

### Q-01-staging-enabled — What `stagingEnabled` gates

| | |
|---|---|
| **Question** | *(Premise corrected 2026-11-02: not every block is `True` — 663 of 29,492 `MODULE` blocks are `False`, among them all 473 `ModuleRCSFX` and 53 `ModuleDecouple`; 24 `False` decoupler blocks still have `sqor >= 0`, and stock `Ships/SPH/Osprey.craft` has two such decouplers. The earlier sentence held only for the modules §12.6.2.7 lists. Variants `E1`–`E3` set it `False` on the engine, the decoupler, both.)* Every `MODULE` block in the `.craft` corpus carries `stagingEnabled = True`, including on modules that demonstrably earn no stage entry (reaction wheels 1 of 64, solar panels **0 of 118**, per §12.6.2.7). What does the key actually control? |
| **Hypothesis** | Per-part opt-out of staging for modules that *could* be staged, defaulting to `True`, i.e. it can only ever remove an entry, never create one **[H]**. |
| **Procedure** | 1. Take a craft with a staged engine and a staged parachute. 2. Set `stagingEnabled = False` on the engine's `ModuleEngines` block only. 3. Load the editor; check whether the engine's icon disappears from its stage. 4. Set `stagingEnabled = False` on a solar panel's module and confirm nothing changes. 5. Save from the editor and check what `sqor` / `sidx` become for the disabled engine. |
| **Measure** | Whether the stage entry disappears; what the derived fields become. |
| **Promote to** | `01` §12.6.2.7 and §12.8 item 8. |
| **Priority** | P1 — affects the `sqor` predicate for a writer, not the read path. |

### Q-01-symmetry-axis — Is the mirror/radial axis a craft property or an editor-session choice?

| | |
|---|---|
| **Question** | §12.6.3.2/.4 measure that each stock craft's `Mirror` pairs and `Radial` groups consistently use one axis (X or Z for `Mirror`, mostly Y for `Radial`), correlating loosely with the craft's `type` (`VAB`/`SPH`) but not perfectly (one `VAB` file's lone `Mirror` pair uses X). Does the editor derive the mirror/radial axis from the craft's own orientation, or does the player choose a plane per symmetry operation, with the corpus's per-craft consistency just reflecting that players don't mix planes within one build? |
| **Hypothesis** | Editor offers a small fixed set of planes tied to the current workspace orientation (so `VAB` and `SPH` naturally differ), rather than deriving one from craft geometry **[H]** — the data cannot distinguish "the tool enforces this" from "no stock author happened to mix planes." |
| **Procedure** | 1. In the VAB, place a part off-centre and mirror it; note which axis/plane the tool uses and whether it is offered as a choice. 2. Repeat in the SPH. 3. Attempt to mirror across a different plane than the tool's default, if the UI allows it, and save the result; check whether the resulting `.craft` still fits this document's per-craft-single-axis rule or breaks it. |
| **Measure** | Whether the axis is a UI-exposed choice, and whether a deliberately "wrong-axis" mirrored craft still round-trips through the editor without the tool silently reinterpreting it. |
| **Promote to** | `01` §12.6.3.2 and §12.6.3.4 — resolves whether a writer may always default to the type-based axis or must recover it from any existing group in the file (the current guidance, §12.6.3.5, already does the latter, so this only affects whether that caution can be relaxed). |
| **Priority** | P2 — the writer guidance already works either way; this only explains *why*. |

### Q-01-05 / Q-01-06 — Escape processing / `\c`

| | |
|---|---|
| **Question** | Are `\n` escapes expanded for display? What does `\c` do? |
| **Procedure** | Display dictionary strings known to contain `\n` in UI; find the single `\c` entry and view in-game. |
| **Priority** | P2 for English; P1 if localization polish. |

### Q-01-sym-axis — Reference axis/plane for live radial and mirror symmetry

| | |
|---|---|
| **Question** | While placing a part with radial or mirror symmetry active in the vehicle assembly building, what axis (radial) or plane normal (mirror) does the reference install actually use — the current attach point's own local axis, or one fixed vessel-wide axis regardless of where the cursor is attaching? |
| **Hypothesis** | `01` §12.6.3 (the corpus geometry pass, run after this question was first drafted) found the axis is a **per-craft** choice, not one fixed vessel-wide constant: 33 of 39 stock files with `Mirror` pairs use local X (32 `SPH`, 1 `VAB`), 6 use local Z (all `VAB`); `Radial` groups favour Y (217 of 253) but also use X and Z. This correlates loosely with the craft's `type` (`VAB`/`SPH`) but not perfectly — see `Q-01-symmetry-axis` for the narrower question of whether that correlation means the editor *derives* the axis from geometry/workspace, or the per-craft consistency is just "no stock author mixed planes." Either way, static analysis cannot tell us the axis chosen at an attach point the stock corpus never tried, which is what this procedure actually tests. Periapsis's `017b-editor-symmetry.md` (scope decision 3) currently guesses one fixed axis ("assembly +Y / assembly YZ plane") for the whole editor session regardless of attach point — the corpus finding already weighs against that being right *between* crafts, and this procedure is what would confirm or refute it *within* one placement. |
| **Procedure** | 1. Build a stock-parts craft where a stack sub-assembly is mounted at a non-trivial angle to the vessel's main stack axis (e.g. a radially-attached side-booster stack, or a tilted adapter). 2. On a cylindrical tank that is part of that tilted sub-assembly, enable radial symmetry ×4 and surface-attach a small part (strut or fin). 3. Observe (and screenshot-describe, per `11` §3) whether the four copies wrap around *that tank's own* local axis or around the main vessel's vertical axis — visually distinguishable because the tank is tilted relative to vessel "up". 4. Repeat with mirror ×2 on an off-centreline surface, checking whether the reflection plane passes through the vessel's actual centreline or through the local part/attach point. 5. Save the craft after each step; record each copy's `pos`/`rot` as a cross-check against whichever axis/plane visually won. |
| **Measure** | Which axis/plane (attach-point-local vs one fixed vessel-global axis) the copies actually orbit or reflect around; whether radial and mirror use the same reference or different ones. |
| **Promote to** | `01` new §12.6.3 (symmetry geometry, pending the corpus-analysis pass) and Periapsis `docs/plans/017b-editor-symmetry.md` scope decision 3. |
| **Priority** | **P0** — this is exactly 017b's currently-unverified placement assumption; blocks that plan's implementation from being more than a guess. |

### Q-01-sym-center — Origin point for the mirror plane / radial rotation

| | |
|---|---|
| **Question** | What point does the reference install use as the centre of a radial rotation or the point a mirror plane passes through — the vessel root's position, the immediate parent part's own origin, or the specific attach node/point being mounted to? |
| **Hypothesis** | `01` §12.6.3 (corpus pass, complete) **refutes** "shared immediate parent" outright — only 206 of 576 `Mirror` and 123 of 253 `Radial` groups even share one, so most groups have no common-parent anchor at all. What the stored data *does* show: `Mirror` reflects `pos` through a plane at the *vessel root part's own coordinate* (576 of 576 exact), and `Radial` rotates about each group's own *centroid* (near-exact circles, 0.015% mean radius spread). Leading hypothesis for the live tool, then: **root-anchored for Mirror, group-centroid for Radial** — not the parent, and not the specific attach node clicked. A live test is still needed because the corpus only shows where stock craft *happened* to place symmetric parts, not what the editor computes at a attach point/part shape the stock corpus never exercised (e.g. off-centre on a large asymmetric part with multiple attach nodes, which is exactly where root-anchored and attach-point-anchored predictions diverge). |
| **Procedure** | 1. Take a single large part with two or more surface attach points that are not equidistant from the part's own centre. 2. Surface-attach a small part near one of those points with radial ×3 active. 3. Compare the resulting circle's centre (visually, and via saved `pos` values) against: (a) the big part's own geometric centre, (b) the specific attach point clicked, (c) the vessel root's position. 4. Repeat mirror ×2 the same way, checking whether the reflected copy's distance from the big part's centreline matches the original's distance (consistent with a plane through the part) or from the vessel's actual centreline (consistent with a vessel-wide plane). |
| **Measure** | Which of the three candidate centres/planes the placement actually uses; whether it changes between mirror and radial. |
| **Promote to** | `01` new §12.6.3 and Periapsis `017b` scope decision 3. |
| **Priority** | **P0** — same blocking reason as Q-01-sym-axis; the two together fully pin down 017b's operator. |

### Q-01-sym-count — Legal radial symmetry count range and whether it is part-dependent

| | |
|---|---|
| **Question** | Does the editor's radial-symmetry control offer every integer count, a fixed enumerated set, or a range that depends on the part being placed (e.g. its attach-node count or category)? |
| **Hypothesis** | A fixed UI-offered range uniform across all parts **[H]** — refuted if any part's reachable maximum or step pattern differs from another's. `01` §12.6.1's `{2,3,4,6,8}` finding is a census of counts *used* in 59 stock ships, not a measurement of what the editor *permits*; 017b scope decision 1 currently hard-codes that used-set as the legal set, which is an untested leap from "observed" to "exhaustive." |
| **Procedure** | 1. In the VAB, pick a small surface-attachable part and cycle the radial-symmetry count control through its full range (whatever stepper/hotkey/scroll the reference UI exposes); record the minimum, maximum, and whether every integer in between is reachable or only some are. 2. Repeat with a structurally different part (e.g. a large fuel tank, and a part with a native multi-node symmetry-relevant shape such as a docking port or a part with exactly 3 or 4 built-in radial attach nodes) to check for part-dependence. 3. Repeat once more attempting radial symmetry while **stack**-attaching rather than surface-attaching, to see whether it is offered at all in that mode and with what range. |
| **Measure** | Min/max count and gap pattern per part; whether the range or its offering differs between surface- and stack-attach. |
| **Promote to** | `01` §12.6.1 (as a correction/confirmation of what `{2,3,4,6,8}` actually represents) and Periapsis `017b` scope decision 1. |
| **Priority** | **P0** — 017b currently ships only those five counts as a hard limit; this decides whether that is a correct reading of an editor rule or an accidental narrowing of what stock craft happened to use. |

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
| Q-09-flowMode | Reachability for each `flowMode` token on a multi-tank vessel | P1 | `09` Q4. 2026-11-02: tanks carry no flow mode; tokens are per resource definition plus overrides on 20 engine/RCS parts (`09` §1.6 corrected). Test: top tank, decoupler, lower tank, crossfeed off; 10 s burn each with a plain liquid engine, a `STAGE_STACK_FLOW_BALANCE` jet-type engine and a `STAGE_PRIORITY_FLOW` consumer; note which tank drains |
| Q-09-drag-layout | Drag-cube 24-float face order vs velocity axes | P1 | wind-tunnel or controlled orientation. 2026-11-02 census (`09` §1.5.1): ±Y sign has no global convention. Test: the stock nose cone at fixed airspeed nose-first, then base-first; drag ratio ≈ 7.7 (0.323/0.042) in the direction the convention says; roll 90° and repeat for the unexplained +X/−X coefficient gap |
| Q-14-066 | Terrain altitude at the pad, both runway ends of each site, and points around each site | **P1 — blocks Periapsis plan 066** | **Taken 2026-10-03 from the reconstruction** (`OBS-2026-10-03-launch-site-terrain-heights.md`, [P] ceiling). Still open here: a shipped-game spot check of the pad and one runway end, to upgrade to [C]. Feeds `14` §7.14.6.1–2 (decal scale, rotation, height formula) and `17` §7.3 (east axis) |
| Q-09-aero-mult | Effective force vs `Physics.cfg` multipliers on a simple shape | P1 | numerical set |
| Q-09-soi | SOI transition hysteresis / exact boundary | P1 | moon flyby |
| Q-09-warp | Rails ↔ physics handoff triggers | P1 | |
| Q-09-maxTemp | Does a part fail when its temperature passes `maxTemp`, and is the unit kelvin? (`09` §2.7.1 reads it as [P]; effective value is the number before any `// = N` comment.) | P1 | Plan 070. Re-enter a pod nose-first at a steep angle and record the temperature shown for the leading part when it fails; also whether the value after `// =` ever appears. 2026-11-02 (plan 1383): the wiki page https://wiki.kerbalspaceprogram.com/wiki/Basic_Fin shows Max. Temp. 934 K, the config's value, so kelvin is `[P]` twice over; only the failure test remains. 2026-11-02: kelvin `[P]` from `basicFin.cfg` (`934 // Aluminum melting point`, 933 K); quickest check is the VAB part info for that fin (expect 934 K, not 660 °C), then fly it through a fast atmospheric pass and note the temperature at failure, 3 repeats |
| Q-09-crashTolerance | Does `crashTolerance` mean impact speed in m/s a part survives? | P1 | Plan 062 reads the key as [P]; drop a pod at measured speeds either side of its value (14 m/s) and record which parts break. 2026-11-02 (plan 1383): the wiki page https://wiki.kerbalspaceprogram.com/wiki/Basic_Fin shows Impact Tolerance 4 m/s for `crashTolerance = 4`, so an impact speed in m/s is `[P]`; the drop test remains. 2026-11-02: weak mass correlation (r = 0.30) argues against an energy threshold; drop at 11 and 17 m/s (v = √(2gh), airless low-gravity body), then repeat with doubled mass — a threshold that stays put is a speed |
| Q-09-wheel-suspension | What do `springRatio`, `damperRatio` and `maximumLoad` (`ModuleWheelSuspension` / `ModuleWheelBase`) mean physically? Plan 068 reads `maximumLoad` as tonnes-force, stiffness as `springRatio × maximumLoad(N) / travel / 18` and damping as `damperRatio` × critical for the element's share of vessel mass — all [H]. Falsifier: with a stock rover (four `roverWheel1`) parked on level ground, the suspension piston's compression as a fraction of travel; plan 068 predicts ≈ 2–3 % at the stock rover's weight (0.643 at rated load). Also `wheelSpeedMax` (now read as m/s ground speed — corrected from rad/s, see `ContactElement.FromSpec`), `torqueCurve` values (read as kN·m against ground speed in m/s), `maxBrakeTorque` (read as kN·m), and the slip-speed friction model on `ModuleWheelBase` (`adherentStart`/`frictionAdherent`, `peakStart`/`frictionPeak`, `limitStart`/`frictionLimit`; plan 068 uses only `frictionAdherent` for drive traction and a flat μ = 0.8 elsewhere). Falsifier for the drive reading: the stock rover's standing-start acceleration on level ground (plan 068 predicts ≈ 0.3 g) | P1 | Plan 068 §D; settle-sweep table in its Outcome. 2026-11-02: the stiffness formula is not supported by the 14 shipped suspensions (`09` §1.5, negative result); `damperRatio` > 1 on 6 of 14. Added test: same 1 t load on two legs that differ mainly in `maximumLoad` (`landingLeg1` 20 vs `landingLeg1-2` 40); if sag does not change, `maximumLoad` is not a stiffness term |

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

### Q-chute — Parachute safe-speed bands, failure, and saved states *(2026-10-27)*

| | |
|---|---|
| **Question** | At what speeds does a chute show Safe, Risky or Unsafe? Does an opening chute, or a fully open one, get destroyed by speed? What remains on the vessel afterwards, and how are armed, semi-deployed and deployed saved? |
| **Hypothesis** | The safe speed is computed (`09` §1.4.4c, `#autoLOC_214899`), is lower for mains than drogues, and falls with density. A destroyed chute goes to `CUT` and the part stays **[H]**. |
| **Procedure (one session)** | 1. **Editor.** Read *Max Safe Deploy Speed at Home* from the part info of Mk16, Mk2-R, Mk25 and Mk12-R. Note all four. 2. **Craft.** Pod, Mk16 on top, one Mk2-R radial on the side, a small liquid engine and tank below. Put each chute in its own stage and leave Deploy Mode as loaded. 3. **Bands.** Fly to about 8 km, cut the engine, and dive. Note speed and altitude each time a chute's icon background changes (Safe/Risky/Unsafe), going down and coming back. 4. **Open-state drag and save.** Stage both chutes below the safe speed. Quicksave once when armed, once when semi-deployed and once when fully open, and keep the three `.sfs` files. Note the descent speed at 500 m with only the Mk16 open, then with only the Mk2-R (cut the other). 5. **Torn off while open.** Revert. Open the Mk16 fully, then go to full throttle so speed rises under the canopy. Note the speed, altitude and message when it fails (if it fails), whether the part is still attached, and quicksave. 6. **Opened too fast.** Revert. Set the Mk2-R to `Immediate` and stage it in the Unsafe band. Note the outcome, then quicksave. |
| **Measure** | Four safe speeds. Band edges with speed and altitude. Three save snapshots (`persistentState`, `animTime`). Two descent speeds. Failure speed, message and remaining part for steps 5–6. |
| **Promote to** | `09` §1.4.4c (a)–(e), the Periapsis chute failure model, and the `ModuleDragModifier` double-count question (step 4 descent speeds against the cube prediction). |

## Ready — atmosphere (`16`) — **P0 for Periapsis `019-atmosphere-and-drag`**

### Q-16-pressure-model — Does the original read pressure from the stored pressure curve? *(reframed 2026-10-10)*

| | |
|---|---|
| **Question** | `16` §5.5 found a stored pressure-against-altitude curve (the eighth `AnimationCurve` in each atmosphere body's block; `Kerbin` 21 keyframes, 101.325 kPa at 0 m → 0 at 70,000 m). Does the reference install's in-flight pressure follow it? The original question — isothermal exponential vs. barometric formula over the temperature curve — is **superseded**: neither reproduces the stored curve for 4 of 5 bodies (`16` §5.5, `atmopressurefit-output.txt`), so the only live alternative to "reads the stored curve" is "computes something else that happens to be close to it". |
| **Hypothesis** | **Partly run 2026-10-10:** the reconstruction's pressure function returns the stored curve on 5 of 5 bodies (`OBS-2026-10-10-pressure-curve-reconstruction.md`, `[P]` ceiling). Still wanted: the shipped game, to lift the cap. `[P]`: readings equal the curve evaluated with cubic-Hermite interpolation between the stored keyframes (`01` §6), to the readout's precision. The table of expected values is in the **Procedure** column below, generated from the stored keys. |
| **Procedure** | 1. On `Kerbin` (any vessel, any altitude-capable craft; a probe on a sounding rocket or an aircraft is enough), read the pressure readout (F3 flight-log overlay or any part's atmosphere-condition readout) at **three altitudes: about 3,000 m, 8,000 m and 20,000 m**, noting the altitude shown beside each. 2. Compare with the curve: at 2,439.59 m → 69.6814 kPa; 4,714.94 m → 47.9086 kPa; 8,815.22 m → 22.6321 kPa; 12,101.40 m → 11.8731 kPa; 21,143.10 m → 2.0501 kPa (all stored keyframes; between keyframes the Hermite interpolation of `01` §6 applies, the tool `atmopressurefit.py` hermite() is the reference). 3. Optional second body for a different keyframe set: one reading on `Duna` or `Eve` at an altitude within 10 % of a stored key (`Eve` 15,000 m → 95.6891 kPa; `Duna` 12,000 m → 1.276 kPa). 4. If the readout is in atmospheres, convert (1 atm = 101.325 kPa). **Faster and denser: run the `PressureProbe` plugin** (`analysis-tools/pressureprobe/README.md`) — it logs the flight readouts every 250 m and can sweep the body's pressure function in one keypress, and `pressureprobe-compare.py` does the comparison. |
| **Measure** | Whether each reading is within the readout's rounding of the stored curve. If all agree: close `16` §6 Q4 to `[C]`. If they disagree, record the three altitude/pressure pairs and fit them against the two models of `atmopressurefit.py` — the pairs are what is needed, the conclusion is the next draft's. |
| **Promote to** | `16` §5.5 (`[P]` → `[C]` on agreement) and Periapsis `docs/plans/019-atmosphere-and-drag.md` (the placeholder exponential scale-height convention is replaced by the stored curve either way; see plan 146, `StockAtmosphere` reading `ATM_PRESSURE_CURVE`). |
| **Priority** | **P1 for confirmation, no longer P0 for building** — the curve is in the data and implementation proceeds on it; this observation only upgrades the claim's confidence. |

### Q-16-curve2-variable — Which 0–90° variable does the second `AnimationCurve` follow?

| | |
|---|---|
| **Question** | `16` §5.2/§5.3 narrows the second `AnimationCurve`'s meaning to a temperature-bias function over a fixed 0–90° domain, most likely latitude (equator → pole) or solar elevation/zenith angle (subsolar point → terminator), but the corpus cannot distinguish between them (or rule out local time or another 0–90°-ranging variable). |
| **Hypothesis** | Exploratory — both leading candidates are equally consistent with the bytes. |
| **Procedure** | 1. On one atmosphere-bearing body (`Kerbin` again, for the fully-decoded temperature curve as a baseline), measure surface/near-surface temperature at a fixed altitude and fixed local time, across a spread of latitudes (equator to as far poleward as the map allows). 2. Separately, measure temperature at a fixed altitude and fixed latitude, across different local times (dawn/noon/dusk/night) — this varies solar angle while holding latitude constant, isolating the two candidates. 3. Subtract curve 1's own altitude-based prediction (`16` §3.2) from each reading to isolate the bias; compare the shape of that residual against curve 2's own values as latitude vs. as solar angle. |
| **Measure** | Whether the residual tracks latitude, solar angle, both (e.g. a combination), or neither. **Decisive reading (2026-11-02):** take the latitude spread at local **midnight**. Latitude predicts a residual still varying by about 67 K (curve 2's 17 − (−50)) from equator to pole; solar angle clamped at 90° predicts a flat residual. A fit of the stored keys alone cannot separate the two (home body: RMS 3.03 sin², 3.55 linear, 7.17 cos over 9 keys; the 4-key bodies do not discriminate) — a negative result. Repeat at two altitudes in case a separate night term flattens it. |
| **Promote to** | `16` §5.4/§6 Q1, closing the `[H]` down to `[C]` or `[P]`. |
| **Priority** | P1 — narrows an already-narrowed, non-blocking question; `019` does not depend on this the way it depends on Q-16-pressure-model. |

---

## Ready — space-centre facility geometry (`17`, `036d`) — **P0 for compass orientation**

### Q-17-compass — Which horizontal axis of the space-centre-local frame is east?

| | |
|---|---|
| **Question** | The space-centre local frame is y-polar (upward along the body axis), but the horizontal (xz) plane's convention — which axis points east — is `[P]` and unresolved (`17` §7.3, `docs/00-project-plan.md` item 25). |
| **Hypothesis** | Exploratory — cannot be inferred from parsing alone. The axis assignment determines where on the body the whole site ends up. |
| **Procedure** | 036d anchors the site to the data-derived `LaunchPad_spawn` marker by positioning the site so the marker lands on the session pad. This makes the site internally consistent but rotatable about the vertical. 1. Enter the space centre in the reference install and navigate to a visible landmark or feature of known compass bearing (e.g. the runway, which should end at 090° and 270° headings per `17` §7.1's `End09`/`End27` markers). 2. Use in-game coordinate readout (F3 flight-log overlay, or freecam, or in-Editor scene tools) to read either the pad's location or another measured point on the visible complex and the runway's axis. 3. From the data-derived marker offsets and the known runway heading, read back which axis (x or z) in the stored Transform frame corresponds to the eastward direction. |
| **Measure** | Runway heading confirmation (should be ~270° from End09 to End27, or equivalent measured bearing for another axis-aligned feature); axis assignment (which Transform direction = east). |
| **Promote to** | `17` §7.3 and `docs/00-project-plan.md` item 25, closing the `[P]`. The value settles `siteYawDegrees` in 036d's `SpaceCenterController` from the temporary 0° placeholder (see Future Enhancement 1 in that plan). |
| **Priority** | **P0 for next iteration after 036d** — the current build is valid with `siteYawDegrees = 0f` but the compass orientation is unresolved. This observation cannot be taken against placeholder geometry and is queued here as it becomes possible for the first time. |

---

## Ready — facility levels and limits (`17` §5.4, plan 417) — **P1 for career step 03**

### Q-17-limits — What does each building level allow, and what does an upgrade cost?

| | |
|---|---|
| **Question** | The install holds each building's three levels, the price float of each and the list of stats a level's tooltip shows (`17` §5.4), but not the number behind a stat. Plan 423 filled `FacilityLimitsTable.Default` from the wiki (`[P]`, secondary source); still open: DSN power and the unowned-object class per tracking-station level, EVA at level 1 (the original may allow it on the home body's surface or the pad), the starting levels, and an in-game reading to turn any `[P]` row into `[OBS]`. A stat with no figure is not limited. |
| **Procedure** | In a Career game, open each of the nine buildings (right click or its screen) at each level and copy every tooltip line: vessel assembly and hangar (max parts, custom action groups); launch pad (max mass, height and diameter); runway (max mass, size); tracking station (orbits or patched conics in the map, max DSN power, unowned object class, manoeuvre tool); research (science limit, surface samples on foot, resource transfer); astronaut complex (capacity, EVA, flags); mission control (active contracts, flight planning); administration (strategies, commitment). One screenshot of each panel per level is enough. Also: the funds an upgrade takes (one level 1 to 2 and 2 to 3, to confirm the install's floats are the prices and whether difficulty scales them); the starting levels of a new Career game; whether launch clamps count in the part count and mass; how the craft size is measured; which building gates the manoeuvre tool and flight planning, and which gates surface samples on foot. **Conflict to settle (2026-11-02):** plan 423 gates manoeuvre nodes on mission control's flight planning, but the install's refusal text `autoLOC_6002238` reads "Tracking Station Upgrade required for Flight Planning" and the `ManeuverTool` stat sits on the tracking station: try a manoeuvre node with each building at level 1. Searched 2026-11-02: no limit figure and no difficulty-preset table in any shipped text file (the dictionary holds labels only); the binary assets were not searched for presets. |
| **Promote to** | one record under `docs/observations/` and a figure file (`FacilityLimitsTable.Parse`: `building level key value`) or rows in `FacilityLimitsTable.Default`, each citing the record; `17` §5.4; the open items of `docs/plans/417-career-03-facilities.md`. |
| **Priority** | **P2** — plan 423 filled the limits from the wiki; this record upgrades them to `[OBS]` and fills the gaps. |

---

## Ready — body rotation (`15` §11.2a, plan 666) — **P1**

### Q-15-11 — Does the rotation+100 flag mean "turns once per orbit"?

| | |
|---|---|
| **Question** | Seven bodies carry a bool at rotation+100. Do they rotate once per orbit, ignoring their stored period? |
| **Hypothesis** | Yes **[H]**. Falsifying cases: ids 15 and 16 store 12,950 s and 14,800 s and carry the flag. |
| **Procedure** | In the shipped game, for ids 15, 16, 12 and one `100` body (6, 9, 13 or 14), plus an unflagged control (id 7 or 17): read the sidereal rotation period and the orbital period from the in-game body info screen; or land a craft and time one full turn of the parent against the sky. |
| **Measure** | Rotation period vs orbital period vs the stored value in `15` §11.2a. |
| **Promote to** | `15` §11.2a meaning `[H]` → `[C]`; the generator then keys synchronous rotation on the flag, not on the value `100`. |

## Ready — resource abundance field (`25` §11) — **P1**

### Q-25-abundance — How does a distribution become an abundance at a position?

| | |
|---|---|
| **Question** | Is the abundance at a place a function of the save's `GameSeed`? How does it vary across a body (correlation length, range, biome steps, altitude), and does a drill's rate follow it? |
| **Hypothesis** | Seeded, smooth field over latitude–longitude, values within 1–15 % on a body using the global entry, not stepping at biome edges, independent of altitude **[H]** (`25` §11.7). |
| **Setup** | Sandbox, debug menu allowed (set orbit / move vessel). One small airless body: the home body's second moon (`Minmus`) — short trips, flat ground. Craft: probe core, battery, solar, `SurveyScanner`, `OrbitalScanner`, `SurfaceScanner`, `MiniDrill`, `RadialDrill`, `SmallTank`, antenna, legs. Run the orbital survey once (polar orbit) so the map overlay and cursor readout work. Note each game's `GameSeed` from `persistent.sfs`. |
| **Procedure** | **A. Seed** (≈10 min): in game 1 read the overlay/cursor abundance at the 8 fixed points (lat, lon) = (0, 0), (0, 90), (0, 180), (0, -90), (45, 45), (-45, -45), (70, 0), (-70, 180). Make game 2 (new sandbox, different `GameSeed`), survey, read the same 8. Then quit and reload game 1 and re-read 3 of them. **B. Transects** (≈20 min, game 1): cursor readings along the equator every 5° of longitude (72) and along the 0° meridian every 5° of latitude (37); for each write the biome name the map shows. **C. Ground truth** (≈30 min): land at 4 places — two in the same biome ~20 km apart, one in another biome, one where the overlay shows below 2.5 %. At each: surface scanner reading, narrow-band (`OrbitalScanner`) reading if shown, terrain altitude, then run each drill 60 s at its working temperature and note Ore gained (or the refusal text). **D. Multiplier** (≈5 min): at one landed place, set difficulty `ResourceAbundance` to 0.5 (or the nearest the menu allows) and re-read scanner and drill. |
| **Measure** | CSV: `game, GameSeed, lat, lon, biome, altitude_m, source (overlay/narrowband/surface), abundance_pct, drill, ore_per_s, note`. About 140 rows; one play session. |
| **Falsifies** | A: game 1 = game 2 at all 8 points refutes seed dependence; any change on reload refutes determinism. B: values outside 1–15 % refute §11.3's unit reading; a step coinciding with biome edges in ≥ 2/3 of crossings supports biome modulation; the autocorrelation length along the transects is what `Dispersal` is fitted against. C: surface ≠ overlay at the same spot quantifies the "accuracy" step; drill rate / abundance constant across the 3 working places supports rate ∝ abundance (refuted if the ratio spreads more than 10 %); the low place tests `HarvestThreshold` (`MiniDrill` should refuse, `RadialDrill` has none). |
| **Promote to** | `25` §11 `[P]`/`[H]` → `[C]`; inputs for Periapsis's seeded field (owner design choice where it stays open). |

### Q-25-coreheat — How fast does a drill or processor core heat, and what does a radiator do?

| | |
|---|---|
| **Question** | Core temperature against time for a running drill and ore processor, with and without a radiator; what the part window's cooling numbers are. |
| **Hypothesis** | Exponential approach to `CoreTempGoal`, ~20 s time constant, held there by radiators and overshooting without **[H]** (`25` §10, §12). |
| **Setup** | Sandbox, debug menu allowed. Home body's second moon (`Minmus`), landed, flat ground, Ore present. Craft A: probe core, large battery bank, solar or `rtg`s, `RadialDrill`, `MiniISRU`, `SmallTank` with ~300 Ore, legs, no radiator. Craft B: same plus one `foldingRadSmall`, deployed. Turn on the part-window core temperature readout (right-click the part; enable advanced thermal info in settings if needed). Before running: screenshot the editor info panel of `RadialDrill`, `MiniISRU`, `foldingRadSmall`, `radPanelSm`. |
| **Procedure** | (≈30 min). For each craft: 1. Read core temp and part temp at rest. 2. Start the drill only; read core temp, part temp, efficiency/status line at 0, 30 s, 60 s, 120 s (video and step through is easiest). 3. Stop it; read again at +30 s, +60 s, +120 s. 4. Repeat 2–3 with the `MiniISRU` (one recipe). 5. On craft B also read the radiator's part window (cooling kW, `IsCooling`). 6. Quicksave after step 2's 120 s reading and once after step 3; keep both `persistent.sfs`/quicksave files. |
| **Measure** | CSV: `craft, part, phase (run/stop), t_s, core_K, part_K, efficiency_or_status, radiator_kW`. Plus the 4 editor screenshots and the 2 saves per craft (`CoreThermalEnergy` at two known core temperatures). |
| **Falsifies** | (2026-11-02, plan 1383: the wiki already gives the rate rule ore = B x c x T x m, charge = config x T x m, m by engineer level, `25` §10.1 `[P]`; this reading would promote it. Test it with no engineer aboard (m = 5 %) and with a level 0 engineer (25 %).) Fit `ln(goal − T)` against t: not a straight line refutes exponential warm-up; its slope gives the time constant. Core not settling at the goal without a radiator refutes "goal is where it holds". `CoreThermalEnergy` / core temp equal on both saves and ≈ part mass × 800 supports §12.5's heat capacity; unequal refutes it. Editor `Core Heat xFer` for `foldingRadSmall` = 2.5 settles `maxEnergyTransfer` ÷1000. **Rate (2026-11-02):** log Ore every 10 s too. Radial ÷ mini rate ≈ 5 (`Efficiency` 5 vs 1) supports `Efficiency` as the rate multiplier; a rate near 10 % of peak at 250 K or 750 K core supports `ThermalEfficiency` multiplying it. On an asteroid, note whether the drill stops at `massThreshold`. **Converter (2026-11-02, plan 1386):** the wiki gives an ore converter's rate as T x m on inputs and outputs, and 200 kW heat per conversion whatever the engineer (`25` §10.2 `[P]`); run the large converter with no crew and with a level 0 engineer, log EC/s, Ore/s, fuel/s and core heat kW. |
| **Promote to** | `25` §10 time constants and §12.5–12.6 `[H]` → `[P]`/`[C]`; `CoreHeatModel.WarmSeconds`/`CoolSeconds`. |

## Ready — science lab (`33` §11.1) — **P1 for the lab's rate**

| Id | Question | Priority | Notes |
|---|---|---|---|
| Q-33-lab | The lab's science rate, its time base, what scientist level/count and the three bonuses do, and the saved lab state | P1 | **Answered from the wiki at `[P]` (plan 1382, 2026-11-02; source https://wiki.kerbalspaceprogram.com/wiki/Mobile_Processing_Lab_MPL-LG-2; `33-science-data.md` §11 holds the one model: per-day share of held data by scientist level, level 0 counts, flat 5 EC/s). A game reading below would make it `[C]`; the day length stays `[H]`.** **One session, sandbox or science game.** Craft: the large crewed lab + pod, batteries and solar enough for 15 charge/s, an antenna, 2 goo canisters, 1 thermometer. (1) On the pad, one level-1 scientist: run goo and thermometer, store in the lab, process both. Screenshot the lab panel (data held, "Data = Science", "sci/day", "Time w/ Data"). Quicksave; time-warp exactly 1 game day; read the stored science; quicksave again. (2) Repeat with a level-0 scientist (expect 0), then two scientists (sum of stars), changing one thing at a time. (3) In low home orbit, same experiments: compare with the pad (`SurfaceBonus`, `homeworldMultiplier`). (4) If possible, data from the moon processed in moon orbit (`ContextBonus`). (5) Watch the charge rate while idle-with-data vs researching (10 vs 5/s; plan 791 reads a flat 5/s, so this step tests 791). **Revised 2026-11-02:** level 0 is now contested (plan 686: contributes nothing; plan 791/wiki: 0.108 %/day) — run it, don't assume 0. Rows in order: no scientist; one at level 0, 1, 5; two at level 1; two at level 5; the level-1 row again holding half the data (rate should halve). Each experiment result needs a different situation (one result per subject per lab). If goo data is too small for the "sci/day" readout's rounding, use a larger result (atmosphere analysis) in a second session. No shipped save holds the lab (0 of 75), so the before/mid-research quicksave diff is the only source for its saved keys. Send: screenshots, and the two quicksaves' lab `MODULE` blocks (any `ScienceData` nodes in them) — the delta gives the rate. Time to read: game clock at each save |

## Ready — space objects (`41`) — **P1 for Periapsis asteroid/comet vessels**

### Q-ast-spawn — Asteroid spawning, tracking states, and one grab-and-drill test

| | |
|---|---|
| **Question** | `41` §7: the spawn interval, what each `DISCOVERY.state` bit means, when untracked objects vanish, how size class relates to mass, how a comet is saved, and how drilling changes the rock's saved state. |
| **Hypothesis** | `41` §3.2 `[P]`: lifetime counts from `lastObservedTime`, tracking resets it; `state` is a bit field (1 = detected only). §3.3 `[P]`: `massThreshold` = non-ore mass, drilling stops there. |
| **Procedure** | One session, career or science save with the tracking station upgraded and a grabbing unit + small drill + battery unlocked. **A. Watch (≈20 min):** 1. Copy `persistent.sfs` aside (`S0`). In the tracking station note every Unknown Object: name, signal strength, size class, and which fields read Unknown. 2. Time-warp **2 game days**; save (`S1`). Note objects gained/lost. 3. Track one object (note it); save (`S2`). Untrack a different one; save (`S3`). 4. Warp until any untracked object disappears, or 20 game days; save (`S4`). If a comet appears at any point, track it and save (`S5`). **B. Grab and drill (≈30 min):** 5. Launch to one tracked asteroid (or use cheats/debug to place a craft beside one), save just before contact (`S6`). 6. Grab it; note the rock's mass and the grabbing unit's right-click fields; save (`S7`). 7. Run the drill 1 game hour; note Ore gained and the rock's mass; save (`S8`). Release; save (`S9`). |
| **Measure** | Paste or keep `S0`–`S9`. From them: `SentinelScenario.NextSpawnTime` vs `UT` per save (spawn interval); `DISCOVERY.state`/`lifetime`/`lastObservedTime` before/after track/untrack; which object vanished and its `lastObservedTime + lifetime` vs the UT it vanished; module keys on the grabbed rock before/after drilling (`currentMass`, `abundance`, any new key marking "disturbed"); a comet's full `VESSEL` node if one appeared. **Disturbed marker (2026-11-02):** the leading candidate is `DISCOVERY.state = -1` with `lifetime = Infinity` and `lastObservedTime = 0` (9 of 9 such sightings carry modules, 0 of 257 state-1 ones; only 3 distinct rocks) **[H]**. To separate grab from drill, add a save after release *before* drilling (S7 → release → save → re-grab → drill → S8); tracking alone (S2/S3) must not set −1. `PART.connected = True` marks a current attachment only. |
| **Promote to** | `41` §3.2 (state bits, lifetime rule), §3.3 (drilling, disturbance flag), §2.4 (spawn interval), §7 items 1, 5, 6, 7. |
| **Priority** | P1 — Periapsis can ship asteroids from `41`'s `[P]` readings; this closes them. |

---

## Ready — presentation (`10`) — **P1**

| Id | Question | Priority |
|---|---|---|
| Q-10-uv | Are stock mesh UVs top-left or bottom-left origin vs DDS? | P1 — before shader investment (`10` P1) |
| Q-10-opacity | When does `_Opacity` change in editor? | P2 |

---

## Ready — sound (`29`) — **P2** *(2026-11-03)*

Data side done in `OBS-2026-11-03-embedded-audio-clip-bindings.md`; these need listening in the shipped game.

### Q-29-clips — Do EVA jetpack, footsteps and docking make a sound, and which clip?

| | |
|---|---|
| **Question** | In the shipped game, does an EVA crew member's jetpack (start, hold, stop), walking/running on grass, rock and a vessel, landing from a jump, and a docking-port latch and undock each play a sound? For each that does, which clip? |
| **Hypothesis** | Docking latch plays one of `couple1..8` (varies between dockings) [P]; undock plays `sound_release_quick` [H]; jetpack and footsteps either play nothing or reuse an RCS loop (`sound_rocket_mini`/`sound_rocket_spurts`) [H]. No dedicated jetpack/footstep clip exists in the data. |
| **Falsifier** | A jetpack or footstep sound that matches none of the 185 embedded and 86 loose clips (would mean audio outside the census, contradicting `08` §2); a docking sound that is not one of `couple1..8`. |
| **Procedure** | 1. Stock install, music volume 0, ambience 0, effects 100. 2. On the pad, EVA a crew member: walk on concrete, then on grass; jump and land; record each with system audio capture. 3. Fly the jetpack in vacuum (orbit) and in atmosphere; record start, sustained thrust and stop. 4. Dock two `dockingPort2` vessels in orbit three times; undock each time; record. 5. Match each recording to a clip by length and spectrum against `assetprobe audiores list` (lengths in the OBS TSV). Record only which clip name and whether it loops — no audio enters the repo. |

### Q-29-unnamed-groups — Do the 104 unnamed `EFFECTS` groups fire? (`29` §8 Q2)

| | |
|---|---|
| **Question** | On an engine part whose module names no `engageEffectName`/`flameoutEffectName`/`disengageEffectName`/`runningEffectName` but whose `EFFECTS` has `engage`/`flameout`/`disengage`/`running` groups, do those groups play on ignition, flameout, shutdown and while running? Do the EVA `golf`/`banana*` groups play anywhere? |
| **Hypothesis** | Yes for the engine groups — consumers fall back to the fixed group names [H]. Data cannot bind them: no serialized record carries a default effect name (OBS §3.4). |
| **Falsifier** | Ignition of such an engine is silent of its `engage` clip, or flameout (fuel starvation) shows no `flameout` effect. |
| **Procedure** | 1. List the parts with an unnamed `engage` group (`effectscensus.py`; 18 groups). Pick one liquid engine among them. 2. On the pad: ignite, run 5 s, cut throttle to 0, re-ignite, then drain the tank to flameout. 3. Record audio and note visual effects at each step; compare with an engine whose module *does* name `engageEffectName`. 4. For `golf`/`banana*`: as an EVA crew member on the surface, try the EVA action menu and any idle animations; record whether the loose `ksp1_golf_*`/`ksp1_banana_*` clips are heard. |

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
