# 1070 The KV capsule's cradle is a real jettisoned piece

**Fixes:** known-bugs "KV capsules: the released cradle is presentation only" (removed). Also removes the emptied backlog stub `electric-charge-part-two` (owner OK).

## Change

Plan 890 drew the cradle (the `Jettison` object of a KV capsule, `PartCradle`) as a head-only drifting copy; its mass stayed on the capsule and a reload drew it on the capsule again. Now, as with the original's `ModuleAnchoredDecoupler` (`partDecoupled = false`):

- **Sim.** When a stage or "decouple here" fires a capsule's decoupler and it lets go of something (its explosive node holds a child: `ExplosiveCuts` has an entry), `DemoFreePlaySession.ReleaseCradles` (before the split reads masses) calls `World.AddCradleDebris`: a new debris vessel whose one part is the capsule's part with `CradleOnly`, id `<capsule id>-cradle`, the cradle's mass, no tanks, at the capsule part's place with the vessel's velocity, its turning, plus `CradleDriftMetresPerSecond` (1.5, `[H]`) down the part's own -Y; the capsule gets the opposite momentum. The capsule's part loses the mass and gets `CradleReleased`; the vessel's dry mass and centre of mass follow (`CommitFreshPrimaryParts`, as a dropped fairing's panels do). `ClassifyNewPieces` types it Debris (a `CradleOnly` part is not a command part).
- **Mass `[H]`.** No config states the cradle's mass (`ModuleAnchoredDecoupler` has only `ejectionForce`, `anchorName`, `explosiveNodeID`, `partDecoupled`), so `PartCradle.MassFraction` = one tenth of the part's config mass (kv1Pod 75 kg, kv2Pod 150 kg, kv3Pod 225 kg), to be replaced by a reading. `LiveMassRefresh` and `BuildDryMassByInstanceId` subtract it for a part with `CradleReleased` (the capsule owns an EC tank, so the refresh would otherwise restore it) and take a `CradleOnly` part's own mass.
- **Save.** `cradleReleased = True` / `cradleOnly = True` on the saved PART (`World.BuildAssemblyPartNode`, `FlightSave`). A reload keeps the lighter capsule and the debris vessel.
- **Head.** `RenderPartSnapshot.CradleReleased/CradleOnly` go to `PartVisibility.Apply`: a released capsule does not draw the model's cradle object (applied last, after variants and switches), the cradle piece draws only that object. The head-only `CradleDebris` is removed; the debris vessel is drawn by the ordinary vessel path.

## Check

`KvCradleReleaseTests` (install, three capsules over a lone tank): kv1Pod part 770 -> 695 kg, kv2Pod 1520 -> 1370, kv3Pod 2270 -> 2045 (the cradle's 75/150/225 kg), the debris vessel (type Debris, own pid) weighs the cradle, a saved and reloaded world holds both with the flags and masses. `-harness staging -craft <kv2Pod over fuelTank>`: `cradleDebrisVessels` 1, `cradleDebrisKg` 150, `capsulePartKgBefore/After` 1520/1370, meshes drawn on the cradle piece 1 (all under the cradle object), elsewhere 0, on the capsule under the cradle object 0.
