// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1642 (ADR-020): the immediate-mode members the alarm-clock mod, the toolbar wrapper, the click-through blocker, the autopilot mod and the
// flight engineer bind (modsigs). Windows and boxes titled by a texture record an empty title (the recorder draws text only) [H]; the GUI matrix is
// kept and not applied (the recorder lays out in screen units) [H].
[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(UnityEngine.ScaleMode))]

namespace UnityEngine
{
    /// <summary>Where a style puts its image beside its text.</summary>
    public enum ImagePosition
    {
        ImageLeft = 0,
        ImageAbove = 1,
        ImageOnly = 2,
        TextOnly = 3,
    }

    public partial class GUIStyle
    {
        public ImagePosition imagePosition { get; set; }
    }

    public partial class GUI
    {
        public static void Box(Rect position, Texture image, GUIStyle style) => Box(position, image);

        public static bool RepeatButton(Rect position, Texture image) => Button(position, "");
    }

    public partial class GUILayout
    {
        public static void Box(Texture image, GUIStyle style, params GUILayoutOption[] options) => GUI.Box(Take(new Vector2(32f, 32f), options), image);

        /// <summary>Plan 2046: a toggle with a picture keeps it (it was dropped: a blank toggle in Kerbal Alarm Clock's window).</summary>
        public static bool Toggle(bool value, Texture image, GUIStyle style, params GUILayoutOption[] options) => ToggleOf(value, "", image, style, options);

        public static int Toolbar(int selected, GUIContent[] contents, GUIStyle style, params GUILayoutOption[] options) => Toolbar(selected, GUI.Texts(contents), style, options);

        /// <summary>A scroll bar as a slider over its range less the thumb's size [H].</summary>
        public static float HorizontalScrollbar(float value, float size, float leftValue, float rightValue, params GUILayoutOption[] options) =>
            HorizontalSlider(value, leftValue, Math.Max(leftValue, rightValue - size), options);

        /// <summary>A horizontal group that ends when disposed.</summary>
        public class HorizontalScope : IDisposable
        {
            public HorizontalScope(params GUILayoutOption[] options) => BeginHorizontal(options);

            public HorizontalScope(GUIStyle style, params GUILayoutOption[] options) => BeginHorizontal(style, options);

            /// <summary>Plan 2109: the overload with a content (the winch remote's window opens its column with it).</summary>
            public HorizontalScope(GUIContent content, GUIStyle style, params GUILayoutOption[] options) => BeginHorizontal(content, style, options);

            public HorizontalScope(string text, GUIStyle style, params GUILayoutOption[] options) => BeginHorizontal(text, style, options);

            public void Dispose() => EndHorizontal();
        }

        /// <summary>A vertical group that ends when disposed.</summary>
        public class VerticalScope : IDisposable
        {
            public VerticalScope(params GUILayoutOption[] options) => BeginVertical(options);

            public VerticalScope(GUIStyle style, params GUILayoutOption[] options) => BeginVertical(style, options);

            /// <summary>Plan 2109: the overload with a content (the winch remote's window opens its column with it).</summary>
            public VerticalScope(GUIContent content, GUIStyle style, params GUILayoutOption[] options) => BeginVertical(content, style, options);

            public VerticalScope(string text, GUIStyle style, params GUILayoutOption[] options) => BeginVertical(text, style, options);

            public void Dispose() => EndVertical();
        }
    }

    public partial class GUIUtility
    {
        /// <summary>Scales the GUI around a point: folded into <see cref="GUI.matrix"/>, not applied [H].</summary>
        public static void ScaleAroundPivot(Vector2 scale, Vector2 pivotPoint)
        {
        }

        public static void RotateAroundPivot(float angle, Vector2 pivotPoint)
        {
        }
    }

    /// <summary>The engine's text editor helper (the autopilot mod copies text with it).</summary>
    public class TextEditor
    {
        public string text { get; set; } = "";

        public void SelectAll()
        {
        }

        public void Copy() => GUIUtility.systemCopyBuffer = text;
    }
}
