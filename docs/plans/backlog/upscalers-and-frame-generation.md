# Backlog stub — upscalers and frame generation beyond FSR 2.2

**Goal.** Record the upscaling and frame-generation options looked at on 2026-10-21, so the decision can be revisited
without repeating the research. Decision then (owner): focus on Godot's built-in FSR 2.2 (the FSR 2.2 plan) and revisit
the options below later.

> **2026-11-10:** FSR 3 and FSR 4 are now planned in [`1601-fsr3-fsr4.md`](../1601-fsr3-fsr4.md) (AMD's SDK 2.4 added Vulkan on 2026-10-28). The rows below are the 2026-10-21 research; DLSS and the driver options stay here.

## Options seen

| Option | What it is | Why not now |
|---|---|---|
| Godot built-in FSR 1 / FSR 2.2 | FSR 1 (spatial) since Godot 4.0, FSR 2.2 (temporal) since 4.2 | Chosen: FSR 2.2 is being added as a graphics option |
| AMD driver upgrade / AFMF | The owner reports the AMD driver can switch FSR 2-capable titles to FSR 3. AFMF is driver frame generation that needs nothing in the game | Nothing to build. Whether the driver upgrade covers FSR 2.2 titles (our understanding is it needs FSR 3.1) is unchecked |
| [kimmikimmikimmi/godot-fsr3-frame-gen-nexy](https://github.com/kimmikimmikimmi/godot-fsr3-frame-gen-nexy) | Experimental C++ GDExtension bridging Godot's RenderingDevice to the AMD FFX API for FSR 3 frame generation | Seen 2026-10-21: 3 commits, no releases, no stars. The author's status reads "i'm tired. that's all". Godot minor version, backends and GPUs are unstated. The licence conflicts (MIT in the sidebar, "All rights reserved" in the README). It would need a double-precision build to load in our engine |
| [NVIDIA-RTX/godot, branch `nvidia-pt-dlss`](https://github.com/NVIDIA-RTX/godot/tree/nvidia-pt-dlss) | NVIDIA's own full engine fork with DLSS (and, by the branch name, path tracing). The owner recalls it was launched in early form at GDC in March 2026 | It is an engine fork, so we would build and maintain our own double-precision C# engine from it and follow upstream through NVIDIA's merges. DLSS needs an RTX card, and the owner's laptop is AMD. The DLSS SDK licence terms need checking for an Apache-2.0 project. Its base Godot version, features and requirements were not visible on the repo page |

## Revisit when

- NVIDIA upstreams DLSS into Godot or ships it as a GDExtension.
- The FSR 3 extension (or another) reaches a release with stated Godot version, backends and a clear licence.

## Shared prerequisite

Correct motion vectors for everything that moves: terrain, haze, water, plumes, sky and orbit lines at space scales.
FSR 2.2 needs these, and so would DLSS and any FSR 3 frame generation. The FSR 2.2 plan does this work first.

## Note on frame generation

Frame generation needs a good base frame rate (roughly 60 fps) and adds input latency. It helps least where we are slowest
(the hub at Medium on integrated graphics, 600-part craft).
