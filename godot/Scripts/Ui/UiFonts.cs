// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using Godot;

namespace Periapsis.GodotHead.Ui;

/// <summary>
/// Plan 1546: the UI font's fallbacks. Godot's built-in default font (Open Sans) covers Latin, Greek and Cyrillic, so the Russian text of the string tables
/// needs nothing; Chinese is not in it. Godot's own system fallback finds a CJK font on a normal desktop, but a machine with no system font for the script
/// (a minimal Linux, a container) would draw boxes, so the game carries <c>Droid Sans Fallback</c> (Apache-2.0, <c>NOTICE</c>) as the last fallback of the
/// default font. A system font still serves a script it does not hold (Japanese kana, Korean).
/// </summary>
public static class UiFonts
{
    private static bool _installed;

    /// <summary>Adds the bundled CJK fallback to the theme's default font. Idempotent; call once at start, on the main thread.</summary>
    public static void Install()
    {
        if (_installed)
            return;
        _installed = true;
        if (System.Environment.GetEnvironmentVariable("PERIAPSIS_NO_FALLBACK_FONT") == "1")
            return; // a check's negative control: the report's missingGlyphsOnScreen then lists what only a system font would draw
        using var stream = typeof(UiFonts).Assembly.GetManifestResourceStream("fonts/DroidSansFallback.woff2");
        if (stream is null)
        {
            GD.PushWarning("[Periapsis.Godot] the bundled fallback font is missing from the build");
            return;
        }
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        var fallback = new FontFile { Data = memory.ToArray(), AllowSystemFallback = true, Antialiasing = TextServer.FontAntialiasing.Gray };
        ThemeDB.FallbackFont.Fallbacks = new Godot.Collections.Array<Font>(ThemeDB.FallbackFont.Fallbacks) { fallback };
    }
}
