// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;

/// <summary>
/// Plan 1622: named colours (6 corpus DLLs; SystemHeat's settings read them in a type initialiser). The class name is the public xkcd colour survey's,
/// so each getter is that survey's published value for its name (xkcd.com/color/rgb.txt, public domain) [P: that the game's class uses the survey's
/// values]. Only the names the corpus references are here.
/// </summary>
public static partial class XKCDColors
{
    private static Color H(int rgb) => new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f, 1f);

    public static Color A(Color c, float alpha) => new Color(c.r, c.g, c.b, alpha);

    public static Color Algae => H(0x54ac68);
    public static Color Amber => H(0xfeb308);
    public static Color Aqua => H(0x13eac9);
    public static Color ArmyGreen => H(0x4b5d16);
    public static Color BlueGrey => H(0x607c8e);
    public static Color BrightCyan => H(0x41fdfe);
    public static Color CamoGreen => H(0x526525);
    public static Color Cerulean => H(0x0485d1);
    public static Color DarkGreen => H(0x033500);
    public static Color DarkGrey => H(0x363737);
    public static Color DarkPurple => H(0x35063e);
    public static Color DarkTeal => H(0x014d4e);
    public static Color GrassGreen => H(0x3f9b0b);
    public static Color Green => H(0x15b01a);
    public static Color Lemon => H(0xfdff52);
    public static Color LightGrey => H(0xd8dcd6);
    public static Color LightIndigo => H(0x6d5acf);
    public static Color LightRed => H(0xff474c);
    public static Color Magenta => H(0xc20078);
    public static Color Marigold => H(0xfcc006);
    public static Color Mauve => H(0xae7181);
    public static Color Orange => H(0xf97306);
    public static Color OrangeRed => H(0xfd411e);
    public static Color Puce => H(0xa57e52);
    public static Color PukeGreen => H(0x9aae07);
    public static Color PurpleGrey => H(0x866f85);
    public static Color PurplyPink => H(0xf075e6);
    public static Color Red => H(0xe50000);
    public static Color Reddish => H(0xc44240);
    public static Color RustRed => H(0xaa2704);
    public static Color Saffron => H(0xfeb209);
    public static Color Sage => H(0x87ae73);
    public static Color SlateGrey => H(0x59656d);
    public static Color White => H(0xffffff);
    public static Color Yellow => H(0xffff14);
    public static Color YellowBrown => H(0xb79400);
    public static Color YellowGreen => H(0xc0fb2d);
    // Plan 1865 (KIS's pointer reads these in its type initialiser): the survey's values for the three names, as the others above [P].
    public static Color LightOrange => H(0xfdaa48);
    public static Color Periwinkle => H(0x8e82fe);
    public static Color SeaGreen => H(0x53fca1);

    /// <summary>Colour to text.</summary>
    public static class ColorTranslator
    {
        private static int B(float v) => (int)Math.Round(Math.Max(0f, Math.Min(1f, v)) * 255f);

        /// <summary>"#RRGGBBAA" [H: the prefix and case].</summary>
        public static string ToHexA(Color c) => "#" + B(c.r).ToString("X2") + B(c.g).ToString("X2") + B(c.b).ToString("X2") + B(c.a).ToString("X2");

        /// <summary>
        /// Plan 1904: the game's colour text parser. Kopernicus's colour parser (<c>ColorParser.SetFromString</c>, its <c>#</c> branch) calls
        /// <c>XKCDColors.ColorTranslator.FromHtml</c> (the reference names this nested type); with it missing, Eeloo's colour value threw "Method not
        /// found". Takes <c>#RGB</c>, <c>#RGBA</c>, <c>#RRGGBB</c> or <c>#RRGGBBAA</c>, alpha 1 when absent [H: the formats the game accepts].
        /// </summary>
        public static Color FromHtml(string htmlColor)
        {
            if (htmlColor == null)
                throw new ArgumentNullException(nameof(htmlColor));
            var hex = htmlColor.Trim();
            if (hex.StartsWith("#", StringComparison.Ordinal))
                hex = hex.Substring(1);
            if (hex.Length == 3 || hex.Length == 4)
            {
                var expanded = new System.Text.StringBuilder();
                foreach (var ch in hex)
                    expanded.Append(ch).Append(ch);
                hex = expanded.ToString();
            }
            if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, System.Globalization.CultureInfo.InvariantCulture, out var value))
                throw new FormatException("Not a colour: " + htmlColor);
            var rgba = hex.Length == 6 ? (value << 8) | 0xFFu : value;
            return new Color(((rgba >> 24) & 0xFF) / 255f, ((rgba >> 16) & 0xFF) / 255f, ((rgba >> 8) & 0xFF) / 255f, (rgba & 0xFF) / 255f);
        }
    }
}
