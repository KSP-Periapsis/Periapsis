# 043-flight-test-harness.md — Launch a named craft at a named site, and read the state back

## Goal

Get from "nothing running" to "this craft, on this pad, and here is what the sim thinks is holding
it up" in one call. Reproducing a flight situation by hand — boot, menu, assembly building, pick,
launch — is slow enough that it discourages measuring, and measuring is the only thing that has
reliably found defects in this project.

---

## Problem

Three consecutive fixes in `042b` were made against bad readings, and every one was a tooling
failure rather than a reasoning failure:

1. A stopping distance derived from mesh bounds along `vessel.position.normalized` — the vessel sits
   at the floating origin, so that vector is noise. Wrong "up", wrong conclusion.
2. A spawn-clearance constant raised on the theory that the craft starts embedded because the spawn
   is too low. The craft is *landed* at spawn, so the surface hold re-pins it every frame and the
   spawn height is discarded. The change did nothing and was reverted.
3. Two measurements taken while `DemoFreePlaySession` was **null** — nothing had stepped, so the
   numbers described the raw spawn placement, not the behaviour under test. This went unnoticed for
   two rounds.

All three are the same shape: the state was hard to read, so it was inferred. The fix is not more
care, it is a readout.

There is a second, mechanical cost. The Unity MCP command sandbox references
`Periapsis.UnityIntegration` but **not** `Periapsis.Sim`, and bans `System.Reflection.BindingFlags`.
So sim-side values — `AftClearance`, `IsLanded`, the contact radius, the resting surface — are not
reachable from an ad-hoc script at all. Every diagnosis so far has worked around that by measuring
Unity geometry and guessing at the sim state behind it.

---

## Solution

Two small types in `Periapsis.UnityIntegration`, which *can* see `Periapsis.Sim` and which any
caller — the editor console, a tools menu, an automation client — can reach.

### Decision 1 — reuse the real launch path, do not reimplement it

`PeriapsisHarness.Launch` calls exactly what the assembly building's launch button calls:
`EditorLaunchHandoff.RequestLaunch(path, site)` followed by a load of the world scene
(`EditorLaunchUI.cs:143`). A harness that placed craft its own way would exercise its own code path
instead of the game's, which is worse than no harness — it would report success on a route no player
ever takes.

### Decision 2 — the readout is the valuable half

`PeriapsisHarness.Describe()` returns one text block: session present or not, UT, landed/crashed,
`AftClearance`, contact radius, resting-surface radius, vessel radius, collision sphere count,
facility-collision readiness — and then the geometry, measured **along the space centre's true local
up** rather than Unity's +Y or a normalized vessel position.

It is safe to call in any state and says what is missing rather than throwing. In particular it says
`session: NULL — nothing is stepping yet`, which is precisely the condition that went unnoticed
twice.

### Decision 3 — a command line for built players, not for the editor

`-craft <path> [-site pad|runway]` skips the menu and goes straight to that flight. It is a front
door onto the harness, not a second implementation.

**It does not help in the Unity Editor**, and the plan says so plainly rather than implying
otherwise: `System.Environment.GetCommandLineArgs()` returns the *Editor's* arguments, which have
nothing to do with entering play mode. Inside the editor, call `PeriapsisHarness.Launch` directly.
The argument is for running a built player against a specific craft repeatedly.

It is consumed once per process, so a scene reload cannot relaunch and trap the player in a loop
they cannot leave by returning to the menu.

### Not debug-only

An earlier draft proposed stripping this from release builds on the grounds that a "spawn any craft
anywhere" entry point is a gameplay surface. That was a threat model borrowed from multiplayer and
it does not apply: this is a single-player game, and there is nothing to protect against. The
tooling ships.

---

## File Changes Summary

| File | Change | Rationale |
|---|---|---|
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | New | `Launch`, `IsFlightReady`, `Describe`. |
| `unity/Assets/Periapsis/Scripts/BootArguments.cs` | New | `-craft` / `-site` parsing, deferring to the harness. |
| `unity/Assets/Periapsis/Scripts/LoadingSceneManager.cs` | Modify | Check the command line at the end of loading, before the menu — content roots and caches are only ready then. |

---

## Verification

- [x] Both types compile into `Assembly-CSharp` and are reachable from the MCP command sandbox.
- [x] `Describe()` in a non-world scene reports "No DemoFreePlayHost" rather than throwing.
- [ ] `Launch("…/demo.craft", "runway")` from a running editor session reaches the runway with the
      craft loaded, and `Describe()` then reports a live session.
- [ ] `Describe()` on the pad reports `restingOnPad: True` and a contact radius equal to the pad deck.
- [ ] A built player with `-craft <path> -site runway` enters that flight directly.
- [ ] A bad `-craft` path logs the reason and falls through to the normal menu, rather than hanging
      on a scene that never loads.

The unchecked rows need a full editor run and are not claimed.

---

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---|---|---|
| The harness drifts from the real launch path as launching changes. | Medium | It calls `RequestLaunch` directly; there is no second implementation to drift. If that signature changes, this fails to compile rather than silently diverging. |
| `Describe()`'s geometry half depends on the facility collision layer being configured. | Low | Reports "collision layer not configured" instead of returning a misleading zero. |
| `-craft` consumed once per process could still surprise someone who expects it on every scene load. | Low | Documented on the field; the alternative (relaunching on every load) is an unescapable loop. |

---

## Note on the tooling this exposed

`Unity_ReadConsole` filtered to errors returned **zero entries** while
`LoadingSceneManager.cs` had a hard compile error (`CS1622`, a bare `return` in a coroutine,
introduced by this plan). The error was only visible in `Editor.log`. Anything checking whether a
Unity change compiled should read `Editor.log`, or verify the type is actually present in a loaded
assembly, rather than trusting an empty console.

---

## Future Enhancements

1. **Spawn at an arbitrary lat/lon/altitude**, not just the two launch sites — useful for testing
   landings and facility contact away from the space centre.
2. **A settle helper** that runs N steps after launch and returns `Describe()`, so a caller cannot
   accidentally measure a pre-session state.
3. **Fold `Describe()` into the in-game debug overlay**, so the same numbers are visible while
   flying rather than only on request.
