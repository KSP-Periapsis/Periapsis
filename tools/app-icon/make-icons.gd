# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
#
# Renders the app icon (plan 1598). Run through make-icons.ps1 / make-icons.sh with the double-precision editor:
#   godot --headless --script make-icons.gd -- <icon.svg> <out dir>
# Writes <out>/periapsis.png (256 px) and <out>/periapsis.ico (PNG-compressed entries 16..256), plus
# <out>/preview-<size>.png for each size when a third argument "preview" is given.
extends SceneTree

const SIZES := [16, 24, 32, 48, 64, 128, 256]

func _init() -> void:
	var args := OS.get_cmdline_user_args()
	var svg := FileAccess.get_file_as_string(args[0])
	var out := args[1]
	var preview := args.size() > 2 and args[2] == "preview"
	var pngs := {}
	for s in SIZES:
		var img := Image.new()
		img.load_svg_from_string(svg, float(s) / 256.0)
		if img.get_width() != s:
			img.resize(s, s, Image.INTERPOLATE_LANCZOS)
		img.convert(Image.FORMAT_RGBA8)
		pngs[s] = img.save_png_to_buffer()
		if s == 256:
			img.save_png(out.path_join("periapsis.png"))
		if preview:
			img.save_png(out.path_join("preview-%d.png" % s))
	var f := FileAccess.open(out.path_join("periapsis.ico"), FileAccess.WRITE)
	f.store_16(0)
	f.store_16(1)
	f.store_16(SIZES.size())
	var offset := 6 + 16 * SIZES.size()
	for s in SIZES:
		var b: PackedByteArray = pngs[s]
		f.store_8(0 if s == 256 else s)
		f.store_8(0 if s == 256 else s)
		f.store_8(0)
		f.store_8(0)
		f.store_16(1)
		f.store_16(32)
		f.store_32(b.size())
		f.store_32(offset)
		offset += b.size()
	for s in SIZES:
		f.store_buffer(pngs[s])
	f.close()
	quit()
