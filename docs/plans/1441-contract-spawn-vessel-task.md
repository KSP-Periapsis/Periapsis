# Task 1441: SpawnVessel and Monolith

Plan: `1441-contract-spawn-vessel.md`. Implement the `SpawnVessel` behaviour (host call to put a craft file in orbit or on the ground, removal when the contract ends) and the `Monolith` parameter in the contract-config runtime; keep the quick tier and the config tests green; the corpus test asserts every type playable; godot builds with 0 warnings.

Done when: `ConfigContractVesselTests` and the session test pass, the corpus meter reads 105 of 105 with the modded copy, no new warnings.
