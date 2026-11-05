# Plan 1488: a batch of small owner-reported fixes

**Branch:** `1488-small-fixes`. Owner requests, pre-approved. Task doc: `1488-small-fixes-task.md`.

## Items and what was done

1. **Recovery: tourists.** A tourist leaves after recovery and earns no experience: no line in the recovery summary, no flight-log events (`RecordCrewEvent`), no contract `AwardExperience`.
2. **Window-position reset moved into Settings** (General page, Interface section; `SettingsGeneralPage.ResetWindowsButton`). Removed from the pause menu. The main menu's settings (item 14) do not show it: the layout belongs to a game.
3. **Delete a saved craft** from the load list: trash icon (`UiKit.DrawTrash`, tooltip), confirm dialog, `CraftDeletion.Delete` removes the `.craft` and its thumbnail; stock craft (`CraftSource.Install`) have no icon and `CanDelete` is false. Keys `#PERI_pick_delete_*` in 7 languages.
4. **Hub layering.** `HubView.RestackAboveBuildings` keeps the draw order: building windows, then messages and contracts, then the right-hand button row. Building windows leave room for the row (`DraggablePanel.RightReserve`).
5. **R&D labels.** `TechTreeCanvas.WrapTitle` wraps each title once at the reference zoom and keeps it; the type shrinks until the widest line fits.
6. **R&D shimmer.** Lines and borders have one width in screen pixels (even whole number), snapped coordinates, no anti-aliasing; tile and icon rectangles are rounded.
7. **Contract "Take an EVA report".** `MissionControlModel`: an experiment implied by the situation (evaReport/surfaceSample with EVA, crewReport with crew or EVA) is no row; a raw experiment id is never shown (catalogue title, else the row is left out).
8. **Blocked hatch.** `GoEva` refuses with "hatch obstructed" (and a toast message) when the exit would put the person's centre under the ground (terrain, pad deck, building top) or, for a hatch exit, inside the craft's own part boxes.
9. **Station and base offers.** Capabilities and seats are judged by parts unlocked by the tree (`PartAvailability.IsUnlocked`: a part lent for an accepted test contract is not unlocked: this was the path that made "can generate power" appear early); a crewed build needs an unlocked part with a seat (`ContractWorldInfo.HasUnlockedCrewSeat`). Completion already sums the seats of the whole craft.
10. **Part counter** counts only parts attached to the craft (`FacilityLimitRules.OfDraft` uses `CopyConnectedToRoot`), count, mass and launch check alike.
11. **Re-seat on facility change.** `AttachFacilityCollision` calls `ReseatOnFacilities`: flags, ground fixtures and landed craft that stood on the old world's surface move radially by what the surface moved under them; on a load (no old world) a buried flag or fixture is raised onto the surface.
12. **known-bugs.md** biplane gear item corrected (wheel turned wrong, hub right).
13. **Pinned footers.** Each settings page may have a `Footer` (Graphics: Apply row; Controls: Reset; Cache: Clear) shown by `SettingsWindow` under the scroll area.
14. **Main menu Settings.** `StartMenu.SettingsButton`, `BootFlow.OpenMenuSettings` (same window, no window reset, no debug button).
15. **Default UI scale from the display.** `UiScaleDefaults.ForDisplay(osScale, dpi)` (OS factor above 1, else dpi/96; nearest 0.25, held to 100 to 150 percent); `UiSettings.UiScaleChosen` tells a stored choice (also 100 percent) from none; `SettingsService.AutoUiScale` is used only while none is stored; logged once at start-up; scripted runs keep 100 percent. The mapping works through Godot's `DisplayServer.ScreenGetScale/ScreenGetDpi` on all three platforms.

## Outcome

- Quick tier: Data 1224 + new tests, Sim 5521 + new tests; the 19 failures a first run showed (two EVA repair fixtures with a hatch lying in their plane of ground) were fixed by giving those fixtures a ground below the craft for the step out.
- New tests: `CraftDeletionTests`, `UiScaleDefaultsTests`, `ContractCapabilityGatingTests` (incl. an install-tier check that a new career has no power part), `FacilityReseatTests`, `Airlock362Tests` (hatch against the ground refused, others allowed), tourist in `Funds415Tests`, loose part in `Facilities417Tests`, EVA report rows in `ContractsPanel486Tests`.
- Harness: new `settings-menu` scenario (main menu Settings, no window reset, pinned rows visible at top and bottom of the scroll on Graphics, Controls and Cache, Apply kept across reopen) passes at 1152x648 and 1920x1080; `tech` zoom sweep (border ink 2.5 at every zoom after the first sample, title line counts equal at every zoom) passes. No before-run of the sweep was made (the baseline worktree run was cancelled), so the "before" is by the old formulas (width max(1.5, 1.6 x zoom)).
- Not run in a harness: craft-picker delete (unit-tested only), hub layering with messages and contracts open over R&D (checked by the `tech` picture: the row is above the window and clear of it), item 9 on the owner's save.
- Item 9 cause is the contract-lent part path; if the owner still sees it with no test contract accepted, the offer came from an older save's stored offers.
