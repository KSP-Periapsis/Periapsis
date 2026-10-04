# 071-crew-and-eva.md — Crew, extravehicular activity, boarding and flags

**Status:** DONE (2026-10-04): 071a, 071b, 071c — outcomes at the end. Split into three sub-plans, delivered in order, each with
its own acceptance gate: **071a crew model**, **071b EVA physics**, **071c presentation and controls**. One
branch per sub-plan (`071a-crew-model`, `071b-eva-physics`, `071c-eva-presentation`).

## Goal

A launched craft carries people. Crewed parts are filled from a persistent roster when the craft leaves the
editor (by default, or as chosen in the editor), and who is aboard survives quicksave/quickload and the
per-game save. In flight the player can send one crew member out of a hatch: the crew member becomes a small
vessel of their own, walks on the ground under gravity, flies with a jetpack in space, can plant a flag that
stays where it was planted, and can climb back into any vessel with a free seat. Losing a crewed part in a
crash loses the people in it. The camera follows whoever the player is controlling.

## Problem (what exists today)

- **No crew model.** Nothing in `sim/` or `data/` reads `CrewCapacity`; `WorldVessel` (`sim/World/World.cs`,
  bottom of file) has no crew field; `World.ToFlightStateTree` writes VESSEL / ORBIT / PART names only, and the
  game save (`sim/Save/GameSave.cs`, format version 3) has no roster.
- **The corpus carries the data.** 39 part configs under the reference install's `GameData` declare
  `CrewCapacity` (values 0, 1, 2, 3, 4, 16; 15 declare 0). Crewed command parts also carry an `INTERNAL` node
  (interior reference; out of scope). Saves carry a top-level `ROSTER` node with one `KERBAL` child per crew
  member (`name`, `gender`, `type`, `trait`, `state`, `brave`, `dumb`, `idx`, suit/helmet keys, …) and each
  `PART` lists its occupants as repeated `crew = <name>` lines. An on-EVA crew member is a VESSEL with
  `type = EVA` whose single PART is `name = kerbalEVA`. Resource `EVA Propellant` is already in `09`'s resource table
  (density 0.005, `NO_FLOW`). These observations are from the shipped saves (bytes), but **no format-docs specification of
  `ROSTER`/`KERBAL`/`crew =` exists** — `01` only lists `ROSTER` in the top-level order and `INTERNAL` /
  `EXPERIENCE_TRAIT` in the node census. See Risk 1.
- **A walking character exists, but outside the sim.** Plan 007's `SurfaceCharacter` /
  `SurfaceModeController` / `SurfaceCameraFollow` (`unity/Assets/Periapsis/Scripts/Surface/`) is a Unity
  `CharacterController` capsule in its own 1:1 floating frame, spawned at a fixed lat/lon, not a vessel, not
  saved, and with a known slope-creep gap. Its tangent-plane walking maths and follow camera are reusable;
  its ownership model (Unity physics owns position) is not, because an EVA must be a world vessel that rails,
  saves and collides like any other.
- **The primary vessel is a constant.** `DemoFreePlaySession.PrimaryVesselIndex = 0`. There is no vessel
  switching; every flight path, `_flight`, the HUD and the camera assume index 0. EVA requires switching
  control between the pod and the crew member, and back.

## Solution

### 071a — crew model (sim + data, no visuals beyond a list)

1. **Spec first (workshop, Activity A).** Before code, a short corpus-derived section is added to the
   workshop's `format-docs/01-config-container-format.md` (save section) describing `ROSTER` / `KERBAL` keys
   with a census over every `.sfs` in the reference install (denominators, confidence labels), and the
   `PART` `crew =` key and `VESSEL type = EVA` / `kerbalEVA` part. This is a census of save bytes, done with
   `census.ps1`; then refreshed into `Periapsis/docs/`. Only keys we read or write are needed at `[C]`; the rest
   are listed as preserved-unknown.
2. **Roster** (`sim/Crew/`): a crew member record (stable id, display name, role — pilot/engineer/scientist,
   status — available / assigned / on-EVA / lost) and a roster owned by the game session. New games seed a
   small default roster with **project-authored names generated from our own syllable tables** (never the
   original's naming scheme or surname). Roles use our vocabulary; the save literal values are matched as
   code literals.
3. **Seats**: `WorldVessel` gains an optional per-part-instance occupancy (part id → ordered crew ids).
   Capacity is read from the part catalogue's `CrewCapacity` by a small reader in `data/Parts/` (like
   `PartCrashTolerance`); missing → 0.
4. **Assignment at launch**: a pure function fills seats from available roster members, pilots first into the
   root command part, then by part order. An explicit editor manifest (071c) overrides it. A craft with no
   capacity launches uncrewed, as today.
5. **Persistence**: occupancy written as `crew = ` lines in each PART of the flight-state tree, roster as a
   `ROSTER` node in the game save; `GameSave.CurrentFormatVersion` → 4, version-3 saves load with an empty
   seeded roster and empty seats (no crash, no migration prompt).
6. **World operations keep crew consistent**: every split (`Decouple`, `Undock`, `TailSplit`,
   `DecouplerSplit`, `RemoveParts`) partitions occupancy by part ownership, the same way activated-part ids
   already are; `TryDock` merges it. **Plan 062 rule:** crew in a part dropped by `RemoveParts` become
   *lost* (roster status), and the last-impact record lists them; a total loss loses everyone aboard.
   Debris destroyed on rails (067 §B) loses its occupants too.

### 071b — EVA physics (sim)

7. **The crew member is a vessel.** Going EVA removes the crew member from their seat and adds a
   `WorldVessel` of kind EVA: one synthetic part, mass 0.09 t `[H]` (tuning constant, documented as ours),
   one collision sphere of 0.35 m `[H]`, an `EVA Propellant` inventory (capacity a tuning constant), spawned
   just outside the source part's bounding sphere on the side away from the vessel's CoM, with the source
   vessel's velocity. Exiting requires the source part to be a crewed part with an occupant; the hatch
   position is the part sphere's surface (no hatch transforms are read — out of scope).
8. **Ground mode** (EVA within contact distance of terrain): body-fixed walking. The sim integrates the EVA
   point mass with gravity; on contact it is held at plan 065's clearance (its sphere radius) and moved in the
   local tangent plane by walk input (speed and turn rate are tuning constants, reusing plan 007's values).
   Slopes steeper than a limit slide. No drag; landed speed above the 062 tolerance for the EVA (a tuning
   constant) kills the crew member.
9. **Space mode** (no contact): jetpack. Translation input in the EVA's own frame produces a thrust from a
   tuning-constant force, burning `EVA Propellant`; rotation input turns the EVA directly (rate-limited,
   no torque model). Empty propellant → no thrust. In atmosphere the jetpack is the same; aero is a point
   drag with a small constant area.
10. **On rails and in the bubble**: an EVA vessel off focus behaves as any non-primary piece — held with
    `LandedBodyFixed` when on the ground (067), rails otherwise, inside `MaintainNearbyPhysics` it is a
    sphere that collides with held pieces and other vessels (067 §C).
11. **Boarding**: when the controlled EVA is within a boarding distance (2 m `[H]`) of a part with free
    capacity on any vessel at low relative speed, the board action removes the EVA vessel and seats the
    crew member there. Reuse the dock-pair proximity search pattern (`FindDockablePairs`), not the dock merge.
12. **Flag**: on ground mode only, plant creates a new single-part non-controllable vessel of kind Flag
    at the EVA's feet, `LandedBodyFixed` from creation, with a player-editable name and planter id. It has a
    collision sphere and saves like a held piece. Flags cannot be boarded or controlled.
13. **Control switching**: introduce a *controlled vessel index* in `DemoFreePlaySession` that may differ
    from 0. Lowest-risk route: **keep `PrimaryVesselIndex = 0` as a contract and swap list positions** — a
    `World.MoveToFront(index)` that reorders the vessel list so the newly controlled vessel is index 0, then
    rebuild `_flight` as the staging block does after `DecouplerSplit`. Everything that already assumes 0
    keeps working; the cost is that indices are not stable across a switch, so any stored index (debris
    sets, docking target, harness arguments) must be remapped or cleared in one place. A switch is only
    allowed between vessels inside the physics bubble (no switching to far vessels in this plan).

### 071c — presentation and controls (Unity)

14. **Editor crew manifest**: a panel in the vessel editor listing crewed parts and their seats with a
    dropdown per seat from the available roster plus "empty"; the manifest travels with the launch
    (`EditorLaunchUI` → session) and is not saved into `.craft` files.
15. **Flight**: a crew line in the HUD/part right-click for crewed parts with an "EVA" button per occupant;
    keybinds in `InputBindings` for walk/jetpack (WASD + Shift/Ctrl, Q/E roll), board (B), plant flag (G),
    and switch to nearest vessel (`[` / `]`). All tuning constants, labelled as our own choices (docs/10 §1.6).
16. **Crew-member visual**: **no asset from the reference install may be used** (not even loaded at runtime
    as a stand-in, since the user's install is not guaranteed and the look would be the original's
    trademark). Ship a project-authored primitive figure (capsule body + sphere helmet + backpack box,
    coloured by role), built procedurally in code like plan 007's placeholder. A proper model is a future art
    task (CC-0/self-made). Flag: a pole + quad with a project-authored default texture; the original's flag
    images under `GameData/.../Flags` are not used.
17. **Camera**: on switch, the flight camera targets the new controlled vessel; for an EVA, a closer default
    distance. Reuse `SurfaceCameraFollow`'s up-vector handling, not its frame. Plan 007's Surface mode stays
    as a separate debug mode and is not removed.
18. **Harness additions** (`PeriapsisHarness`): `DescribeCrew()` (roster + seats + EVA vessels),
    `Eva(partIdOrIndex, crewIndex)`, `SetEvaInput(fwd, right, up, durationSteps)`, `Board()`,
    `PlantFlag(name)`, `SwitchTo(vesselIndex)`, and crew in `Describe()` / `DescribeImpact()`.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `../format-docs/01-config-container-format.md` (workshop) | Modify | `ROSTER`/`KERBAL`/`crew =`/EVA vessel census, 071a §1 |
| `docs/` copy of 01 | Refresh | implementer copy |
| `data/Parts/PartCrewCapacity.cs` | New | `CrewCapacity` reader |
| `sim/Crew/CrewMember.cs`, `CrewRoster.cs`, `CrewAssignment.cs`, `CrewNames.cs` | New | roster, seats, default fill, name generator |
| `sim/World/World.cs` | Modify | `WorldVessel` occupancy + kind; partition in splits; merge in dock; board/EVA/flag ops; `MoveToFront` |
| `sim/Save/GameSave.cs`, `sim/World/World.cs` (`FromFlightSave`/`ToFlightStateTree`) | Modify | roster + `crew =` persistence, version 4 |
| `sim/Physics/EvaMotion.cs` | New | ground walk + jetpack integration, pure |
| `sim/Presentation/DemoFreePlaySession.cs`, new `DemoFreePlaySession.Crew.cs` | Modify/New | launch fill, EVA/board/flag/switch, crash losses, 067 bubble inclusion |
| `unity/.../VesselEditor/EditorCrewUI.cs` | New | manifest panel |
| `unity/.../VesselEditor/EditorLaunchUI.cs` | Modify | pass manifest |
| `unity/.../Crew/CrewFigureRenderer.cs`, `FlagRenderer.cs` | New | procedural visuals |
| `unity/.../PartVesselRenderer.cs` or the vessel renderer selector | Modify | render EVA/Flag kinds |
| `unity/.../InputBindings.cs`, `DemoFreePlayHost.cs`, `FlightMessage.cs` | Modify | keys, wiring, messages |
| `unity/.../PeriapsisHarness.cs` | Modify | harness entries §18 |
| `tests/Periapsis.Sim.Tests/Crew*Tests.cs`, `EvaMotionTests.cs`, `CrewSaveTests.cs` | New | unit tests |
| `docs/plans/known-bugs.md` | Modify | record deferred limits |

## Implementation Order

1. 071a: spec census → capacity reader → roster/seats → launch fill → persistence → split/merge/loss rules →
   tests. Gate: suite green, quicksave round-trip measured in Editor.
2. 071b: `MoveToFront` + control switch (alone, tested on a decoupled stage before any EVA exists) →
   `EvaMotion` → EVA spawn → bubble/rails/held integration → boarding → flag → tests.
3. 071c: harness entries first (so everything below is measurable) → visuals → input → camera → editor
   manifest → in-Editor acceptance.

## Verification

**Unit (sim)** — assert against independent quantities:
- Capacity reader: over the catalogue, report "N of 39" parts with capacity > 0 and the sum of capacities;
  missing key → 0.
- Default fill: seats filled ≤ declared capacity for every part (sum invariant); pilot in root command part.
- Every split and `RemoveParts`: total crew aboard + lost before = after (conservation); dropped crewed part →
  its crew are lost.
- Save round-trip: roster and seats identical; version-3 save loads with no crew.
- `EvaMotion`: free fall with no input matches `PhysicsIntegrator` gravity; jetpack Δv = F/m·t until
  propellant runs out, then zero; propellant used = declared rate × time; walking speed on flat ground equals
  the constant; held at clearance = sphere radius.
- Boarding: refused when full, too far, or too fast; accepted moves one crew member and removes one vessel.
- `MoveToFront`: the switched vessel's state vector is unchanged, vessel count unchanged.

**In-Editor (PeriapsisHarness over Unity MCP)** — never handed back to the user:

| Check | Expected |
|---|---|
| Launch a crewed craft, `DescribeCrew` | seats filled, roster statuses `assigned` |
| Quicksave/quickload | identical `DescribeCrew` |
| `Eva` on the pad | EVA vessel at the pod's side, on the ground, held at its radius; gravity arrow / fall direction toward body centre (frame check known independently) |
| `SetEvaInput` forward 5 s | displacement ≈ speed × 5 s along the tangent plane, height constant |
| `Board` | EVA gone, crew back in seat, camera on the pod |
| `PlantFlag` then walk away, quicksave/load | flag still at its lat/lon |
| EVA in orbit (orbit craft), jetpack 2 s | Δv matches F/m·t, propellant reduced |
| `DropTest` crewed pod at 40 m/s | pod destroyed → its crew `lost` in `DescribeCrew` and impact line |
| Console | no errors |

**Regression:** whole sim suite; plan 067 debris checks; plan 062 drop tests; uncrewed craft unchanged.

## Risk / Trade-offs (ranked)

| # | Concern | Impact | Mitigation |
|---|---------|--------|-----------|
| 1 | No spec for `ROSTER`/`crew =`; writing persistence "from saves seen once" violates the provenance bar | High | 071a §1 census first; only keys we use need `[C]`; unknown keys preserved verbatim |
| 2 | Index-0 primary contract: switching control touches every stored vessel index | High | `MoveToFront` + one remap point; switch shipped and tested before EVA |
| 3 | Seam errors between sim EVA frame and Unity render (body-fixed vs inertial, Z-up vs Y-up — plan 007's own warning) | High | EVA state lives only in sim; Unity reads it like any vessel; gravity-direction check in the acceptance table |
| 4 | Human-scale object in the flight renderer's precision (007 §Problem 2) | Medium | the flight scene already renders parts at 1:1 near the camera; verify jitter at 1 m scale |
| 5 | Walking on terrain mesh vs sim `SurfaceQuery` height disagreement (007's convention mismatch) → floating/sinking figure | Medium | hold at `SurfaceQuery` contact radius as 065 does for craft; measure gap in Editor |
| 6 | Crash-loss rule surprises the player (debris on rails kills unseen crew) | Medium | loss shown once on HUD (067 pattern) |
| 7 | Tuning constants (mass, thrust, speeds) feel wrong | Low | constants grouped, labelled `[H]`/ours |
| 8 | Art gap: placeholder figure looks crude | Low | procedural primitive now; real model is a future art task, never from the install |

## Future Enhancements

1. Interiors (`INTERNAL`) and crew portraits.
2. Experience / traits from `EXPERIENCE_TRAIT`.
3. EVA parachute, ladders, grabbing, EVA construction.
4. Switching to vessels outside the physics bubble (tracking view).
5. Custom flag images chosen by the player from a user folder.

---

## Outcome — 071a crew model (2026-10-04)

Suites: sim **1457/1457** (1421 before), data **658/658**. Editor compiles clean; plugins synced.

**Spec (Activity A).** `format-docs/01` §12.4.1 (and `docs/01`), tool `docs/analysis-tools/savecrewcensus.py`, over the
**75** reference saves: `ROSTER` under `GAME` 75/75; **2,069** `KERBAL` entries with per-key presence (10 keys
on all, the rest optional), enum values for `gender`/`type`/`trait`/`state`/`suit`; `crew =` occupancy on 51
of 13,185 PARTs (1–4 per part); falsification tests: every `crew =` name resolves to a roster name **87/87**;
for `type = Crew`, aboard ⇒ `Assigned` **85/85**, `Available` ⇒ never aboard **412/412**, `Assigned` ⇒ aboard
**85/87**; EVA vessels are one PART (`kerbalEVA`/`kerbalEVAfemale`, n = 2) whose `crew =` names the person,
state `Assigned` (2/2); flags are one PART `flag` (98/98). The 1,359 `Unowned` entries are carried, not
interpreted. `00-project-plan.md` updated.

**Built.** `data/Parts/PartCrewCapacity` (`CrewCapacity`, missing → 0); `sim/Crew/` — `CrewMember` (name is the
identity, role, status Available/Assigned/Eva/Lost/Missing, save `type` kept, every uninterpreted pair and
child node preserved in order), `CrewRoster` (+ default roster of 8 from our own syllable tables), `CrewNames`,
`CrewRosterConfig` (read/write `ROSTER`/`KERBAL`; numerals `0`/`1` read as Available/Assigned), `CrewAssignment`
(default fill: pilots first, root part first; manifest apply). `WorldVessel.Crew` (part id → names in seat
order) and `Kind` (Craft/Eva/Flag); `World.Roster`, `SetCrew`, `LoseAllCrew`, `LastLostCrew`; every split
(`DecouplerSplit`, `RemoveParts`, `Decouple`, `Undock`, `TailSplit`) partitions crew by part ownership,
`TryDock` merges, `RemoveParts` loses the occupants of destroyed parts. Saves: `crew =` per PART, `type =
EVA|Flag` per VESSEL, a top-level `ROSTER` node (this file has no `GAME` wrapper; the reader also accepts
`GAME/ROSTER`); `GameSave.CurrentFormatVersion` = 4, a save without `ROSTER` loads the default roster with
nobody aboard. Session: seats filled at launch; on a launch from a game, the game's persistent roster is used
and anyone it shows aboard a vessel not in this flight is released; any total loss (`IsCrashed`), part loss
(impact or overheat) and debris destroyed by the ground loses the people aboard (`LastCrewLoss`, HUD line
"Crew lost: …"). Harness: `DescribeCrew`; crew-loss line in `DescribeImpact`.

**Delegation review.** The assignment agent's `DefaultFill` overwrote the root part's seats after seating the
pilot, and two of its writer tests read `state` from the `ROSTER` node instead of the entry; both fixed.

**Editor gate.**

| Check | Result |
|---|---|
| Launch a crewed craft (stock Kerbal X, 3-seat pod) | 3/3 seats, three pilots `Assigned`, five `Available` |
| Quicksave / quickload | `DescribeCrew` identical; `quicksave.sfs` carries three `crew =` lines and the `ROSTER` node |
| Next launch from the same game (pod + shield) | the two crew the save had aboard the previous craft are released; one pilot seated |
| Drop the crewed pod at 40.8 m/s | pod and shield destroyed; occupant `Lost`; impact report "crew lost: …" |

## Outcome — 071b EVA physics (2026-10-04)

Suites: sim **1470/1470**. Plugins synced; Editor compiles clean.

**Built.** `World.MoveToFront(index, out remap)`; session `SwitchControlTo` (bubble only, flags refused): the
outgoing primary is committed and either held where it stood (`LandedBodyFixed`) or handed to the bubble
(`_unpacked`); every per-index reference is remapped in one place (`RemapVesselIndices`), per-primary caches
reset, the launch site's pad deck kept. `EvaMotion` (pure): ground mode in the body-fixed frame (held at the
0.35 m radius above the surface point, tangent-plane walk at 2 m/s, turn 2 rad/s, slide above 45 deg, death
landing above 12 m/s) and free flight in the inertial frame (exact two-body gravity, 400 N jetpack along the
person's axes burning `EVA Propellant` at 0.02 units/s per axis, 5 units carried, point drag) — all [H] except
the propellant density [C]. `GoEva`: out of the seat (roster `Eva`), a one-part `kerbalEVA` vessel beside the
part's collision sphere, away from the vessel axis, with the vessel's velocity; control moves to it. `StepEva`
in `Step` for an EVA primary (ground probe = the craft's `ContactProbe`: terrain + pad deck). `Board`: the
nearest part with a free seat within 2 m of its sphere and under 2.5 m/s relative (a part without a sphere is
1 m at its origin); seats the person, switches control, removes their vessel. `PlantFlag`: a one-part `flag`
vessel held one step ahead of the person, `FlagPlanter` saved (`PERIAPSIS_FLAG_PLANTER`). The renderer never
loads the install's model for `kerbalEVA*` or `flag` parts (plan §16; placeholder until 071c).

**Tests.** `EvaMotionTests` (7): free fall = ½gt² within 1 %; jetpack Δv = F/m·t within 0.5 % and propellant =
rate × t; thrust stops when empty; thrust along the person's own axes; walk = speed × time at constant height;
turn rate about the normal; slide downhill. `EvaSessionTests` (6): `MoveToFront` keeps every state vector and
the count; launch crew; EVA → ground at 0.35 m → board back (roster Eva → Assigned, vessel count 2 → 1); walk
10 m in 5 s at constant height, boarding refused far away; flag held, not controllable, survives a save (with
the EVA vessel's crew); switch to the held pod and back.

**Editor gate (stock pad, test capsule).** EVA out: on the ground, clearance **0.350 m** above the deck, gravity
vs local up **180.00 deg**; board next to the pod: ok, crew back in the seat; out again and walk 5 s: **10.000 m
at 2.000 m/s, 0.000 m** along up; board from there: refused ("no part with a free seat in reach"). A reading
trap recorded: the session's pad "contact radius" includes the craft's aft clearance (0.547 m for the capsule),
so measured against it the person read 0.197 m "below contact" while standing correctly on the deck;
`DescribeEva` now reports clearance above the surface actually under them.

## Outcome — 071c presentation and controls (2026-10-04)

Suites: sim **1470/1470**, data **658/658** (input catalogue 72 → 76 actions). Editor compiles clean; console
clean through every run below.

**Built.** Harness: `DescribeCrew`, `Eva`, `SetEvaInput`, `MeasureEva` (walk/jetpack with gravity's share
removed), `DescribeEva`, `Board`, `PlantFlag`, `SwitchTo`; crew in `Describe` and `DescribeImpact`. Visuals:
`CrewFigures` builds a primitive person (capsule body, helmet, visor, backpack; suit colour by role) and a
pole-and-cloth flag in our own colours; the vessel renderer uses them for `kerbalEVA*`/`flag` parts and never
loads the install's models for them. Input: new `crew` context — **O** go outside (first occupant), **B** board,
**U** plant flag, **P** take control of the camera-focused vessel (`[`/`]` already cycle focus). While a person
outside is controlled the host builds their input from the keys (ground: W/S walk, A/D turn; jetpack: W/S,
A/D, Shift/Ctrl, Q/E roll, I/K pitch, J/L turn). Camera refocuses on the controlled vessel on any switch, 6 m
for a person, 25 m back on a craft. `CrewPanel`: occupants with an EVA button each; outside, the key hints.
`FlightMessage` lines for going out, boarding, flags and crew lost. Editor: `EditorCrewUI` ("Crew" button)
cycles each seat through the game's crew / empty / default, handed to the launch by part index (the craft
file's part order) and converted to part ids by the host.

**Deviations.** Flag key **U**, not G (G already toggles plan 007's surface mode); switching uses focus
(`[`/`]`) + **P** instead of `[`/`]` themselves (they are camera focus keys). No part right-click menu exists in
flight, so the EVA buttons live in `CrewPanel`. On load the person outside is restored as `Eva` (the save writes
the stock `Assigned`).

**Editor acceptance (stock pad; test capsule = pod + shield + chute; plus orbit).**

| Check | Result |
|---|---|
| Launch crewed craft, `DescribeCrew` | seat filled, `Assigned` (071a gate: 3/3 on a 3-seat pod) |
| Quicksave/quickload | crew identical (071a); after an EVA + flag: flag at **7.009 m** and pod at **6.245 m** from the person before and after; person restored outside |
| `Eva` on the pad | on the ground, clearance **0.350 m**, gravity vs local up **180.00 deg**; figure upright (helmet above its root at **0.0 deg** from local up) |
| Walk forward | **10.000 m in 5 s** and **8.000 m in 4 s** (2.000 m/s), 0.000 m along up |
| `Board` | next to the pod: back in the seat, `Assigned`, one vessel fewer; 10 m away: refused |
| `PlantFlag`, walk away, save/load | flag held, not controllable, planter saved, position identical after load |
| Jetpack 2 s in a 100 km orbit | away from the pod: Δv without gravity **6.975 / 6.987 m/s** vs F/m·t **6.98 m/s**; propellant −0.04 units (0.02/s); thrusting into the pod first shares momentum with it (2.04 m/s, pod pushed off) |
| Drop crewed pod at 40.8 m/s | pod destroyed, occupant `Lost`, impact report names them (071a) |
| Editor manifest | `CrewManifestByPartIndex {0: engineer}` → the engineer, not the default pilot, is seated |
| Console | no errors |

Not done in-Editor: a screenshot of the figure (the MCP camera capture failed to render in this scene); the
figure was checked numerically instead.
