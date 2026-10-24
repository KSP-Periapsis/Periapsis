# Plan 637: the light-blue FuelTanksPlus tank (follow-up to plan 629)

**Branch:** `637-mod-albedo`

## Problem

The picture of plan 629 (a FuelTanksPlus stack on the pad) showed the tank light blue, which looked like a normal map drawn as the albedo or a wrong `texture =` override order in
`PartAssetResolver`.

## Finding

Not a texture fault. Checked in turn:

- **Albedo pick, all parts of both packs** (`ModAlbedo637Tests`): for every material, the `_MainTex` the model names, resolved with the part's texture lines, compared with the pre-629
  rule and tested for a normal-map file name.

| | parts | materials | with an albedo | albedo overridden by `texture =` | changed by the resolver | named like a normal map | albedo slot = bump slot |
|---|---|---|---|---|---|---|---|
| FuelTanksPlus | 48 | 134 | 134 | 61 | 0 | 0 | 0 |
| Mk2Expansion | 91 | 226 | 226 | 226 | 0 | 0 | 0 |
| stock install | 504 | - | 657 | - | 0 | - | - |

- **The texture itself**: the tank body's file (`TPtank1m-Specular.dds`, DXT5 512 x 512) decoded by hand is a brushed-white strip beside a teal block (the "Blue" variant); the body object's texture
  coordinates (`u 0.16-0.28, v 0.34-0.99`) lie wholly in the white strip, the `Blue` object's in the teal block, and Godot's image holds the same pixels (0.77 to 0.81 grey at 12 sample points of the body's
  region). The launched part shows the White and Zcaps objects only, opaque, with the albedo texture and no vertex tint.
- **The cause**: `PartHeatNodes` puts the hover highlight (the UI's cyan translucent material) on every mesh of the part under the cursor. The scenario's last editor click had left the cursor where the
  stack appears on screen in flight, so the picture was taken with the tank highlighted: the 12 meshes of the stack carried an overlay, the stock tank (elsewhere on screen) none.

## Change

- `editor-part-mods` moves the cursor off the vessel before the picture and checks that no mesh carries an overlay (`meshesWithOverlayAtPicture` 0); `-mods-stack a,b,c` (root first) picks the stack, so
  a stock tank can stand with a pack's. The JSON reports `launchedMeshesWithOverlay` and `launchedVisibleMeshes`.
- `ModAlbedo637Tests`: the table above as a test (the mod half on the modded copy, the stock half on the stock install).
- No change to `PartAssetResolver`, the texture cache or the model builder.

## Outcome

Picture at normal quality, a stock fuel tank above a FuelTanksPlus tank on the pad, cursor off the vessel: both read white (the pack's tank is the brushed white of its "Vega" variant); no cyan.
Run: `-harness editor-part-mods -mods-parts 0 -mods-stack fuelTank,TPtank1mL05625`, passed. The full 139-part cycle of plan 629 is unchanged code and was not rerun.
