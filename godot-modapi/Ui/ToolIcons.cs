// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// The small monochrome icons of the tool rail and the warp bar (plan 267): project-authored SVG, white on transparent, drawn by Godot's
/// SVG loader at run time and tinted by the control that shows them (<see cref="UiTheme.IconTint"/>). Nothing here comes from the install.
/// </summary>
public static class ToolIcons
{
    /// <summary>The names of the icons.</summary>
    public const string Menu = "menu", StepBack = "step-back", StepForward = "step-forward", Drop = "drop", Bolt = "bolt",
        Sun = "sun", Resources = "resources", Manoeuvre = "manoeuvre", Transfer = "transfer", Crew = "crew", Vessels = "vessels", Overlays = "overlays",
        Fan = "fan", Message = "message", Info = "info", Contract = "contract", Science = "science", ScanMap = "scan", ScanSmallMap = "scan-small", ScanInstruments = "scan-instruments",
        // Plan 573: the vessel editor's toolbar.
        CentreOfMass = "com", CentreOfThrust = "cot", CentreOfLift = "col", Trash = "trash",
        // Plan 1426: the vessel type filter row.
        TypeCraft = "type-craft", TypeDebris = "type-debris", TypeFlag = "type-flag", TypeAsteroid = "type-asteroid";

    private const string Head = "<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 64 64' fill='none' stroke='white' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'>";

    private static readonly Dictionary<string, string> Svg = new()
    {
        [Menu] = Head + "<path d='M10 18h44M10 32h44M10 46h44'/></svg>",
        [StepBack] = Head + "<path d='M44 12 20 32l24 20z' fill='white'/><path d='M12 12v40'/></svg>",
        [StepForward] = Head + "<path d='M20 12l24 20-24 20z' fill='white'/><path d='M52 12v40'/></svg>",
        [Drop] = Head + "<path d='M32 6C22 22 14 31 14 42a18 18 0 0 0 36 0C50 31 42 22 32 6z' fill='white'/></svg>",
        [Fan] = Head + "<circle cx='32' cy='32' r='6' fill='white'/><path d='M32 26C30 14 36 6 44 8 46 16 40 24 32 26zM38 32C50 30 58 36 56 44 48 46 40 40 38 32zM32 38C34 50 28 58 20 56 18 48 24 40 32 38zM26 32C14 34 6 28 8 20 16 18 24 24 26 32z' fill='white' stroke-width='2'/></svg>",
        [Bolt] = Head + "<path d='M36 4 14 36h16l-4 24 24-34H34z' fill='white'/></svg>",
        [Sun] = Head + "<circle cx='32' cy='32' r='11' fill='white'/><path d='M32 6v8M32 50v8M6 32h8M50 32h8M13.6 13.6l5.7 5.7M44.7 44.7l5.7 5.7M13.6 50.4l5.7-5.7M44.7 19.3l5.7-5.7'/></svg>",
        [Resources] = Head + "<path d='M32 6C22 22 14 31 14 42a18 18 0 0 0 36 0C50 31 42 22 32 6z'/></svg>",
        [Manoeuvre] = Head + "<ellipse cx='32' cy='32' rx='26' ry='14' transform='rotate(-25 32 32)'/><circle cx='48' cy='23' r='5' fill='white'/></svg>",
        [Transfer] = Head + "<path d='M8 22h44M42 12l10 10-10 10M56 42H12M22 32 12 42l10 10'/></svg>",
        [Crew] = Head + "<circle cx='32' cy='20' r='10'/><path d='M12 54c0-12 9-18 20-18s20 6 20 18'/></svg>",
        // Plan 364: the message tool and the category icons of the message window.
        [Message] = Head + "<rect x='8' y='14' width='48' height='36' rx='5'/><path d='M8 20l24 18 24-18'/></svg>",
        [Info] = Head + "<circle cx='32' cy='32' r='24'/><path d='M32 28v16'/><circle cx='32' cy='19' r='2.5' fill='white'/></svg>",
        [Contract] = Head + "<path d='M16 8h24l10 10v38H16z'/><path d='M40 8v10h10M24 32h18M24 42h18'/></svg>",
        // Plan 1404: the scan map (a framed world map with a grid).
        [ScanMap] = Head + "<rect x='6' y='12' width='52' height='40' rx='4'/><path d='M6 32h52M32 12v40M19 12v40M45 12v40'/></svg>",
        // Plan 1443: the small scan map (a small framed map with one grid line each way).
        [ScanSmallMap] = Head + "<rect x='14' y='20' width='36' height='24' rx='3'/><path d='M14 32h36M32 20v24'/></svg>",
        // Plan 1416: the scan instruments (a gauge with a needle).
        [ScanInstruments] = Head + "<path d='M8 46a24 24 0 0 1 48 0'/><path d='M32 46 44 28'/><circle cx='32' cy='46' r='3' fill='white'/><path d='M12 54h40'/></svg>",
        [Science] = Head + "<path d='M26 8h12M28 8v18L12 52a4 4 0 0 0 4 6h32a4 4 0 0 0 4-6L36 26V8'/><path d='M20 42h24'/></svg>",
        [CentreOfMass] = Head + "<circle cx='32' cy='32' r='18'/><path d='M32 14v36M14 32h36'/><path d='M32 32m-18 0a18 18 0 0 1 18-18v18z' fill='white'/></svg>",
        [CentreOfThrust] = Head + "<path d='M32 6v34M20 20l12-14 12 14'/><path d='M20 48c4 4 8 6 12 10 4-4 8-6 12-10' stroke-width='4'/><circle cx='32' cy='44' r='3' fill='white'/></svg>",
        [CentreOfLift] = Head + "<path d='M6 38c10-6 18-20 26-22 8 2 16 16 26 22-8 4-18 4-26 8-8-4-18-4-26-8z'/><circle cx='32' cy='34' r='4' fill='white'/></svg>",
        [Trash] = Head + "<path d='M10 16h44M24 16V8h16v8M16 16l3 40h26l3-40M28 26v22M36 26v22'/></svg>",
        [Overlays] = Head + "<path d='M32 8 6 22l26 14 26-14z'/><path d='M6 34l26 14 26-14M6 44l26 14 26-14'/></svg>",
        [TypeCraft] = Head + "<path d='M32 6c8 10 10 22 8 36H24C22 28 24 16 32 6z'/><circle cx='32' cy='22' r='4' fill='white'/><path d='M24 42 14 54h12M40 42l10 12H38'/></svg>",
        [TypeDebris] = Head + "<path d='M10 14l16 4-6 14zM38 10l14 10-12 8zM30 40l18 6-10 12zM8 44l12 2-4 10z'/></svg>",
        [TypeFlag] = Head + "<path d='M16 58V8'/><path d='M16 10h34l-9 11 9 11H16' fill='white'/></svg>",
        [TypeAsteroid] = Head + "<path d='M18 14l16-6 16 10 6 18-10 16-18 6-16-12-4-16z'/><circle cx='28' cy='28' r='4'/><circle cx='42' cy='42' r='3'/></svg>",
        [Vessels] =Head +"<path d='M32 6c8 10 10 22 8 36H24C22 28 24 16 32 6z'/><path d='M24 42 14 54h12M40 42l10 12H38'/></svg>",
    };

    private static readonly Dictionary<string, ImageTexture?> Cache = new();

    /// <summary>The icon as a texture (cached), or null when the engine could not draw the SVG.</summary>
    public static ImageTexture? Get(string name)
    {
        if (Cache.TryGetValue(name, out var cached))
            return cached;
        ImageTexture? texture = null;
        if (Svg.TryGetValue(name, out var svg))
            texture = FromSvg(name, svg);
        Cache[name] = texture;
        return texture;
    }

    /// <summary>
    /// Plan 1808 pass A: builds an icon from a whole SVG document (a mod's icon, not one of the stock names). <paramref name="key"/> names the cache entry, so a mod's icon
    /// is drawn once however many rails and windows show it. Returns null when the engine cannot draw the document.
    /// </summary>
    public static ImageTexture? FromSvg(string key, string svg)
    {
        // Step 1: a drawn icon is kept under its key; the cache is shared with the stock names, so a mod must pick a key no stock name uses (the mod's id prefix does).
        if (Cache.TryGetValue(key, out var cached))
            return cached;
        // Step 2: the engine rasterises the SVG at the UI's icon scale (UiTheme.IconRasterScale), so an icon stays sharp at the interface scale.
        var image = new Image();
        ImageTexture? texture = null;
        if (image.LoadSvgFromString(svg, UiTheme.IconRasterScale) == Error.Ok)
            texture = ImageTexture.CreateFromImage(image);
        // Step 3: a failed draw is cached as null too, so a bad icon is not re-parsed every time a rail is built.
        Cache[key] = texture;
        return texture;
    }

    /// <summary>
    /// Plan 1808 pass A: wraps the body of a 64-unit icon (its paths and shapes) in the stock icon document (white strokes on transparent, like the stock icons), so a mod
    /// writes only what it draws. The body is the same markup the stock icons use.
    /// </summary>
    public static string Document(string body) => Head + body + "</svg>";
}
