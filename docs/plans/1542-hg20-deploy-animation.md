# Plan 1542: the HG-20 antenna's deploy animation (Euler rotation channels in clips)

**Branch:** `1542-hg20-deploy-animation`. **Status:** implemented. **Fixes:** the known-bugs entry "HG-20 antenna does not animate on deploy".

## Problem

Owner report 2026-11-07: "HG-20 antenna is missing animation on deployment." The HG-20 High Gain Antenna is `restock-relay-radial-2` (hidden) and `restock-relay-radial-2_v2` (the visible one) of ReStockPlus in the modded copy,
on the ReStock model `GameData/ReStock/Assets/Communication/restock-relay-radial-2.mu`. Its module is the stock `ModuleDeployableAntenna` (`animationName = Deploy`, `isTracking = false`, `pivotName = lower pivot`).

## Diagnosis (by numbers)

Everything resolved: the clip `Deploy` is found, its owner is `restock-relay-radial-2/dish_radial`, and all 7 target nodes resolve (the harness listed them). The clip is 2.88 s long with 21 curves, and 15 of them are not
`m_LocalRotation.*` but **`localEulerAnglesRaw.{x,y,z}`**: the `lower pivot` (the arm's swing, 0 to -90 degrees about Y) and each arm's `dish` (+90 to -90 about Y). `ClipPose.SampleAll` knew only the quaternion, position and
scale spellings and dropped the rest, so only the 0.05 m emitter slide moved: the harness's `lower pivot` read 0 degrees at both ends and `maxRotationBetweenEndsDegrees` was 0.
The stock install has no such curve (0 of its `.mu` files; 8 files of the modded copy have), which is why no stock part showed it.

## Fix

1. `ClipPose.SampleAll` reads `localEulerAnglesRaw.x/y/z` (degrees, Unity's order: Z, then X, then Y; `FromEulerDegrees`, `ToEulerDegrees`). A path with no quaternion channel and any Euler channel takes its rotation from them; an axis the clip does not drive keeps the rest pose's angle about it.
   The one implementation serves the deploy parts, the generic animation modules and the chute/glow users of the sampler in both places they call it.
2. `-harness deploy`: the end-pose check reads the Euler channels too (from the raw end keys); its rotation error is the angle of the relative quaternion by `atan2` (the `acos` of a dot near 1 turned a 2e-8 rounding into 0.02 degrees);
   a craft whose only deployable is an antenna, radiator or boom (`otherDeployParts`) is checked and photographed (close shot from outside the craft) instead of reading as "no deploy parts".
3. Tests: `ClipPoseTests` (Euler channels, rest angle kept for an undriven axis, round trip), `DeployClipResolutionTests` (the HG-20 model of `PERIAPSIS_MOD_CORPUS`: `lower pivot` 0 to -90 degrees about Y, the arm dish +90 to -90).
4. `docs/21` section 1.1: the fourth spelling. The known-bugs entry is deleted.

## Outcome

`-harness deploy -install <modded copy> -craft <pod + restock-relay-radial-2_v2> -site pad -sun-elevation 80` (temp saves and settings, `PERIAPSIS_HUD=off`):

| | Before | After |
|---|---|---|
| `lower pivot` rotation, deployed | 0 degrees | 90 degrees (-90 about Y) |
| `maxRotationBetweenEndsDegrees` | 0 | 180 (the dishes) |
| `maxRotationErrorDegrees` (node against the raw end key) | n/a | 2e-6 |
| `endsWithin` | false (no gear or panel) | true |

Stock install, default craft: 3 gear parts, 2 other deploy parts, `endsWithin` true, rotation error 3e-14 degrees, 175 degrees between ends. Screenshot: the deployed HG-20 with both dishes on their arms.
