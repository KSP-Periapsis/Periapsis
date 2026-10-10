# 157-pod-rcs-axis-check.md — the Mk1-3 pod's RCS pushes the right way

**Status:** DONE (2026-10-10). Measurement only; closes the `mk1-3pod` half of plan 148's open axis question.
**Branch:** `157-pod-rcs-axis-check`

Pod-only scratch craft (`mk1-3pod`), 100 km orbit, RCS on, `DescribeRcsThrusters` + `RcsRotationDrift(axis, 3)`:
8 nozzles, all at body z −0.18, corner pairs pushing inward on X and Y (exhaust outward). Translate up 0.2755 m/s up,
right 0.2756 m/s right, forward 0.0007 m/s; coupled rotation 0.058 rad/s. Plan 148's −Y rule is physically right
here; the "+Y wins 8/8" pair-centroid result came from perpendicular pairs. Details in known-bugs
"RCS nozzle geometry approximations".
