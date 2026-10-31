// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-missing-parts</c> scenario (plan 663, phase 6 of plan 623): a craft file that names a part the install does not hold (a pack that was uninstalled) is opened in the editor. It must load without that part, the
/// parts that hung on it must stay (joined to the part above), and the status line must tell the player which part is missing. The craft is written by the scenario (a stock pod and engine around a part no install defines);
/// nothing of a pack is needed. Arguments as for <c>editor</c>. Writes <c>harness-editor-missing-parts.json</c> and <c>editor-missing-parts.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The missing-parts scenario (plan 663, <c>EditorCheck.MissingParts.cs</c>).</summary>
    public const string MissingPartsScenario = "editor-missing-parts";

    private bool _missingPartsMode;

    private const string MissingPartName = "zzPackFuelTank";

    private static string MissingPartsCraftText() => string.Join("\n",
        "ship = Missing Part Demo",
        "version = 1.12.5",
        "type = VAB",
        "PART",
        "{",
        "\tpart = mk1pod.v2_100",
        "\tpos = 0,15,0",
        "\trot = 0,0,0,1",
        "\tlink = " + MissingPartName + "_101",
        "\tattN = bottom," + MissingPartName + "_101",
        "}",
        "PART",
        "{",
        "\tpart = " + MissingPartName + "_101",
        "\tpos = 0,13.4,0",
        "\trot = 0,0,0,1",
        "\tlink = liquidEngine_102",
        "\tattN = top,mk1pod.v2_100",
        "\tattN = bottom,liquidEngine_102",
        "\tMODULE",
        "\t{",
        "\t\tname = ModuleZzPackModule",
        "\t\tdepth = 3",
        "\t}",
        "}",
        "PART",
        "{",
        "\tpart = liquidEngine_102",
        "\tpos = 0,11.9,0",
        "\trot = 0,0,0,1",
        "\tattN = top," + MissingPartName + "_101",
        "}",
        "");

    private void AddMissingPartsScript()
    {
        OpenAndWait(CraftFacility.Vab);
        var path = Path.Combine(_outDir, "missing-part-demo.craft");
        Do(() =>
        {
            File.WriteAllText(path, MissingPartsCraftText());
            Check(!_catalogue.TryGet(MissingPartName, out _), "the part the craft names must not be in the catalogue");
            Check(Editor.LoadFile(path), "a craft with a missing part must still load");
        });
        Add(() => _stepSeconds > 0.8);
        Do(() =>
        {
            var note = Editor.LastNote;
            _report["statusNote"] = note;
            _report["parts"] = Editor.Draft.Entries.Select(e => e.PartName).ToArray();
            Check(Editor.Draft.Entries.Count == 2, $"the draft must hold the 2 parts that are installed, holds {Editor.Draft.Entries.Count}");
            Check(note.Contains(MissingPartName) && note.Contains("not installed"), "the status line must name the missing part: " + note);
            var pod = Editor.Draft.Entries.FirstOrDefault(e => e.PartName == "mk1pod_v2");
            var engine = Editor.Draft.Entries.FirstOrDefault(e => e.PartName == "liquidEngine");
            Check(pod.EntryId is not null && engine.EntryId is not null && engine.ParentEntryId == pod.EntryId, "the engine that hung on the missing part must stay, joined to the pod");
            Check(File.ReadAllText(path).Contains(MissingPartName), "the craft file on disk must be left as it was");
            Shot("editor-missing-parts.png");
        });
    }
}
