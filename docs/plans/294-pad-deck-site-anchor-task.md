# 294 task - Pad deck gap and the Unity site anchor

Read `docs/plans/294-pad-deck-site-anchor.md` first. Branch `294-pad-deck-site-anchor`. Done in one pass by the planner; no delegation.

- [x] Trace the 0.12 m: marker, deck, trigger, ground, clamp feet (Godot `site` and `pad-idle`; `PadDeck294Tests`)
- [x] Trigger boxes and capsules give no shape in `FacilityCollisionWorldBuilder`; authored counts unchanged
- [x] `PadMarkerAboveDeckMetres`; Godot `site` pad check holds it within 5 mm
- [x] Unity `PlaceKscAnchor` from `SpaceCentreSiteFrame`; yaw constant removed; basis test in `SpaceCentreSiteFrameTests`
- [x] Unity offline compile, C# 9, 0 errors
- [x] known-bugs entries removed; `godot/README.md` `site` row updated
- [ ] Unity `SiteFrameAgreement()` over MCP after merge (not run here: the Editor is on the main checkout)
- [x] Full `dotnet test Periapsis.sln`: Data 995 of 995, Sim 2748 of 2749 (`ControlFrame089Tests.Kinematic_fallback_rates_are_control_frame_rates_too` fails on main too; known-bugs)
