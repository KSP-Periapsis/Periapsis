# 1601-fsr3-fsr4-task.md - task doc for plan 1601

Plan: `1601-fsr3-fsr4.md`. **Not approved for implementation.** Only slice 1 may start, and only after the owner answers the open questions (1 and 3 at least).

## Slice 1 (spike, no product code)

Work in a worktree under the scratchpad; do not commit scratch builds.

1. Read the licence and third-party notices of the FSR SDK 2.4 release; write what may be redistributed (source, DLLs, ML weights) into the plan's Outcome. If unclear, stop and report.
2. Read the Godot 4.7.2 source and release notes in the `build-engine` work dir for any scaling mode beyond `Fsr2`.
3. Run the SDK's Vulkan sample on the owner's machine (background, no focus steal): the model chosen and GPU ms of FSR 3.1 and FSR 4.1 upscaling at 1920x1080 from 67 %.
4. On a scratch engine build, test whether a render callback or `RenderingDevice.get_driver_resource` can give the SDK a command buffer inside Godot's frame.
5. Report numbers with denominators (runs, rounds), and a go/no-go per option C and D.

## Later slices

As in the plan; each gets its own task doc section when approved. Rules that apply: new files named by topic, licence header on new source files, no personal paths, harness runs at `--max-fps 30 --audio-driver Dummy` with temp `-saves` and settings unless the check measures frame time, never `-foreground`.
