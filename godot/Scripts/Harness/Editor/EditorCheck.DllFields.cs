// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1619, <c>editor-part-mods -mods-dll-slider</c> (native mod layer on: <c>PERIAPSIS_MODHOST_NATIVE=1</c>, <c>PERIAPSIS_MODHOST_NATIVE_MODS</c> naming
/// <c>NearFutureElectrical</c>, an install with that mod): the capacitor's editor slider that its own DLL module declares (<c>Discharge Rate</c>, 80 to 160) is
/// dragged in the part window as a player does; the window shows the new value, the saved craft carries it in the module's node, and it loads back. Plan
/// 1616 checked the same through the sim only. Pictures: <c>editor-dll-slider.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    // Plan 1634: the part, the field, the value and the saved line can be named (PERIAPSIS_DLL_SLIDER_PART, _FIELD, _VALUE, _SAVED): B9PartSwitch's
    // subtype selector is checked with B9_Aero_HL_Extension_A, currentSubtypeIndex, 2 and "currentSubtypeIndex = 2". The defaults are plan 1619's capacitor.
    private static string DllSliderPart => System.Environment.GetEnvironmentVariable("PERIAPSIS_DLL_SLIDER_PART") is { Length: > 0 } p ? p : "capacitor-0625";

    private static string DllSliderField => System.Environment.GetEnvironmentVariable("PERIAPSIS_DLL_SLIDER_FIELD") ?? "";

    private static double DllSliderValue => double.TryParse(System.Environment.GetEnvironmentVariable("PERIAPSIS_DLL_SLIDER_VALUE"), System.Globalization.NumberStyles.Float,
        System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 120;

    private static string DllSliderSaved => System.Environment.GetEnvironmentVariable("PERIAPSIS_DLL_SLIDER_SAVED") is { Length: > 0 } s ? s : "dischargeActual = 120";

    private static string DllSliderValueText => DllSliderValue.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Plan 1636: the keys a MODULE node of a craft file's text lists more than once (its own values only, not its child nodes'), as "module.key".</summary>
    private static System.Collections.Generic.List<string> DoubledModuleKeys(string craft)
    {
        var found = new System.Collections.Generic.List<string>();
        var lines = craft.Split('\n').Select(l => l.Trim()).ToArray();
        for (var i = 0; i < lines.Length; i++)
        {
            if (lines[i] != "MODULE" || i + 1 >= lines.Length || lines[i + 1] != "{")
                continue;
            var depth = 0;
            var module = "";
            var seen = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (var j = i + 1; j < lines.Length; j++)
            {
                if (lines[j] == "{")
                    depth++;
                else if (lines[j] == "}")
                {
                    if (--depth == 0)
                        break;
                }
                else if (depth == 1 && lines[j].IndexOf('=') is var eq && eq > 0)
                {
                    var key = lines[j][..eq].Trim();
                    if (key == "name")
                        module = lines[j][(eq + 1)..].Trim();
                    if (!seen.Add(key))
                        found.Add(module + "." + key);
                }
            }
        }
        return found;
    }

    private void AddDllSliderScript()
    {
        var entry = "";
        var sliderId = "";
        var report = new System.Collections.Generic.Dictionary<string, object?>();
        _report["dllSlider"] = report;
        Do(() =>
        {
            Editor.Clear();
            PickFromCatalogue(DllSliderPart);
            Check(Editor.Draft.Entries.Count == 1, "the capacitor must go on as the root");
            entry = Editor.Draft.Entries.Select(e => e.EntryId).FirstOrDefault() ?? "";
            Editor.PartWindows.CloseAll();
            Check(entry.Length > 0 && Editor.PartWindows.Open(entry, new Vector2(40, 120)) == "opened", "the capacitor's window opens");
        });
        Wait(0.4);
        Do(() =>
        {
            var window = Editor.PartWindows.Find(entry);
            var ids = window?.SliderIds ?? Array.Empty<string>();
            report["sliders"] = ids.ToArray();
            sliderId = ids.FirstOrDefault(i => i.StartsWith(DemoFreePlaySession.ActionExternalFieldPrefix, StringComparison.Ordinal) && i.EndsWith(DllSliderField, StringComparison.Ordinal)) ?? "";
            Check(sliderId.Length > 0, "the window has a slider from the capacitor's DLL module (native layer on): " + string.Join(",", ids));
            var slider = window?.SliderFor(sliderId);
            report["before"] = window?.SliderText(sliderId);
            if (slider is not null)
                slider.Value = DllSliderValue; // the slider's own value_changed handler runs, as a drag ends there
        });
        Wait(0.4);
        Do(() =>
        {
            var text = Editor.PartWindows.Find(entry)?.SliderText(sliderId) ?? "";
            report["after"] = text;
            Check(text.Contains(DllSliderValueText, StringComparison.Ordinal), "the window shows the DLL slider at " + DllSliderValueText + ": " + text);
            Shot("editor-dll-slider.png");
        });
        Wait(0.3);
        Do(() =>
        {
            var path = Editor.Save("DLL slider harness");
            var craft = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
            report["savedCraft"] = path;
            Check(craft.Contains(DllSliderSaved, StringComparison.Ordinal), "the saved craft carries " + DllSliderSaved + " in the part's module");
            // Plan 1636: no MODULE node of the saved craft names a key twice (plan 1634 saw B9's currentSubtype written twice in one module).
            var doubled = DoubledModuleKeys(craft);
            report["doubledModuleKeys"] = doubled;
            Check(doubled.Count == 0, "no module node of the saved craft repeats a key: " + string.Join(", ", doubled));
            Editor.PartWindows.CloseAll();
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(path is not null && Editor.LoadFile(path), "the saved craft loads back");
        });
        Wait(0.8);
        Do(() =>
        {
            entry = Editor.Draft.Entries.Select(e => e.EntryId).FirstOrDefault() ?? "";
            Check(entry.Length > 0 && Editor.PartWindows.Open(entry, new Vector2(40, 120)) == "opened", "the loaded capacitor's window opens");
        });
        Wait(0.4);
        Do(() =>
        {
            var text = Editor.PartWindows.Find(entry)?.SliderText(sliderId) ?? "";
            report["reloaded"] = text;
            Check(text.Contains(DllSliderValueText, StringComparison.Ordinal), "the loaded craft's DLL slider shows " + DllSliderValueText + ": " + text);
        });
    }
}
