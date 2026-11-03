# 1422 task: docking latch tolerance

1. Add `LatchSpec`, `CanLatch` to `sim/Physics/DockingMagnet.cs`.
2. Gate `_pendingAutoCaptureIndex` in `DemoFreePlaySession.ApplyDockingMagnet` on `CanLatch` with the pair's stricter spec.
3. Unit test; run quick tier, the docking tests and the `docking` harness; 0 new warnings.
