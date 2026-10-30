# Plan 769: a part turns about the node it is attached by

**Owner bug (2026-10-30).** Turning the Mk1 crew cabin with the rotate gizmo swung it about its centre, so its attach point left the node; the original turns a part about the node it is attached by.

**Cause.** The shared rule was already right (`EditorGizmoRules.RotationPivot`, `EditorGizmoDrag` take the node's position in the part's own frame). The head's `EditorGizmo.PivotNodeLocal` looked for a transform in the part's model named like the attach node key (`node_stack_top`, `node_attach`). Only a few models have one, so for every other part the pivot fell back to the part's origin. Any part whose attaching node is off its centre (the cabin's top node is a metre from its origin) swung away from the joint. The held part was checked and is correct: the stack ghost (`StackGhostPose`) and the surface ghost (`EditorSurfaceAttach.GhostPose`) put the part's own node on the parent's node or the hit point for every rotation, so a turn with the keys keeps it attached (pinned by a test; no change needed).

**Fix.** `PivotNodeLocal` takes the config node position through `EditorGizmoRules.ChildNodeLocal` (the variant's and mount layout's node), keeping the model transform only as a fallback. `EditorScene.DefinitionOf` gives the head the definition. Symmetry twins already follow through `TwinLocalDelta`: each twin's delta is in its own frame, so it turns about its own node.

**Tests.** `RotateAboutNodeTests` (off-centre stack node: node stays put, origin swings; a Radial pair: both nodes stay put; held ghost keeps its node on the parent's node over five turns). Harness `-harness editor-gizmo` (real input): after the 47-degree ring drag the booster's attach node has not moved (0 m) while its centre swung 0.48 m.
