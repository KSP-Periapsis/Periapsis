// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using UnityEngine;
using Periapsis.ModHost.Native.Gui;
using UnityEngine.UI;

// Plan 1625 (ADR-020): the text component names a compiled mod refers to (TMPro.*: B9PartSwitch, Contract Configurator, ModuleManager,
// RasterPropMonitor, SCANsat; members from the load census, which finds these references scoped to the game assembly). The text is kept and the canvas
// recorder draws it as a label (IPeriapsisLabel); layout sizes are estimates from the font size [H: no text is measured here].
namespace TMPro
{
    /// <summary>Text alignment (values: horizontal bits 1 left, 2 centre, 4 right, 8 justified, 16 flush, 32 geometry centre; vertical bits 256 top, 512 middle,
    /// 1024 bottom, 2048 baseline, 4096 midline, 8192 capline; the published TextMeshPro source order [P]).</summary>
    public enum TextAlignmentOptions
    {
        TopLeft = 257,
        Top = 258,
        TopRight = 260,
        TopJustified = 264,
        Left = 513,
        Center = 514,
        Right = 516,
        Justified = 520,
        BottomLeft = 1025,
        Bottom = 1026,
        BottomRight = 1028,
        BottomJustified = 1032,
        BaselineLeft = 2049,
        Baseline = 2050,
        BaselineRight = 2052,
        MidlineLeft = 4097,
        Midline = 4098,
        MidlineRight = 4100,
        CaplineLeft = 8193,
        Capline = 8194,
        CaplineRight = 8196,
    }

    /// <summary>Font styles (flags, the published source's values [P]).</summary>
    [Flags]
    public enum FontStyles
    {
        Normal = 0,
        Bold = 1,
        Italic = 2,
        Underline = 4,
        LowerCase = 8,
        UpperCase = 16,
        SmallCaps = 32,
        Strikethrough = 64,
        Superscript = 128,
        Subscript = 256,
        Highlight = 512,
    }

    /// <summary>A font asset (by name only).</summary>
    public class TMP_FontAsset : ScriptableObject
    {
    }

    /// <summary>The base text component.</summary>
    public partial class TMP_Text : MaskableGraphic, IPeriapsisLabel
    {
        public virtual string text { get; set; } = "";

        public float fontSize { get; set; } = 36f;

        public TextAlignmentOptions alignment { get; set; } = TextAlignmentOptions.TopLeft;

        public FontStyles fontStyle { get; set; }

        public TMP_FontAsset font { get; set; }

        public bool enableWordWrapping { get; set; } = true;

        public bool isOverlay { get; set; }

        public bool richText { get; set; } = true;

        public float lineSpacing { get; set; }

        public Color32 outlineColor { get; set; }

        public float outlineWidth { get; set; }

        public bool autoSizeTextContainer { get; set; }

        public bool m_isAlignmentEnumConverted;

        private Material _material;

        public Material fontMaterial
        {
            get => _material ??= new Material((Shader)null) { name = "TMP font material" };
            set => _material = value;
        }

        public Material fontSharedMaterial
        {
            get => fontMaterial;
            set => _material = value;
        }

        public float alpha
        {
            get => color.a;
            set => color = new Color(color.r, color.g, color.b, value);
        }

        private int Lines => string.IsNullOrEmpty(text) ? 0 : text.Split('\n').Length;

        /// <summary>Estimated: lines times 1.2 font sizes [H].</summary>
        public float preferredHeight => Lines * fontSize * 1.2f;

        /// <summary>Estimated: the longest line's characters times half a font size [H].</summary>
        public float preferredWidth
        {
            get
            {
                var longest = 0;
                foreach (var l in (text ?? "").Split('\n'))
                    longest = Math.Max(longest, l.Length);
                return longest * fontSize * 0.5f;
            }
        }

        public Vector2 GetPreferredValues(string value, float width, float height)
        {
            var keep = text;
            text = value;
            var w = preferredWidth;
            var h = preferredHeight;
            text = keep;
            return new Vector2(w, h);
        }

        public Bounds textBounds => new Bounds(Vector3.zero, new Vector3(preferredWidth, preferredHeight, 0f));

        string IPeriapsisLabel.PeriapsisText => text;

        int IPeriapsisLabel.PeriapsisFontSize => (int)Math.Round(fontSize);

        bool IPeriapsisLabel.PeriapsisBold => (fontStyle & FontStyles.Bold) != 0;

        int IPeriapsisLabel.PeriapsisAlignment
        {
            get
            {
                var a = (int)alignment;
                var col = (a & 4) != 0 ? 2 : (a & 2) != 0 ? 1 : 0;
                var row = (a & 256) != 0 ? 0 : (a & 1024) != 0 ? 2 : 1;
                return row * 3 + col;
            }
        }
    }

    /// <summary>Text on a canvas.</summary>
    public class TextMeshProUGUI : TMP_Text
    {
        public TextMeshProUGUI()
        {
        }

        protected override void Awake()
        {
            base.Awake();
        }
    }

    /// <summary>Text in the world.</summary>
    public class TextMeshPro : TMP_Text
    {
    }

    /// <summary>A text input field: the text it holds and its settings; typing is not routed to it [H].</summary>
    public partial class TMP_InputField : Selectable
    {
        public enum ContentType
        {
            Standard = 0,
            Autocorrected = 1,
            IntegerNumber = 2,
            DecimalNumber = 3,
            Alphanumeric = 4,
            Name = 5,
            EmailAddress = 6,
            Password = 7,
            Pin = 8,
            Custom = 9,
        }

        public class OnChangeEvent : UnityEngine.Events.UnityEvent<string>
        {
        }

        private string _text = "";

        public TMP_InputField()
        {
        }

        public string text
        {
            get => _text;
            set
            {
                if (_text == (value ?? ""))
                    return;
                _text = value ?? "";
                onValueChanged.Invoke(_text);
            }
        }

        public OnChangeEvent onValueChanged { get; } = new OnChangeEvent();

        public bool isFocused => false;

        public float caretBlinkRate { get; set; } = 0.85f;

        public int caretWidth { get; set; } = 1;

        public int characterLimit { get; set; }

        public ContentType contentType { get; set; }

        public TMP_FontAsset fontAsset { get; set; }

        public Graphic placeholder { get; set; }

        public bool readOnly { get; set; }

        public Color selectionColor { get; set; }

        public bool shouldHideMobileInput { get; set; }

        public TMP_Text textComponent { get; set; }

        public RectTransform textViewport { get; set; }
    }

    /// <summary>Extension helpers.</summary>
    public static class TMPro_ExtensionMethods
    {
        public static bool Compare(this Color32 a, Color32 b) => a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;
    }
}

/// <summary>Plan 1625: the game's mapping from the engine's text settings to TextMeshPro's.</summary>
public static class TMPProUtil
{
    public static TMPro.FontStyles FontStyle(UnityEngine.FontStyle style) => style switch
    {
        UnityEngine.FontStyle.Bold => TMPro.FontStyles.Bold,
        UnityEngine.FontStyle.Italic => TMPro.FontStyles.Italic,
        UnityEngine.FontStyle.BoldAndItalic => TMPro.FontStyles.Bold | TMPro.FontStyles.Italic,
        _ => TMPro.FontStyles.Normal,
    };

    public static TMPro.TextAlignmentOptions TextAlignment(TextAnchor anchor) => anchor switch
    {
        TextAnchor.UpperLeft => TMPro.TextAlignmentOptions.TopLeft,
        TextAnchor.UpperCenter => TMPro.TextAlignmentOptions.Top,
        TextAnchor.UpperRight => TMPro.TextAlignmentOptions.TopRight,
        TextAnchor.MiddleLeft => TMPro.TextAlignmentOptions.Left,
        TextAnchor.MiddleCenter => TMPro.TextAlignmentOptions.Center,
        TextAnchor.MiddleRight => TMPro.TextAlignmentOptions.Right,
        TextAnchor.LowerLeft => TMPro.TextAlignmentOptions.BottomLeft,
        TextAnchor.LowerCenter => TMPro.TextAlignmentOptions.Bottom,
        _ => TMPro.TextAlignmentOptions.BottomRight,
    };
}
