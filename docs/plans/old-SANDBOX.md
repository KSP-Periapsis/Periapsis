# Sandbox mode — finish plan (pre-Unity)

> **Status: complete (F1–F5), historical.** Kept for the record. Superseded on one point: the
> "without requiring a stock install" goal below no longer holds — the install is a hard runtime
> requirement (`AGENTS.md` → Hard rules). Synthetic `content/` survives for tests and fixtures.

## What “sandbox” means here

**Free flight only.** No missions, no scenario scripts, no contracts, no science points, no career progress, no tech tree.

The player (or Headless operator) chooses craft, place, and actions freely. The engine must support that loop on **synthetic demo content** without requiring a stock install.

This is **not** a mission/scenario pack. Do not add `SANDBOX_SCENARIO` files, mission nodes, or checklist “levels.”

---

## Definition of done (sandbox free-play)

A free-play session can:

1. Start from **surface/pad** or orbit without a mission wrapper.  
2. Fly with rails and/or physics (burn, coast, handoff) under operator control.  
3. Stage / drop mass; optionally split a **new free vessel** (debris/stage) without “mission undock.”  
4. Navigate multi-body SOI (planet ↔ moon) as free flight, not a scripted scenario.  
5. Dock / undock other free vessels when the operator chooses.  
6. Save / load partial flight state (still not career).  
7. See a plain **session status** line (UT, body, orbit, mass, vessel count) — telemetry, not objectives.

**Explicitly out of sandbox scope (and out of this finish list):**

| Out | Why |
|---|---|
| Missions / contracts / scenarios | Not sandbox |
| Science / research / progression | Not sandbox |
| Career currency / reputation | Not sandbox |
| Stock body µ extract | Stock fidelity later |
| Full flowMode graph | Stock craft later |
| Joint multibody flex | Later structural work |
| Unity / shaders | Presentation later |
| Residual `.mu` | Allowlist OK |

---

## Remaining free-play list (order)

| # | Item | Why free-play | Status |
|---|---|---|---|
| F1 | **Surface / pad spawn** | Free-play must start on the ground, not only circular orbit | **done** |
| F2 | **Rails time warp** | Operator control for long coasts | **done** |
| F3 | **Decouple → new vessel** (no prior dock) | Free staging/debris, not mission undock | **done** |
| F4 | **Multi-body free flight** (moon SOI reachable via flags/burns) | Free navigation proof | **done** |
| F5 | **Session status block** (telemetry only, no objectives) | Readable free-play output | **done** |
| — | Stock µ, full flow, joints, Unity presentation, career, science, missions | After free-play sandbox | **after** → see `docs/plans/old-UNITY.md` |

**Sandbox free-play complete (F1–F5).**

**Next track:** Unity integration & content root — **`docs/plans/old-UNITY.md`** (read install in place; no wholesale copy).

Definition of done check:

1. Surface/pad or orbit spawn — F1 + default orbit.  
2. Rails/physics free-play under operator flags — existing Headless.  
3. Stage / decouple free vessel — F3 + staging.  
4. Multi-body SOI free flight — F4.  
5. Dock / undock free vessels — existing.  
6. Partial flight save/load — existing.  
7. Session status telemetry — F5 (`FormatStatusBlock`, no objectives).

---

## Already in place (free-play building blocks)

Demo bodies/parts/craft/resources, wet inventory, thruster MODULE, flowMode subset, staging bookkeeping, dual-mode flight, atmo/drag/thermal CLI, impulsive Δv, Hohmann, multi-vessel dock/undock, SOI body-change print, FLIGHTSTATE save/load, patch needs/forbids, mesh extract, Validate, surface spawn, rails warp, decouple, multi-body layout, session status.

**Tests:** run `dotnet test Periapsis.sln`.

Headless is a free-play **tool** (flags only). No mission content.

---

## How we work

- One `NEXT.md` at a time; **no stretch sections**.  
- No mission/scenario/career/science features in briefs.  
- Demo content stays **synthetic** (not stock).  
- Update this file’s status column when a row completes.
