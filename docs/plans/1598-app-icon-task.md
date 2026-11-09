# Task 1598: app icon

- [x] `godot/AppIcon/periapsis.svg`, original design, no outside material.
- [x] `tools/app-icon/make-icons.{gd,ps1,sh}`; regenerate `periapsis.png` and `periapsis.ico`.
- [x] `project.godot` (icon, windows native icon, boot splash) and `export_presets.cfg` (Windows, macOS).
- [x] 0-warning `dotnet build godot/Periapsis.Godot.csproj`; `-harness version` run boots.
- [ ] First export on each platform: check the exe, bundle and desktop icons.
