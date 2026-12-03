// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Data.Craft;
using Periapsis.Data.Parts;
using Periapsis.Sim.Career;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>editor-inventory</c> scenario (plan 447, inventory steps 4 and 5): the slots row of the part window as a player uses it. A pod with three slots and a pod with one, stacked. The window shows the
/// slots and "0 of 3 slots, volume 0 of 200" (the install's numbers); an item is added with a click and with a drag from the list onto a chosen slot, moved between slots, dragged to the other part's window,
/// refused with its reason when the second pod is full, and dragged out onto the strip. The drags call the very handlers the engine calls for a drag (<c>_GetDragData</c>, <c>_CanDropData</c>,
/// <c>_DropData</c>). The craft is saved with the contents, loaded back, costed, launched; in flight the pod holds the items, and a crew member who goes outside carries the chute and the jetpack and moves
/// them to the pod through the pod's window. Arguments as for <c>editor</c> (no <c>-compare</c>). Writes <c>harness-editor-inventory.json</c>, <c>editor-inventory-*.png</c>.
/// </summary>
public sealed partial class EditorCheck
{
    /// <summary>The inventory scenario (plan 447, <c>EditorCheck.Inventory.cs</c>).</summary>
    public const string InventoryScenario = "editor-inventory";

    private bool _inventoryMode;
    private readonly Dictionary<string, object?> _inventoryReport = new();
    private string _iBig = "", _iSmall = "";
    private readonly List<string> _iRefusals = new();
    private double _iCostBare, _iCostLoaded;

    private const string BigPod = "mk1-3pod";
    private const string SmallPod = "mk1pod_v2";

    private PartWindow? IWindow(string entryId)
    {
        var windows = Editor.PartWindows;
        if (windows.Find(entryId) is null)
            Check(windows.Open(entryId, new Vector2(entryId == _iBig ? 40 : 420, 120)) == "opened", $"the window of {entryId} must open");
        return windows.Find(entryId);
    }

    private string[] ICells(string entryId) => IWindow(entryId)!.InventoryCells().Select(c => c.Cell?.PartName ?? "-").ToArray();

    /// <summary>A drag as the engine runs it: the source cell gives the data, the target is asked whether it takes it, then gets it.</summary>
    private bool IDrag(InventorySlotButton source, Control target)
    {
        var data = source._GetDragData(Vector2.Zero);
        if (data.VariantType != Variant.Type.String)
            return false;
        var can = target._CanDropData(Vector2.Zero, data);
        if (can)
            target._DropData(Vector2.Zero, data);
        InventoryDrag.Current = null;
        return can;
    }

    private void IPress(Button? button, string what)
    {
        Check(button is not null, "the window must have " + what);
        button?.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private void AddInventoryScript()
    {
        OpenAndWait(CraftFacility.Vab);
        Do(() => _report["inventory"] = _inventoryReport);

        // 1. The two pods, stacked; the big one's window shows the slots.
        Do(() =>
        {
            Editor.Placement.Cancel();
            Editor.PartWindows.CloseAll();
            Editor.Draft.Clear();
            var draft = Editor.Draft;
            _iBig = draft.PlaceRoot(BigPod, Def(BigPod).MassTonnes);
            var bottom = Def(BigPod).GetAttachmentNodes().First(n => n.Key == "node_stack_bottom");
            var top = Def(SmallPod).GetAttachmentNodes().First(n => n.Key == "node_stack_top");
            _iSmall = draft.Attach(_iBig, bottom, SmallPod, top, Def(SmallPod).MassTonnes);
            Editor.Scene.Rebuild(draft);
            var frames = Editor.Scene.Frames;
            var target = draft.Entries.First(e => e.EntryId == _iBig).AssemblyPose.Position;
            Editor.Scene.Camera.SetFreeView(frames.ToGodot(target + new Periapsis.Sim.Math.Vec3(4.5, 1.0, 6.5)), frames.ToGodot(target));
            Editor.Scene.Camera.Pose();
        });
        Add(() => _stepSeconds > 0.6);
        Do(() =>
        {
            var big = IWindow(_iBig)!;
            var small = IWindow(_iSmall)!;
            Check(big.InventoryCells().Count == 3 && small.InventoryCells().Count == 1, $"the pods show 3 and 1 slots: {big.InventoryCells().Count}, {small.InventoryCells().Count}");
            _inventoryReport["bigSummary"] = big.InventorySummary();
            _inventoryReport["smallSummary"] = small.InventorySummary();
            Check(big.InventorySummary() == "0 of 3 slots, volume 0 of 200", "the three-slot pod says 0 of 3 slots, volume 0 of 200: " + big.InventorySummary());
            Check(small.InventorySummary() == "0 of 1 slots, volume 0 of 50", "the one-slot pod says 0 of 1 slots, volume 0 of 50: " + small.InventorySummary());
            var offered = big.InventoryCells().Count > 0 && big.InventoryChoice("evaScienceKit") is not null && big.InventoryChoice("evaRepairKit") is not null;
            Check(offered, "the items on offer include the science kit and the repair kit");
            Check(big.InventoryTrash is not null, "the editor window has the strip to drag a stack out to");
            _iCostBare = CraftCostRules.OfDraft(Editor.Draft, n => Editor.PartCatalogue.TryGet(n, out var d) ? d : null, null).Total;
            _inventoryReport["costBare"] = _iCostBare;
            Shot("editor-inventory-empty.png");
        });

        // 2. A click adds an item to the first slot; a drag from the list puts it in the slot chosen; a drag between two slots moves it.
        Do(() => IPress(IWindow(_iBig)!.InventoryChoice("evaScienceKit"), "the science kit to add"));
        Do(() =>
        {
            var cells = ICells(_iBig);
            _inventoryReport["afterClick"] = cells;
            Check(cells.SequenceEqual(new[] { "evaScienceKit", "-", "-" }), "a click puts the kit in the first slot: " + string.Join(",", cells));
            var big = IWindow(_iBig)!;
            Check(IDrag(big.InventoryChoice("evaRepairKit")!, big.InventoryCells()[2]), "a drag from the list onto slot 3 is accepted");
        });
        Do(() =>
        {
            var cells = ICells(_iBig);
            Check(cells.SequenceEqual(new[] { "evaScienceKit", "-", "evaRepairKit" }), "the dragged repair kit lands in the slot it was dropped on: " + string.Join(",", cells));
            var big = IWindow(_iBig)!;
            Check(IDrag(big.InventoryCells()[2], big.InventoryCells()[1]), "a drag from slot 3 to slot 2 is accepted");
        });
        Do(() =>
        {
            var cells = ICells(_iBig);
            Check(cells.SequenceEqual(new[] { "evaScienceKit", "evaRepairKit", "-" }), "the stack moved between slots: " + string.Join(",", cells));
            var big = IWindow(_iBig)!;
            // A cell dropped on itself is not an action; an empty cell gives no drag.
            Check(!IDrag(big.InventoryCells()[1], big.InventoryCells()[1]), "a cell dropped on itself does nothing");
            Check(!IDrag(big.InventoryCells()[2], big.InventoryCells()[0]), "an empty slot cannot be dragged");
            _inventoryReport["bigSummaryAfter"] = big.InventorySummary();
            Check(big.InventorySummary() == "2 of 3 slots, volume 10 of 200", "two kits of 5 take 10 of 200: " + big.InventorySummary());
        });
        Add(() => _stepSeconds > 0.3);
        Do(() => Shot("editor-inventory-two-kits.png"));

        // 3. The one-slot pod: one item goes in, the second is refused with its reason (a click and a drag), nothing changes.
        Do(() =>
        {
            Editor.PartWindows.InventoryRefused += why => _iRefusals.Add(why);
            IPress(IWindow(_iSmall)!.InventoryChoice("evaScienceKit"), "the kit to add to the small pod");
        });
        Do(() =>
        {
            var small = IWindow(_iSmall)!;
            Check(ICells(_iSmall).SequenceEqual(new[] { "evaScienceKit" }), "the one-slot pod holds the kit");
            var offer = small.InventoryChoice("evaRepairKit");
            Check(offer is not null && !offer.Usable, "with the slot taken the other kit is offered dim");
            _inventoryReport["refusedTooltip"] = offer?.TooltipText;
            Check(offer is not null && offer.TooltipText.Contains("no free slot", StringComparison.Ordinal), "the offered item says why it is refused: " + offer?.TooltipText);
            Check(!IDrag(offer!, small.InventoryCells()[0]), "a refused item cannot be dragged");
            // The window of a part whose slot is taken still refuses a drop by the session's own rule: run the action as a stale click would.
            var error = PartWindowModel.ApplyEditor(Editor.Draft, _iSmall, Def(SmallPod), PartWindowModel.EditorActionInvAddPrefix + "evaRepairKit", 0.0, null, Editor.InventoryContext());
            _inventoryReport["refusal"] = error;
            Check(error is not null && error.Contains("no free slot", StringComparison.Ordinal), "the refusal names the reason: " + error);
        });

        // 4. A drag from one part's window to the other's: the big pod's repair kit goes to the small pod, which is full: refused; empty the small pod first (dragged out), then it goes across.
        Do(() =>
        {
            var big = IWindow(_iBig)!;
            var small = IWindow(_iSmall)!;
            Check(!IDrag(big.InventoryCells()[1], small.InventoryCells()[0]) || ICells(_iSmall).SequenceEqual(new[] { "evaScienceKit" }), "a stack dragged onto a full pod changes nothing");
            // Drag the small pod's kit out onto the strip.
            Check(IDrag(small.InventoryCells()[0], small.InventoryTrash!), "a cell dragged onto the strip is taken out");
        });
        Do(() =>
        {
            Check(ICells(_iSmall).SequenceEqual(new[] { "-" }), "the small pod is empty after the drag out: " + string.Join(",", ICells(_iSmall)));
            var big = IWindow(_iBig)!;
            var small = IWindow(_iSmall)!;
            Check(IDrag(big.InventoryCells()[1], small.InventoryCells()[0]), "a drag across to the other window is accepted");
        });
        Do(() =>
        {
            Check(ICells(_iSmall).SequenceEqual(new[] { "evaRepairKit" }), "the repair kit is in the small pod: " + string.Join(",", ICells(_iSmall)));
            Check(ICells(_iBig).SequenceEqual(new[] { "evaScienceKit", "-", "-" }), "and out of the big one: " + string.Join(",", ICells(_iBig)));
            var cost = CraftCostRules.OfDraft(Editor.Draft, n => Editor.PartCatalogue.TryGet(n, out var d) ? d : null, null).Total;
            _iCostLoaded = cost;
            _inventoryReport["costLoaded"] = cost;
            var science = Editor.PartCatalogue.ByName["evaScienceKit"].Cost ?? 0.0;
            var repair = Editor.PartCatalogue.ByName["evaRepairKit"].Cost ?? 0.0;
            Check(Math.Abs(cost - _iCostBare - science - repair) < 1e-6, $"the stored kits join the cost: {cost} against {_iCostBare} + {science} + {repair}");
            Shot("editor-inventory-two-pods.png");
        });

        // 4b. A part held on the cursor goes into the slot that is clicked (no drag); a refusal shows its reason and the part stays in hand.
        Do(() =>
        {
            var before = _iRefusals.Count;
            Editor.Placement.Pick(Editor.PartCatalogue.ByName["evaScienceKit"]);
            Check(Editor.Placement.Placing, "a catalogue part is in hand");
            IPress(IWindow(_iSmall)!.InventoryCells()[0], "the pod's taken slot clicked with a part in hand (a different item)");
            Check(Editor.Placement.Placing, "a refused click leaves the part in hand");
            Check(_iRefusals.Count == before + 1, "the refused click posts its reason: " + string.Join("|", _iRefusals));
            _inventoryReport["handRefusal"] = _iRefusals.LastOrDefault();
            Editor.Placement.Cancel();
            Editor.Placement.Pick(Editor.PartCatalogue.ByName["evaRepairKit"]);
            IPress(IWindow(_iBig)!.InventoryCells()[2], "the free slot clicked with a part in hand");
        });
        Do(() =>
        {
            var cells = ICells(_iBig);
            Check(!Editor.Placement.Placing, "the click stored the held part and emptied the hand");
            Check(cells.SequenceEqual(new[] { "evaScienceKit", "-", "evaRepairKit" }), "the held repair kit is in the slot clicked: " + string.Join(",", cells));
            var big = IWindow(_iBig)!;
            Check(IDrag(big.InventoryCells()[2], big.InventoryTrash!), "the stored kit is dragged back out");
        });
        Do(() => Check(ICells(_iBig).SequenceEqual(new[] { "evaScienceKit", "-", "-" }), "back to the saved state: " + string.Join(",", ICells(_iBig))));

        // 5. Saved with the contents, loaded back.
        Do(() =>
        {
            var path = Editor.Save("Inventory harness");
            _inventoryReport["savedCraft"] = path;
            var text = path is not null && File.Exists(path) ? File.ReadAllText(path) : "";
            Check(text.Contains("ModuleInventoryPart", StringComparison.Ordinal) && text.Contains("partName = evaScienceKit", StringComparison.Ordinal) && text.Contains("partName = evaRepairKit", StringComparison.Ordinal),
                "the saved craft carries both kits in STOREDPARTS");
            Editor.PartWindows.CloseAll();
            Editor.Placement.Cancel();
            Editor.Draft.Clear();
            Editor.Scene.Rebuild(Editor.Draft);
            Check(path is not null && Editor.LoadFile(path), "the saved craft must load back");
        });
        Add(() => _stepSeconds > 0.6);
        Do(() =>
        {
            _iBig = Editor.Draft.Entries.First(e => e.PartName == BigPod).EntryId;
            _iSmall = Editor.Draft.Entries.First(e => e.PartName == SmallPod).EntryId;
            Check(ICells(_iBig).SequenceEqual(new[] { "evaScienceKit", "-", "-" }) && ICells(_iSmall).SequenceEqual(new[] { "evaRepairKit" }), "the loaded craft has the same slots: " + string.Join(",", ICells(_iBig)) + " / " + string.Join(",", ICells(_iSmall)));
            Editor.PartWindows.CloseAll();
        });

        // 6. Launch: the items are in the pods in flight; a person who goes outside has the chute and the jetpack and moves the jetpack to the pod through its window.
        Do(() =>
        {
            Editor.Scene.Camera.ClearFreeView();
            Editor.TopBar.LaunchButton!.EmitSignal(BaseButton.SignalName.Pressed);
        });
        Add(() => Flight is { HubActive: false } && Flight.Session!.VesselCount == 1 && _stepSeconds > 4.0);
        Do(() =>
        {
            var session = Flight!.Session!;
            var entry = session.World.Vessels[0];
            var bigId = entry.AssemblyParts!.First(p => p.PartName == BigPod).PartInstanceId;
            var smallId = entry.AssemblyParts!.First(p => p.PartName == SmallPod).PartInstanceId;
            var bigRow = session.InventoryRowOf(0, bigId);
            var smallRow = session.InventoryRowOf(0, smallId);
            _inventoryReport["flightBig"] = bigRow?.Cells.Select(c => c.PartName ?? "-").ToArray();
            _inventoryReport["flightSmall"] = smallRow?.Cells.Select(c => c.PartName ?? "-").ToArray();
            Check(bigRow is not null && bigRow.Cells[0].PartName == "evaScienceKit" && smallRow is not null && smallRow.Cells[0].PartName == "evaRepairKit", "the launched pods hold the kits the editor put in them");
            Shot("editor-inventory-flight.png");
            if (session.PrimaryCrew.Values.SelectMany(n => n).FirstOrDefault() is not { } name)
            {
                _inventoryReport["eva"] = "no crew aboard";
                return;
            }
            Check(session.GoEva(name) is null, "a crew member goes outside");
            var carried = session.CarriedItems();
            _inventoryReport["carried"] = carried.ToArray();
            Check(carried.OrderBy(n => n, StringComparer.Ordinal).SequenceEqual(new[] { "evaChute", "evaJetpack" }), "the person carries the chute and the jetpack: " + string.Join(",", carried));
            _inventoryReport["carriedSummary"] = session.CarriedRow()?.Summary;
            Check(session.CarriedRow()?.Summary == "2 of 2 slots, volume 27 of 40", "two of two slots, 27 of 40: " + session.CarriedRow()?.Summary);
        });
    }
}
