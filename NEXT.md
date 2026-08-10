# NEXT — implementer brief (clean-room)

**Audience:** implementer working **only** in this `Periapsis` git repository.  
**Orchestrator:** separate session.  
**Previous brief:** Headless FLIGHTSTATE save/load — **accepted** (`STATUS.md`; 94 data + 222 sim green).

**Unity:** still deferred.

---

## Hard constraints

1. Work **only** inside this repository. Do not browse parent directories.
2. Use only existing projects, `docs/`, `content/`, this file, `README.md`, `STATUS.md`.
3. No decompiled / reconstructed game sources.
4. No hardcoded install paths. Do not write under a game install.
5. Naming: `docs/06-terminology.md`, `docs/CONTRIBUTING.md`.
6. Demo content stays **synthetic** (not stock).
7. Keep **all existing tests green**.
8. Prefer small commits. No Unity.

---

## Gaps this brief targets

| Gap | Deliverable |
|---|---|
| Dock without undock on CLI | Headless `--try-undock` (bookkeeping split) |
| SOI changes invisible on CLI | Print when primary dominant body id changes |
| Multi-body demo unused | Smoke path that can cross into moon SOI (or unit-level SOI step) |

Not this brief: stock µ, automated moon transfer design, Unity, soft-dock physics, full career save, `forbidsMod` (stretch only).

---

## Already done (reuse)

| Area | Location |
|---|---|
| `World.Undock` | mass fraction + separation |
| `World.TryDock` / Headless `--try-dock` | multi-vessel |
| SOI select + re-elementise on rails step | `RailsPropagator` / vessel step |
| Demo bodies 1–3 (root, planet, moon) | `content/demo-bodies.cfg` |
| Save/load partial FLIGHTSTATE | `--save` / `--load` |

---

## Primary task A — `--try-undock` **[required]**

Close the dock loop on the CLI.

```text
dotnet run --project tools/Headless -- --steps 5 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000 --try-undock --undock-at 3
```

| Flag | Meaning |
|---|---|
| `--try-undock` | Enable undock attempt(s). |
| `--undock-at <UT>` | When UT ≥ this (once), call `World.Undock` on the primary (index 0). Default: **0** = first opportunity after create / after dock. |
| `--undock-fraction <0..1>` | Mass fraction for the new vessel (use existing API default if any; document). |
| `--undock-sep <m>` | Separation distance (document default, e.g. 10). |

Rules:

1. Undock is **bookkeeping** (existing `World.Undock`) — not physics separation burn.  
2. If only one vessel when undock fires → clear stderr warning or error once; do not throw uncaught. Prefer **non-zero exit only if flag required success**; otherwise warn `undock: skipped (single vessel)`.  
3. Typical path: dock first (2→1 vessels) then undock (1→2). Order in the step loop: document whether dock is tried before undock each step. Suggested: **dock check, then undock-at check**, so same UT can dock then undock only if you stagger UTs — simpler: undock-at after dock success on a later UT.  
4. stderr once on success: `undock: ok newIndex=… vessels=N`.  
5. Works with `--save` at end (two vessels after undock).

**Tests:**

1. Start 1 vessel equivalent after dock, then undock → vessel count 2.  
2. `--try-undock` with never-docked single vessel → no crash; skip/warn path covered.  
3. Existing dock tests still pass.

---

## Primary task B — SOI / body-id change report **[required]**

On rails steps, track primary vessel **dominant body id**. When it changes:

```text
soi: UT=… body=2 -> body=3
```

(stderr once per transition).

Also include `body=` on sample lines (primary) always or when multi-body catalogue loaded — minimum is **transition line**.

**Tests:**

1. Unit/session: construct or load a vessel state that, after propagation with demo bodies, changes dominant body **or** call the SOI re-select path with a position inside body-3 SOI and assert id 3.  
2. If a full Headless moon-intercept is hard without a tuned burn, a **sim-level** test that Headless wiring would use is enough for the transition printer helper; still wire the printer into Headless step loop.  
3. No false transition on ordinary circular LEO steps (body stays 2).

Optional Headless smoke (stretch-level): impulsive or high alt near moon — not required if unit test proves the reporter.

---

## Primary task C — docs **[required]**

1. README: dock then undock example; note SOI transition line.  
2. `content/README.md`: undock flags + defaults.  
3. Clarify undock is not a decoupler impulse.

---

## Acceptance

```powershell
cd Periapsis
dotnet test Periapsis.sln
dotnet run --project tools/Headless -- --steps 8 --dt 1 --alt 200000 --target-alt 200000 --target-phase-deg 0 --try-dock --dock-distance 1000 --try-undock --undock-at 4 --save out/after-undock.cfg
dotnet run --project tools/Headless -- --steps 20 --dt 1 --alt 200000
# no soi: spam on circular LEO
```

---

## Stretch (at most one)

**A.** `forbidsMod` on `@PATCH` (inverse of `needsMod`).  
**B.** Headless scenario that enters body-3 SOI via a committed fixture save (hand-built partial FLIGHTSTATE).  
**C.** `--undock` without dock: split primary inventory if wet tanks allow (already API) from single craft.

---

## Out of scope

- Soft-dock / collision  
- Automated transfer to moon  
- Unity  
- Stock body µ  
- Full `.sfs` career  

---

## When finished

Update **`STATUS.md`**. Stop for a new `NEXT.md`.

---

## Human hand-off

```text
Working directory: Periapsis repo root
Instruction: Follow NEXT.md only.
git log -1 --oneline
```
