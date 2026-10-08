# 077-flight-tool-rail.md — One tool rail for the flight scene's planning and status tools

**Status:** DONE (2026-10-08). The rail, five tools, resource summary and map-view support shipped, plus the review fixes listed under Outcome. Deferred: docking-from-the-tool check (blocked by the "Orbit pair" bug) and a full `UiAudit` pass. Depends on 073 (UI kit, `UiWindow`, `UiLayers`, `UiInput`) and 076 (EC pool
and rates). Companion task doc: `077-flight-tool-rail-task.md`.

## Goal

The flight scene's tools live in one place the player can open, close and combine, in flight and in map view.
A slim rail of labelled buttons on the right edge opens one tool panel beside it; the same button or × closes
it, and a tool can be popped out to a free window so several stay open. The buttons carry live badges (power
level, time to the next burn, distance to a docking target), so the player often does not need to open
anything. The player can, for the first time, see how much of every resource the craft carries and how long
its power lasts.

## Problem

Flight tools are scattered, always on and placed by hand in `unity/Assets/Periapsis/Scripts/FlightHud.cs`
(1,447 lines):

| Tool | Today | Issue |
|---|---|---|
| Transfer planner | `BuildHohmannPanel`, a fixed 240 px panel anchored bottom-right at y = 510; target dropdown, plan button, result text ("wait … Dv …") | Always on screen; most of `FlightHud`'s bulk |
| Docking | Three loose buttons "orbit pair", "place target", "dock" (`FlightHud.cs:421–423`) over the instrument panel | Debug-looking, always on, no feedback beyond a failure reason |
| Manoeuvre | `ManoeuvreDeltaVPanel.cs` (Δv gizmo, left centre, 315×408) with prev/next/delete in its header; nodes owned by the session's `ManoeuvrePlan` | No overview of the nodes or when they burn |
| Crew | `Crew/CrewPanel.cs`, docked bottom-left (`UiLayers.HudPanels`) | Always on |
| Resources | Nothing. The stage fuel bar shows one fraction; plan 076 deferred its EC readout | No resource or power overview at all |

Map view is a camera mode (`SolarSystemCamera.IsMapView`), not a scene: the flight HUD canvas stays up in map
view, so all of the above already shows there. That keeps the rail cheap to show in map view; it also means
the rail must not hide or move when the camera switches.

Side finding: the HUD's "current-stage" fuel bar (`DemoFreePlaySession`, snapshot build around line 1617) sums
the active engines' propellants over **every** tank, not the current stage's. The Resources tool must not copy
that. Recorded in known-bugs as part of this plan; not fixed here.

## Solution

### Decisions (owner, 2026-10-07, plus ours)

1. **No keyboard shortcuts for now.** Tools open from the rail only (owner).
2. **The rail shows in flight and in map view**, and the open tool carries across the switch (owner).
3. **Escape does not close tools** (ours, following plan 073 decision 4: Escape opens and closes the pause menu
   only). The rail button and × close a tool. This supersedes the draft's "Esc closes".
4. **One docked tool at a time; any number popped out.** Opening a tool that is popped out brings its window to
   the front instead of docking a second copy.
5. **The open docked tool is remembered** across flight scene loads and game restarts, in the settings file
   (`GameSettingsFile`, a new small `Ui` section). Popped-out windows are not remembered (our choice: keeps the
   schema to one field; easy to extend).
6. **"This stage" for resources** means the tanks dropped next: the highest tank `Stage` (istg) still aboard,
   which is the same rule plan 076 uses for EC draw order (docs/01: higher istg activates and drops sooner). `[H]`

### The rail (UI kit, Block A)

A reusable `UiToolRail` component in `Ui/` hosts an ordered list of tools. Each tool supplies an id, a short
label, an icon glyph (text glyph from the kit's font, no new textures), a content builder, a periodic refresh,
and optionally a badge.
- **Rail:** a vertical strip of buttons on the right edge, vertically centred, on `UiLayers.HudPanels`. Each
  button shows glyph and label, its badge underneath, and is lit while its tool is open (docked or popped out).
- **Docked panel:** opens to the left of the rail with the part-window look (title bar with title, a pin to pop
  out, and ×). Clicking another button switches tools; clicking the open tool's button, or ×, closes it.
- **Pop out:** the pin turns the docked panel into a `UiWindow` (pinned, draggable, managed by `UiWindows`); the
  rail button stays lit; the rail's docked slot becomes free. Closing the window un-lights the button.
- **Refresh:** open tools refresh at 5 Hz, like part windows; badges refresh at 2 Hz whether or not their tool
  is open. Neither rebuilds layout on refresh, only updates values.
- **Clicks:** the rail and panels count as UI for `UiInput.PointerOverUi`, so clicking them never reaches the
  world or the manoeuvre gizmo.
- **Style lives in the kit** (memory): `UiKit`/`UiTheme` only, so the audit (`PeriapsisHarness.UiAudit`) stays
  clean.

The flight HUD owns one rail instance and registers five tools in this order: Resources, Manoeuvre, Transfer,
Docking, Crew.

### Resource summary (sim, Block B)

A small pure helper in `sim/Presentation/` builds what the Resources tool shows, so it is testable without
Unity:
- per resource, amount and capacity for the **whole vessel** and for **this stage** (decision 6), skipping
  resources with zero capacity; mass per resource where a density is known;
- for electric charge, the net rate from the session's last generation and draw rates (plan 076), and the time
  to empty (net < 0) or to full (net > 0), or "steady";
- a low-level flag per row at public `[H]` thresholds (default: below 20 % amber, below 5 % red).

The session exposes it as one read-only snapshot, computed on demand (not every physics step).

### The tools (Block C)

- **Resources (new).** A *This stage / Whole vessel* toggle (an improvement on the original's whole-vessel-only
  list), one row per resource with a kit `Bar`, amount/capacity and mass; EC rows add net rate and time to
  empty/full. **Badge:** a mini EC bar; amber or red when EC, or the current stage's main propellant, is low.
  This is the EC display plan 076 deferred.
- **Manoeuvre.** Lists the plan's nodes in order with time to burn start, Δv and burn duration; selecting a row
  selects that node (the same selection the gizmo uses); a delete per row. The Δv gizmo stays where it is,
  because it is a direct-manipulation control; its header keeps prev/next/delete so it works without the tool.
  **Badge:** time to the next node's burn start, when there is one.
- **Transfer.** The existing Hohmann planner moved out of `FlightHud` into its own tool class, unchanged in
  behaviour: target list, plan, result. **Badge:** time until the planned departure, counting down, once a
  transfer is planned.
- **Docking.** The three buttons ("orbit pair", "place target", "dock") plus the target's name and distance and
  the last failure reason. They leave the instrument panel. **Badge:** distance to the target when one is set.
- **Crew.** The `CrewPanel` content (rows with name, role, EVA) moved into a tool, each row with an empty
  portrait slot for the future crew camera. The old always-on bottom-left panel goes away. **Badge:** crew
  count, or the name of the person out on EVA.

### Map view (Block D)

Nothing hides the rail on the map toggle: the rail lives on the flight HUD canvas, which already stays up. The
docked tool stays open across the switch. Check in map view that the rail and the docked panel do not overlap
map labels or the manoeuvre gizmo's screen area; if they do, the rail's vertical position is a public `[H]`
offset.

## File Changes Summary

| File | Change | Rationale |
|------|--------|-----------|
| `unity/Assets/Periapsis/Scripts/Ui/UiToolRail.cs` | New | Rail, docked slot, pop-out, badges, refresh |
| `unity/Assets/Periapsis/Scripts/Ui/UiTheme.cs` (+ `.Flight.cs`) | Modify | Rail tokens (button size, lit tint, badge colours) |
| `unity/Assets/Periapsis/Scripts/Ui/UiWindows.cs` | Modify | Accept a popped-out tool window kind |
| `unity/Assets/Periapsis/Scripts/Tools/ResourcesTool.cs` | New | Resources tool and badge |
| `unity/Assets/Periapsis/Scripts/Tools/ManoeuvreTool.cs` | New | Node list tool and badge |
| `unity/Assets/Periapsis/Scripts/Tools/TransferTool.cs` | New | Hohmann planner moved from `FlightHud` |
| `unity/Assets/Periapsis/Scripts/Tools/DockingTool.cs` | New | Docking buttons, target readout |
| `unity/Assets/Periapsis/Scripts/Tools/CrewTool.cs` | New | Crew rows, portrait slots |
| `unity/Assets/Periapsis/Scripts/FlightHud.cs` | Modify | Remove Hohmann panel and docking buttons; host the rail |
| `unity/Assets/Periapsis/Scripts/Crew/CrewPanel.cs` | Modify/Delete | Content moves to `CrewTool` |
| `unity/Assets/Periapsis/Scripts/ManoeuvreDeltaVPanel.cs` | Modify | Expose selection for the tool if needed; otherwise untouched |
| `sim/Presentation/ResourceSummary.cs` | New | Whole-vessel / this-stage totals, EC rate and time to empty/full |
| `sim/Presentation/DemoFreePlaySession.cs` | Modify | Read-only resource summary; next-node burn time and target distance accessors if missing |
| `data/Settings/GameSettingsFile.cs` (+ store) | Modify | `Ui` section: open flight tool id |
| `unity/Assets/Periapsis/Scripts/PeriapsisHarness.cs` | Modify | Rail readout and drive (open, pop out, close, badges) |
| `tests/Periapsis.Sim.Tests/ResourceSummaryTests.cs` | New | Summary rules |
| `tests/Periapsis.Data.Tests/GameSettingsStoreTests.cs` | Modify | `Ui` section round-trip and old-file compatibility |
| `docs/plans/known-bugs.md` | Modify | The stage fuel bar side finding |

## Implementation Order

1. **Block A — rail in the kit:** `UiToolRail` with a placeholder tool; docked open/switch/close, pop-out,
   badges, refresh rates, pointer-over-UI. Harness readout. Gate: rail works with a dummy tool in flight and map
   view.
2. **Block B — sim and settings:** `ResourceSummary` with tests; session accessor; settings `Ui` section with
   tests.
3. **Block C — tools:** Resources, then Transfer (move), Docking (move), Crew (move), Manoeuvre (new list).
   Remove the old surfaces as each tool lands.
4. **Block D — map view and persistence:** remembered tool, map-view checks, layout offset if needed.
5. **Live verification**, known-bugs, plan status.

## Verification

- **Unit (sim/data):**
  - whole-vessel totals equal the sum over all tanks; this-stage totals cover only the highest remaining stage;
    zero-capacity resources are skipped;
  - EC time to empty/full from net rate; "steady" at zero net; thresholds give amber/red at the right fractions;
  - after staging drops the highest stage, "this stage" moves to the next;
  - settings: `Ui` section round-trips; a settings file without it loads with no tool open.
- **Live (harness + MCP, screenshots):**
  - each rail button opens its tool; another button switches; the same button and × close; Escape opens the
    pause menu and leaves the tool open;
  - pop out two tools and dock a third: three panels open together; closing a window un-lights its button;
  - Resources numbers match `DescribeEc` and the inventory (`CompareTankTotals`) on a stock multi-stage craft,
    before and after staging; the EC badge goes amber/red when the pool is drained;
  - Transfer plans the same transfer as before the move (same wait and Δv for the same target and time);
  - Docking: orbit pair, place target and dock work from the tool; distance badge counts down while closing;
  - Manoeuvre: rows match the plan's nodes; selecting a row moves the gizmo to that node; badge counts down;
  - Crew: rows and EVA button work; the old bottom-left panel is gone;
  - map view: rail and open tool stay; toggling back keeps the same tool open;
  - the open tool survives a quickload and a restart of the flight scene;
  - `UiAudit` reports no off-theme colours or sizes.
- **Regression:** part windows still open/close/pin (073b); clicks on the rail never select parts or move the
  camera; the gizmo drag still cancels on Escape.

## Outcome (2026-10-08)

Reviewed live through the harness and MCP. Blocks B–D were ticked but broken on first review, and were redone and re-verified.

The review also fixed problems the owner reported while testing:
- propellant not draining, the thrust limiter, and RCS;
- node sliders, rover motor EC, and editor pick/attach;
- night-side and map-view lighting;
- KSC missing after Resume;
- the solar-panel deploy button, the sun readout (eclipse body and %), and visible sun tracking;
- the launch site lost on part loss.

The panel-tracking work found three frame bugs, written up in `docs/23-axes-and-handedness.md`. Tracking was checked at two rover headings: every panel reaches the best angle its arm allows.

Not checked live:
- Docking from the tool: "Orbit pair" is broken, see known-bugs.
- `UiAudit`: not re-run after the restyles.
- Fixed (non-tracking) panel facing after the frame fixes.

## Risk / Trade-offs

| Concern | Impact | Mitigation |
|---------|--------|-----------|
| Moving the transfer planner breaks its behaviour | Medium | Move, don't rewrite; compare a planned transfer before/after |
| Rail overlaps the navball, gizmo or map labels on some resolutions | Medium | Docked panel left of the rail, right edge clear of the gizmo (left centre); public `[H]` offset; screenshot at 1920×1080 and 1280×720 |
| "This stage" rule disagrees with what the player expects | Medium | Same rule as EC draw order, `[H]`, one place to change; label says which stage |
| Badge refresh cost | Low | 2 Hz, values only, no layout rebuild |
| Settings schema change | Low | Optional section; old files load; tested |
| Losing the always-on crew panel | Low | Crew badge shows count/EVA; owner asked for crew in the rail |

## Future Enhancements

1. **Live crew cameras** (owner, 2026-10-07): each crew member's portrait slot shows a live render of them in
   the cabin, with animated reactions to what the craft is doing (g-load, spin, staging, landing). Needs crew
   models, an IVA/cabin scene and an animation/reaction layer; its own plan.
2. Keyboard shortcuts per tool, shown in tooltips (must not clash with flight controls in `InputBindings`).
3. Remember popped-out windows and their positions.
4. A rail in the editor (staging, EC balance per stage from plan 076's future list) using the same component.
