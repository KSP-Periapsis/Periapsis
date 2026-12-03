# 1986: the seismic hammer's thump ray (the clip pose is right; the cast is not)

**Status:** investigated, not fixed. Branch `1986-seismic-clip-pose` from `origin/experimental-native-modssupport` (plan 1983's head). Not pushed. No code changed: the stand-in's pose matches the data and the Godot head's composition, and the remaining miss comes from how the casing is oriented, which needs a decision (below).

## Goal

Plan 1983 left `DMagicSeismicTests` (2 tests) failing at the thump (`DMagicSeismicTests.cs` line 129). The arm moves but `ThumperCasing`'s forward stays horizontal. Plan 1986 asked whether `ModelClipPlayer` poses the stand-in differently from the Godot head, and whether the one-time NRE at IL 0x16 can be fixed.

## Findings (measured with temporary logging in the stand-in, `DMagicSeismicTests` run alone; the logging was reverted)

1. **The sampled pose is right.** The `hammerDeploy` clip (9.125 s) drives 11 transform curves on three targets: `Base/MainArm` (quaternion), `Base/MainArm/RotationTransform/ThumperBody` (quaternion) and `.../ThumperCasing/Thumper` (position only). No Euler channels are involved. The sampled values equal the curve values, the quaternion order is the one `ClipPose` uses, and the stand-in's `Transform.rotation` composes the parent chain. The arm swings to about 91 degrees about X by t≈2 s and returns to rest by the end of the clip.
2. **The Godot head cannot differ by a frame map.** The head samples the same `ClipPose` on the same data and places each node with `GodotFrames.ModelNodeTransform`, which conjugates every local transform by the same map F. The head's world transform of every node is therefore F·(stand-in world)·F⁻¹, and a fixed conjugation cannot make a casing horizontal in one and vertical in the other.
3. **`ThumperBody` cancels the arm exactly.** Its rotation curve is the inverse of `MainArm`'s at every sampled time (t=2.016: `MainArm` (-0.7134, 0, 0, 0.7008), `ThumperBody` (0.7134, 0, 0, 0.7008)). So `ThumperCasing` (a child of `ThumperBody`) keeps its world orientation for the whole clip. `RotationTransform` does turn: its forward is (0.01, -1.00, -0.02) at t=2.016, so the arm does point that transform down. DMagic does not cast along that transform.
4. **The cast is along `-ThumperCasing.forward`.** The two rays DMagic casts (logged at `Physics.Raycast`) are origin (-0.071, -1.124, 0.119) toward (0.502, -0.172, -0.848), and origin (0.618, -1.584, -1.042) toward (0.510, 0.002, -0.860). The second direction equals the negated `ThumperCasing` forward at its time (0.510, 0.002, -0.860). Both miss the ground because they are horizontal.
5. **Why the casing is horizontal at rest.** The model object `thumper` (child of the file's `GameObject` root) carries a -90 degree X rotation. The head applies child-object transforms the same way, so both heads have it. The part is landed on its `node_attach` (normal -Z), so the part's Z is world up in the sim's own attitude: `AssemblyToInertial((0,0,1))` is (0, 0, 1) at spawn and `AssemblyToInertial((0,1,0))` is horizontal. The casing's forward is therefore the part's Y axis, which lies flat. The stand-in's vessel rotation (`NativeModuleProvider`, `LookRotation` of `AssemblyToInertial`) follows the sim's attitude; it is not a stand-in mapping error.

## Why the thump misses (what is and is not established)

With the clip as authored, the casing stays at its rest orientation for the whole stroke, so the thump direction is the same before, during and after the arm moves. The arm only lowers the thumper's position (about 0.3 m, the `Thumper` stroke between 3.2 s and 6.3 s).

For the thump to reach ground, the casing's forward must point at the ground during the stroke. That can happen only if one of these is true in the shipped game, and none is settled here:

- `ThumperBody`'s counter-rotation is not in effect (the curve is read in a different sense, or belongs to another transform);
- the `thumper` object's -90 degree child rotation is not applied (the part's Z then points up and the cast points down);
- the craft is not landed on its side (the sim's spawn attitude, which the head shares).

Each is a data or sim question. Which one the original game uses needs a reading of the shipped game's casing orientation during a thump. Choosing one here would be a guess that moves the test without showing the real behaviour, so this plan changes no code.

## Not changed, found on the way

- **The last sample of a non-looping clip is skipped.** `Animation.AdvanceStates` sets `enabled = false` when a `Once` state reaches its end, and `Sample()` then skips it, so the stand-in holds the pose from the tick before the clip's end. The gap is at most one tick. The fix is to sample at the clip's end before disabling the state (`modhost/Stubs/UnityEngine.AnimationModule/Animation.cs`). Not made here: it changes every clip a mod plays and needs the animation-class regression run.
- **The NRE at IL 0x16 in `DMSeismicHammer.Update`** is not investigated further; plan 1983's diagnosis stands.

## Checks

- `DMagicSeismicTests.The_seismic_hammer_alone_loads_arms_and_scores_from_its_dll`: fail at line 129, as before (the thump misses).
- No code changed; the quick tier and the builds below run on the unchanged branch.
