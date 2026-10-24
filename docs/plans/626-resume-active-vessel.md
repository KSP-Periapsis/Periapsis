# Plan 626: resume and vessel switching never land on debris

**Status:** implemented (owner pre-approved).

## Problem

Owner report (2026-10-24): resume of a career save started on staging debris in orbit. A craft with no command part (pod, probe core)
and nobody aboard cannot be flown. Resume ordered the saved vessels "craft first" (plan 506) but treated every craft and EVA as
flyable, so when the flown craft was gone from the save (recovered, destroyed) the first debris became the active vessel. The vessel
switcher (`SwitchControlTo`, used by the `[`/`]` keys, the Vessels list, the tracking station and the target menu) refused only flags and
clamps, so debris could be taken too.

Owner clarification: anything without a pod or probe core is plain debris: typed Debris, named `-debris`, shown as debris, never
jumped to (resume, switching, focus after staging).

## Change

- `DemoFreePlaySession.ControlClass.cs`: `IsUncontrollableEntry` / `IsUncontrollableVessel`: a craft typed Debris, or (judged by parts when
  the catalogue models command parts and knows every part) with no command module and no crew, or (parts unknown) named `-debris`.
  `ClassifyNewPieces(first)`: after any split that makes vessels, a piece with no pod/core gets type Debris and a `-debris` name; a
  piece that kept a pod/core loses a `-debris` name the split gave it. Called after staging/decouple/undock (`SplitAtParts`) and after
  every part break-off (`RemoveParts`: ground impact, debris impact, overheating).
- `SwitchRefusal`: refuses debris ("debris cannot be controlled"); the vessel list, `SwitchControlTo`, the tracking station and the
  Godot panels all go through it.
- `FlightResume`: the primary is the first saved vessel that is a craft/EVA and not debris; none: `HoldsNoVessel` (space centre).

## Tests

`ResumeNeverDebris626Tests`: a staged piece is typed/named debris and cannot be switched to; resume after staging keeps the pod craft;
a save listing the debris first resumes into the pod craft; a save with only debris goes to the space centre.

## Not done

- A split whose root component holds no pod while another piece does leaves control on the root piece (no focus-follow); not seen in play.
- The owner's `career` save (written 2026-10-22 from the hub) holds no vessels, so it does not reproduce the report; the state that did is gone.
