# 077-flight-tool-rail.md — One tool rail for the flight scene's planning and status tools

**Status:** DRAFT (2026-10-07), written during plan 076's planning; to be investigated and approved on its own
branch after 076. Depends on 076 (EC data for the Resources tool) and 073 (UI kit, windows).

## Goal

The flight scene's tools live in one place the player can open, close and combine. A slim rail of labelled
buttons on the right edge opens one tool panel beside it; the same button, Esc or × closes it, and a tool can be
popped out to a free window so several stay open. The buttons carry live badges (power level, time to the next
transfer window or burn, distance to a docking target), so the player often does not need to open anything.

## Problem

Flight tools are scattered and always on, each placed by hand in `unity/Assets/Periapsis/Scripts/FlightHud.cs`:
the Hohmann transfer panel (`BuildHohmannPanel`, fixed on the right), three loose docking buttons ("orbit pair",
"place target", "dock") over the instrument panel, the manoeuvre Δv gizmo (`ManoeuvreDeltaVPanel.cs`) and node
interaction, the crew panel bottom-left (`Crew/CrewPanel.cs`), and from plan 076 a minimal EC readout beside the
fuel bar. There is no resource overview at all: no per-stage or whole-vessel amounts. The original game has a
column of tab-like buttons, one of which lists whole-vessel resource amounts ignoring staging, and the transfer
planner lives there too; its manoeuvre planner, as this project has it, does not exist in the original.

## Solution (to be detailed after investigation)

- **Rail:** vertical strip of icon + short label buttons on the right edge, between the transfer area and the
  instruments. One docked tool open at a time; clicking another switches; same button / Esc / × closes. Built in
  the UI kit as a reusable component (`Ui/`), so other scenes can host one.
- **Pop out:** a pin on a docked panel turns it into a `UiWindow` (pinnable, draggable, same as part windows);
  its rail button stays lit. Several tools can then be open together.
- **Badges:** each tool supplies a small live badge for its button: Resources — mini EC bar, amber/red when
  power or current-stage fuel is low; Transfer — time to the next window; Manoeuvre — time to the next node's
  burn start; Docking — distance to target when set.
- **Resources tool (new):** amounts per resource with a **this stage / whole vessel** toggle (an improvement on
  the original's whole-vessel-only list); EC rows with net rate and time to empty/full; absorbs plan 076's
  minimal HUD readout.
- **Moved tools:** Transfer (existing planner), Manoeuvre (node list, add/delete, the Δv gizmo controls),
  Docking (the three buttons), **Crew** (owner, 2026-10-07: joins the rail). The crew tool's panel is laid out
  so each crew member has a portrait slot, which the live crew camera (Future 1) fills later.
- **Keyboard shortcuts** per tool, shown in tooltips; the open tool is remembered across flight scene loads.
- **Style lives in the kit** (memory): rail, badges and panels from `UiKit`/`UiTheme`; tool panels can use
  `PartWindowView`-style models where it fits.

## Open questions for the plan review

1. Shortcut keys (must not clash with flight controls in `InputBindings`).
2. Whether the rail also appears in map view (transfer and manoeuvre are used there most).

## Future Enhancements

1. **Live crew cameras** (owner, 2026-10-07): each crew member's portrait slot shows a live render of them in
   the cabin, with animated reactions to what the craft is doing (g-load, spin, staging, landing). Needs crew
   models, an IVA/cabin scene and an animation/reaction layer; its own plan.

## File Changes Summary, Implementation Order, Verification

To be written after Stage 1 investigation on the plan's own branch.
