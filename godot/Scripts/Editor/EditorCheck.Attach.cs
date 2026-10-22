// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Craft;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-attach</c> scenario (plan 490). (1) A NERV held upside down over a tank's top node mates by its own top node (the one that now faces down) and snaps; upright it mates by its bottom node.
/// (2) A size-0 probe core held over the 10 m inflatable heat shield's node (two size classes apart) is legal and snaps, and the shield is not put in a stage. (3) The catalogue pictures of the
/// radial parachutes, an RCS block and a radial decoupler show the side that faces away from the hull. Arguments as for <c>editor</c>. Writes <c>harness-editor-attach.json</c>, <c>editor-attach-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The attach scenario (plan 490, <c>EditorCheck.Attach.cs</c>).</summary>
    public const string AttachScenario = "editor-attach";

    private bool _attachMode;

    private void AddAttachScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => Editor.SetUiVisible(false));

        // 1. A NERV upside down over a tank's top node.
        Do(() =>
        {
            PickFromCatalogue("fuelTank");
            Check(Editor.Draft.Entries.Count == 1, "the tank goes on as the root");
        });
        Do(() => PickFromCatalogue("nuclearEngine"));
        Do(() => Aim(NodeWorld(0, "node_stack_top") - Editor.Placement.FreeRotation.Rotate(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_bottom")), Front));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _log.Add("upright over the tank: " + text);
            Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_bottom"), "an upright engine mates by its bottom node: " + text);
        });
        Do(() => Editor.Placement.Rotate(EditorRotationStep.XPositive, flip: true));
        Do(() =>
        {
            var turned = Editor.Placement.FreeRotation.Rotate(Vec3.UnitY);
            Check(turned.Y < -0.99, "a half turn about X must turn the engine upside down: " + turned.Y);
            Aim(NodeWorld(0, "node_stack_top") - Editor.Placement.FreeRotation.Rotate(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_top")), Front);
        });
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _report["flippedHover"] = text;
            Check(text.StartsWith("candidate=0/node_stack_top<-node_stack_top"), "an engine held upside down must mate by its top node and snap: " + text);
            Shot("editor-attach-1-flipped-hover.png");
        });
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.3);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, "the flipped engine must be placed: " + Editor.Draft.Entries.Count);
            if (Editor.Draft.Entries.Count == 2)
            {
                var engine = Entry(1);
                Check(engine.ParentEntryId == Entry(0).EntryId && engine.ChildNodeKey == "node_stack_top" && engine.ParentNodeKey == "node_stack_top", $"the engine must hang on the tank's top node by its own top node: {engine.ParentNodeKey}/{engine.ChildNodeKey}");
                var topNode = Entry(1).AssemblyPose.TransformPoint(NodeLocal(Editor.PartCatalogue, "nuclearEngine", "node_stack_top"));
                Check((topNode - NodeWorld(0, "node_stack_top")).Magnitude < 0.01, "the engine's top node must sit on the tank's top node");
                var up = Entry(1).AssemblyPose.Rotation.Rotate(Vec3.UnitY);
                Check(up.Y < -0.99, "the placed engine must stay upside down: " + up.Y);
            }
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-attach-2-flipped-placed.png"));

        // 2. The 10 m heat shield, with a size-0 probe core over it.
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.Clear();
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
        });
        Wait(0.4);
        Do(() =>
        {
            PickFromCatalogue("InflatableHeatShield");
            Check(Editor.Draft.Entries.Count == 1, "the heat shield goes on as the root");
        });
        Do(() => PickFromCatalogue("probeCoreOcto_v2"));
        Do(() => Aim(NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "probeCoreOcto_v2", "node_stack_bottom"), Front));
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _report["shieldHover"] = text;
            Check(text.StartsWith($"candidate={Entry(0).EntryId}/node_stack_bottom<-node_stack_bottom"), "a size-0 probe core must snap to the size-2 heat shield node: " + text);
            Shot("editor-attach-3-shield-hover.png");
        });
        Do(() => ClickAim());
        Add(() => _stepSeconds > 0.4);
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 2, "the probe core must be placed on the shield: " + Editor.Draft.Entries.Count);
            Check(Entry(0).Stage is null, "the heat shield must not be in a stage: " + Entry(0).Stage);
            _report["shieldStage"] = Entry(0).Stage?.ToString() ?? "none";
            _report["stages"] = Editor.Draft.GetStages().Count(r => r.Members.Count > 0);
            Editor.FrameDraft();
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-attach-4-shield-placed.png"));

        // 3. The catalogue pictures of radial parts show their outer side.
        var radial = new[] { "parachuteRadial", "radialDrogue", "RCSBlock_v2", "radialDecoupler" };
        Do(() => Editor.Previews.Request(radial));
        Add(() => radial.All(n => Editor.Previews.Get(n) is not null) || (_stepSeconds > 30 && FailOnce("radial previews not ready")));
        Do(() =>
        {
            var toCamera = new Godot.Vector3(0.8f, 0f, 1.0f).Normalized();
            foreach (var name in radial)
            {
                var definition = Editor.Models.Definition(name)!;
                var holder = Editor.Models.Instance(name, false);
                var bounds = EditorPartModels.MeshBoundsLocal(holder);
                var outward = bounds is { } b ? PartPreviewRules.OutwardDirection(definition, b.Centre, b.Size) : null;
                if (outward is not { } o)
                {
                    _log.Add($"{name}: no outer side (plate, strut or no surface node)");
                    holder.QueueFree();
                    continue;
                }
                var pose = PartPreviewRenderer.TurnedToFaceCamera(PartPreviewRenderer.HolderTransform(definition), definition, holder);
                var stageOutward = pose.Basis * GodotFrames.ModelBasis * new Godot.Vector3((float)o.X, (float)o.Y, (float)o.Z);
                var flat = new Godot.Vector3(stageOutward.X, 0f, stageOutward.Z);
                var facing = flat.Length() < 0.01f ? 1f : flat.Normalized().Dot(toCamera);
                _report["facing-" + name] = Math.Round(facing, 3);
                _log.Add($"{name}: outer side {o.X:F2},{o.Y:F2},{o.Z:F2}; facing the camera {facing:F3}");
                Check(Math.Abs(stageOutward.Y) > 0.9f || facing > 0.99f, $"{name}: its outer side must face the camera ({facing:F3})");
                holder.QueueFree();
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                    continue;
                image.Resize(image.GetWidth() * 3, image.GetHeight() * 3, Image.Interpolation.Lanczos);
                image.SavePng(Path.Combine(_outDir, "editor-attach-preview-" + name + ".png"));
            }
        });
    }
}
