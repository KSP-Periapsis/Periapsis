# 1601-fsr3-fsr4-task.md - task doc for plan 1601

Plan: `1601-fsr3-fsr4.md` (revised 2026-11-10). **Not approved for implementation.** Only slice 1 may start, and only after the owner's go-ahead.

## Slice 1 (spike: upscaler engine branch, no product code)

Work in a worktree under the scratchpad; do not commit scratch builds, and never commit vendor DLLs or NVIDIA headers.

1. In the engine work dir of `godot/build-engine.ps1`, make a test branch: Godot PR #114670 (custom upscaler API) cherry-picked, then bekaIva/godot #6 (XeSS) and #7 (DLSS) on top. Keep the double-precision build and the local package folder rules of `godot/README.md`.
2. Libraries (`libxess.dll`, the DLSS library) are loaded at run time only if present; one quality-setting entry each, shown only where available (ADR-015).
3. Report: does it build, does the editor and a harness run start, does the known project-setting gap of #114670 need our own hook, which Vulkan features the iGPU reports (XeSS needs shaderIntegerDotProduct, shaderStorageReadWithoutFormat, mutableDescriptorType).

## Slice 2 (measure)

Owner's AMD iGPU: XeSS vs FSR 2.2 vs native. Owner's son's RTX 3070: DLSS. GPU and CPU ms as ratios within one run, `PERIAPSIS_AB_REPS` rounds, stock-part craft then the 600-part craft; `-harness tick-smooth`; screenshots (plume, smoke, orbit lines, haze, sun high). Report numbers with denominators and a go/no-go per upscaler.

## Slices 3 to 5

Shipping decision (bundle with licence files and attribution, or user-supplied); FSR 3/4 only after upstream moves FSR 3 onto the upscaler API; frame generation not planned. Each gets its own task doc section when approved.

Rules that apply: new files named by topic, licence header on new source files, no personal paths, harness runs at `--max-fps 30 --audio-driver Dummy` with temp `-saves` and settings unless the check measures frame time, never `-foreground`. Licence readings in the plan are not legal advice.
