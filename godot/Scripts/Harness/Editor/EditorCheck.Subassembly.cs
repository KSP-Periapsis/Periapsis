// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Save;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-subassembly</c> scenario (plan 751): the build of <c>editor</c> (12 parts, a staged engine and boosters) is saved in pieces as subassemblies through the save window (one side of a symmetry set, then the whole upper stack),
/// found in the parts list's Subassemblies category (search by name and description, pictures of the branch alone), attached to a new craft by the stack node (staging merged into the craft's same-numbered stages, symmetry sets inside kept,
/// one undo step) and by the hull surface in Mirror x3, cancelled, deleted after a question, and found again in the other building (one list). Arguments as for <c>editor</c>. Writes <c>harness-editor-subassembly.json</c> and
/// <c>editor-subassembly-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The subassembly scenario (plan 751, <c>EditorCheck.Subassembly.cs</c>).</summary>
    public const string SubassemblyScenario = "editor-subassembly";

    private bool _subassemblyMode;

    private const string SideBooster = "Side booster";
    private const string UpperStack = "Upper stack";

    private string SubassemblyFolder => new GameFolder(_flow.SavesRoot).SubassembliesPath(Flight!.ActiveGameSlug!);

    private static bool LayerOn(Node node)
    {
        if (node is VisualInstance3D visual && (visual.Layers & EditorScene.CraftLayer) != 0)
            return true;
        foreach (var child in node.GetChildren())
        {
            if (LayerOn(child))
                return true;
        }
        return false;
    }

    private void SaveSubassemblyThroughTheWindow(string label, Func<string> entryId, string name, string description)
    {
        Do(() => Check(Editor.RequestSaveSubassembly(entryId()), $"{label}: the save window must open"));
        Add(() => Editor.OpenSubassemblyDialog is { } dialog && (dialog.Picture?.Texture is not null || _stepSeconds > 15));
        Do(() =>
        {
            var dialog = Editor.OpenSubassemblyDialog;
            Check(dialog is not null, $"{label}: the window is open");
            if (dialog is null)
                return;
            Check(dialog.Picture?.Texture is not null, $"{label}: the window must show the picture the tile will have");
            dialog.NameField!.Text = name;
            dialog.DescriptionField!.Text = description;
            dialog.SaveButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenSubassemblyDialog is null, $"{label}: Save must close the window");
        });
        Add(() => ThumbnailCapture.Pending == 0 && _stepSeconds > 0.4);
    }

    private void AddSubassemblyScript()
    {
        // Plan 809: a file already in the game's Subassemblies folder before the editor opens enables the category and is listed (it is taken away again below).
        const string Seeded = "Seeded before opening";
        Do(() =>
        {
            Directory.CreateDirectory(SubassemblyFolder);
            File.WriteAllText(SubassemblyLibrary.PathFor(SubassemblyFolder, Seeded), "ship = " + Seeded + "\nversion = 1.12.5\ntype = Debris\n");
        });
        OpenAndWait(CraftFacility.Vab);
        Do(() =>
        {
            // Plan 810: the editor's per-game folders are those of the active game as it is now (read at use, not when the editor was built).
            var games = new GameFolder(_flow.SavesRoot);
            var slug = Flight!.ActiveGameSlug!;
            var (ships, autosave, subassemblies) = Editor.GamePathsNow;
            Check(ships == games.ShipsVabPath(slug), $"the editor's ships folder must be the active game's: {ships}");
            Check(autosave == games.EditorPath(slug), $"the editor's autosave folder must be the active game's: {autosave}");
            Check(subassemblies == games.SubassembliesPath(slug), $"the editor's subassemblies folder must be the active game's: {subassemblies}");
            Check(Editor.Catalogue.SubassembliesEnabled, "a file present before the editor opens must enable the Subassemblies category");
            Check(Editor.Catalogue.CategoryButton(CataloguePanel.SubassembliesCategory) is { Disabled: false } button && button.Modulate.A > 0.99f, "the category button must be enabled and at full strength");
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.ListedSubassemblyNames.SequenceEqual(new[] { Seeded }), "the seeded subassembly must be listed: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
            _report["seededListed"] = Editor.Catalogue.ListedSubassemblyNames.Count;
            File.Delete(SubassemblyLibrary.PathFor(SubassemblyFolder, Seeded));
            Editor.Catalogue.RefreshSubassemblies();
            Check(!Editor.Catalogue.SubassembliesEnabled && Editor.Catalogue.ListedSubassemblyNames.Count == 0, "with the folder empty again the category must read as empty");
            Editor.Catalogue.SelectCategory(Editor.Catalogue.Categories[0]);
        });
        AddBuild();
        string Decoupler() => Editor.Draft.Entries.First(e => e.PartName == "radialDecoupler").EntryId;
        string Tank() => Editor.Draft.Entries[IndexOf("fuelTank")].EntryId;
        Do(() =>
        {
            // Stages: the engine fires last (stage 2), the boosters before it (stage 1; the set goes together).
            while (Editor.Draft.StageCount < 3)
                Editor.Draft.AddStage();
            Editor.Draft.AssignStage(Editor.Draft.Entries.First(e => e.PartName == "liquidEngine").EntryId, 2);
            Editor.Draft.AssignStage(Editor.Draft.Entries.First(e => e.PartName == "fuelTankSmall").EntryId, 1);
            _report["buildStageCount"] = Editor.Draft.StageCount;
            Check(Editor.Draft.StageCount == 3, $"the build must have 3 stage slots, has {Editor.Draft.StageCount}");
            _report["subassemblyFolder"] = "<scratchpad>/.../" + SubassemblyLibrary.FolderName;
        });

        // ---- save one side of a symmetry set, and the picture of its branch alone ----------------------------------------------------
        Do(() =>
        {
            // Plan 810: empty folder, a parts category open: the button is at half strength.
            Check(!Editor.Catalogue.InSubassemblies && !Editor.Catalogue.SubassembliesEnabled, "before the first save the category must read as empty with a parts category open");
            Check(Editor.Catalogue.CategoryButton(CataloguePanel.SubassembliesCategory) is { } empty && empty.Modulate.A < 0.6f, "the empty category's button must be at half strength");
        });
        SaveSubassemblyThroughTheWindow("side booster", Decoupler, SideBooster, "Radial decoupler\nwith a small tank");
        Do(() =>
        {
            // The save alone (no editor re-entry, another category still open) must bring the button to full strength.
            Check(!Editor.Catalogue.InSubassemblies && Editor.Catalogue.SubassembliesEnabled, "a save must enable the category with another category open");
            Check(Editor.Catalogue.CategoryButton(CataloguePanel.SubassembliesCategory) is { Disabled: false } full && full.Modulate.A > 0.99f, "after a save the button must be at full strength");
            Check(Editor.Catalogue.SubassemblySource?.Invoke()?.Any(i => i.Name == SideBooster) == true, "the saved file must be in the list");
            _report["buttonFullAfterSave"] = true;
            var path = SubassemblyLibrary.PathFor(SubassemblyFolder, SideBooster);
            Check(File.Exists(path), "the side booster file must be written in the game's Subassemblies folder");
            var doc = CraftDocument.Parse(ConfigParser.ParseFile(path).File!);
            _report["sideBoosterParts"] = doc.Parts.Count;
            Check(doc.Parts.Count == 2, $"saving one side of the set must save only that side: a decoupler and its booster, file holds {doc.Parts.Count}");
            Check(doc.GetHeader("vesselType") == "Debris", "a subassembly file carries vesselType Debris");
            Check(doc.Description is { } text && text.Contains(EditorSubassembly.LineBreakGlyph) && !text.Contains('\n'), "the description's line break must be one header line");
            var picture = SubassemblyLibrary.PicturePathFor(path);
            Check(File.Exists(picture), "the picture must be written beside the file");
            var image = Image.LoadFromFile(picture);
            _report["pictureSize"] = image is null ? "none" : image.GetWidth() + "x" + image.GetHeight();
            Check(image is not null && image.GetWidth() == ThumbnailCapture.CraftWidth, "the picture must be a craft-width PNG");
            // The picture shows the branch alone: only its parts' visuals carry the picture layer.
            var branch = Editor.Draft.GetSubtree(Decoupler()).Select(e => e.EntryId).ToHashSet();
            var wrong = 0;
            for (var i = 0; i < Editor.Draft.Entries.Count; i++)
            {
                var on = Editor.Scene.HolderAt(i) is { } holder && LayerOn(holder);
                if (on != branch.Contains(Editor.Draft.Entries[i].EntryId))
                    wrong++;
            }
            Check(wrong == 0, $"the picture layer must be on the branch's parts only; {wrong} parts are wrong");
        });

        // ---- the whole upper stack; the name is refused while it is a placeholder; an overwrite is asked --------------------------------
        Do(() => Check(Editor.RequestSaveSubassembly(Tank()), "the upper stack's window must open"));
        Add(() => Editor.OpenSubassemblyDialog is not null);
        Do(() =>
        {
            var dialog = Editor.OpenSubassemblyDialog!;
            dialog.NameField!.Text = "Untitled Ship";
            dialog.SaveButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenSubassemblyDialog is not null && dialog.Message.Contains("Name the subassembly"), "a placeholder name must be refused: " + dialog.Message);
            dialog.NameField.Text = SideBooster;
            dialog.SaveButton.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenSubassemblyDialog is not null && dialog.SaveButton.Text == "Overwrite" && dialog.Message.Contains("already saved"), "a name in use must ask before it overwrites: " + dialog.Message);
            _report["overwriteMessage"] = dialog.Message;
            dialog.CancelButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenSubassemblyDialog is null, "Cancel must close the window");
            Check(CraftDocument.Parse(ConfigParser.ParseFile(SubassemblyLibrary.PathFor(SubassemblyFolder, SideBooster)).File!).Parts.Count == 2, "a cancelled overwrite must leave the file as it was");
        });
        SaveSubassemblyThroughTheWindow("upper stack", Tank, UpperStack, "Tank, engine, boosters and fins");
        Do(() =>
        {
            var doc = CraftDocument.Parse(ConfigParser.ParseFile(SubassemblyLibrary.PathFor(SubassemblyFolder, UpperStack)).File!);
            _report["upperStackParts"] = doc.Parts.Count;
            _report["upperStackStages"] = doc.Parts.Select(p => p.GetFirst("istg")).ToArray();
            // The build's 12 parts less the pod and the panel (which hangs on the pod, not under the tank).
            Check(doc.Parts.Count == 10, $"the upper stack file must hold the 10 parts under the tank, holds {doc.Parts.Count}");
            Check(doc.Parts.Any(p => p.GetFirst("istg") == "2") && doc.Parts.Any(p => p.GetFirst("istg") == "1"), "the stage numbers must be kept as they were");
        });

        // ---- the category: list, search by name and description, pictures ---------------------------------------------------------------
        Do(() =>
        {
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.InSubassemblies, "the Subassemblies category must be selectable");
            Check(Editor.Catalogue.ListedSubassemblyNames.OrderBy(n => n).SequenceEqual(new[] { SideBooster, UpperStack }), "the category must list both: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
            Check(Editor.Catalogue.CategoryButton(CataloguePanel.SubassembliesCategory) is not null, "the icon bar must have the category's button");
            Editor.Catalogue.RefreshSubassemblies();
            Check(Editor.Catalogue.SubassemblyPicture(SideBooster) is not null && Editor.Catalogue.SubassemblyPicture(UpperStack) is not null, "both tiles must show their picture");
            Editor.Catalogue.SetSearch("small tank");
            Check(Editor.Catalogue.ListedSubassemblyNames.SequenceEqual(new[] { SideBooster }), "a search must match the description: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
            Editor.Catalogue.SetSearch("upper");
            Check(Editor.Catalogue.ListedSubassemblyNames.SequenceEqual(new[] { UpperStack }), "a search must match the name: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
            Editor.Catalogue.SetSearch("zzz");
            Check(Editor.Catalogue.ListedSubassemblyNames.Count == 0, "a search with no match must list nothing");
            Editor.Catalogue.SetSearch("");
            Check(Editor.Catalogue.ListedSubassemblyNames.Count == 2, "an empty search lists both again");
            Check(Editor.Catalogue.ListedPartNames.Count == 0, "no part tile is listed in the category");
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-subassembly-category.png"));

        // ---- attach by the stack node: a craft of a pod whose stage 2 already exists ---------------------------------------------------------
        Do(() =>
        {
            Editor.Clear();
            PickFromCatalogue("mk1pod_v2");
            Check(Editor.Draft.Entries.Count == 1, "the pod must be the root");
            for (var i = 0; i < 3; i++)
                Editor.Draft.AddStage();
            Editor.Draft.AssignStage(Editor.Draft.Entries[0].EntryId, 2);
            Editor.CommitHistory(); // the pod alone is the step an undo goes back to
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.PickSubassembly(UpperStack), "the tile must be pickable");
            Check(Editor.Placement.Placing && Editor.Placement.HoldingSubassembly, "a picked tile must put the subassembly in hand");
            Check(Editor.Placement.Hand?.Name == "fuelTank", "the root part of the subassembly is the part in hand");
        });
        Do(() => Aim(NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), Front));
        Add(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _log.Add("hover upper stack: " + text);
            Check(text.StartsWith($"candidate={Editor.Draft.Entries[0].EntryId}/node_stack_bottom<-node_stack_top") && text.Contains("copies=0"), "the subassembly must snap to the pod's bottom node by its root part's node: " + text);
            Shot("editor-subassembly-attach.png");
            return true;
        });
        Do(() => ClickAim());
        Do(() =>
        {
            var draft = Editor.Draft;
            _report["attachedParts"] = draft.Entries.Count;
            Check(!Editor.Placement.Placing, "the click must put the subassembly down");
            Check(draft.Entries.Count == 11, $"the pod and the 10 parts must make 11, got {draft.Entries.Count}");
            Check(draft.IsNodeOccupied(draft.Entries[0].EntryId, "node_stack_bottom"), "the pod's bottom node must be occupied");
            Check(draft.Entries.Select(e => e.EntryId).Distinct().Count() == draft.Entries.Count, "no two entries may share an id");
            var decouplers = draft.Entries.Where(e => e.PartName == "radialDecoupler").ToList();
            Check(decouplers.Count == 3 && draft.GetGroupMembers(decouplers[0].EntryId).Count == 3, "the symmetry set inside the subassembly must be a set of 3 again");
            var fins = draft.Entries.Where(e => e.PartName == "basicFin").ToList();
            Check(fins.Count == 2 && draft.GetGroupMembers(fins[0].EntryId).Count == 2, "the fins' set must be a set of 2 again");
            Check(draft.TryGetGroupSymmetryMethod(decouplers[0].SymmetryGroupId!, out var method) && method == EditorSymmetryMethod.Mirror, "the decouplers' set must keep its Mirror method");
            Check(draft.TryGetGroupSymmetryMethod(fins[0].SymmetryGroupId!, out var finMethod) && finMethod == EditorSymmetryMethod.Radial, "the fins' set must keep its Radial method");
            // Stages merge into the craft's same-numbered stages: no slot was added, the pod and the engine share stage 2, the boosters are in stage 1.
            Check(draft.StageCount == 3, $"the stages must merge, not add: {draft.StageCount} slots");
            var rows = draft.GetStages();
            var two = rows.Single(r => r.Index == 2).Members.Select(m => m.PartName).OrderBy(n => n).ToArray();
            _report["stage2"] = two;
            Check(two.SequenceEqual(new[] { "liquidEngine", "mk1pod_v2" }), "stage 2 must hold the pod and the engine: " + string.Join(", ", two));
            Check(rows.Single(r => r.Index == 1).Members.Count(m => m.PartName == "fuelTankSmall") == 3, "stage 1 must hold the 3 boosters");
            Editor.CommitHistory();
        });
        Do(() =>
        {
            Check(Editor.Undo() && Editor.Draft.Entries.Count == 1, $"one undo must take the whole attached set away, {Editor.Draft.Entries.Count} parts left");
            Check(Editor.Redo() && Editor.Draft.Entries.Count == 11, $"redo must bring it back, {Editor.Draft.Entries.Count} parts");
        });

        // ---- cancel: nothing was taken from the draft ----------------------------------------------------------------------------------------
        Do(() =>
        {
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.PickSubassembly(SideBooster) && Editor.Placement.HoldingSubassembly, "the side booster must be pickable");
            Editor.Placement.Cancel();
            Check(!Editor.Placement.Placing && !Editor.Placement.HoldingSubassembly && Editor.Draft.Entries.Count == 11, "a cancel must drop the subassembly and leave the craft as it was");
        });

        // ---- attach on the hull surface in Mirror x3: one held part, three branches ---------------------------------------------------------
        Do(() =>
        {
            PressSegment(Editor.Symmetry.MethodRow, 1);
            PressKey(Key.X);
            PressKey(Key.X);
        });
        Do(() =>
        {
            Check(Editor.Draft.ToolMethod == EditorSymmetryMethod.Mirror && Editor.Draft.RadialCount == 3, $"Mirror x3 must be set, got {Editor.Draft.ToolMethod} x{Editor.Draft.RadialCount}");
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.PickSubassembly(SideBooster), "the side booster must be pickable");
        });
        Do(() => Aim(Entry(IndexOf("fuelTank")).AssemblyPose.Position + new Periapsis.Sim.Math.Vec3(0, 0.3, 0), Az(15)));
        Add(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            _log.Add("hover side booster: " + text);
            Check(text.Contains("surface") && text.Contains("copies=2"), "the side booster must lie on the hull with two copies: " + text);
            return true;
        });
        Do(() => ClickAim());
        Do(() =>
        {
            var draft = Editor.Draft;
            _report["afterSymmetryParts"] = draft.Entries.Count;
            Check(draft.Entries.Count == 17, $"the 11 parts and three branches of two must make 17, got {draft.Entries.Count}");
            Check(draft.Entries.Select(e => e.EntryId).Distinct().Count() == draft.Entries.Count, "no two entries may share an id");
            Check(draft.Entries.Count(e => e.PartName == "radialDecoupler") == 6 && draft.Entries.Count(e => e.PartName == "fuelTankSmall") == 6, "the craft must hold 6 decouplers and 6 boosters");
            Check(draft.StageCount == 3, $"the stages must merge into the same numbers, not add slots: {draft.StageCount}");
            var sixBoosters = draft.GetStages().Single(r => r.Index == 1).Members.Count(m => m.PartName == "fuelTankSmall");
            Check(sixBoosters == 6, $"stage 1 must now hold all 6 boosters, holds {sixBoosters}");
            var landed = draft.Entries.Where(e => e.PartName == "radialDecoupler").GroupBy(e => e.SymmetryGroupId).ToList();
            Check(landed.Count == 2 && landed.All(g => g.Count() == 3), "the new decouplers must be one set of 3, the old ones another");
            Editor.Scene.Camera.ClearFreeView();
            Editor.FrameDraft();
            Editor.Scene.Camera.Distance = 12;
            Editor.Scene.Camera.YawDegrees = 28;
            Editor.Scene.Camera.PitchDegrees = 12;
        });
        Add(() => _stepSeconds > 0.4);
        Do(() => Shot("editor-subassembly-symmetry.png"));

        // ---- the other building has the same list; the frame is carried; delete asks first -----------------------------------------------
        Do(() => Flight!.CloseEditor());
        OpenAndWait(CraftFacility.Sph);
        Do(() => PickFromCatalogue("mk1pod_v2"));
        Add(() => _stepSeconds > 0.6); // the pod's meshes are what the hover looks at
        Do(() =>
        {
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Check(Editor.Catalogue.ListedSubassemblyNames.OrderBy(n => n).SequenceEqual(new[] { SideBooster, UpperStack }), "the hangar must list the same subassemblies: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
            Check(Editor.Catalogue.PickSubassembly(UpperStack) && Editor.Placement.HoldingSubassembly, "the upper stack must be pickable in the hangar");
        });
        Do(() => Aim(NodeWorld(0, "node_stack_bottom") - NodeLocal(Editor.PartCatalogue, "fuelTank", "node_stack_top"), Front));
        Add(() =>
        {
            var text = Describe(Editor.Draft, Editor.Placement);
            Check(text.StartsWith($"candidate={Editor.Draft.Entries[0].EntryId}/node_stack_bottom<-node_stack_top"), "SPH: the subassembly must snap to the pod's bottom node: " + text);
            return true;
        });
        Do(() => ClickAim());
        Do(() =>
        {
            Check(Editor.Draft.Entries.Count == 11, $"SPH: the attached stack must make 11 parts, got {Editor.Draft.Entries.Count}");
            // A stack built in the assembly building is the same assembly in the hangar: its tank hangs on the pod's bottom node, along the draft's -Y (the hangar's root lays that along the floor).
            var tankPosition = Editor.Draft.Entries[IndexOf("fuelTank")].AssemblyPose.Position;
            var podPosition = Editor.Draft.Entries[0].AssemblyPose.Position;
            _report["sphTankBelowPod"] = tankPosition.Y < podPosition.Y - 0.5;
            Check((bool)_report["sphTankBelowPod"]!, "SPH: the attached tank must hang on the pod's bottom node");
            Check(Editor.Draft.IsNodeOccupied(Editor.Draft.Entries[0].EntryId, "node_stack_bottom"), "SPH: the pod's bottom node must be occupied");
            Editor.Catalogue.SelectCategory(CataloguePanel.SubassembliesCategory);
            Editor.Catalogue.SubassemblyDeleteButton(UpperStack)!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenConfirm is not null, "delete must ask first");
            Check(File.Exists(SubassemblyLibrary.PathFor(SubassemblyFolder, UpperStack)), "nothing may be deleted before the answer");
            Editor.OpenConfirm?.CancelButton!.EmitSignal(BaseButton.SignalName.Pressed);
            Check(Editor.OpenConfirm is null && File.Exists(SubassemblyLibrary.PathFor(SubassemblyFolder, UpperStack)), "a cancelled delete must leave the file");
            Editor.Catalogue.SubassemblyDeleteButton(UpperStack)!.EmitSignal(BaseButton.SignalName.Pressed);
            Editor.OpenConfirm!.ConfirmButton!.EmitSignal(BaseButton.SignalName.Pressed);
            var path = SubassemblyLibrary.PathFor(SubassemblyFolder, UpperStack);
            Check(!File.Exists(path) && !File.Exists(SubassemblyLibrary.PicturePathFor(path)), "a confirmed delete must remove the file and its picture");
            Check(File.Exists(SubassemblyLibrary.PathFor(SubassemblyFolder, SideBooster)), "the other subassembly must stay");
            Check(Editor.Catalogue.ListedSubassemblyNames.SequenceEqual(new[] { SideBooster }), "the list must follow: " + string.Join(", ", Editor.Catalogue.ListedSubassemblyNames));
        });
    }
}
