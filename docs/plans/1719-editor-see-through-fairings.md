# 1719 - Editor: see into fairings and cargo bays

GitHub issue KSP-Periapsis/Periapsis#12, "Cant peek inside fairings in VAB". Owner request (2026-11-15, approved in the request itself): in the editor, hovering the mouse over a fairing makes its shell transparent, and while it is transparent the parts inside it can be picked up, moved and attached. Clicks go through the shell to the part inside. The original also has a fairing option in the part window that expands (spreads open) the fairing in the editor. Cargo bays get the same hover rule (their doors and walls go see-through, clicks pass them). Service bays: no stock service-bay part is identified in the data this head reads, so they are not covered (see Not covered).

## Evidence

- A fairing's shell is procedural: `FairingShellNodes` builds panels under the part holder (`FairingShell` root), next to the stock base model. A cargo bay is a stock model with a `ModuleCargoBay` (`EditorPlacement.IsCargoBay`).
- Picking is a ray cast over the drawn meshes of the placed parts (`MeshRayCast`, `EditorPlacementController.SurfaceHitUnderCursor`). The first mesh the ray meets wins, so the shell always hides the parts inside.
- Parked parts are already drawn see-through (`EditorScene.ParkedTransparency`, `SetTransparency`), so the transparency mechanism exists; it also adds a blue overlay (`GhostTint`), which a see-through shell must not get.
- The hover outline (`VesselEditor.RefreshHoverOutline`) already looks up the part under the cursor about 20 times a second, and only when the cursor, the drawn craft or the selection changed. The see-through hover uses the same throttle.
- The part window's fairing rows are built in `PartWindowModel.BuildEditor` (`sim/Presentation/PartWindowModel.Editor.cs`); the "Build fairing" and "Remove fairing" actions are next to where an "Expand fairing" row goes.

## Design

1. **Hover (see-through).** `VesselEditor` (throttled like the hover outline) asks the placement controller for the part the ray meets first, with no see-through applied (`RawTopIndexUnderCursor`). When that part is a fairing base with a shell, or a cargo bay, `EditorScene.SetSeeThrough(index, true)` gives its meshes a transparency of `SeeThroughTransparency` (0.8). When the cursor moves on, the old part goes back (`ParkedTransparency` if it is parked, else opaque). Nothing is hovered: no cast beyond that throttled one, nothing applied. Hovering is off while a fairing is being built, and while the pointer is over a window or a panel (the same test the hover outline uses).
2. **Pick-through.** In `SurfaceHitUnderCursor`, when the first hit is the see-through part and the part's own shell is the one the ray meets, the ray is cast again without that part. The second hit wins only when its point lies inside the part's box (the hollow of the shell, the bay's box), so a part far behind a fairing is not picked by accident. Otherwise the fairing is the hit, so an empty fairing is still picked. Every caller of the surface cast gets the rule (pick, copy, double click, the mount search of a part in hand, so a part can be attached inside), because the see-through state decides it, not the caller.
3. **Expand (fairing).** The part window gets an "Expand fairing" row (it reads "Fold fairing" while expanded) for a fairing base with a shell. It is an editor view only: `EditorScene` keeps the expanded entries, `FairingShellNodes.Expand(true)` swings each panel about its bottom edge (the base ring stays), and the state is re-applied when the holder is rebuilt. It is not saved in the craft file and it does not change the launch: flight still releases the panels only when the staging or the part window deploys them. This is a view choice, so the craft file and the sim are not touched by it.
4. **Strings.** Two keys, `#PERI_l4_pe_fair_expand` and `#PERI_l4_pe_fair_fold`, in all seven `data/Strings/*.cfg` files (the translations of the other six are the author's, to be checked by a native speaker).

## Not covered

- Service bays (no identified stock part; see above).
- Shadows: the see-through shell still casts its shadow in the editor, so the part inside may be darker than it looks. Not changed here.
- The expanded state is not saved: a craft loaded again opens folded.
- Flight: nothing changes in flight.

## Performance

- Nothing hovered: the see-through hover does no more work than the throttled outline lookup it sits beside, and applies nothing.
- A hover over a fairing or bay costs one extra ray cast (the second hit) per surface query while the cursor stays on it. Measured numbers: see the task doc's report.

## Acceptance

- The harness scenario `editor-seethrough` (`godot/Scripts/Harness/Editor/EditorCheck.SeeThrough.cs`): a craft with a payload attached inside a fairing. Hover the fairing: its meshes are see-through and the payload's are not; pick the payload (a click on it through the shell), move it, place it: the payload moved and the fairing's pose, sections and variant are unchanged. The mouse leaves: the fairing is opaque again. Screenshot of the transparent fairing with the payload visible.
- The expand row toggles the panels apart and back, without changing the draft.
- Quick tier tests, a targeted test for the pick rule (`SurfaceHitUnderCursor` is a Godot method, so the pick rule's geometry test is the harness), and no new build warnings.

## Outcome

- Harness `-harness editor-seethrough` (`godot/Scripts/Harness/Editor/EditorCheck.SeeThrough.cs`) passes: the probe core attached inside a 1.5 m fairing stays solid while the fairing is hovered (fairing transparency 0.8, probe 0); a click through the shell picks the probe up (the hand reads "In hand: probeCoreOcto_v2"); the probe moves 2.6 m into the open and is put down; the fairing's pose is unchanged to the bit and its shell is unchanged; the pointer leaving the craft makes the fairing opaque again; the window's row reads "Expand fairing", and the expanded panels move 1.96 m and fold back to identity.
- Pictures (in-harness, good light, sun not adjusted): the hover shot shows the probe clearly inside the see-through shell; the expanded shot shows the panels hinged at the base ring.
- Regression: `-harness editor-fairing` passes (the build mode, the variants, Remove fairing, save and load).
- Quick tier: `dotnet test Periapsis.sln --filter "Tier!=Install&Tier!=Slow"`: Data 1346 passed, Sim 6168 passed, 1 skipped, 0 failed. `dotnet build godot/Periapsis.Godot.csproj`: 0 warnings, 0 errors.
- Not verified: the expand row's click path (the harness calls `SetFairingExpanded` directly after reading the row, it does not press the row); cargo bays (no harness check yet; the hover rule is the same code path as the fairing); the translations of the six non-English strings; the per-frame cost of the hover in a 600-part craft (see the Performance section: the hover adds one cast on a moved cursor, throttled to about 20 Hz, and nothing when the pointer is still).
- Naming: the harness scenario is `editor-seethrough` (topic name, no plan number).
