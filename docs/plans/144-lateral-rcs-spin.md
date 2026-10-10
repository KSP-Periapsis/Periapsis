# 144-lateral-rcs-spin.md — Is the lateral-RCS spin physical?

**Status:** DONE (2026-10-10). Not physical: stock RCS nozzle directions never resolved, and once they did they
ignored the part's orientation. Both fixed; the lateral spin falls from 1.38 to 0.12 rad/s.
**Branch:** `144-lateral-rcs-spin`
**Fixes:** known-bugs "Lateral RCS translation spins the Super-Heavy Lander" (plan 143).

## Goal

Decide, from the craft's own geometry, whether 5 s of full right-translate on the stock `Super-Heavy Lander` should
yaw it to 1.38 rad/s. Fix the coupled torque if its arm or sign is wrong.

## Solution

1. Per nozzle, in the vessel frame: position relative to the CoM, thrust direction and thrust; which fire for a right
   command and at what duty. Sum r × F by hand (a corpus-guarded test with the real craft and catalogue) and compare
   with `TranslationForce`'s `coupledTorque`, and with the yaw acceleration implied by 1.38 rad/s in 5 s and the
   craft's moment of inertia.
2. If they agree, the spin is the craft's (ports above the CoM): record it and close. If not, fix it with a test.

## Outcome

- **Diagnosis.** The hand sum Σ r × F equals `coupledTorque` (0, −15,047, 83) N·m, so the coupling arithmetic is right.
  With I = 54,325 kg·m² it predicts 1.38 rad/s after 5 s, which is the measured value. The thrusters were wrong:
  - **`RcsData` read `model` only from the PART node.** 6 of the 8 stock RCS parts declare it in a `MODEL { model = … }`
    child, so no direction resolved. All 17 ports fell back to the omnidirectional pool and each pushed its full
    thrust along the command from its part origin.
  - **`BuildRcsThrusters` took model-frame directions without the part's orientation.** Every `linearRcs` pushed
    body −Y.
- **Fix.**
  - `RcsData.BuildByPartName` reads the model from the first `MODEL` child when the PART node has none.
  - `BuildRcsThrusters` rotates each nozzle direction by `CraftAssembly.AssemblyToBodyOrientation(part pose)`.
- **Tests.**
  - `LateralRcsSpin144Tests`, three tests, two corpus-guarded:
    - the per-nozzle table, with hand Σ r × F = `coupledTorque`;
    - the ports resolve at least 4 distinct directions;
    - a turned block pushes along its turned direction.
  - `RcsDataTests.BuildByPartName_reads_the_model_from_a_MODEL_child_node`.
  - `dotnet test`: Data 723, Sim 2013. No test moved.
- **Live, `Super-Heavy Lander`** in a 100 km orbit, assist off, 5 s each (spin carried over between runs):

  | Command | Δv from RCS (forward / up / right) | Spin added | RCS used |
  |---|---|---|---|
  | right | 1.35 m/s (−0.22 / −0.13 / **1.33**) | 0.118 rad/s (was 1.38) | 11.4 kg |
  | forward | 0.35 m/s (**0.35** / 0.00 / 0.00) | ~0.004 rad/s | 6.4 kg |
  | up | 1.32 m/s (−0.21 / **1.19** / 0.51) | 0.12 rad/s roll | 11.4 kg |
  | pitch | 0.09 m/s residual | rate reaches 0.785 rad/s | 7.1 kg |
  | roll | 0.06 m/s residual | rate reaches 0.785 rad/s | 5.5 kg |

  Each command now pushes along itself. Forward is weak because few ports face aft on this lander; the 10.36 m/s
  measured in plan 143 came from the omnidirectional fallback.
- **Left open** (known-bugs "RCS nozzle geometry approximations"):
  - arms are measured to the part origin, not to the nozzle transform;
  - three legacy parts (`mesh = x.mu`) still resolve no direction;
  - the force sign convention (along the model's forward axis) is unverified against a reference.
