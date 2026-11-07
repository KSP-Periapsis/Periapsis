# 1542 task

1. Find the HG-20 (`restock-relay-radial-2_v2`, ReStockPlus), its module and clip; dump the model's tree and the clip's curves (`DeployClipResolutionTests`).
2. `ClipPose`: `localEulerAnglesRaw.x/y/z` channels (Unity order Z, X, Y), `FromEulerDegrees`/`ToEulerDegrees`, rest angle kept for an undriven axis.
3. `AnimationCheck` (`-harness deploy`): Euler end keys, `atan2` rotation error, antenna/radiator/boom craft counted and shot close (`otherDeployParts`).
4. Tests with `PERIAPSIS_KSP_INSTALL` and `PERIAPSIS_MOD_CORPUS` set; harness on the modded copy with a pod + HG-20 craft, and on the stock install.
5. `docs/21` note, delete the known-bugs entry.

Acceptance: quick tier two `Passed!` lines, `ClipPoseTests` and `DeployClipResolutionTests` green, 0 new warnings, harness numbers above.
