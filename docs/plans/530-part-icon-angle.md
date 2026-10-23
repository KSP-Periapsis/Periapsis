# 530 - Catalogue part pictures at a three-quarter angle

**Reported (owner, 2026-10-23):** rover wheel pictures in the editor catalogue are taken straight from the front and read as a flat disc; decouplers likewise. The original shows parts three-quarter.

## Diagnosis

`PartPreviewRenderer` already uses one fixed three-quarter camera (yaw about 39 deg, pitch about 33 deg) for every part, and the pictures are rendered in memory per session (no disk cache, so there is no cache version to bump). The face-on pictures came from plan 490's `TurnedToFaceCamera`: a surface-mounted part (wheel, radial decoupler, parachute, RCS block) is turned so its outward side faces the camera exactly, and for a disc whose outward side is its face that is a square-on view.

## Change

`TurnedToFaceCamera` adds `ThreeQuarterYaw` (0.7 rad, 40 deg) after facing the camera, so the outward side is seen at cos 0.765 to the view, not 1.0. Stack parts (stack decouplers, separators, heat shields, docking ports) are not turned and are unchanged. The `editor-attach` check now expects 0.7 < facing < 0.85 and writes `editor-attach-contact-sheet.png` plus each silhouette's share of its tile (`fill-<part>`, must exceed 0.6).

Second rule (`TurnedOffFlatFace`): a part with no outer side, or whose outer side is vertical, whose mesh box is under 0.6 times as thick along one horizontal axis as the other (solar panels, boxy cases, the navigation light) and whose face is within 57 deg of square on, is turned about the vertical so the face is 63 deg off the view. Round and lying parts (heat shields, stack decouplers, docking ports) are not touched by either rule, so their pictures are unchanged.

Follow-up: the radial chutes (`parachuteRadial`, `radialDrogue`), the mobility enhancers (`ladder1`, `telescopicLadder`, `telescopicLadderBay`) and the Drill-O-Matic (`MiniDrill`, `RadialDrill`) all have an outer side, so they took the outer-side path and never reached the flat-face rule; the outer side is not their broad face. `TurnedToFaceCamera` now runs the broad-face check on the outer-side result too, finding the box's two ground axes from the pose (a rotated box, not the stage axes). A flat part (thin axis under 0.6 of the other) within 57 deg of square on ends 63 deg off; a boxy one within 20 deg ends 45 deg off.

## Outcome

`-harness editor-attach` writes `editor-attach-contact-sheet.png` (wheels, gear, radial parachutes, RCS, decouplers, separators, heat shields, docking ports, solar panels, navigation/spot light, ladder, drills, tanks, engine) and `fill-<part>` in `harness-editor.json`. All 29 silhouettes span 59 % or more of their tile (check: above 50 %); wheels read as tyres with a visible tread, boxes and panels show their side. Outward-face check: 0.765 (cos 0.7 rad) for the four radial parts. Passed, no failures. Not changed: radial parachute slab and drills (not flat by box, already read well). There is no disk cache of the pictures (rendered in memory per session), so no version to bump.
