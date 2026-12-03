// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1615 (ADR-020): the legacy input names a compiled mod refers to (Near Future Electrical's NearFutureElectrical.dll references
// UnityEngine.Input in UnityEngine.InputLegacyModule, modsigs). The layer has no keyboard of its own: our head owns input, so a key is down only while the head forwards it (plan 2119, slice 2).
// The mouse is fed by the harness's presses only (plan 1967, PeriapsisMouse); until one, it sits at the origin [H]. A mod's own windows (which read these)
// are not drawn by the layer.
using System;
using System.Collections.Generic;
using System.Linq;

namespace UnityEngine
{
    /// <summary>Legacy input queries: nothing is ever pressed.</summary>
    public static partial class Input
    {
        // Plan 2119 (slice 2): the keyboard is the player's, forwarded by the head (PeriapsisKeys) while a mod that reads it is in use (KIS's kerbal on EVA); with
        // nothing forwarded no key is ever down, as before. A key is held while it is in the set; its down and up edges last until the engine's tick has seen
        // them (PeriapsisEndFrame), like the mouse's, so a tap between two physics ticks is not lost.
        private static readonly HashSet<KeyCode> KeysHeld = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> KeysDownEdge = new HashSet<KeyCode>();
        private static readonly HashSet<KeyCode> KeysUpEdge = new HashSet<KeyCode>();

        /// <summary>Plan 2119: the keys down now (the head's keyboard). A key not in the set before is a down edge, one that left it an up edge; both stay until
        /// <see cref="PeriapsisEndFrame"/>. A mouse key (<c>Mouse0</c> to <c>Mouse2</c>) is the mouse button's, fed by <see cref="PeriapsisMouse"/>, and is ignored here.</summary>
        public static void PeriapsisKeys(IEnumerable<KeyCode> down)
        {
            var now = new HashSet<KeyCode>();
            foreach (var key in down)
                if (key != KeyCode.None && !IsMouseKey(key))
                    now.Add(key);
            foreach (var key in now)
                if (KeysHeld.Add(key))
                    KeysDownEdge.Add(key);
            foreach (var key in KeysHeld.ToList())
                if (!now.Contains(key))
                {
                    KeysHeld.Remove(key);
                    KeysUpEdge.Add(key);
                }
        }

        /// <summary>Plan 2119: forgets every key and mouse state (a new flight, or a test putting the process-wide state back).</summary>
        public static void PeriapsisResetInput()
        {
            KeysHeld.Clear();
            KeysDownEdge.Clear();
            KeysUpEdge.Clear();
            Array.Clear(ButtonDown, 0, ButtonDown.Length);
            Array.Clear(ButtonUp, 0, ButtonUp.Length);
            Array.Clear(ButtonHeld, 0, ButtonHeld.Length);
            PeriapsisPointer = default;
        }

        private static bool IsMouseKey(KeyCode key) => key >= KeyCode.Mouse0 && key <= KeyCode.Mouse6;

        public static bool GetKeyDown(KeyCode key) => IsMouseKey(key) ? GetMouseButtonDown(key - KeyCode.Mouse0) : KeysDownEdge.Contains(key);

        public static bool GetKey(KeyCode key) => IsMouseKey(key) ? GetMouseButton(key - KeyCode.Mouse0) : KeysHeld.Contains(key);

        public static bool GetKeyUp(KeyCode key) => IsMouseKey(key) ? GetMouseButtonUp(key - KeyCode.Mouse0) : KeysUpEdge.Contains(key);

        /// <summary>Plan 1634 (Firespitter): a key by name. Plan 2119: the player's key (<see cref="KeyFromName"/> reads the engine's names).</summary>
        public static bool GetKey(string name) => GetKey(KeyFromName(name));

        public static bool GetKeyDown(string name) => GetKeyDown(KeyFromName(name));

        /// <summary>
        /// Plan 2119 (slice 1): a key by name, released. KIS's pick-up addon calls it every frame once the active vessel is a kerbal on EVA
        /// (<c>KISAddonPickup.Update</c> through <c>KIS_Shared.IsKeyUp</c>); the missing overload threw on ten frames in a row and the host then muted the addon.
        /// </summary>
        public static bool GetKeyUp(string name) => GetKeyUp(KeyFromName(name));

        /// <summary>
        /// Plan 2119: the key the engine's input functions take a name for: a letter or digit (<c>g</c>, <c>1</c>), the engine's spelled names with their spaces
        /// (<c>left shift</c>, <c>page up</c>, <c>return</c>, <c>mouse 0</c>, <c>[1]</c> for the pad's 1), and the key code's own names (<c>Alpha1</c>, <c>LeftControl</c>,
        /// <c>UpArrow</c>). Case does not matter (KIS lower-cases its keys; its settings file writes <c>tab</c> and <c>Alpha1</c>). <see cref="KeyCode.None"/> for a name
        /// that is none of them (the engine throws; a mod's wrong name is not a reason to stop the host).
        /// </summary>
        public static KeyCode KeyFromName(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return KeyCode.None;
            var key = name.Trim().ToLowerInvariant();
            if (key.Length == 1)
            {
                var c = key[0];
                if ((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '\\')
                    return (KeyCode)c;
                if (SpelledNames.TryGetValue(key, out var symbol))
                    return symbol;
            }
            if (SpelledNames.TryGetValue(key, out var spelled))
                return spelled;
            var squeezed = key.Replace(" ", "").Replace("_", "");
            if (squeezed.StartsWith("mouse", StringComparison.Ordinal) && int.TryParse(squeezed.Substring(5), out var button) && button >= 0 && button <= 6)
                return KeyCode.Mouse0 + button;
            if (squeezed.Length >= 2 && squeezed[0] == '[' && squeezed[squeezed.Length - 1] == ']')
                return SpelledNames.TryGetValue("[" + squeezed.Substring(1, squeezed.Length - 2) + "]", out var pad) ? pad : KeyCode.None;
            return Enum.TryParse<KeyCode>(squeezed, true, out var parsed) && Enum.IsDefined(typeof(KeyCode), parsed) ? parsed : KeyCode.None;
        }

        private static readonly Dictionary<string, KeyCode> SpelledNames = BuildSpelledNames();

        private static Dictionary<string, KeyCode> BuildSpelledNames()
        {
            var names = new Dictionary<string, KeyCode>(StringComparer.Ordinal)
            {
                ["backspace"] = KeyCode.Backspace, ["delete"] = KeyCode.Delete, ["tab"] = KeyCode.Tab, ["clear"] = KeyCode.Clear, ["return"] = KeyCode.Return,
                ["enter"] = KeyCode.KeypadEnter, ["pause"] = KeyCode.Pause, ["escape"] = KeyCode.Escape, ["space"] = KeyCode.Space,
                ["up"] = KeyCode.UpArrow, ["down"] = KeyCode.DownArrow, ["right"] = KeyCode.RightArrow, ["left"] = KeyCode.LeftArrow,
                ["insert"] = KeyCode.Insert, ["home"] = KeyCode.Home, ["end"] = KeyCode.End, ["page up"] = KeyCode.PageUp, ["page down"] = KeyCode.PageDown,
                ["numlock"] = KeyCode.Numlock, ["caps lock"] = KeyCode.CapsLock, ["scroll lock"] = KeyCode.ScrollLock,
                ["right shift"] = KeyCode.RightShift, ["left shift"] = KeyCode.LeftShift, ["right ctrl"] = KeyCode.RightControl, ["left ctrl"] = KeyCode.LeftControl,
                ["right alt"] = KeyCode.RightAlt, ["left alt"] = KeyCode.LeftAlt, ["alt gr"] = KeyCode.AltGr, ["help"] = KeyCode.Help, ["print screen"] = KeyCode.Print,
                ["sys req"] = KeyCode.SysReq, ["break"] = KeyCode.Break, ["menu"] = KeyCode.Menu,
                ["!"] = KeyCode.Exclaim, ["\""] = KeyCode.DoubleQuote, ["#"] = KeyCode.Hash, ["$"] = KeyCode.Dollar, ["&"] = KeyCode.Ampersand, ["'"] = KeyCode.Quote,
                ["("] = KeyCode.LeftParen, [")"] = KeyCode.RightParen, ["*"] = KeyCode.Asterisk, ["+"] = KeyCode.Plus, [","] = KeyCode.Comma, ["-"] = KeyCode.Minus,
                ["."] = KeyCode.Period, ["/"] = KeyCode.Slash, [":"] = KeyCode.Colon, [";"] = KeyCode.Semicolon, ["<"] = KeyCode.Less, ["="] = KeyCode.Equals,
                [">"] = KeyCode.Greater, ["?"] = KeyCode.Question, ["@"] = KeyCode.At, ["["] = KeyCode.LeftBracket, ["]"] = KeyCode.RightBracket, ["^"] = KeyCode.Caret,
                ["_"] = KeyCode.Underscore, ["`"] = KeyCode.BackQuote,
                ["[.]"] = KeyCode.KeypadPeriod, ["[/]"] = KeyCode.KeypadDivide, ["[*]"] = KeyCode.KeypadMultiply, ["[-]"] = KeyCode.KeypadMinus,
                ["[+]"] = KeyCode.KeypadPlus, ["[enter]"] = KeyCode.KeypadEnter, ["[=]"] = KeyCode.KeypadEquals,
            };
            for (var n = 0; n <= 9; n++)
                names["[" + n + "]"] = KeyCode.Keypad0 + n;
            for (var f = 1; f <= 15; f++)
                names["f" + f] = KeyCode.F1 + (f - 1);
            return names;
        }

        /// <summary>
        /// Plan 2119: the key of a head-neutral name (<c>Periapsis.Data.Settings.KeyNameCatalog</c>: <c>W</c>, <c>Digit1</c>, <c>LeftCtrl</c>, <c>Numpad0</c>, <c>Enter</c>), or
        /// <see cref="KeyCode.None"/>. Not the engine's names (<see cref="KeyFromName"/>): the head's settings file spells a few of them differently.
        /// </summary>
        public static KeyCode KeyFromNeutral(string neutral)
        {
            if (string.IsNullOrEmpty(neutral))
                return KeyCode.None;
            if (neutral.StartsWith("Digit", StringComparison.Ordinal) && neutral.Length == 6)
                return KeyFromName("alpha" + neutral[5]);
            if (neutral.StartsWith("Numpad", StringComparison.Ordinal))
            {
                var rest = neutral.Substring(6);
                return rest.Length == 1 && char.IsDigit(rest[0]) ? KeyCode.Keypad0 + (rest[0] - '0') : KeyFromName("keypad" + rest);
            }
            switch (neutral)
            {
                case "Enter": return KeyCode.Return;
                case "Backquote": return KeyCode.BackQuote;
                case "LeftCtrl": return KeyCode.LeftControl;
                case "RightCtrl": return KeyCode.RightControl;
                default: return KeyFromName(neutral);
            }
        }

        /// <summary>
        /// Plan 2119: the head-neutral name of a key (the reverse of <see cref="KeyFromNeutral"/>), or null for a key the neutral catalogue has no name for. The
        /// key-bindings screen and the suppression of the head's own keys compare KIS's keys with the player's by these names.
        /// </summary>
        public static string KeyToNeutral(KeyCode key)
        {
            if (key >= KeyCode.A && key <= KeyCode.Z)
                return ((char)('A' + (key - KeyCode.A))).ToString();
            if (key >= KeyCode.Alpha0 && key <= KeyCode.Alpha9)
                return "Digit" + (key - KeyCode.Alpha0);
            if (key >= KeyCode.Keypad0 && key <= KeyCode.Keypad9)
                return "Numpad" + (key - KeyCode.Keypad0);
            if (key >= KeyCode.F1 && key <= KeyCode.F12)
                return "F" + (key - KeyCode.F1 + 1);
            switch (key)
            {
                case KeyCode.Return: return "Enter";
                case KeyCode.BackQuote: return "Backquote";
                case KeyCode.LeftControl: return "LeftCtrl";
                case KeyCode.RightControl: return "RightCtrl";
                case KeyCode.KeypadPeriod: return "NumpadPeriod";
                case KeyCode.KeypadDivide: return "NumpadDivide";
                case KeyCode.KeypadMultiply: return "NumpadMultiply";
                case KeyCode.KeypadMinus: return "NumpadMinus";
                case KeyCode.KeypadPlus: return "NumpadPlus";
                case KeyCode.KeypadEnter: return "NumpadEnter";
                case KeyCode.Space: case KeyCode.Tab: case KeyCode.Backspace: case KeyCode.Escape: case KeyCode.Insert: case KeyCode.Delete: case KeyCode.Home:
                case KeyCode.End: case KeyCode.PageUp: case KeyCode.PageDown: case KeyCode.UpArrow: case KeyCode.DownArrow: case KeyCode.LeftArrow: case KeyCode.RightArrow:
                case KeyCode.Comma: case KeyCode.Period: case KeyCode.Slash: case KeyCode.Backslash: case KeyCode.Semicolon: case KeyCode.Quote: case KeyCode.Minus:
                case KeyCode.Equals: case KeyCode.LeftBracket: case KeyCode.RightBracket: case KeyCode.LeftShift: case KeyCode.RightShift: case KeyCode.LeftAlt:
                case KeyCode.RightAlt:
                    return key.ToString();
                default: return null;
            }
        }

        /// <summary>Plan 1628: a named input axis (SCANsat reads the mouse wheel). Nothing is moved through the stand-in: 0.</summary>
        public static float GetAxis(string axisName) => 0f;

        /// <summary>Plan 1967: the mouse buttons (0 left, 1 right, 2 middle) that went down or up in the engine's current frame, and the ones held.</summary>
        private static readonly bool[] ButtonDown = new bool[3];
        private static readonly bool[] ButtonUp = new bool[3];
        private static readonly bool[] ButtonHeld = new bool[3];

        /// <summary>Plan 1967: a mouse button went down (or up) at screen pixels (x, y), origin bottom left as <see cref="mousePosition"/> reads it. A button that
        /// goes down is held until it goes up. Fed by the harness's presses (the same events a window's controls read, plan 1953). A button outside 0 to 2 is
        /// ignored.</summary>
        public static void PeriapsisMouse(int button, bool down, float x, float y)
        {
            PeriapsisPointer = new Vector3(x, y, 0f);
            if (button < 0 || button >= ButtonHeld.Length)
                return;
            if (down)
            {
                ButtonDown[button] = true;
                ButtonHeld[button] = true;
            }
            else
            {
                ButtonUp[button] = true;
                ButtonHeld[button] = false;
            }
        }

        /// <summary>Plan 1967: clears the button edges of the frame. The engine calls it after its tick, so a release is seen by the Update that follows it
        /// (KIS's pick-up releases an item in the world on that Update).</summary>
        public static void PeriapsisEndFrame()
        {
            System.Array.Clear(ButtonDown, 0, ButtonDown.Length);
            System.Array.Clear(ButtonUp, 0, ButtonUp.Length);
            KeysDownEdge.Clear();
            KeysUpEdge.Clear();
        }

        public static bool GetMouseButtonDown(int button) => button >= 0 && button < ButtonDown.Length && ButtonDown[button];

        public static bool GetMouseButton(int button) => button >= 0 && button < ButtonHeld.Length && ButtonHeld[button];

        /// <summary>Plan 1642 (the autopilot mod): released when the harness releases a button in the frame (plan 1967); never otherwise.</summary>
        public static bool GetMouseButtonUp(int button) => button >= 0 && button < ButtonUp.Length && ButtonUp[button];

        /// <summary>Plan 1660: the pointer where the head last pressed a mod control (screen pixels, origin bottom left, as the engine gives it), set by
        /// the provider on a click; the origin before any. The aerodynamics mod's drop-down closes its list at once while the pointer is off both the
        /// control and the list [C: its published source checks it on every GUI call], so a pointer at the origin closed it before it was drawn.</summary>
        public static Vector3 PeriapsisPointer;

        public static Vector3 mousePosition => PeriapsisPointer;
    }
}
