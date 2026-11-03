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
                // Plan 530: a three-quarter view, 0.7 rad short of square on (cos 0.765), not face-on.
                Check(Math.Abs(stageOutward.Y) > 0.9f || (facing > 0.3f && facing < 0.85f), $"{name}: its outer side must face the camera at a slant, not square on ({facing:F3})");
                holder.QueueFree();
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                    continue;
                image.Resize(image.GetWidth() * 3, image.GetHeight() * 3, Image.Interpolation.Lanczos);
                image.SavePng(Path.Combine(_outDir, "editor-attach-preview-" + name + ".png"));
            }
        });

        // 4. Plan 530: wheels and a spread of other parts, drawn in the three-quarter view, as a contact sheet and with the share of the tile each silhouette fills.
        var sheetNames = new[] { "roverWheel1", "roverWheel2", "roverWheel3", "wheelMed", "GearSmall", "parachuteRadial", "radialDrogue", "RCSBlock_v2", "radialDecoupler", "fuelTank", "liquidEngine", "Decoupler_1", "Decoupler_2", "Separator_1", "radialDecoupler2", "HeatShield1", "HeatShield2", "dockingPort2", "dockingPortLarge", "solarPanels1", "solarPanels2", "solarPanels3", "solarPanels4", "solarPanels5", "navLight1", "telescopicLadder", "parachuteSingle", "MiniDrill", "RadialDrill", "ladder1", "telescopicLadderBay", "spotLight1" };
        Do(() => Editor.Previews.Request(sheetNames));
        Add(() => sheetNames.All(n => Editor.Models.Definition(n) is null || Editor.Previews.Get(n) is not null) || (_stepSeconds > 40 && FailOnce("sheet previews not ready")));
        Do(() =>
        {
            const int tile = PartPreviewRenderer.Size;
            var sheet = Image.CreateEmpty(tile * 6, tile * 6, false, Image.Format.Rgba8);
            sheet.Fill(new Color(0.18f, 0.2f, 0.24f));
            var index = 0;
            foreach (var name in sheetNames)
            {
                var image = Editor.Previews.Get(name)?.GetImage();
                if (image is null)
                {
                    _log.Add($"{name}: no picture (not in this install)");
                    continue;
                }
                image.Convert(Image.Format.Rgba8);
                int x0 = tile, y0 = tile, x1 = -1, y1 = -1;
                for (var y = 0; y < image.GetHeight(); y++)
                    for (var x = 0; x < image.GetWidth(); x++)
                        if (image.GetPixel(x, y).A > 0.1f)
                        {
                            x0 = Math.Min(x0, x); x1 = Math.Max(x1, x);
                            y0 = Math.Min(y0, y); y1 = Math.Max(y1, y);
                        }
                var fill = x1 < 0 ? 0.0 : Math.Max(x1 - x0 + 1, y1 - y0 + 1) / (double)tile;
                _report["fill-" + name] = Math.Round(fill, 3);
                _log.Add($"{name}: silhouette spans {fill:P0} of the tile");
                Check(fill > 0.5, $"{name}: silhouette fills only {fill:P0} of its tile");
                sheet.BlitRect(image, new Rect2I(0, 0, image.GetWidth(), image.GetHeight()), new Vector2I(index % 6 * tile, index / 6 * tile));
                index++;
            }
            sheet.SavePng(Path.Combine(_outDir, "editor-attach-contact-sheet.png"));
        });

        // 5. Plan 1430: a radial part aimed at an open lattice girder attaches to it (box pick); at a tank it attaches to the tank (mesh pick).
        foreach (var rootPart in new[] { "trussPiece1x", "strutOcto", "strutCube", "fuelTank", "structuralMiniNode", "Size1p5_Strut_Decoupler" })
        {
            var rootName = rootPart;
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
                PickFromCatalogue(rootName);
                Check(Editor.Draft.Entries.Count == 1, rootName + " goes on as the root");
            });
            Do(() => PickFromCatalogue("RCSBlock_v2"));
            Do(() => Aim(Entry(0).AssemblyPose.TransformPoint(Vec3.Zero), Front));
            Add(() => _stepSeconds > 0.4);
            Do(() => ClickAim());
            Add(() => _stepSeconds > 0.4);
            Do(() =>
            {
                var placed = Editor.Draft.Entries.Count == 2;
                Check(placed, rootName + ": the radial part must be placed: " + Editor.Draft.Entries.Count);
                var onRoot = placed && Entry(1).ParentEntryId == Entry(0).EntryId;
                _report["girderAttach-" + rootName] = onRoot;
                Check(onRoot, rootName + ": the radial part must attach to the part aimed at");
            });
        }

        AddControlSurfaceAttach();
    }

    /// <summary>
    /// Plan 774: control surfaces (elevon, canard, rudder) held over the face of a wing with real cursor motion and a click, in both buildings, angle snap on and off, no symmetry, Radial 2x and Mirror 2x:
    /// the hover must name the wing's surface node (a surface candidate) and the click must place the surface on that wing, plus its twin.
    /// </summary>
    private void AddControlSurfaceAttach()
    {
        var wings = new[] { "structuralWing", "deltaWing" };
        var surfaces = new[] { "StandardCtrlSrf", "elevon2", "wingShuttleElevon1", "AdvancedCanard" };
        foreach (var facility in new[] { CraftFacility.Vab, CraftFacility.Sph })
        {
            OpenAndWait(facility);
            Do(() => Editor.SetUiVisible(false));
            foreach (var wingName in wings)
            foreach (var surfaceName in surfaces)
            foreach (var snap in new[] { true, false })
            foreach (var mode in new[] { "none", "radial", "mirror" })
            {
                var wing = wingName;
                var surface = surfaceName;
                var snapOn = snap;
                var symmetry = mode;
                var label = $"{facility}-{wing}-{surface}-snap{(snapOn ? "On" : "Off")}-{symmetry}";
                ResetHangar(wing);
                Do(() =>
                {
                    Editor.Draft.SurfaceSnap = snapOn;
                    if (symmetry != "none")
                    {
                        PressSegment(Editor.Symmetry.MethodRow, symmetry == "mirror" ? 1 : 0);
                        PressSegment(Editor.Symmetry.CountRow, 1);
                    }
                    else
                    {
                        PressSegment(Editor.Symmetry.CountRow, 0);
                    }
                    PickFromCatalogue(surface);
                    var box = BoundsOf(0);
                    var thin = Thinnest(Extent(box));
                    var towardCamera = Axis(thin);
                    var other = new[] { 0, 1, 2 }.Where(a => a != thin).ToArray();
                    // A point on the face a third of the way along its longer side, seen along the thin axis.
                    var target = Centre(box) + Axis(other[0]) * (Extent(box)[other[0]] * 0.2);
                    Aim(target, towardCamera);
                });
                Add(() => _stepSeconds > 0.4);
                Do(() =>
                {
                    var text = Describe(Editor.Draft, Editor.Placement);
                    _log.Add($"{label}: {text}");
                    Check(text.Contains(" surface", StringComparison.Ordinal) && text.StartsWith($"candidate={Entry(0).EntryId}/", StringComparison.Ordinal), $"{label}: a control surface over a wing's face must name a surface candidate on the wing: {text}");
                    _report["cs-hover-" + label] = text;
                });
                Do(() => ClickAim());
                Add(() => _stepSeconds > 0.3);
                Do(() =>
                {
                    var expected = symmetry == "none" ? 2 : 3;
                    var onWing = Editor.Draft.Entries.Count(e => e.ParentEntryId == Entry(0).EntryId && e.PartName == surface);
                    Check(onWing == expected - 1, $"{label}: {expected - 1} control surface(s) on the wing expected, found {onWing} (entries {Editor.Draft.Entries.Count})");
                    Editor.Placement.Cancel();
                });
            }
        }
    }
}
