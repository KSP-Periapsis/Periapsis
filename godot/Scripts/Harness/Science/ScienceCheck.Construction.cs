// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.Sim.Craft;
using Periapsis.Sim.Crew;
using Periapsis.Sim.Inventory;
using Periapsis.Sim.Math;
using Periapsis.Sim.Presentation;

namespace Periapsis.GodotHead;

/// <summary>
/// The <c>construction</c> script of the <c>science</c> scenario (plan 1460): an engineer goes outside carrying two of the install's small storable struts, enters construction mode from the crew
/// window, attaches one to a free node of the craft through the part window, takes it off into the pack again, and attaches it, picks it up and puts it down on another node. A pilot's crew window
/// shows the button greyed. Pictures are taken with the sun high (<c>-sun-elevation 70</c>).
/// </summary>
public sealed partial class ScienceCheck
{
    private const string ConstructionItem = "strutCube"; // the install's Cubic Octagonal Strut: 1 kg, 14 of volume, stacks to three, a stack node at each end
    private string _builtOn = "", _builtNode = "", _builtId = "";
    private int _partsBefore, _builtItem = -1;
    private double _massBefore;

    private (string Part, string Node)? FreeNode(int craft, string? notPart = null, string? notNode = null, string? skipPart = null)
    {
        var parts = _session.World.Vessels[craft].AssemblyParts!;
        if (_session.PartDefinitionByName(ConstructionItem) is not { } held)
            return null;
        foreach (var part in parts)
        {
            if (part.PartInstanceId == skipPart || _session.PartDefinitionByName(part.PartName) is not { } def)
                continue;
            foreach (var node in PartAttach.FreeStackNodes(parts, part.PartInstanceId, part.BoundDefinition(def), held, Quat.Identity))
                if (!(part.PartInstanceId == notPart && node == notNode))
                    return (part.PartInstanceId, node);
        }
        return null;
    }

    private Func<int, VesselNodes?>? _otherNodes;

    /// <summary>Plan 1463: the drawn nodes of a vessel that is not the controlled one, so the check can read what a built part is drawn as.</summary>
    public void UseOtherNodes(Func<int, VesselNodes?> nodes) => _otherNodes = nodes;

    /// <summary>What part <paramref name="partId"/> of craft <paramref name="craft"/> is drawn as: how many meshes its holder carries, whether the stand-in box is among them, and the model's size.</summary>
    private (bool Drawn, bool StandIn, int Meshes, string Names) DrawnAs(int craft, string partId)
    {
        var holder = _otherNodes?.Invoke(craft)?.PartHolder(partId);
        if (holder is null)
            return (false, false, 0, "no holder");
        var meshes = 0;
        var standIn = false;
        var names = new List<string>();
        void Walk(Node n)
        {
            if (n.Name == "placeholder")
                standIn = true;
            if (n is MeshInstance3D)
                meshes++;
            if (names.Count < 6)
                names.Add(n.Name);
            foreach (var c in n.GetChildren())
                Walk(c);
        }
        Walk(holder);
        return (true, standIn, meshes, string.Join(",", names));
    }

    private readonly List<(string Name, string Id)> _allItemIds = new();

    private double CraftMass(int craft) => _session.World.Vessels[craft].Inventory?.TotalMassKg ?? 0.0;

    private void BuildConstructionScript()
    {
        BuildEvaScript();
        _script.RemoveRange(3, _script.Count - 3); // keep: go outside, outside, standing
        _script.Insert(0, ("construction: carry", () =>
        {
            var name = _session.PrimaryCrew.Values.SelectMany(n => n).First();
            var def = _session.PartDefinitionByName(DemoFreePlaySession.EvaPartName)!;
            var items = _session.ItemCatalogue!;
            var holder = EditorInventory.Open(def, null, items)!;
            for (var i = 0; i < holder.Items.SlotCount; i++)
                if (holder.Items[i] is { } start)
                    holder.Items.TryRemove(i, start.Quantity, out _);
            var spec = items.Get(ConstructionItem);
            var one = spec is { } s1 && holder.Items.TryAdd(s1, 2).Ok; // one stack of two
            var two = one;
            var node = RosterInventory.ToRosterNode(holder);
            _session.World.Roster.Update(name, m => (m with { Role = CrewRole.Engineer }).WithNode(node));
            Check("the engineer carries two struts when they step out", one && two, $"{name}: {ConstructionItem} storable {spec is not null}, slots {holder.Items.SlotCount}");
            return 0;
        }));
        _script.Add(("construction: find a free node", () =>
        {
            var craft = CraftIndex();
            _person = _session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
            var spot = FreeNode(craft);
            Check("the craft has a free stack node a strut can mate with", spot is not null, spot is { } s ? s.Part + " " + s.Node : "none");
            if (spot is { } found)
            {
                (_builtOn, _builtNode) = found;
                var near = _session.PlaceEvaNearPart(craft, _builtOn);
                Check("the person stands beside the part", near is null, near ?? "");
            }
            _hud.Rail!.ButtonFor(ToolRail.CrewId).EmitSignal(BaseButton.SignalName.Pressed);
            return 4;
        }));
        _script.Add(("construction: the button", () =>
        {
            var button = CrewButton("Construction");
            Check("the crew window has a Construction button, enabled for an engineer", button is { Disabled: false }, $"buttons [{string.Join(",", _hud.Crew?.EvaButtons.Select(b => b.Name + (b.Disabled ? "(off:" + b.TooltipText + ")" : "")) ?? Array.Empty<string>())}]");
            Press(button);
            return 4;
        }));
        _script.Add(("construction: mode on", () =>
        {
            Check("construction mode is on", _session.ConstructionMode, _session.ConstructionStatusText());
            var slots = _hud.Crew?.ConstructionSlotButtons ?? Array.Empty<Button>();
            Check("the crew window shows a grid with the stack of two struts", slots.Count == 1 && slots[0].Text.Contains("x2", StringComparison.Ordinal), string.Join(",", slots.Select(b => b.Text)));
            Check("the button now says how to leave", CrewButton("Construction")?.Text == "Leave construction mode", CrewButton("Construction")?.Text ?? "none");
            Shot("construction-crew");
            return 0;
        }));
        _script.Add(("construction: attach", () =>
        {
            var craft = CraftIndex();
            _partsBefore = _session.World.Vessels[craft].AssemblyParts!.Count;
            _massBefore = CraftMass(craft);
            var window = OpenWindow(craft, _builtOn);
            var id = DemoFreePlaySession.ActionConstructPrefix + "attach:" + _session.ConstructionCarried()[0].Slot + ":" + _builtNode;
            var button = window?.ButtonFor(id);
            Check("the part's window offers Attach for the carried strut, enabled", button is { Disabled: false }, $"wanted {id}, buttons [{string.Join(",", window?.ButtonIds ?? Array.Empty<string>())}]");
            Press(button);
            return 8;
        }));
        _script.Add(("construction: attached", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            Check("the craft has one more part, the strut, on that part", parts.Count == _partsBefore + 1 && parts[^1].PartName == ConstructionItem && parts[^1].ParentInstanceId == _builtOn, $"{_partsBefore} -> {parts.Count}, last {parts[^1].PartName} on {parts[^1].ParentInstanceId}");
            _builtId = parts[^1].PartInstanceId;
            Check("the craft weighs the strut more and the person carries one strut", System.Math.Abs(CraftMass(craft) - _massBefore - 1.0) < 1e-6 && (_session.CarriedCount(ConstructionItem) ?? -1) == 1, $"mass {_massBefore} -> {CraftMass(craft)}, carried {_session.CarriedCount(ConstructionItem)}");
            var drawn = DrawnAs(craft, _builtId);
            Check("the attached strut is drawn with its own model, not the stand-in box", drawn.Drawn && !drawn.StandIn && drawn.Meshes > 0, $"drawn {drawn.Drawn}, stand-in {drawn.StandIn}, meshes {drawn.Meshes}, nodes {drawn.Names}");
            Shot("construction-attached");
            // The windows are in front of the part: close them for a clear picture, and open the crew window again after it.
            OpenWindow(craft, _builtOn)?.Hide();
            _hud.Rail!.ButtonFor(ToolRail.CrewId).EmitSignal(BaseButton.SignalName.Pressed);
            return 6;
        }));
        _script.Add(("construction: attached, clear view", () =>
        {
            Check("the crew window is closed for the picture", !_hud.CrewOpen, $"open {_hud.CrewOpen}");
            Shot("construction-attached-clear");
            _hud.Rail!.ButtonFor(ToolRail.CrewId).EmitSignal(BaseButton.SignalName.Pressed);
            return 4;
        }));
        _script.Add(("construction: take off", () =>
        {
            var craft = CraftIndex();
            _session.PlaceEvaNearPart(craft, _builtId);
            var button = OpenWindow(craft, _builtId)?.ButtonFor(DemoFreePlaySession.ActionConstructPrefix + "takeoff");
            Check("the strut's window offers Take off, enabled (a strut is light and storable)", button is { Disabled: false }, $"disabled {button?.Disabled}, tooltip '{button?.TooltipText}'");
            Press(button);
            return 8;
        }));
        _script.Add(("construction: taken off", () =>
        {
            var craft = CraftIndex();
            Check("the part is off the craft, the strut is in the pack and the mass is as it was", _session.World.Vessels[craft].AssemblyParts!.Count == _partsBefore && (_session.CarriedCount(ConstructionItem) ?? -1) == 2 && System.Math.Abs(CraftMass(craft) - _massBefore) < 1e-6,
                $"parts {_session.World.Vessels[craft].AssemblyParts!.Count}, carried {_session.CarriedCount(ConstructionItem)}, mass {CraftMass(craft)} vs {_massBefore}");
            Shot("construction-removed");
            // One strut goes on the ground (the craft has a single free node: a lying strut is the second place a part can go, the move between craft), the other is attached again.
            Check("a spare strut is put on the ground", _session.PlaceItem(0) is null && _session.WorldItemCount == 1, $"items {_session.WorldItemCount}");
            _session.PlaceEvaNearPart(craft, _builtOn);
            var id = DemoFreePlaySession.ActionConstructPrefix + "attach:" + _session.ConstructionCarried()[0].Slot + ":" + _builtNode;
            Press(OpenWindow(craft, _builtOn)?.ButtonFor(id));
            return 8;
        }));
        _script.Add(("construction: pick up", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            Check("the strut is attached again", parts.Count == _partsBefore + 1, $"parts {parts.Count}");
            _builtId = parts[^1].PartInstanceId;
            _session.PlaceEvaNearPart(craft, _builtId);
            Press(OpenWindow(craft, _builtId)?.ButtonFor(DemoFreePlaySession.ActionConstructPrefix + "pick"));
            return 4;
        }));
        _script.Add(("construction: put down", () =>
        {
            var craft = CraftIndex();
            Check("the strut is in hand and the status says so", _session.ConstructionHeld is { } h && h.PartId == _builtId && _session.ConstructionStatusText().Contains("holding", StringComparison.Ordinal), _session.ConstructionStatusText());
            // Onto the lying strut: another craft, within reach of the person.
            var item = ItemVessel();
            var lying = item < 0 ? "" : _session.World.Vessels[item].AssemblyParts![0].PartInstanceId;
            var node = item < 0 ? "" : PartAttach.FreeStackNodes(_session.World.Vessels[item].AssemblyParts!, lying, _session.PartDefinitionByName(ConstructionItem)!, _session.PartDefinitionByName(ConstructionItem)!, Quat.Identity).FirstOrDefault() ?? "";
            var button = item < 0 ? null : OpenWindow(item, lying)?.ButtonFor(DemoFreePlaySession.ActionConstructPrefix + "moveto:" + node);
            Check("the lying strut's window offers Put down here, enabled", button is { Disabled: false }, $"item {item}, node '{node}', tooltip '{button?.TooltipText}'");
            _builtOn = lying;
            _builtNode = node;
            _builtItem = item;
            Press(button);
            return 8;
        }));
        _script.Add(("construction: moved", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            var joined = _builtItem < 0 ? Array.Empty<CraftAssemblyPart>() : _session.World.Vessels[_builtItem].AssemblyParts!.ToArray();
            Check("the strut left the craft and joined the lying strut, which is now a craft of two parts", parts.Count == _partsBefore && joined.Length == 2 && joined[1].ParentInstanceId == _builtOn && _session.ConstructionHeld is null,
                $"craft parts {parts.Count} (wanted {_partsBefore}), lying craft parts {joined.Length}, held {_session.ConstructionHeld}");
            Shot("construction-moved");
            // Leave the mode.
            Press(CrewButton("Construction"));
            return 4;
        }));
        _script.Add(("construction: leave", () =>
        {
            Check("construction mode is off and the part windows no longer offer it", !_session.ConstructionMode
                && !_session.GetAvailableActions(_builtItem, _builtOn).Any(a => a.ActionId.StartsWith(DemoFreePlaySession.ActionConstructPrefix, StringComparison.Ordinal)), _session.ConstructionStatusText());
            return 0;
        }));
        // Plan 1463: the surface mount through the real part window, then every storable part of the install on a surface, each read back as what it is drawn as.
        _script.Add(("construction: surface, carry and offer", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            var strut = _session.PartDefinitionByName(ConstructionItem)!;
            _surfaceOn = parts.Where(p => _session.PartDefinitionByName(p.PartName) is { } d && EditorSurfaceAttach.EvaluateMount(strut, p.BoundDefinition(d), out _, out _, out _)).Select(p => p.PartInstanceId).FirstOrDefault() ?? "";
            Check("the craft has a part that takes a surface mount of a strut", _surfaceOn.Length > 0, _surfaceOn);
            var person = _session.World.Vessels[0].AssemblyParts![0].PartInstanceId;
            var holder = EditorInventory.Open(_session.PartDefinitionByName(DemoFreePlaySession.EvaPartName)!, null, _session.ItemCatalogue!)!;
            for (var i = 0; i < holder.Items.SlotCount; i++)
                if (holder.Items[i] is { } start)
                    holder.Items.TryRemove(i, start.Quantity, out _);
            Check("a strut is put in the pack",holder.Items.TryAdd(_session.ItemCatalogue!.Get(ConstructionItem)!.Value).Ok, "");
            _session.World.SetInventoryStates(0, new Dictionary<string, string> { [person] = holder.ToText() });
            Check("construction mode is on again", _session.SetConstructionMode(true) is null, _session.ConstructionStatusText());
            _partsBefore = parts.Count;
            _session.PlaceEvaNearPart(craft, _surfaceOn);
            var id = DemoFreePlaySession.ActionConstructPrefix + "attach:0:" + DemoFreePlaySession.ConstructionSurfaceKey;
            var button = OpenWindow(craft, _surfaceOn)?.ButtonFor(id);
            Check("the part's window offers the strut on the surface, enabled", button is { Disabled: false }, $"wanted {id}, buttons [{string.Join(",", OpenWindow(craft, _surfaceOn)?.ButtonIds ?? Array.Empty<string>())}]");
            Press(button);
            return 8;
        }));
        _script.Add(("construction: surface mounted", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            var added = parts[^1];
            Check("the strut joined by the surface of that part", parts.Count == _partsBefore + 1 && added.PartName == ConstructionItem && added.ParentInstanceId == _surfaceOn && added.AttachLinks!.Any(l => l.IsSurface), $"{_partsBefore} -> {parts.Count}, last {added.PartName} on {added.ParentInstanceId}");
            var drawn = DrawnAs(craft, added.PartInstanceId);
            Check("the surface-mounted strut is drawn with its own model", drawn.Drawn && !drawn.StandIn && drawn.Meshes > 0, $"drawn {drawn.Drawn}, stand-in {drawn.StandIn}, meshes {drawn.Meshes}, nodes {drawn.Names}");
            // The windows are in front of the part: close them for a clear picture.
            OpenWindow(craft, _surfaceOn)?.Hide();
            _hud.Rail!.ButtonFor(ToolRail.CrewId).EmitSignal(BaseButton.SignalName.Pressed);
            return 6;
        }));
        _script.Add(("construction: surface, clear view", () =>
        {
            var craft = CraftIndex();
            var parts = _session.World.Vessels[craft].AssemblyParts!;
            Shot("construction-surface");
            // Every other storable part that mounts on a surface, on the same part.
            var parent = parts.First(p => p.PartInstanceId == _surfaceOn);
            var parentDef = parent.BoundDefinition(_session.PartDefinitionByName(parent.PartName)!);
            _allItemIds.Clear();
            foreach (var def in _session.TechParts!.Parts)
            {
                if (_session.ItemCatalogue?.Get(def.Name) is not { IsStorable: true } || !EditorSurfaceAttach.EvaluateMount(def, parentDef, out _, out _, out _))
                    continue;
                if (_session.AttachPart(craft, def.Name, _surfaceOn, DemoFreePlaySession.ConstructionSurfaceKey, null, out var newId) is null)
                    _allItemIds.Add((def.Name, newId));
            }
            Check("storable parts of the install joined the craft by the surface", _allItemIds.Count > 0, $"{_allItemIds.Count} joined");
            return 8;
        }));
        _script.Add(("construction: every item's model", () =>
        {
            var craft = CraftIndex();
            var bad = _allItemIds.Where(p => DrawnAs(craft, p.Id) is var d && (!d.Drawn || d.StandIn || d.Meshes == 0)).Select(p => p.Name).ToList();
            Check("every storable part that joined the craft is drawn with its own model", bad.Count == 0, $"{bad.Count} of {_allItemIds.Count} drawn as the stand-in or not at all: {string.Join(",", bad)}");
            return 0;
        }));
    }

    private string _surfaceOn = "";
}
