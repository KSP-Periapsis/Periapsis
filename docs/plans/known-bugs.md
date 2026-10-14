# Known bugs and deferred issues

Collected during implementation. Each entry names the plan/feature, the symptom, and any
diagnosis so far. Fix or triage when the relevant area is next touched.

Only game problems belong here. Editor-only resource use is not one: the Editor's Mono heap growing to tens of
GB before it collects is expected on the 64 GB development machine. Do not log it.

Entries are marked with how much confidence to place in them:

- **[verified]** — read in the code, or observed in a log/profile during the session that recorded it.
- **[reported]** — carried from a plan doc or a sweep; plausible and cited, but not independently
  re-confirmed here. Verify before acting.
- **[blocked]** — diagnosed, but the fix needs information nobody has measured yet.

---

## Open

### `Aeris 4A` loses its cockpit at about 800 m/s — [reported, owner 2026-10-14]

After plan 233 the plane flies stably to 600–700 m/s (owner); at about 800 m/s the cockpit came off (altitude not
recorded). The sim removes parts only by overheat or impact (there is no joint-strength model), so this is almost
certainly the Mk1 Cockpit overheating: it has the lowest limit on the craft (1,100 K). It was 543 K in an ordinary flight
afterwards and heats at about 600 K/s at 1,380 m/s and 500 m. **Needed:** whether the reference cockpit survives about 800 m/s
low down **with heating on**, and how fast it heats there. If it survives, our convective heating at Mach 2–3 is too
strong.

### Craft loading: landing gear sits below the plane, fuel lines stick out — [reported, owner 2026-10-14]

On the stock `Aeris 4A` the LY-10 landing gear renders floating below its bay, and the FTX-2 fuel ducts stick out of the
fuselage instead of lying along it. Not diagnosed. Candidates: the gear's deploy animation pose (plans 214/221 era)
against its stowed or extended attach offset; the fuel duct's stretch-between-endpoints mesh, which we may draw at the
part pose only.

### Body lift per shape — [measured 2026-10-12, plans 175, 177]

One `BodyLiftFitScale` (2.47) fits lone tanks within 1.1 % but leaves `pointyNoseConeB` 18 % and `solidBooster1-1` 11 % low
at AoA 7 (`OBS-2026-10-11` §4.9, reference 976 / 9,152 N); the ratio differs by shape, so the area-only model misses a term.

### Plane departs in pitch at Mach 3+; top speed never reached — [measured 2026-10-14]

Reference (owner, stock `Aeris 4A`, jets only, gear up, heating ignored, half fuel): level top speed **1,380 m/s at
500 m**, each jet showing **353 kN** (706 kN total), so drag = 706 kN there. It also reached **1,466 m/s at 5,656 m**. It is
"extremely wobbly, needs constant adjustment even with SAS". There is no flame-out, so intake air does not set the top
speed; the earlier "intake air limits it" reading is refuted.

Ours (full tanks, gear up): drag at 1,380 m/s and 500 m is about 640 kN at level-flight AoA (`AeroNetAt`), within about 10 % of
the reference. Intake supply is far above demand. Heating at that speed (≈ 600 K/s on the cockpit) matches the
reference needing "ignore heating"; use `SetThermalScales(0)` to test. An earlier note here said the plane "breaks
into 11 pieces at once"; that was refuted the same day. The pieces came from a harness run that let the plane fly
unguided into the ground at 686 m/s.

**The defect:** our Aeris is statically unstable in pitch.
- `PitchMomentBreakdown` at 5.8 km gives a pitch-moment slope of **+11 kN·m/deg** at 1,050 m/s (−128 / −86 / −40 kN·m at
  AoA −4 / 0 / +4) and +1.5 kN·m/deg at 300 m/s.
- Hands-off from AoA 0.5° at 1,050 m/s, it reaches −13° in 1 s and tumbles.
- Per part (kN·m/deg): structural wings +67 each, R8 winglets +65 each, cockpit body +26, delta wings −97 each,
  elevons −24 each, standard control surfaces −20 each.
- Near neutral, so fuel state (centre of mass) or the per-wing-type lift at Mach 3 decides the sign.

Since plan 232 the CoM follows the fuel. At 100 / 50 / 10 % fuel the slope is +3.2 / +5.8 / +9.8 kN·m/deg at 300 m/s and
+23 / +42 / +70 at 1,050 m/s, so draining fuel moves the CoM aft and makes the plane less stable. The owner reports the
reference at full fuel and 300 m/s is "way more stable", needing only fine adjustments to hold altitude. Ours noses
down hard there.
Plan 233 moved wing lift to each part's `CoLOffset`. At the stock load the slope fell to +0.9 at 300 m/s and +7 at
1,050 m/s; at 10 % fuel it is still +9.4 / +67. Per part at 300 m/s, stock load (kN·m/deg): R8 winglets (canards) +10.1
each, structural wings +7.4 each, delta wings −9.4 each, elevons −3.1 each, standard control surfaces −2.4 each, body
lift about +3. The layout is right.
**Next:** check lift magnitude per wing type. Our canards (`deflectionLiftCoeff` 0.5) each out-pitch a delta wing (2.0)
because of their arm; compare the lift-curve and Mach scaling, and `CoMOffset` (not applied; wing mass sits at the
part origin), against a reference reading such as each surface's lift at one AoA.

### Chute full-opening profile — [measured 2026-10-12, plan 203; references disagree]

Live (`ChuteDescentReport` now reports peak deceleration above 20 m; felt g ≈ deceleration + 1). Linear blend (current):
- `Kerbal 1` pod + `parachuteSingle`: full deploy at ~1,000 m / 152 m/s, peak **8.87 g** deceleration ~1 s in (7.25 g
  before plan 204's 1.65 deployed-drag fit), ~5 s to settle. Reference (`[P]`, reconstruction, 10 Hz): 140 m/s, peak **6.9 g** felt 3.4 s in at 87 m/s, ~8 s to settle.
- `Kerbal X` Mk1-3 pod + `parachuteLarge` (shield dropped): peak **6.15 g** deceleration (~7.2 felt) at 85 m/s, ~3 s to
  settle. Shipped game: **~11.25 g** felt (needle, one run), ~4 s.

Sweep of the deploy-weight exponent (`SetChuteOpeningExponent`, `DragCubeBlend.FullOpeningExponent`, default 1):
- Exponent 3 (before plan 204's fit): single peaks 4.38 g at 4.0 s / 89.5 m/s, matching the reference's timing. The large chute drops to 3.31 g, away from 11.25.
- Exponent 4.5: single peaks 4.77 g at 5.3 s, later than the reference.

The single's trace wants a late-rising area; the large's shipped reading wants a harsher one. No single curve fits
both, so the blend stays linear. **Needed:** a logged (≥ 10 Hz) shipped-game opening of `parachuteLarge` on the Mk1-3
pod. The needle reading may be off, or `parachuteLarge` may open differently.

### Terrain elevation scale is short by roughly 2× — [blocked]

`elevation = texel/255 × A + B` gives the home body a 3,500 m peak against a publicly known
>6,700 m (`docs/plans/006-body-elevation-maps.md:242`, `:510`; `docs/14-planetary-scene-data.md` §8
item 12 calls it *"the single highest-value open item for close-range terrain"*). The shipped
scale/exaggeration values are placeholders — `docs/00-project-plan.md` §4.1 says so outright:
*"a placeholder pending that task, not a final answer."* Downstream: a character near the real peak
stands on ground that reads lower and smoother than it should
(`docs/plans/007-surface-character-and-gravity.md:266`).

*Plan 192 (2026-10-12):* the reference's seven altitudes (`OBS-2026-10-12` item 6) against our raw map bytes
(`TerrainScaleMeasureTests`): sea floor byte 21.5 → −846.7 m; near sea level 70.3 → 3.5 m; summits 205.8 → 6,583 m and
209.8 → 6,438 m; the two highest summits sit on saturated bytes (255) at 6,768 / 6,603 m. No linear map fits: the low
pair gives 17.4 m/byte, the summits need ~47 m/byte, and the higher byte reads lower. The summits were refined to
local maxima, so they include procedural detail the map does not hold. **Needed:** unrefined altitudes on a regular
grid (e.g. every 5° of lat/lon, or a meridian at 0.5° steps), with the map-only height if the reference can
separate it.

Blocked on a texel-to-metres behavioural observation. **Never cite the current formula as
reverse-engineered** — it is known to be short.

### Unrun observation queue blocks several items above — [verified as a dependency]

`docs/observations/QUEUE.md` is entirely unrun — `docs/00-project-plan.md` §8 carries it as a live
risk row (*"Behavioural observations not yet **run** … blocks attachRules / flowMode / stock aero
claims"*) and §6 records *"procedures not yet run"*. Note the queue has since **grown** (four `.craft`
questions added: `Q-01-craft-root`, `Q-01-staging-cache`, `Q-01-stage-order`,
`Q-01-staging-enabled`), not shrunk. This single
gap is the upstream blocker for the atmosphere density profile, the terrain elevation scale, and the
`attachRules` gate — `docs/00-project-plan.md` §10 item 32 records `attachRules` as *"narrowed by
structural correlation, not closed"*, so the editor's attach gate is a guess and
`docs/plans/017-editor-catalogue-and-attach.md:344` concedes it *"lets you build a craft the real
game would reject (or vice versa)."*

---

This list holds open defects only; missing features and design gaps are plan stubs in `docs/plans/backlog/`. A
plan that fixes an entry deletes it here and names it on the plan's `**Fixes:**` line; the plan's Problem and Outcome
are the record. Entries fixed before 2026-10-09 are in git history
(`git log -S "<title>" -- docs/plans/known-bugs.md`).
