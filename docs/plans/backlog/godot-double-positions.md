# Godot head: double-precision positions end to end

**Goal.** The Godot head already runs on a double-precision engine build (plan 258) but still consumes the
camera-local float32 snapshots. Use 64-bit positions all the way from sim to scene and measure whether the
floating-origin rebasing can go.

**Measure.** Jitter of a vessel in a 600 km orbit and on the pad far from the origin, with and without rebasing;
the frame cost of double transforms. Record numbers, not impressions.

**Open question.** Whether `RenderFrameSnapshot` should gain a double-precision variant or the Godot head should
read sim state through another adapter. Either is a `sim/Presentation` contract change with two consumers.
