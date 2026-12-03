// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text.RegularExpressions;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1684: the rich-text tags of the engine's text components (script reference: "Rich Text" for UI and IMGUI text, and the TextMeshPro tag list)
/// taken out of a caption or label before it reaches the GUI model, which draws plain text. SCANsat's drop-down items read
/// <c>&lt;size=14&gt;Altimetry</c> on the screen and in every comparison. Only the tag names those components know are removed, so a text that
/// merely holds a '&lt;' (a comparison, "&lt;none&gt;") is kept; typed text (a text field) is never stripped.
/// </summary>
public static partial class RichTextMarkup
{
    [GeneratedRegex(@"</?(?:b|i|u|s|size|color|colour|font|material|quad|align|alpha|cspace|indent|line-height|line-indent|link|lowercase|uppercase|smallcaps|margin|mark|mspace|nobr|noparse|page|pos|rotate|sprite|style|sub|sup|voffset|width)(?:=[^<>]*)?>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Tag();

    /// <summary>The text with the known rich-text tags removed (null as empty).</summary>
    public static string Strip(string? text) => string.IsNullOrEmpty(text) || text.IndexOf('<') < 0 ? text ?? "" : Tag().Replace(text, "");
}
