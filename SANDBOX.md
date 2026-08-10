# Sandbox mode — finish plan (pre-Unity)

**Goal.** A complete **sandbox** loop on synthetic demo content: pick a scenario, fly with Headless (rails/physics), save/load, no career, no stock install required.

**Unity / stock catalogue / full joints:** after sandbox is closed.

---

## Definition of done (sandbox)

A player (or CI) can:

1. Run named scenarios from committed `content/` without an install path.  
2. Spawn on surface or in orbit; burn, stage, coast, hand off rails ↔ physics.  
3. Change SOI (planet ↔ moon) on a documented path.  
4. Dock / undock; save / load partial FLIGHTSTATE.  
5. See clear session summary (UT, body, orbit, mass, vessels).  
6. All of the above covered by automated tests (denominators, not anecdotes).

Not required for sandbox-done: stock µ, stock aero curves, full flowMode graph, joint flex, shaders, career `.sfs`, residual `.mu`.

---

## Remaining list (sandbox-first order)

| # | Item | Why sandbox | Status |
|---|---|---|---|
| S1 | **Scenario pack + `--scenario`** | One entry point; no flag soup for demos | **next** |
| S2 | **Surface / pad spawn** | Sandbox starts on ground, not only circular orbit | pending |
| S3 | **Time warp (rails)** | Useful sandbox control; long coasts | pending |
| S4 | **Stage → new vessel** (decouple without prior dock) | Real staging fantasy without joint sim | pending |
| S5 | **Moon SOI scenario** | Multi-body sandbox proof | pending |
| S6 | **Session summary + scenario checklist** | “Sandbox mode” feels finished | pending |
| — | Stock body µ extract | Stock fidelity, not sandbox | **after** |
| — | Full flowMode / crossfeed | Stock craft fidelity | **after** |
| — | Joint multibody | Structural sandbox later | **after** |
| — | Shaders / Unity host | Presentation | **after** |
| — | Residual `.mu` | Allowlist OK | **after** |
| — | Career / contracts | Not sandbox | **after** |

---

## Already in place (do not rebuild)

Demo bodies/parts/craft/resources, wet inventory, thruster MODULE, flowMode subset, staging bookkeeping, dual-mode flight, atmo/drag/thermal CLI, impulsive Δv, Hohmann, multi-vessel dock/undock, SOI print, FLIGHTSTATE save/load, patch needs/forbids, mesh extract, Validate.

**Tests:** 98 data + 231 sim = 329 (as of forbidsMod/thermal accept).

---

## How we work

- One `NEXT.md` at a time; **no stretch sections**.  
- Sandbox content stays **synthetic** (not stock).  
- Update this file’s status column when a row completes.
