# 029 — RCS translation and torque modeling

**Status: DRAFT.** Needs investigation of current implementation and prior-art reference.
**Created:** 2026-09-06
**Depends on:** 024 (gimbal), 023c (docking RCS translation — current pooled model)

## Goal

RCS thrusters fire at their actual positions and directions, producing correct forces and
torques. Translation commands fire the right thruster group without creating unwanted torque.
Rotation commands fire opposing thruster pairs for torque without creating unwanted translation.
Off-CoM translation forces produce realistic coupling between translation and rotation.

## Current state

`RcsThruster` is defined as:
```csharp
record struct RcsThruster(
    Vec3 ComRelativePosition,   // position relative to CoM
    double ThrustNewtons,
    double VacuumIspSeconds,
    string ResourceName);
```

**Rotation (torque):** `ControlTorque` uses `ComRelativePosition` to compute lever arms.
Thrusters fire to produce commanded torque. This is position-aware. ✓

**Translation:** `TranslationForce` pools ALL thrusters into a single total thrust value,
then applies it as a net force along the commanded body direction. Individual thruster
positions and directions are **ignored**. The comment says "omnidirectional parts fire as a
pooled force along the commanded body direction. Not a torque."

This means:
- All RCS parts contribute equally regardless of where they are or which way they face
- No coupling between translation and rotation (off-CoM thrust doesn't create torque)
- No coupling between rotation and translation (torque thrusters don't push the craft)
- Not physically realistic — real RCS has directional thrusters in groups

## What needs to change

### 1. Thruster direction

Each RCS thruster needs a fixed thrust direction in the body frame (like `GimbalMount` has
a thrust axis). Currently missing from `RcsThruster`.

### 2. Translation thruster selection

For a commanded translation direction, only thrusters that can produce force along that
direction should fire. A thruster can only push, not pull — so for each axis, you need
opposing pairs. The selection algorithm:
- Project each thruster's direction onto the commanded direction
- Fire thrusters with positive projection (they can push along the command)
- Scale by duty cycle (analog input)

### 3. Off-CoM torque from translation

If the net translation force doesn't pass through the CoM, it creates a torque. Currently
ignored. Should be computed: `τ = r × F` where `r` is the offset from CoM to the net force
application point.

### 4. Translation force from rotation

When RCS thrusters fire for torque (opposing pairs), they may produce a net translation
force if the pairs aren't perfectly balanced around the CoM. Currently ignored. Should be
computed as the residual force after torque allocation.

### 5. Thruster groups (optional, for UI)

Real spacecraft have labeled RCS groups: "translate forward", "translate right", "pitch up",
etc. The game's parts may already be tagged with their intended group. If so, use the tags
for selection. If not, compute groups from thruster positions and directions.

## Approach

1. **Investigate the data format.** Check if RCS parts in the reference install have
   direction vectors and group tags. Check `data/` loaders for what's already parsed.
2. **Extend `RcsThruster`.** Add a `Direction` field (body-frame unit vector).
3. **Rewrite `TranslationForce`.** Select thrusters by direction projection, compute net
   force and mass flow from the selected subset only.
4. **Add translation→torque coupling.** Compute off-CoM torque from the net translation
   force application point.
5. **Add rotation→translation coupling.** Compute residual force from torque thrusters.
6. **Test.** Unit tests for thruster selection, coupling terms. Flight test for feel.

## Done when

- [ ] `RcsThruster` has a direction field
- [ ] Translation fires only directionally-appropriate thrusters
- [ ] Off-CoM translation produces measurable torque (testable)
- [ ] Rotation thrusters produce measurable residual translation (testable)
- [ ] Flight test: translation feels correct, no unexpected spin
- [ ] Flight test: rotation doesn't drift the craft off course
- [ ] Existing RCS tests updated or replaced
