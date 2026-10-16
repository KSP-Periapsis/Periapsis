# godot-settings-resolution-shadows — settings: resolution with revert, shadow quality levels

**Goal.** The Godot Graphics page gets a resolution list with the revert-in-N-seconds countdown and Off/Low/Medium/High shadow quality (`SettingsPaneUI.cs`, `GraphicsSettingsApplier.cs`). Move the quality-level table to `data/Settings` first. **Done when.** Settings round-trip through the shared file and the Unity head reads the same values.

From the parity audit ([`../godot/parity-audit.md`](../godot/parity-audit.md), plan 307).
