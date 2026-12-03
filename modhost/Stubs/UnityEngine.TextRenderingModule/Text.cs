// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1617 (ADR-020): the text enums a mod's GUI style sets (Near Future Electrical, modsigs). Values are the engine vendor's public script
// reference order [P] (a mod compiles the number in; the reference lists them in this order and the stand-in reads them as the label only).
namespace UnityEngine
{
    public enum FontStyle
    {
        Normal = 0,
        Bold = 1,
        Italic = 2,
        BoldAndItalic = 3,
    }

    public enum TextAnchor
    {
        UpperLeft = 0,
        UpperCenter = 1,
        UpperRight = 2,
        MiddleLeft = 3,
        MiddleCenter = 4,
        MiddleRight = 5,
        LowerLeft = 6,
        LowerCenter = 7,
        LowerRight = 8,
    }

    /// <summary>
    /// A font (a name only; the head draws with its own). Plan 1634 (RasterPropMonitor builds its screen text from a font's glyphs): a fixed-advance
    /// font of the requested size whose glyphs all have a box and texture corners, so a mod's text layout runs; the numbers are [H] (no font is rasterised).
    /// </summary>
    public class Font : Object
    {
        public Font()
        {
        }

        public Font(string name) => this.name = name;

        public int fontSize { get; private set; } = 16;

        public int lineHeight => (int)System.Math.Ceiling(fontSize * 1.2);

        public int ascent => fontSize;

        public Material material { get; set; } = new Material((Shader)null) { name = "Font Material" };

        public static event System.Action<Font> textureRebuilt;

        internal static void PeriapsisRebuilt(Font f) => textureRebuilt?.Invoke(f);

        public static Font CreateDynamicFontFromOSFont(string fontname, int size) => new Font(fontname) { fontSize = size };

        public static string[] GetOSInstalledFontNames() => new[] { "Arial" };

        public static int GetMaxVertsForString(string str) => (str?.Length ?? 0) * 4 + 4;

        public void RequestCharactersInTexture(string characters, int size)
        {
        }

        public void RequestCharactersInTexture(string characters, int size, FontStyle style)
        {
        }

        public bool GetCharacterInfo(char ch, out CharacterInfo info) => GetCharacterInfo(ch, out info, fontSize, FontStyle.Normal);

        public bool GetCharacterInfo(char ch, out CharacterInfo info, int size, FontStyle style)
        {
            var w = (int)System.Math.Ceiling(size * 0.6);
            info = new CharacterInfo { index = ch, size = size, style = style, advance = w, minX = 0, maxX = w, minY = 0, maxY = size,
                uvBottomLeft = new Vector2(0f, 0f), uvBottomRight = new Vector2(1f, 0f), uvTopLeft = new Vector2(0f, 1f), uvTopRight = new Vector2(1f, 1f) };
            return true;
        }
    }

    /// <summary>Plan 1634: one glyph's box, advance and texture corners.</summary>
    public struct CharacterInfo
    {
        public int index;
        public int size;
        public FontStyle style;

        public int advance { get; set; }
        public int minX { get; set; }
        public int maxX { get; set; }
        public int minY { get; set; }
        public int maxY { get; set; }
        public Vector2 uvBottomLeft { get; set; }
        public Vector2 uvBottomRight { get; set; }
        public Vector2 uvTopLeft { get; set; }
        public Vector2 uvTopRight { get; set; }
    }

    /// <summary>Plan 1634: how lines of text align. Values [P]: the script reference order.</summary>
    public enum TextAlignment
    {
        Left = 0,
        Center = 1,
        Right = 2,
    }
}
