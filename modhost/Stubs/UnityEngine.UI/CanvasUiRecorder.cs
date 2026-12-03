// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using Periapsis.ModHost.Native.Engine;
using UnityEngine;
using UnityEngine.UI;

// Plan 1621: the canvas UI stand-in's link to the GUI model (not a loader literal; no mod refers to it). At the end of each GUI pass every active root
// canvas becomes a draggable window of the same model the immediate-mode GUI records into, so the heads draw it with the same code. Plan 1622: a canvas
// the host made (UIMasterController's screen canvases) is not a window itself; each active object under it is (a mod parents its window there).
// Controls are placed by their RectTransforms: an element's rectangle is its anchors' share of its parent's rectangle plus its size and position,
// about its pivot (script reference: RectTransform), and a vertical or horizontal layout group stacks its active children by their preferred size,
// with its padding and spacing (script reference: VerticalLayoutGroup) [P: the basic rules; content size fitters, flexible sizes, child alignment and
// scroll offsets are not computed: H]. A control is keyed by its window and its path of child indices, and the head's answer for that key runs the
// control as the engine would (a click invokes onClick, a value sets isOn/value).
namespace Periapsis.ModHost.Native.Gui
{
    public static class CanvasUiRecorder
    {
        private const float Top = 24f;
        private static readonly Dictionary<Transform, (float X, float Y)> Positions = new Dictionary<Transform, (float, float)>();

        /// <summary>Plan 2033: the roots the player has dragged (their position is theirs, not the mod's anchor).</summary>
        private static readonly HashSet<Transform> MovedByPlayer = new HashSet<Transform>();

        /// <summary>Adds the recorder to the GUI passes (once).</summary>
        public static void Install()
        {
            if (!GuiRecorder.Contributors.Contains(Record))
                GuiRecorder.Contributors.Add(Record);
        }

        /// <summary>Forgets window positions (a fresh world).</summary>
        public static void Reset()
        {
            Positions.Clear();
            ScrollOffsets.Clear();
            ToolbarAnchors.Clear();
            MovedByPlayer.Clear();
            ButtonOwners.Clear();
            Relocated.Clear();
            OpenDropdowns.Clear();
            DropdownScroll.Clear();
        }

        /// <summary>
        /// Plan 2033: the points a toolbar button hands a mod as its window anchor (<c>GetAnchorUL</c>/<c>GetAnchorUR</c>, canvas units, y up), each with
        /// the button's rectangle (y up). A canvas root a mod moves to such a point opens beside its button (<see cref="BesideButton"/>).
        /// </summary>
        private static readonly Dictionary<(float X, float Y), (Rect Button, string Owner)> ToolbarAnchors = new Dictionary<(float, float), (Rect, string)>();

        /// <summary>
        /// Plan 2036: the toolbar button a root window belongs to (keyed by the root's owner and instance id), recorded when the root sits on its anchor.
        /// The head's close X presses that button (a second press, as the rail's does) to close the window.
        /// </summary>
        private static readonly Dictionary<(string Owner, int Id), string> ButtonOwners = new Dictionary<(string, int), string>();

        /// <summary>Plan 2036: the roots first shown over a head panel and moved off it (their place is kept, not the anchor's).</summary>
        private static readonly HashSet<Transform> Relocated = new HashSet<Transform>();


        /// <summary>Plan 2033: records that <paramref name="point"/> is the anchor of the button drawn at <paramref name="buttonRect"/> (y up), whose owner is <paramref name="owner"/>.</summary>
        public static void SetToolbarAnchor(float x, float y, Rect buttonRect, string owner = "") => ToolbarAnchors[(x, y)] = (buttonRect, owner ?? "");

        /// <summary>Plan 2036: the owner of the toolbar button a canvas window belongs to (its root's anchor was a button's), or null.</summary>
        public static string ButtonOwnerOf(string owner, int id) => ButtonOwners.TryGetValue((owner, id), out var button) ? button : null;

        /// <summary>Plan 2033: the button a root sits on (its position is the anchor a mod gave it), when one is known.</summary>
        private static bool AnchorButton(Transform root, out Rect button, out string owner)
        {
            var p = root.position;
            foreach (var kv in ToolbarAnchors)
                if (Math.Abs(kv.Key.X - p.x) < 0.5f && Math.Abs(kv.Key.Y - p.y) < 0.5f)
                {
                    button = kv.Value.Button;
                    owner = kv.Value.Owner;
                    return true;
                }
            button = default;
            owner = null;
            return false;
        }

        /// <summary>
        /// Plan 2033: the top-left corner (top-down screen pixels) of a window of <paramref name="w"/> x <paramref name="h"/> that opens beside a toolbar
        /// button: its right edge at the button's left edge, its top at the button's top, kept on the screen. The mod's own offset from its anchor
        /// (SystemHeat: 1,180 left and 810 up, for a 1,920 x 1,080 screen) puts the window off a smaller screen, so the side of the button is what counts.
        /// </summary>
        private static (float X, float Y) BesideButton(Rect button, float w, float totalHeight, Rect screen)
        {
            var top = screen.height - button.yMax;
            var x = Math.Max(0f, Math.Min(button.xMin - w, screen.width - w));
            var y = Math.Max(0f, Math.Min(top, screen.height - totalHeight));
            return (x, y);
        }

        /// <summary>Plan 1932: PERIAPSIS_MOD_LAPS=1 (with the frame profiler) times the canvas windows per root (<c>canvas.*</c>); off, the recorder is untimed.</summary>
        private static readonly bool ModLaps = System.Environment.GetEnvironmentVariable("PERIAPSIS_MOD_LAPS") == "1";

        private static EngineRuntime _candidatesRuntime;
        private static int _candidatesVersion = -1;
        private static List<GameObject> _candidates = new List<GameObject>();

        /// <summary>
        /// Plan 1941: the objects that carry a Canvas, in the order of the runtime's objects. The pass scanned every object (7,034 in a launch with the
        /// mods) and asked each for its Canvas every frame; the list is rebuilt only when an object is made or dropped or a component changes
        /// (<see cref="GameObject.ComponentVersion"/>). The pass still checks each candidate's own state (active, enabled, root), as before.
        /// </summary>
        private static List<GameObject> CanvasCandidates(EngineRuntime runtime)
        {
            if (ReferenceEquals(_candidatesRuntime, runtime) && _candidatesVersion == GameObject.ComponentVersion)
                return _candidates;
            var list = new List<GameObject>();
            foreach (var go in runtime.Objects)
                if (go != null && go.GetComponent<Canvas>() != null)
                    list.Add(go);
            _candidatesRuntime = runtime;
            _candidatesVersion = GameObject.ComponentVersion;
            _candidates = list;
            return list;
        }

        private static void Record()
        {
            var runtime = EngineRuntime.Current;
            if (runtime == null)
                return;
            // Plan 1932 (PERIAPSIS_MOD_LAPS=1): the scan of every object, and the windows laid out, timed apart.
            var traced = ModLaps && EngineRuntime.PeriapsisScopeSink is not null;
            var t0 = traced ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
            var windowTicks = 0L;
            var roots = 0;
            foreach (var go in CanvasCandidates(runtime))
            {
                if (go == null || !go.activeInHierarchy || go.GetComponent<Canvas>() is not Canvas canvas || !canvas.enabled || !canvas.isRootCanvas)
                    continue;
                roots++;
                var tw = traced ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                if (canvas.PeriapsisHostCanvas)
                {
                    foreach (Transform child in new List<Transform>(Children(canvas.transform)))
                        if (child != null && child.gameObject.activeSelf) // a destroyed window stays a child of the canvas object [H: not detached]
                            Window(child, ScreenRect());
                }
                else
                    Window(canvas.transform, ScreenRect());
                if (traced)
                {
                    var dt = System.Diagnostics.Stopwatch.GetTimestamp() - tw;
                    windowTicks += dt;
                    EngineRuntime.PeriapsisScopeSink?.Invoke("canvas.root " + go.name + " (" + canvas.transform.childCount + " children)", dt * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
                }
            }
            if (traced)
            {
                var f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                EngineRuntime.PeriapsisScopeSink?.Invoke("canvas.record-total", (System.Diagnostics.Stopwatch.GetTimestamp() - t0) * f);
                EngineRuntime.PeriapsisScopeSink?.Invoke("canvas.windows", windowTicks * f);
                EngineRuntime.PeriapsisCountSink?.Invoke("canvas.objects", runtime.Objects.Count);
                EngineRuntime.PeriapsisCountSink?.Invoke("canvas.roots", roots);
            }
        }

        private static Rect ScreenRect() => new Rect(0f, 0f, Screen.width, Screen.height);

        /// <summary>
        /// Plan 1684 (diagnostics): the objects under every live object named <paramref name="name"/>, one line each (depth, name, active, components),
        /// and every other root canvas's name, so a harness sees where a mod put what it made.
        /// </summary>
        public static List<string> Tree(string name)
        {
            var lines = new List<string>();
            var runtime = EngineRuntime.Current;
            if (runtime == null)
                return lines;
            foreach (var go in new List<GameObject>(runtime.Objects))
            {
                if (go == null)
                    continue;
                if (go.name == name)
                    Describe(go.transform, 0, lines);
                else if (go.GetComponent<Canvas>() is Canvas c && c.isRootCanvas)
                    lines.Add($"(root canvas '{go.name}' active={go.activeInHierarchy} enabled={c.enabled} host={c.PeriapsisHostCanvas} children={go.transform.childCount})");
            }
            return lines;
        }

        private static void Describe(Transform t, int depth, List<string> lines)
        {
            var parts = new List<string>();
            foreach (var c in t.gameObject.GetComponents<Component>())
                if (c != null && c is not Transform)
                    parts.Add(c.GetType().Name);
            lines.Add(new string(' ', depth * 2) + t.gameObject.name + (t.gameObject.activeSelf ? "" : " (inactive)") + " [" + string.Join(",", parts) + "]");
            var facts = LayoutFacts(t);
            if (facts.Length > 0)
                lines.Add(new string(' ', depth * 2 + 4) + facts);
            if (depth < 12)
                foreach (Transform k in new List<Transform>(Children(t)))
                    if (k != null)
                        Describe(k, depth + 1, lines);
        }

        /// <summary>
        /// Plan 2042 (diagnostics): the facts a layout reads from one object, one line: its rect (anchors, pivot, size, position), its layout group's flags
        /// and padding, its layout element's sizes, its size fitter, and a text's font size, wrap and best fit. Empty when it has none of them.
        /// </summary>
        public static string LayoutFacts(Transform t)
        {
            var parts = new List<string>();
            if (t is RectTransform rt)
                parts.Add($"rect a=({rt.anchorMin.x:F2},{rt.anchorMin.y:F2})-({rt.anchorMax.x:F2},{rt.anchorMax.y:F2}) p=({rt.pivot.x:F2},{rt.pivot.y:F2}) "
                    + $"size=({rt.sizeDelta.x:F1},{rt.sizeDelta.y:F1}) pos=({rt.anchoredPosition.x:F1},{rt.anchoredPosition.y:F1})");
            if (t.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is { } g)
            {
                var pad = g.padding ?? new RectOffset();
                parts.Add($"{g.GetType().Name}{(g.enabled ? "" : " (disabled)")} ctrl=({g.childControlWidth},{g.childControlHeight}) "
                    + $"force=({g.childForceExpandWidth},{g.childForceExpandHeight}) pad=({pad.left},{pad.right},{pad.top},{pad.bottom}) spacing={g.spacing:F1} align={g.childAlignment}");
            }
            if (t.gameObject.GetComponent<LayoutElement>() is { } le)
                parts.Add($"layoutElement min=({le.minWidth:F1},{le.minHeight:F1}) pref=({le.preferredWidth:F1},{le.preferredHeight:F1}) "
                    + $"flex=({le.flexibleWidth:F1},{le.flexibleHeight:F1}) ignore={le.ignoreLayout}");
            if (t.gameObject.GetComponent<ContentSizeFitter>() is { } csf)
                parts.Add($"fitter h={csf.horizontalFit} v={csf.verticalFit} enabled={csf.enabled}");
            if (t.gameObject.GetComponent<Text>() is { } txt)
                parts.Add($"text \"{Truncate(txt.text ?? "", 40)}\" size={txt.fontSize} overflowH={txt.horizontalOverflow} bestFit={txt.resizeTextForBestFit} "
                    + $"align={txt.alignment} enabled={txt.enabled}");
            return string.Join(" | ", parts);
        }

        private static string Truncate(string s, int max) => s.Length <= max ? s : s.Substring(0, max) + "...";

        // ---- layout ------------------------------------------------------------------------------------------------------------------------

        /// <summary>A RectTransform's rectangle inside its parent's (both y up, origin bottom left), by its anchors, size, position and pivot.</summary>
        internal static Rect Place(RectTransform rt, Rect parent)
        {
            var aMin = rt.anchorMin;
            var aMax = rt.anchorMax;
            var w = (aMax.x - aMin.x) * parent.width + rt.sizeDelta.x;
            var h = (aMax.y - aMin.y) * parent.height + rt.sizeDelta.y;
            var pivotX = parent.x + aMin.x * parent.width + (aMax.x - aMin.x) * parent.width * rt.pivot.x + rt.anchoredPosition.x;
            var pivotY = parent.y + aMin.y * parent.height + (aMax.y - aMin.y) * parent.height * rt.pivot.y + rt.anchoredPosition.y;
            return new Rect(pivotX - w * rt.pivot.x, pivotY - h * rt.pivot.y, Math.Max(0f, w), Math.Max(0f, h));
        }

        /// <summary>
        /// Plan 1789: a text's width in canvas units at a font size, measured by the head with the font it draws with. Unset (tests, the sim): an estimate
        /// of 0.55 em a character [H].
        /// </summary>
        public static Func<string, int, double> MeasureText
        {
            get => _measureText;
            set
            {
                _measureText = value;
                WrapCache.Clear(); // the widths it gives are the font's: a new measure gives new lines
            }
        }

        private static Func<string, int, double> _measureText;

        private static double MeasureOf(string s, int size) => _measureText != null ? _measureText(s, size) : s.Length * size * 0.55;

        /// <summary>
        /// Plan 1932: the word-wrapped lines of a text at a width and size, by (text, size, width). The layout asks again every GUI pass for the same texts,
        /// and each wrap measures every prefix of every line through the head's font (about 42 ms a frame for one dialog of a mod, plan 1932's profile);
        /// the same inputs give the same lines, so the answer is kept. Bounded: cleared when it holds <see cref="WrapCacheLimit"/> entries.
        /// </summary>
        private static readonly Dictionary<(string Text, int Size, float Width), List<string>> WrapCache = new Dictionary<(string, int, float), List<string>>();

        private const int WrapCacheLimit = 256;

        /// <summary>
        /// Plan 1789: the lines a text takes at a width (its word wrap, as a <c>Text</c> with a wrapping horizontal overflow). A text that does not wrap
        /// is its own one line. Callers read the list only (its count and its lines), so the cached list is shared.
        /// </summary>
        public static List<string> WrappedLines(Text t, float width)
        {
            var text = t.text ?? "";
            if (t.horizontalOverflow != HorizontalWrapMode.Wrap)
                return new List<string> { text };
            var size = t.fontSize > 0 ? t.fontSize : 12;
            var key = (text, size, width);
            if (WrapCache.TryGetValue(key, out var cached))
                return cached;
            var max = Math.Max(1.0, width - 4.0);
            var lines = new List<string>();
            foreach (var hard in text.Replace("\r", "").Split('\n'))
            {
                var rest = hard;
                while (rest.Length > 0 && MeasureOf(rest, size) > max)
                {
                    // The longest prefix that fits, broken at a space when it has one (as a word wrap does).
                    var fit = 1;
                    while (fit < rest.Length && MeasureOf(rest.Substring(0, fit + 1), size) <= max)
                        fit++;
                    var space = rest.LastIndexOf(' ', fit - 1, fit);
                    var cut = space > 0 ? space + 1 : fit;
                    lines.Add(rest.Substring(0, cut));
                    rest = rest.Substring(cut);
                }
                lines.Add(rest);
            }
            if (WrapCache.Count >= WrapCacheLimit)
                WrapCache.Clear();
            WrapCache[key] = lines;
            return lines;
        }

        /// <summary>
        /// Plan 2042 (plan 2040's rule on the uGUI path): a label whose text is at most 15 % wider than its slot on one line is drawn on that line at the largest
        /// size, down to 7, at which it fits; longer text wraps at the label's own size, as before. Returns the text the head draws and its font size.
        /// </summary>
        internal static (string Text, int Size) LabelLines(Text t, float width)
        {
            var wrapped = string.Join("\n", WrappedLines(t, width));
            if (WrappedLines(t, width).Count <= 1 || t.text.Contains('\n') || t.horizontalOverflow != HorizontalWrapMode.Wrap)
                return (wrapped, t.fontSize);
            var size = t.fontSize > 0 ? t.fontSize : 12;
            var room = Math.Max(1.0, width - 4.0);
            if (MeasureOf(t.text, size) > room * 1.15)
                return (wrapped, t.fontSize);
            var fit = size;
            while (fit > 7 && MeasureOf(t.text, fit) > room)
                fit--;
            return (t.text, fit);
        }

        /// <summary>Plan 1789: a text's height when it wraps at <paramref name="width"/>: its lines at 1.25 of the font size, plus 4 [H: the head's line step].</summary>
        internal static float TextHeight(Text t, float width)
        {
            var size = t.fontSize > 0 ? t.fontSize : 12;
            return WrappedLines(t, width).Count * size * 1.25f + 4f;
        }

        /// <summary>
        /// Plan 1789: a layout child's preferred height at the width it is given. A text that wraps is at least its set height and at least the height of
        /// its wrapped lines; other children are <see cref="Preferred"/>.
        /// </summary>
        private static float PreferredAt(Transform k, float width)
        {
            if (k.gameObject.GetComponent<LayoutElement>() is not { preferredHeight: >= 0f }
                && k.gameObject.GetComponent<Text>() is { enabled: true } t && !string.IsNullOrEmpty(t.text) && width > 0f)
            {
                // A text on one line keeps its set height (as before); only a text that wraps to more lines grows the child.
                if (WrappedLines(t, width).Count <= 1)
                    return Preferred(k, true);
                var set = k is RectTransform rt && rt.sizeDelta.y > 0.5f ? rt.sizeDelta.y : 0f;
                return Math.Max(set, TextHeight(t, width));
            }
            return Preferred(k, true);
        }

        private static float Preferred(Transform t, bool vertical)
        {
            var le = t.gameObject.GetComponent<LayoutElement>();
            if (le != null)
            {
                var p = vertical ? le.preferredHeight : le.preferredWidth;
                if (p >= 0f)
                    return p;
                var m = vertical ? le.minHeight : le.minWidth;
                // Plan 1628: on a layout group a min height is a floor under the group's own preferred height, not a replacement for it (the layout
                // system takes the larger [P]): SystemHeat's data panel has min height 0 and its rows lay below it. Leaves keep the min as before.
                if (m >= 0f && vertical && t.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is { enabled: true } lg)
                    return Math.Max(m, GroupPreferred(lg, t, true));
                if (m >= 0f)
                    return m;
            }
            // Plan 1624: a layout group's preferred size is its children's (script reference: a layout group is itself a layout element).
            // Heights only: our widths do not measure text (a 100-wide guess per label), and summed across a row they pushed Dynamic Battery Storage's
            // value column out of its window [H].
            if (vertical && t.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is { enabled: true } g)
                return GroupPreferred(g, t, vertical);
            // Plan 1628: a group's width is its children's when every one of them has a width of its own (a layout element, a set size or such a group):
            // SCANsat's big map row is a 90-wide toggle column and a 728-wide map box, no text to measure.
            if (!vertical && MeasuredWidth(t) is float mw)
                return mw;
            // Plan 2042: a text's preferred width is its one-line width, as the engine's Text gives it (a layout group sizes a label to its words). The 100
            // guess made "Power Generated" wrap in the DBS rows; a text with a width of its own still takes its measured width under a group.
            if (!vertical && OneLineWidth(t) is float tw)
                return tw;
            if (t is RectTransform rt)
            {
                var size = vertical ? rt.sizeDelta.y : rt.sizeDelta.x;
                if (size > 0.5f)
                    return size;
            }
            // A text line or a control without a size of its own.
            return vertical ? 22f : 100f;
        }

        /// <summary>
        /// Plan 1628: the preferred width of a layout group whose width needs no text measured, else null. Along a horizontal group every active child
        /// must give a width (a layout element's preferred or min width, a set size, or a group measured so); across a vertical group the widest child
        /// that gives one counts and a child that does not is taken to stretch (it adds nothing) [P: the script reference's preferred size of a layout
        /// group; the stretching child is H]. Padding and spacing as <see cref="GroupPreferred"/>.
        /// </summary>
        internal static float? MeasuredWidth(Transform t)
        {
            if (t.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is not { enabled: true } g)
                return null;
            var horizontal = g is HorizontalLayoutGroup;
            var pad = g.padding ?? new RectOffset();
            float sum = 0f, max = 0f;
            var n = 0;
            foreach (Transform k in new List<Transform>(Children(t)))
            {
                if (k == null || !k.gameObject.activeSelf || k.gameObject.GetComponent<LayoutElement>() is { ignoreLayout: true })
                    continue;
                var w = OwnWidth(k);
                if (w is null)
                {
                    if (horizontal)
                        return null;
                    continue;
                }
                sum += w.Value;
                max = Math.Max(max, w.Value);
                n++;
            }
            if (n == 0)
                return null;
            return (horizontal ? sum + Math.Max(0, n - 1) * g.spacing : max) + pad.left + pad.right;
        }

        /// <summary>
        /// Plan 2042: a text's width on one line at its font size (the widest of its lines, plus the 4 the wrap keeps back), or null when the object is not an
        /// enabled text with words in it. A text with a preferred width of its own has none of this: its layout element answers first.
        /// </summary>
        private static float? OneLineWidth(Transform t)
        {
            if (t.gameObject.GetComponent<Text>() is not { enabled: true } text || string.IsNullOrEmpty(text.text))
                return null;
            var size = text.fontSize > 0 ? text.fontSize : 12;
            var widest = 0.0;
            foreach (var line in text.text.Replace("\r", "").Split('\n'))
                widest = Math.Max(widest, MeasureOf(line, size));
            return (float)widest + 4f;
        }

        private static float? OwnWidth(Transform k)
        {
            if (k.gameObject.GetComponent<LayoutElement>() is { } le)
            {
                if (le.preferredWidth >= 0f)
                    return le.preferredWidth;
                if (le.minWidth >= 0f)
                    return le.minWidth;
            }
            if (MeasuredWidth(k) is float m)
                return m;
            if (k is RectTransform rt && Math.Abs(rt.anchorMax.x - rt.anchorMin.x) < 1e-6f && rt.sizeDelta.x > 0.5f)
                return rt.sizeDelta.x;
            return null;
        }

        /// <summary>
        /// Plan 1624: a layout group's preferred size along an axis: padding plus its active, laid-out children's preferred sizes and the spacing between them
        /// along its own direction, the largest child across it [P: the script reference's description of the preferred size].
        /// </summary>
        internal static float GroupPreferred(HorizontalOrVerticalLayoutGroup g, Transform t, bool vertical, float width = -1f)
        {
            var pad = g.padding ?? new RectOffset();
            var along = (g is VerticalLayoutGroup) == vertical;
            var sum = 0f;
            var max = 0f;
            var n = 0;
            foreach (Transform k in new List<Transform>(Children(t)))
            {
                if (k == null || !k.gameObject.activeSelf || k.gameObject.GetComponent<LayoutElement>() is { ignoreLayout: true })
                    continue;
                // Plan 1789: a wrapped text takes the height of its lines at the width the group gives its children (when the caller knows that width).
                var p = vertical && width > 0f ? PreferredAt(k, width - pad.left - pad.right) : Preferred(k, vertical);
                sum += p;
                max = Math.Max(max, p);
                n++;
            }
            var inner = along ? sum + Math.Max(0, n - 1) * g.spacing : max;
            return inner + (vertical ? pad.top + pad.bottom : pad.left + pad.right);
        }

        /// <summary>
        /// Plan 1624: a content size fitter sets its object's size on a fitted axis to the preferred size (its layout group's), keeping the pivot where it
        /// was [P]; "min size" is treated as preferred [H]. It only grows an object: our preferred sizes do not measure text, so a fitted size below the
        /// placed one would cut content (Dynamic Battery Storage's window shrank from its placed width to 201 and lost its value column) [H].
        /// </summary>
        internal static Rect Fit(Transform t, Rect r)
        {
            if (t.gameObject.GetComponent<ContentSizeFitter>() is not { enabled: true } fitter)
                return r;
            var rt = t as RectTransform;
            var px = rt != null ? rt.pivot.x : 0.5f;
            var py = rt != null ? rt.pivot.y : 0.5f;
            if (fitter.horizontalFit != ContentSizeFitter.FitMode.Unconstrained)
            {
                var w = Math.Max(r.width, Preferred(t, false));
                r = new Rect(r.x + (r.width - w) * px, r.y, w, r.height);
            }
            if (fitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained)
            {
                var h = Math.Max(r.height, Preferred(t, true));
                r = new Rect(r.x, r.y + (r.height - h) * py, r.width, h);
            }
            return r;
        }

        /// <summary>The rectangles of a layout group's active children (y up), stacked from its top (vertical) or left (horizontal).</summary>
        private static Dictionary<Transform, Rect> Stack(HorizontalOrVerticalLayoutGroup g, Rect r, List<Transform> kids)
        {
            var vertical = g is VerticalLayoutGroup;
            var pad = g.padding ?? new RectOffset();
            var result = new Dictionary<Transform, Rect>();
            var cursor = vertical ? r.yMax - pad.top : r.x + pad.left;
            var innerW = r.width - pad.left - pad.right;
            var innerH = r.height - pad.top - pad.bottom;
            var widths = vertical ? null : HorizontalWidths(g, innerW, kids);
            var index = -1;
            foreach (var k in kids)
            {
                index++;
                if (k.gameObject.GetComponent<LayoutElement>() is { ignoreLayout: true })
                    continue;
                if (vertical)
                {
                    // Plan 2042: a group sizes a child's width only when it controls it (childControlWidth); the force expand is then a stretch. An uncontrolled
                    // child keeps the width its own rectangle gives it (the DBS vessel rows are 183 wide in a 317 column, the script reference's rule [P]).
                    var w = !g.childControlWidth ? Preferred(k, false) : g.childForceExpandWidth ? innerW : Math.Min(innerW, Preferred(k, false));
                    var h = PreferredAt(k, w); // plan 1789: a wrapped text's lines at the width it gets
                    result[k] = new Rect(r.x + pad.left, cursor - h, w, h);
                    cursor -= h + g.spacing;
                }
                else
                {
                    var w = widths[index];
                    var h = g.childForceExpandHeight || g.childControlHeight ? innerH : Math.Min(innerH, Preferred(k, true));
                    result[k] = new Rect(cursor, r.yMax - pad.top - h, w, h);
                    cursor += w + g.spacing;
                }
            }
            return result;
        }

        /// <summary>
        /// Plan 2042: the widths a horizontal group gives its active children, one per child in <paramref name="kids"/> (an ignored child's is unused). A child
        /// the group controls takes its preferred width, and the spare width of the group's inside is shared among the controlled children in proportion to
        /// their flexible width, a child with none counting as 1 under force expand (the script reference's CalcAlongAxis and GetChildSizes [P]). A child the
        /// group does not control keeps the width its rectangle gives it. The share is proportional, so the children never add up past the group's width
        /// (plan 2038's first try gave every child the whole spare width, and the DBS content came out 405 wide in a 320 window).
        /// </summary>
        private static float[] HorizontalWidths(HorizontalOrVerticalLayoutGroup g, float innerW, List<Transform> kids)
        {
            var n = kids.Count;
            var pref = new float[n];
            var weight = new float[n];
            var total = 0f;
            var counted = 0;
            var sumWeight = 0f;
            for (var i = 0; i < n; i++)
            {
                var k = kids[i];
                if (k.gameObject.GetComponent<LayoutElement>() is { ignoreLayout: true })
                    continue;
                pref[i] = Preferred(k, false);
                total += pref[i];
                counted++;
                if (!g.childControlWidth)
                    continue;
                var flex = k.gameObject.GetComponent<LayoutElement>() is { } le && le.flexibleWidth > 0f ? le.flexibleWidth : 0f;
                weight[i] = g.childForceExpandWidth ? Math.Max(flex, 1f) : flex;
                sumWeight += weight[i];
            }
            total += Math.Max(0, counted - 1) * g.spacing;
            var spare = innerW - total;
            if (spare > 0f && sumWeight > 0f)
                for (var i = 0; i < n; i++)
                    pref[i] += spare * weight[i] / sumWeight;
            return pref;
        }

        // ---- windows ----------------------------------------------------------------------------------------------------------------------

        private sealed class Frame
        {
            public GuiWindow W;
            public float OriginX, OriginTop; // window's left and top in canvas space (y up)
            public int Clip = -1; // plan 1624: the mask or scroll view the walk is inside (an element index), or -1
        }

        /// <summary>Plan 1626 (tests): the last window root's vertical size fitter and layout group, as text.</summary>
        public static string LastRootLayout { get; private set; } = "";

        private static void Window(Transform root, Rect screen)
        {
            var rt = root as RectTransform;
            // The window itself is not fitted (plan 1624): our preferred widths do not measure text, and the enlarged box below fits the mods' windows better [H].
            var rect = rt != null ? Place(rt, screen) : new Rect(screen.width / 2f - 150f, screen.height / 2f, 300f, 200f);
            // Plan 1628: a root with a horizontal size fitter over a group whose width is measured (no text in its sum) is that wide, left kept. SCANsat's
            // big map root is such a fitter (sizeDelta 0): the 320-wide box below held a 842-wide layout, so its map ran past the frame.
            if (root.gameObject.GetComponent<ContentSizeFitter>() is { enabled: true } hFit && hFit.horizontalFit != ContentSizeFitter.FitMode.Unconstrained
                && MeasuredWidth(root) is float fittedW && fittedW > rect.width)
                rect = new Rect(rect.x - (fittedW - rect.width) * (rt != null ? rt.pivot.x : 0f), rect.y, fittedW, rect.height);
            // Plan 1628: a root with a size fitter but no layout group has nothing to size it (preferred size 0 [P]); its content is laid out against the
            // root's own rectangle and may lie outside it. SystemHeat's root is 200 x 0 and its panel is anchored at the root's top edge, growing upward by
            // its own fitter over a vertical group: the window is the box around the root and its active children, the children still placed against the
            // root's rectangle (layout), not the box.
            var layout = rect;
            var boxed = false;
            if (root.gameObject.GetComponent<ContentSizeFitter>() is { enabled: true } && root.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is not { enabled: true }
                && rect.height < 20f && ChildBox(root, rect) is Rect box && box.height >= 20f)
            {
                rect = box;
                boxed = true;
            }
            if (rect.width < 40f || rect.height < 20f)
            {
                // A window sized by its content (a size fitter): give it a usable box about its pivot [H].
                var w = Math.Max(rect.width, 320f);
                var h = Math.Max(rect.height, 240f);
                rect = new Rect(rect.x + rect.width / 2f - w / 2f, rect.y + rect.height / 2f - h / 2f, w, h);
            }
            // Plan 1626: a window whose height its content sets (a vertical size fitter over a layout group) is as high as its stacked rows, top kept: the
            // 240-high box above cut Dynamic Battery Storage's rows. Heights only, as in plan 1624 (they are measured; widths are not).
            var fitter = root.gameObject.GetComponent<ContentSizeFitter>();
            var group = root.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>();
            LastRootLayout = $"fitter {(fitter == null ? "none" : fitter.verticalFit.ToString())}, group {(group == null ? "none" : group.GetType().Name)}";
            if (fitter is { enabled: true } && fitter.verticalFit != ContentSizeFitter.FitMode.Unconstrained && group is { enabled: true })
            {
                var fh = Math.Max(rect.height, GroupPreferred(group, root, true, rect.width));
                rect = new Rect(rect.x, rect.yMax - fh, rect.width, fh);
            }
            var owner = "Canvas:" + root.gameObject.name;
            var id = root.GetInstanceID();
            var firstShow = !Positions.ContainsKey(root); // plan 2078: the first show of a root is placed among the other windows too
            // Plan 2033: a root the mod anchored to its toolbar button sits beside that button on every pass until the player moves it (the root is first
            // recorded at its default place, before the mod gives it the anchor). Any other root first shown at the top left (the mod did not place it) is
            // centred, as an IMGUI window is (docs 2022-mod-window-center), and then keeps the position it has.
            (float X, float Y) pos;
            // Plan 2036: the first show of a root is the one a head panel may push it off (below); the button's place is then kept, not followed.
            var anchored = AnchorButton(root, out var button, out var buttonOwner);
            if (anchored)
                ButtonOwners[(owner, id)] = buttonOwner;
            var placedByButton = anchored && !MovedByPlayer.Contains(root) && !Relocated.Contains(root);
            if (placedByButton)
                pos = BesideButton(button, rect.width, rect.height + Top, screen);
            else if (!Positions.TryGetValue(root, out pos))
            {
                pos = (Math.Max(0f, rect.x), Math.Max(0f, screen.height - rect.yMax));
                if (pos.X <= GuiRecorder.TopLeftMargin && pos.Y <= GuiRecorder.TopLeftMargin)
                    pos = (Math.Max(0f, (screen.width - rect.width) / 2f), Math.Max(0f, (screen.height - rect.height - Top) / 2f));
            }
            var move = GuiRecorder.TakeMove(owner, id);
            if (move.Dx != 0f || move.Dy != 0f)
                MovedByPlayer.Add(root);
            pos = (pos.X + move.Dx, pos.Y + move.Dy);
            // Kept on the screen: a mod places its window by its toolbar button, which our head shows elsewhere [H].
            pos = (Math.Max(0f, Math.Min(pos.X, screen.width - rect.width)), Math.Max(0f, Math.Min(pos.Y, screen.height - rect.height - Top)));
            Positions[root] = pos;
            // Plan 2036: the title is the window's own (a canvas has none: the root's name is an object name, not a title); the strip holds the close X only.
            var w0 = new GuiWindow { Id = id, Owner = owner, Draggable = true, X = pos.X, Y = pos.Y, Title = "", TitleStrip = Top, Width = rect.width, Height = rect.height + Top };
            var f = new Frame { W = w0, OriginX = rect.x, OriginTop = rect.yMax };
            Walk(root, boxed ? layout : rect, "", f);
            // Plan 2064: the elements of a canvas are laid out against the root's rectangle, which a layout group may put beside or above the place
            // the window is shown at (KER's flight menu: content 380 right and 500 above its frame). The frame takes the content's box and the
            // content moves into it, so the picture is one window at its place beside the button.
            if (w0.Elements.Count > 0 && w0.Elements.Exists(e => e.ClipIndex < 0 && (e.X < 0f || e.Y < Top - 0.5f)))
            {
                FitContentToFrame(w0);
                if (placedByButton)
                {
                    pos = BesideButton(button, w0.Width, w0.Height, screen);
                    pos = (Math.Max(0f, Math.Min(pos.X, screen.width - w0.Width)), Math.Max(0f, Math.Min(pos.Y, screen.height - w0.Height)));
                }
                else if (!MovedByPlayer.Contains(root) && !Relocated.Contains(root) && RailSpot(root, w0.Width, w0.Height, screen) is { } railPos)
                    pos = railPos;
                w0.X = pos.X;
                w0.Y = pos.Y;
                Positions[root] = pos;
            }
            // Plan 1642: a canvas with nothing on it is not a window (the game's main screen canvas, which the flight engineer asks for, is empty here).
            if (w0.Elements.Count == 0 && root.childCount == 0)
                return;
            // Plan 2036: a window over one of the head's panels (the editor's top bar, the space centre card, the staging panel) moves to the nearest place it
            // does not cover. Checked on every pass, not only the first show: a panel that registers or changes size after the window is shown (KER's
            // BuildAdvanced, SystemHeat's window) moves it too. Until the player moves the window (MovedByPlayer); a head panel with no size yet waits.
            if (w0.Elements.Count > 0 && !MovedByPlayer.Contains(root) && GuiRecorder.ReservedPending?.Invoke() != true)
            {
                // Plan 2043: the other mod windows recorded so far in this pass are soft obstacles too (WindowSpot); a root the host moved before keeps to them.
                // Plan 2078: the first show keeps to them as well, and the windows of the last pass count whether or not they are recorded yet (OtherWindowRects).
                var (fx, fy) = GuiRecorder.WindowSpot(w0.X, w0.Y, w0.Width, w0.Height, screen.width, screen.height, GuiRecorder.ReservedRects,
                    GuiRecorder.OtherWindowRects(w0), Relocated.Contains(root) || !firstShow);
                if (Math.Abs(fx - w0.X) > 0.5f || Math.Abs(fy - w0.Y) > 0.5f)
                {
                    w0.X = fx;
                    w0.Y = fy;
                    Positions[root] = (fx, fy);
                    Relocated.Add(root);
                }
            }
            GuiRecorder.AddWindow(w0);
        }

        private static readonly HashSet<Transform> RailPlaced = new HashSet<Transform>();

        /// <summary>
        /// Plan 2064: the first place of a canvas window with no toolbar anchor of its own (KER's flight menu): left of the head's tool rail, its top
        /// at the rail's top. The rail is the tallest reserved panel on the right edge. Null when there is no rail, or after the first show.
        /// </summary>
        private static (float X, float Y)? RailSpot(Transform root, float w, float h, Rect screen)
        {
            if (RailPlaced.Contains(root))
                return null;
            Rect? rail = null;
            foreach (var r in GuiRecorder.ReservedRects)
                if (r.height > 200f && r.xMax > screen.width * 0.8f && (rail is null || r.xMin < rail.Value.xMin))
                    rail = r;
            if (rail is not Rect rr)
                return null;
            RailPlaced.Add(root);
            return (Math.Max(0f, rr.xMin - w - 6f), Math.Max(0f, Math.Min(rr.yMin + 6f, screen.height - h)));
        }

        /// <summary>
        /// Plan 2064: moves a window's elements so their box starts a fixed margin below the title strip and left of the window, and sizes the window to
        /// that box (the window's own frame and its content are then one picture, whatever the root's layout did).
        /// </summary>
        private static void FitContentToFrame(GuiWindow w)
        {
            const float margin = 4f;
            var minX = float.MaxValue;
            var minY = float.MaxValue;
            var maxX = float.MinValue;
            var maxY = float.MinValue;
            foreach (var e in w.Elements)
            {
                minX = Math.Min(minX, e.X);
                minY = Math.Min(minY, e.Y);
                maxX = Math.Max(maxX, e.X + e.Width);
                maxY = Math.Max(maxY, e.Y + e.Height);
            }
            var dx = margin - minX;
            var dy = Top + margin - minY;
            foreach (var e in w.Elements)
            {
                e.X += dx;
                e.Y += dy;
            }
            w.Width = (maxX - minX) + 2f * margin;
            w.Height = (maxY - minY) + Top + 2f * margin;
        }

        /// <summary>
        /// Plan 1628: the box around the active children of a root, each placed (and fitted) against the root's rectangle, or null when there are none.
        /// The root's own rectangle is not in the box (docs/plans/2026-ugui-panel-size.md): the caller uses this only for a root no taller than 20, which
        /// holds no area of its own. SystemHeat's root is 200 x 0 at its toolbar button and its panel sits 1,180 to the left and 810 up from it; seeding
        /// the box with the root made the window 1,580 x 1,181 around a 200 x 371 panel.
        /// </summary>
        private static Rect? ChildBox(Transform root, Rect r)
        {
            Rect? box = null;
            foreach (Transform c in new List<Transform>(Children(root)))
            {
                if (c == null || !c.gameObject.activeSelf || c is not RectTransform crt)
                    continue;
                var cr = Fit(c, Place(crt, r));
                if (box is not Rect u)
                {
                    box = cr;
                    continue;
                }
                var xMin = Math.Min(u.x, cr.x);
                var yMin = Math.Min(u.y, cr.y);
                box = new Rect(xMin, yMin, Math.Max(u.xMax, cr.xMax) - xMin, Math.Max(u.yMax, cr.yMax) - yMin);
            }
            return box;
        }

        /// <summary>
        /// Plan 2033: a text whose rectangle starts past its parent's right edge is drawn from the parent's left edge plus the same offset, to the parent's
        /// right edge. SystemHeat's title sits at x 207 in a 200-wide title strip (its other headers sit 7 in) and no mask clips it, so it drew past the
        /// panel over the editor [H: the prefab's 207 is 200 + 7; the header offset is the intent].
        /// </summary>
        private static Rect WithinParentEdge(Transform child, Rect cr, Rect parent)
        {
            if (child.gameObject.GetComponent<Text>() is not { enabled: true } || cr.x - parent.x < parent.width - 0.5f)
                return cr;
            var x = cr.x - parent.width;
            if (x < parent.x)
                return cr;
            return new Rect(x, cr.y, Math.Max(0f, parent.xMax - x), cr.height);
        }

        /// <summary>
        /// Plan 2033: a button's or toggle's caption, drawn at the element's own font size (the head's default otherwise: 12, the prefab's 14 was
        /// not used). A caption wider than the element is cut by the head, so the element is as wide as its caption measured by the head's font
        /// (<paramref name="lead"/> is the space before the caption: a toggle's box).
        /// </summary>
        private static Rect CaptionWidth(Transform t, Rect r, float lead, out int fontSize)
        {
            var text = t.GetComponentInChildren<Text>();
            fontSize = text != null && text.fontSize > 0 ? text.fontSize : 12;
            var caption = Caption(t);
            if (caption.Length == 0)
                return r;
            var need = lead + MeasureOf(caption, fontSize) + 8.0;
            return need > r.width ? new Rect(r.x, r.y, (float)need, r.height) : r;
        }

        private static IEnumerable<Transform> Children(Transform t)
        {
            foreach (Transform c in t)
                yield return c;
        }

        private static void Walk(Transform t, Rect r, string path, Frame f)
        {
            var kids = new List<Transform>();
            var index = new Dictionary<Transform, int>();
            var i = 0;
            foreach (Transform child in new List<Transform>(Children(t)))
            {
                index[child] = i++;
                if (child != null && child.gameObject.activeSelf)
                    kids.Add(child);
            }
            var stacked = t.gameObject.GetComponent<HorizontalOrVerticalLayoutGroup>() is { enabled: true } g ? Stack(g, r, kids) : null;
            var scroll = t.gameObject.GetComponent<ScrollRect>() is { enabled: true } sr ? sr : null;
            var outerClip = f.Clip;
            foreach (var child in kids)
            {
                Rect cr;
                if (stacked != null && stacked.TryGetValue(child, out var s))
                    cr = s;
                else
                    cr = Fit(child, child is RectTransform crt ? Place(crt, r) : r);
                cr = WithinParentEdge(child, cr, r);
                if (ScrollOffsets.TryGetValue(child, out var down))
                    cr = new Rect(cr.x, cr.y + down, cr.width, cr.height); // scrolled down: the content moves up (y up)
                var p = path + "/" + index[child];
                if (Control(child, cr, p, f))
                {
                    // A control's children are its own parts (caption, handle), except one that holds controls of its own: plan 1684, SCANsat opens
                    // its drop-down list (a scroll rect of buttons) as a child of the toggle pressed, and the list was never drawn.
                    var parts = new List<Transform>();
                    var partIndex = new Dictionary<Transform, int>();
                    var j = 0;
                    // Plan 2039: a picture child (an icon Image with a sprite) is a part too: SCANsat's toolbar buttons are a Toggle over an icon Image, and the
                    // Toggle returned before its children were walked, so the icon was never drawn. The control's own graphics (its target graphic and
                    // checkmark) are drawn by the control, not as parts.
                    var own = OwnGraphics(child);
                    foreach (Transform k in new List<Transform>(Children(child)))
                    {
                        partIndex[k] = j++;
                        if (k != null && k.gameObject.activeSelf && (HoldsControls(k) || HoldsPicture(k, own)))
                            parts.Add(k);
                    }
                    foreach (var k in parts)
                    {
                        var kr = Fit(k, k is RectTransform krt ? Place(krt, cr) : cr);
                        // Plan 2039 [H]: a picture part whose centre falls outside its control is centred in the control. Stretch-anchored icons with a large
                        // anchored offset (SCANsat's big map header: Save, Settings, Refresh) are placed 76 canvas units right of their button by the placement
                        // rule above, and the mod's own layout that would move them back is not reproduced.
                        if (!HoldsControls(k))
                        {
                            var mx = kr.x + kr.width / 2f;
                            var my = kr.y + kr.height / 2f;
                            if (mx < cr.x || mx > cr.xMax || my < cr.y || my > cr.yMax)
                                kr = new Rect(cr.x + (cr.width - kr.width) / 2f, cr.y + (cr.height - kr.height) / 2f, kr.width, kr.height);
                        }
                        var kp = p + "/" + partIndex[k];
                        if (Control(k, kr, kp, f))
                            continue;
                        var kClipped = Clip(k, kr, kp, f, null);
                        Walk(k, kr, kp, f);
                        if (kClipped)
                            f.Clip = outerClip;
                    }
                    continue;
                }
                var clipped = Clip(child, cr, p, f, scroll);
                Walk(child, cr, p, f);
                if (clipped)
                    f.Clip = outerClip;
            }
        }

        /// <summary>
        /// Plan 1624: a masked object (<c>Mask</c>, <c>RectMask2D</c>) or a scroll rect's viewport becomes a clip region (a scroll view element) that its
        /// descendants are cut to. A scroll rect's content is moved by its normalized position, and a scroll answer (the wheel) sets that position: the content
        /// is the scroll rect's <c>content</c>, its height its fitted or placed height [P: the script reference's scroll rect; elastic movement and inertia
        /// are not modelled, H]. Returns whether a clip was opened (the caller closes it after the walk).
        /// </summary>
        private static bool Clip(Transform t, Rect r, string path, Frame f, ScrollRect parentScroll)
        {
            var go = t.gameObject;
            var scroll = go.GetComponent<ScrollRect>() is { enabled: true } own ? own : null;
            var isViewport = parentScroll != null && (parentScroll.viewport == t || (parentScroll.viewport == null && parentScroll.content != null && parentScroll.content.parent == t));
            var masked = go.GetComponent<Mask>() is { enabled: true } || go.GetComponent<RectMask2D>() is { enabled: true };
            if (!masked && !isViewport && scroll == null)
                return false;
            var e = Add(f, GuiElementKind.ScrollView, r, "", "");
            var index = f.W.Elements.Count - 1;
            var sr = isViewport ? parentScroll : scroll;
            if (sr != null && sr.content != null)
            {
                var key = f.W.Id + "/" + f.W.Owner + path + "#scroll";
                var contentH = sr.content.gameObject.GetComponent<ContentSizeFitter>() != null ? Preferred(sr.content, true) : Math.Max(r.height, sr.content.sizeDelta.y);
                var range = Math.Max(0f, contentH - r.height);
                if (GuiRecorder.TryTakeAnswer(key, out var kind, out _, out var y, out _) && kind == GuiAnswerKind.Scroll && sr.vertical)
                    sr.verticalNormalizedPosition = range > 0f ? 1f - Math.Clamp(y / range, 0f, 1f) : 1f;
                e.Key = key;
                e.ContentWidth = r.width;
                e.ContentHeight = contentH;
                e.ScrollY = range * (1f - Math.Clamp(sr.verticalNormalizedPosition, 0f, 1f));
                ScrollOffsets[sr.content] = e.ScrollY;
            }
            f.Clip = index;
            return true;
        }

        /// <summary>Plan 1624: how far each scroll rect's content is scrolled down (canvas units), read when the content is placed.</summary>
        private static readonly Dictionary<Transform, float> ScrollOffsets = new Dictionary<Transform, float>();

        /// <summary>
        /// A control's caption: its first text below it, a <c>Text</c> or (plan 1684) a text component of another assembly that says what it shows (the
        /// TextMeshPro stand-in: SCANsat's drop-down and layer toggles were drawn without their words).
        /// </summary>
        /// <summary>Plan 1684: whether an active object under <paramref name="t"/> (or it) is a control or a scroll rect.</summary>
        private static bool HoldsControls(Transform t)
        {
            if (t.gameObject.GetComponent<Selectable>() != null || t.gameObject.GetComponent<ScrollRect>() != null)
                return true;
            foreach (Transform k in new List<Transform>(Children(t)))
                if (k != null && k.gameObject.activeSelf && HoldsControls(k))
                    return true;
            return false;
        }

        /// <summary>Plan 2039: the graphics a control draws itself (its target graphic and a toggle's checkmark), which are not parts of it.</summary>
        private static HashSet<GameObject> OwnGraphics(Transform control)
        {
            var own = new HashSet<GameObject>();
            if (control.gameObject.GetComponent<Selectable>() is { targetGraphic: { } target })
                own.Add(target.gameObject);
            if (control.gameObject.GetComponent<Toggle>() is { graphic: { } check })
                own.Add(check.gameObject);
            return own;
        }

        /// <summary>
        /// Plan 2039: whether an active object under <paramref name="t"/> (or it) draws a picture: an enabled Image with a sprite or a RawImage with a
        /// texture. An object in <paramref name="own"/> (and what is under it) is the control's own graphic and does not count.
        /// </summary>
        private static bool HoldsPicture(Transform t, HashSet<GameObject> own)
        {
            if (own.Contains(t.gameObject))
                return false;
            var go = t.gameObject;
            if (go.GetComponent<Image>() is { enabled: true } img && img.sprite != null)
                return true;
            if (go.GetComponent<RawImage>() is { enabled: true } raw && raw.texture != null)
                return true;
            foreach (Transform k in new List<Transform>(Children(t)))
                if (k != null && k.gameObject.activeSelf && HoldsPicture(k, own))
                    return true;
            return false;
        }

        private static string Caption(Transform t)
        {
            if (t.GetComponentInChildren<Text>()?.text is { Length: > 0 } text)
                return text;
            foreach (var g in t.GetComponentsInChildren<Graphic>())
                if (g is IPeriapsisLabel label && !string.IsNullOrEmpty(label.PeriapsisText))
                    return label.PeriapsisText;
            return "";
        }

        /// <summary>
        /// Plan 2054: the largest rectangle of <paramref name="sprite"/>'s shape (its width to height) that fits in <paramref name="r"/>, centred in it. A
        /// sprite or a rectangle with no area gives <paramref name="r"/> back.
        /// </summary>
        internal static Rect AspectFit(Rect r, Rect sprite)
        {
            if (sprite.width <= 0f || sprite.height <= 0f || r.width <= 0f || r.height <= 0f)
                return r;
            var scale = Math.Min(r.width / sprite.width, r.height / sprite.height);
            var w = sprite.width * scale;
            var h = sprite.height * scale;
            return new Rect(r.x + (r.width - w) / 2f, r.y + (r.height - h) / 2f, w, h);
        }

        private static GuiElement Add(Frame f, GuiElementKind kind, Rect r, string text, string key, bool enabled = true)
        {
            var e = new GuiElement
            {
                Kind = kind,
                X = r.x - f.OriginX,
                Y = Top + (f.OriginTop - r.yMax),
                Width = Math.Max(8f, r.width),
                Height = Math.Max(8f, r.height),
                Text = text ?? "",
                Key = key,
                Enabled = enabled,
                ClipIndex = f.Clip, // plan 1624
            };
            f.W.Elements.Add(e);
            return e;
        }

        /// <summary>Plan 2054: the drop-downs the player opened (their list is drawn), by element key.</summary>
        private static readonly HashSet<string> OpenDropdowns = new HashSet<string>();

        /// <summary>Plan 2054: how far each open drop-down's list is scrolled down (canvas units), by element key.</summary>
        private static readonly Dictionary<string, float> DropdownScroll = new Dictionary<string, float>();

        /// <summary>Plan 2054: the options a drop-down's open list shows at once; more scroll (a scroll view, its wheel answer).</summary>
        private const int DropdownRows = 8;

        /// <summary>
        /// Plan 2054: a drop-down's open list, under its caption <paramref name="r"/>: a scroll view of up to <see cref="DropdownRows"/> rows holding one
        /// button per option (keyed <c>key#i</c>, a click sets the value). The list is drawn over what is under it, as the engine's template is.
        /// </summary>
        private static void DrawDropdownList(Dropdown dropdown, Rect r, string key, Frame f)
        {
            var count = dropdown.options.Count;
            var rows = Math.Min(DropdownRows, count);
            var listH = rows * r.height;
            var contentH = count * r.height;
            var range = Math.Max(0f, contentH - listH);
            DropdownScroll.TryGetValue(key, out var s);
            var listKey = key + "#list";
            if (GuiRecorder.TryTakeAnswer(listKey, out var kind, out _, out var y, out _) && kind == GuiAnswerKind.Scroll)
                s = y;
            s = Math.Clamp(s, 0f, range);
            DropdownScroll[key] = s;
            var list = Add(f, GuiElementKind.ScrollView, new Rect(r.x, r.y - listH, r.width, listH), "", listKey);
            list.ContentWidth = r.width;
            list.ContentHeight = contentH;
            list.ScrollY = s;
            var outer = f.Clip;
            f.Clip = f.W.Elements.Count - 1;
            for (var i = 0; i < count; i++)
                Add(f, GuiElementKind.Button, new Rect(r.x, r.y - (i + 1) * r.height + s, r.width, r.height), dropdown.options[i].text ?? "", key + "#" + i,
                    dropdown.interactable);
            f.Clip = outer;
        }

        private static bool Control(Transform t, Rect r, string path, Frame f)
        {
            var w = f.W;
            var key = w.Id + "/" + w.Owner + path;
            var go = t.gameObject;
            var has = GuiRecorder.TryTakeAnswer(key, out var answered, out var a, out _, out var text);
            if (go.GetComponent<Button>() is Button button)
            {
                if (has && answered == GuiAnswerKind.Click && button.IsInteractable())
                    button.onClick.Invoke();
                var br = CaptionWidth(t, r, 0f, out var bSize);
                Add(f, GuiElementKind.Button, br, Caption(t), key, button.interactable).FontSize = bSize;
                return true;
            }
            if (go.GetComponent<Toggle>() is Toggle toggle)
            {
                if (has && answered == GuiAnswerKind.Value && toggle.IsInteractable())
                    toggle.isOn = a > 0.5f;
                else if (has && answered == GuiAnswerKind.Click && toggle.IsInteractable())
                    toggle.isOn = !toggle.isOn;
                // The head draws a toggle's caption 18 in from its box (plan 2033: the box's width is in the measure).
                var tr = CaptionWidth(t, r, 18f, out var tSize);
                var te = Add(f, GuiElementKind.Toggle, tr, Caption(t), key, toggle.interactable);
                te.Value = toggle.isOn ? 1f : 0f;
                te.FontSize = tSize;
                return true;
            }
            if (go.GetComponent<Slider>() is Slider slider)
            {
                if (has && answered == GuiAnswerKind.Value && slider.IsInteractable())
                    slider.value = a;
                var e = Add(f, GuiElementKind.Slider, r, "", key, slider.interactable);
                e.Value = slider.value;
                e.Min = slider.minValue;
                e.Max = slider.maxValue;
                return true;
            }
            if (go.GetComponent<InputField>() is InputField field)
            {
                if (has && answered == GuiAnswerKind.Text && text != null && field.IsInteractable() && !field.readOnly)
                    field.text = text;
                Add(f, GuiElementKind.TextField, r, field.text, key, field.interactable);
                return true;
            }
            if (go.GetComponent<Dropdown>() is Dropdown dropdown)
            {
                // Plan 2054: a drop-down is a caption showing the chosen option and a list that opens under it, as the engine's does. The caption's click
                // opens or closes the list; an option's click sets the value (onValueChanged runs with it). Until 2054 the options were one toolbar row,
                // a cell of 4 px each for SystemHeat's 32 bodies, with no caption: the body could not be read or picked.
                if (has && answered == GuiAnswerKind.Value && dropdown.IsInteractable())
                    dropdown.value = (int)Math.Round(a);
                if (has && answered == GuiAnswerKind.Click && dropdown.IsInteractable() && !OpenDropdowns.Remove(key))
                    OpenDropdowns.Add(key);
                var count = dropdown.options.Count;
                if (OpenDropdowns.Contains(key) && dropdown.IsInteractable())
                    for (var i = 0; i < count; i++)
                        if (GuiRecorder.TryTakeAnswer(key + "#" + i, out var pick, out _, out _, out _) && pick == GuiAnswerKind.Click)
                        {
                            dropdown.value = i;
                            OpenDropdowns.Remove(key);
                            break;
                        }
                var shown = dropdown.value >= 0 && dropdown.value < count ? dropdown.options[dropdown.value].text ?? "" : "";
                Add(f, GuiElementKind.Button, r, shown + " ▼", key, dropdown.interactable);
                if (OpenDropdowns.Contains(key) && count > 0)
                    DrawDropdownList(dropdown, r, key, f);
                return true;
            }
            // Plan 1624: an image with a sprite or a raw image with a texture is a picture element (the sprite's texture name and its part of the texture,
            // so a head that has the texture draws it); its children are walked too. An image without a sprite (a plain panel tint) is not drawn [H].
            if (go.GetComponent<Image>() is Image image && image.enabled && image.sprite != null)
            {
                // Plan 2054: a simple image with preserveAspect keeps its sprite's shape, fitted inside its rectangle and centred (script reference:
                // Image.preserveAspect). A sliced image is stretched by its border, so it keeps the rectangle.
                var drawn = image.preserveAspect && image.type == Image.Type.Simple ? AspectFit(r, image.sprite.rect) : r;
                var e = Add(f, GuiElementKind.Texture, drawn, "", "");
                var tex = image.sprite.texture;
                e.TextureName = tex?.name ?? image.sprite.name ?? "";
                e.TextureObject = tex;
                if (tex != null && tex.width > 0 && tex.height > 0 && image.sprite.rect.width > 0f)
                {
                    e.U = image.sprite.rect.x / tex.width;
                    e.V = image.sprite.rect.y / tex.height;
                    e.UWidth = image.sprite.rect.width / tex.width;
                    e.VHeight = image.sprite.rect.height / tex.height;
                }
                e.R = image.color.r;
                e.G = image.color.g;
                e.B = image.color.b;
                e.A = image.color.a;
                return false;
            }
            if (go.GetComponent<RawImage>() is RawImage raw && raw.enabled && raw.texture != null)
            {
                var e = Add(f, GuiElementKind.Texture, r, "", "");
                e.TextureName = raw.texture.name ?? "";
                e.TextureObject = raw.texture as Texture2D;
                e.U = raw.uvRect.x;
                e.V = raw.uvRect.y;
                e.UWidth = raw.uvRect.width;
                e.VHeight = raw.uvRect.height;
                return false;
            }
            if (go.GetComponent<Text>() is Text label && label.enabled && !string.IsNullOrEmpty(label.text))
            {
                // Plan 1789: a long line wraps at the element's width (the head draws the lines it is given, one per line).
                var (shown, shownSize) = LabelLines(label, (float)r.width);
                var e = Add(f, GuiElementKind.Label, r, shown, "");
                e.FontSize = shownSize;
                e.Bold = label.fontStyle == FontStyle.Bold || label.fontStyle == FontStyle.BoldAndItalic;
                e.Alignment = (int)label.alignment;
                e.R = label.color.r;
                e.G = label.color.g;
                e.B = label.color.b;
                e.A = label.color.a;
                return false; // a label's children are walked too
            }
            // Plan 1625: a text component from another assembly (the TextMeshPro stand-in) that says what it shows.
            if (go.GetComponent<Graphic>() is IPeriapsisLabel other && other is Behaviour ob && ob.enabled && !string.IsNullOrEmpty(other.PeriapsisText))
            {
                var e = Add(f, GuiElementKind.Label, r, other.PeriapsisText, "");
                e.FontSize = other.PeriapsisFontSize;
                e.Bold = other.PeriapsisBold;
                e.Alignment = other.PeriapsisAlignment;
                var c = ((Graphic)other).color;
                e.R = c.r;
                e.G = c.g;
                e.B = c.b;
                e.A = c.a;
                return false;
            }
            return false;
        }
    }

    /// <summary>
    /// Plan 1625 (not a loader literal): a graphic that draws text but is not <see cref="Text"/> (the TextMeshPro stand-in in the game assembly), so the
    /// canvas recorder draws it as a label: its text, size, weight and alignment (0 to 8 as <see cref="TextAnchor"/>).
    /// </summary>
    public interface IPeriapsisLabel
    {
        string PeriapsisText { get; }

        int PeriapsisFontSize { get; }

        bool PeriapsisBold { get; }

        int PeriapsisAlignment { get; }
    }
}
