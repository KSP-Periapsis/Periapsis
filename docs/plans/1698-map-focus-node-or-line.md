# Plan 1698: map focus on a manoeuvre node or a point of an orbit line

**Status:** done (branch `1698-map-focus-node-or-line`). **Request:** owner, in map view a manoeuvre node or a point on an orbit line can lie far from the focus and be hard to see.

## 1. Diagnosis

The map is framed on one body or one craft (`MapView.FocusBodyId`, `FocusVesselIndex`); its origin is that focus. A manoeuvre node's dot (`ManoeuvreEditor.NodeKey`) and a point on a predicted or the craft's own orbit line (`PathClicked`, `PathContextMenu`) can be far from it, and the only way to bring them to the view was to focus something else. Nothing let the player frame the node or the point they had clicked.

## 2. Change

- **Focus here on a node.** The manoeuvre node popup (`NodeContextMenu`) has a "Focus here" button between Edit node and Delete node. The map then frames the selected node.
- **Focus here on a point.** A click on an orbit line opens the path popup (`PathContextMenu`) as before; it has a "Focus here" button after "Add manoeuvre node". The map frames that point. The point is held about the attractor its line is drawn about (the body of the craft's path, the body of a planned patch), so it rides with a moving moon and stays on its line.
- **Node focus follows the node.** The node focus is the selected manoeuvre node. The plan keeps the selection on the node an edit moves (a retime re-sorts the list), so the focus moves with it through retimes and Δv edits. The origin is the node's marker in the drawn line set (`OrbitLineSet.NodeMarkers`, relative to that set's origin, made inertial), so it is the same point the map draws.
- **Ending a focus.** The node focus ends when no node is selected, or when a node is removed (the selection then lands on a neighbour, which the focus must not take). Adding a node selects it, so the focus moves to the new node while a node focus is active.
- **Other focus targets.** Focusing a body, a vessel, cycling the focus (Tab), a double click on a body or vessel, and the craft key (End) all clear a node or point focus. Zoom and orbit controls are the map's usual ones; the craft-focus limits do not apply to a node or point.
- **Caption.** The map caption shows "Manoeuvre node N" or "Point on an orbit" (seven languages, `data/Strings/*.cfg`).

Decisions:
- The point is stored as an offset from its attractor, not as a fixed inertial point: a fixed point would leave a moon's orbit point behind when the moon moves.
- A node focus is tied to the selection, not to a list index: an index would point at the wrong node after an insertion or a re-sort.

## 3. File changes

| File | Change | Rationale |
|------|--------|-----------|
| `sim/Presentation/MapFocusModel.cs` | New | Pure rules: a point's offset from its attractor and back, the node origin from a marker, node focus holds, removal drops the focus. |
| `godot/Scripts/Map/MapView.cs` | Modify | Node and point focus state, `FocusNode`, `FocusPathPoint`, origin resolution, sync when the node is gone, path and node popup wiring. |
| `godot/Scripts/Map/ManoeuvreEditor.cs` | Modify | `PathClicked` carries the inertial point and the attractor (the hit's display position is converted back to the path's own metres per edge). |
| `godot/Scripts/Map/NodeContextMenu.cs` | Modify | "Focus here" button and `FocusChosen`. |
| `godot/Scripts/Map/PathContextMenu.cs` | Modify | "Focus here" button and `FocusChosen`, disabled when the point has no attractor. |
| `data/Strings/*.cfg` (7 files) | Modify | Four keys: the two button texts with tooltips, the two caption names. |
| `tests/Periapsis.Sim.Tests/MapFocusModelTests.cs` | New | Unit tests of the focus model (15). |
| `godot/Scripts/Harness/Map/MapCheck.FocusHere.cs` | New | Harness phase `PERIAPSIS_MAP_PHASE=focushere`. |
| `godot/Scripts/Harness/Map/MapCheck.cs` | Modify | Dispatch of the new phase. |
| `godot/Scripts/Harness/Map/MapCheck.LinePick.cs`, `ManoeuvreCheck.cs` | Modify | Subscribers of `PathClicked` take the new arguments. |

## 4. Implementation order

1. Model (`MapFocusModel`) and its tests.
2. Editor path hit carries the inertial point and attractor.
3. Popup buttons and their strings.
4. `MapView` focus state, origin resolution, sync, caption.
5. Harness phase `focushere`.

## 5. Verification

- Unit tests: `MapFocusModelTests`, 15 cases (point offset round trip, a point moves with its attractor, node origin from a marker, a missing marker refused, node focus holds only while selected, removal drops the focus, a rebuilt set keeps the node's absolute position).
- Harness `PERIAPSIS_MAP_PHASE=focushere` (`-site orbit`): a node 1200 s ahead, its popup's Focus here puts its dot at the centre of the view (within 4 px); after a retime 300 s later the dot is still there; a click on the vessel's own line away from the panels opens the path popup, Focus here sets a point focus whose origin is the clicked point relative to its attractor (within 1 % of the orbit radius); a body focus drops it; End returns to the craft.
- Regression: the quick tier (see Outcome).

Note on the path click: the hit's position is in the map's display space, so the inertial point is rebuilt from the path's own metres (the edge the hit lies on, interpolated by the hit's fraction). Using the display position directly put the origin 847 km off in the first harness run.

## Outcome

- Harness `focushere`: 0 failures. Node dot 0.10 px from the centre after Focus here, 0 px after the retime; point origin error 0 m (tolerance 7,500 m); caption "Manoeuvre node 1" and "Point on an orbit".
- Unit tests: `MapFocusModelTests` 15 of 15.
- Quick tier (`dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`): Data 1,346 of 1,346; Sim 6,144 of 6,145 (1 skipped, as before). 0 warnings.
- `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Not verified: a point focus on a moon's or a planned patch's line (the harness uses the craft's own orbit around the home body); a focus followed through a node drag with the mouse; the picture of the popup and the focused caption were written (`focus-here-point.png`) but not inspected.
