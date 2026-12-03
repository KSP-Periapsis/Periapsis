// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

/// <summary>
/// Plan 1788, <c>editor-part-mods -mods-depthmask</c> (native layer on, ReStock named in <c>PERIAPSIS_MODHOST_NATIVE_MODS</c>). The ReStock radial air intake
/// (<c>airScoop</c>) carries a depth-mask object (<c>radialintake_mask</c>) that is first a flat blue disc over the intake's opening; the mod's module turns it into
/// a depth mask (its shader becomes <c>Depth Mask</c>, which writes depth and no colour), so it must not be drawn. Checks: the part-list preview template hides the
/// mask object, and the placed intake reports it hidden to the head (the editor's hidden names). Shots: the placed intake framed close, and the whole craft.
/// Writes <c>harness-editor-part-mods.json</c> (the <c>depthMask</c> block) and <c>depthmask-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    private const string DepthMaskPart = "airScoop";
    private const string DepthMaskObject = "radialintake_mask";
    private const string RampIntakePart = "ramAirIntake";
    private const string RampIntakeObject = "rampintake_mask";

    private void AddDepthMaskScript()
    {
        string? intakeId = null;
        var mask = new Dictionary<string, string>(System.StringComparer.Ordinal);
        _report["depthMask"] = mask;
        Do(() =>
        {
            Editor.Draft.Clear();
            Editor.Placement.DraftEdited(); // the empty craft, as a New craft gives it
            Editor.Placement.Pick(Editor.PartCatalogue.ByName[DepthMaskPart]);
            intakeId = Editor.Draft.RootEntryId;
            Check(intakeId is not null, "the air intake is the craft's root part");
        });
        // The craft reaches the provider at most every 0.5 s; the module reacts to it, then the editor takes the change.
        Wait(3.0);
        Do(() =>
        {
            // The part-list preview: the template the editor builds for the catalogue entry (no craft, no placement).
            var preview = Editor.Models.Instance(DepthMaskPart, bottomOccupied: false);
            var previewMask = GodotClipTree.FindBelow(preview, DepthMaskObject);
            mask["previewMaskFound"] = previewMask is null ? "no" : "yes";
            mask["previewMaskVisible"] = previewMask is { Visible: true } ? "yes" : "no";
            var objects = new List<string>();
            ListObjects(preview, objects);
            mask["previewObjects"] = string.Join(",", objects);
            var def = Editor.Models.Definition(DepthMaskPart);
            if (def is not null)
            {
                mask["defModels"] = string.Join(",", def.SourceNode.Nodes.Where(n => n.Name == "MODEL").Select(n => n.GetValues("model").Count > 0 ? n.GetValues("model")[0] : "(none)"));
                mask["defModules"] = string.Join(",", def.SourceNode.Nodes.Where(n => n.Name == "MODULE").Select(n => n.GetValues("name").Count > 0 ? n.GetValues("name")[0] : "(none)"));
                mask["defExtras"] = Periapsis.Data.Parts.PartModelBlocks.Extras(def, Path.Combine(_installPath, "GameData")).Count.ToString(CultureInfo.InvariantCulture);
            }
            preview.QueueFree();
            Check(previewMask is null || !previewMask.Visible, "the part-list preview hides the depth mask object");
        });
        Do(() =>
        {
            // The ramp intake, the one the owner saw blue in the part list (its mask is a flat disc over the ramp's opening).
            var ramp = Editor.Models.Instance(RampIntakePart, bottomOccupied: false);
            var rampMask = GodotClipTree.FindBelow(ramp, RampIntakeObject);
            mask["rampPreviewMaskFound"] = rampMask is null ? "no" : "yes";
            mask["rampPreviewMaskVisible"] = rampMask is { Visible: true } ? "yes" : "no";
            ramp.QueueFree();
            Check(rampMask is null || !rampMask.Visible, "the ramp intake's part-list preview hides its depth mask object");
        });
        Do(() =>
        {
            var placed = HiddenObjectsOf(intakeId);
            mask["placedHidden"] = placed;
            mask["partsPlaced"] = Editor.Draft.Entries.Count.ToString(CultureInfo.InvariantCulture);
            Check(Editor.Draft.Entries.Count == 1, "the intake alone is the one part in the draft");
            Check(placed.Split(',').Contains(DepthMaskObject), "the placed intake reports its depth mask object hidden");
            Shot("depthmask-whole.png");
            Editor.Scene.Camera.SetFreeView(new Vector3(0.0f, 1.4f, 2.6f), new Vector3(0.0f, 1.2f, 0.0f));
        });
        Wait(1.0);
        Do(() =>
        {
            Shot("depthmask-placed.png");
            Editor.Scene.Camera.ClearFreeView();
        });
    }

    // The node names below a node, a hidden one marked "(off)" (the part-list template's objects, for the report).
    private static void ListObjects(Node node, List<string> into)
    {
        foreach (var child in node.GetChildren())
        {
            if (child is Node3D node3d && child.Name != "")
                into.Add(node3d.Name + (node3d.Visible ? "" : "(off)"));
            ListObjects(child, into);
        }
    }
}
