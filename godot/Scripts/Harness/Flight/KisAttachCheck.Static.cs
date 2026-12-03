// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Periapsis.GodotHead;

public sealed partial class KisAttachCheck
{
    /// <summary>
    /// <c>-kis-static</c>: the base part is grabbed (G and a click), carried to the ground with H held (KIS's attach mode: its pointer on the terrain is a static attach) and put
    /// there by a click. Reports the module's <c>staticAttached</c>, the stand-in's joints and what the sim holds, over several seconds.
    /// </summary>
    private async Task RunStatic(string part, string bas)
    {
        await EquipTool();
        await LookPair(part, bas, 2.2f, 1.6f);
        await MouseOver(bas);
        Key(Godot.Key.G, true);
        await Wait(0.4);
        await ClickLeft(0.3);
        await Wait(0.4);
        Key(Godot.Key.G, false);
        await Wait(0.6);
        DumpSim("baseGrabbed");
        await ShotClean("s1-base-grabbed.png");
        await TurnPersonIfAsked();
        Key(Godot.Key.H, true);
        await Wait(0.3);
        var kid = Provider!.KisFlightKerbalId()!;
        // Plan 2140: the drawn ground's relief around the person (the host's ray plane is flat; the sim's contacts are not).
        var personIndex = Enumerable.Range(0, Session!.World.Vessels.Count).FirstOrDefault(i => Session.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.Eva, -1);
        var relief = personIndex < 0 ? null : Session.GroundReliefAround(personIndex, new[] { 0.5, 1.6, 3.0 });
        Note("ground.relief", relief is null ? "none" : string.Join(" ; ", relief.Select(r => $"{r.Metres:0.0} m: north {r.NorthMetres:0.000} m, east {r.EastMetres:0.000} m")));
        // -kis-spot-bearing <degrees>: which side of the person the click goes (as the ground-hand phase's).
        var spotBearing = Arg("-kis-spot-bearing") is { } sb && float.TryParse(sb, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var sbv) ? sbv : 0f;
        var ground = Provider.KisFlightGroundPointNear(kid, 1.6f, spotBearing);
        if (ground is not { } g)
        {
            _failures.Add("no ground point near the person");
            return;
        }
        var cam = Flight!.FlightCamera!;
        var scene = new Vector3(g.X, g.Y, -g.Z) + GodotFrames.SceneOrigin;
        var pixel = cam.UnprojectPosition(scene);
        Note("groundPixel", pixel);
        MouseTo(pixel);
        await Wait(0.8);
        DumpSim("hOverGround");
        Note("placement.hOverGround", Provider.KisFlightPlacement(kid));
        await ShotClean("s2-h-over-ground.png");
        Note("preview.recorded", Provider.KisFlightRecordPreview());
        Note("trace.before", Provider.KisFlightPartTrace(bas!));
        await ClickLeft(0.3);
        await Wait(1.5);
        Key(Godot.Key.H, false);
        Note("trace.after", Provider.KisFlightPartTrace(bas!));
        // The grabbed base is the part that was put: every other base is left out of the reading.
        Note("preview.vsPlaced", Provider.KisFlightPreviewVsPlaced(_baseName, kid, Provider.FlightPartsOfVessels().Where(p => p.Part != null && Norm(p.Part.name) == Norm(_baseName) && p.PartId != bas).Select(p => p.PartId).ToList()));
        DumpSim("afterStaticClick");
        Note("placement.afterStaticClick", Provider.KisFlightPlacement(kid));
        await ShotClean("s3-after-static-click.png");
        StaticReport("afterStaticClick");
        await Wait(4.0);
        DumpSim("afterStatic4s");
        StaticReport("afterStatic4s");
        await ShotClean("s4-after-static-4s.png");
        // The anchor stays put (static, not sliding or falling) and is drawn: a picture aimed at it, and its place read again after 15 and 30 s.
        if (StaticBaseId() is { } anchor)
        {
            await Look(anchor, 3.0f, 1.5f, 1.2f);
            await ShotClean("s5-anchor-close.png");
        }
        await Wait(11.0);
        StaticReport("afterStatic15s");
        await Wait(15.0);
        StaticReport("afterStatic30s");
        if (StaticBaseId() is { } anchor30)
        {
            await Look(anchor30, 3.0f, 1.5f, 1.2f);
            await ShotClean("s6-anchor-30s.png");
        }
    }

    private int InventoryWindows() => Provider!.GuiWindows().Count(w => w.Owner.EndsWith("ModuleKISInventory", StringComparison.Ordinal) && w.Title != "Action");

    /// <summary>
    /// The backpack key twice (scripted key state, as the other keys of this scenario): each press must toggle exactly one inventory window, and the person must carry one
    /// inventory module. Reports the person's modules and the windows open before and after each press.
    /// </summary>
    private async Task TabCheck(string tag)
    {
        Note(tag + ".persons", string.Join(" ; ", Provider!.KisFlightPersonInventoryCounts()));
        var before = InventoryWindows();
        Key(Godot.Key.Tab, true);
        await Wait(0.3);
        Key(Godot.Key.Tab, false);
        await Wait(1.5);
        var one = InventoryWindows();
        Note(tag + ".windows", $"{before} before, {one} after the first press");
        await ShotClean(tag + "-1.png");
        Key(Godot.Key.Tab, true);
        await Wait(0.3);
        Key(Godot.Key.Tab, false);
        await Wait(1.5);
        var two = InventoryWindows();
        Note(tag + ".windows2", $"{two} after the second press");
        var persons = Provider.KisFlightPersonInventoryCounts();
        Note(tag + ".persons.after", string.Join(" ; ", persons));
        if (System.Math.Abs(one - before) != 1 || two != before) // the person's window toggles; the container's window of the ground-hand phase stays as it was
            _failures.Add($"{tag}: the backpack key did not toggle one window ({before} -> {one} -> {two})");
        if (persons.Count != 2 || !persons[0].Contains(": 1 inventory modules", StringComparison.Ordinal))
            _failures.Add($"{tag}: the person does not carry exactly one inventory module");
    }

    /// <summary>The base part that KIS's static attach acted on: the one whose item says <c>staticAttached</c>, else the first part of the base's name.</summary>
    private string? StaticBaseId() => Provider!.FlightPartsOfVessels().Where(p => p.Part != null && Norm(p.Part.name) == Norm(_baseName))
        .Select(p => p.PartId).OrderByDescending(id => !_basesAtStart.Contains(id)).ThenByDescending(id => Provider.KisFlightPartHold(id).StartsWith("staticAttached True", StringComparison.Ordinal)).FirstOrDefault();

    private readonly System.Collections.Generic.HashSet<string> _basesAtStart = new();

    /// <summary>Where every base part is and how the stand-in holds it: the vessel it is on, its place above the sim's surface and its hold (joints, kinematic).</summary>
    private void StaticReport(string tag)
    {
        Note(tag + ".madeParts", string.Join(" || ", Provider!.KisFlightMadeParts()));
        Note(tag + ".persons", string.Join(" ; ", Provider.KisFlightPersonInventoryCounts()));
        Note(tag + ".bases",string.Join(" || ", Provider!.KisFlightPlacedReport(_baseName)));
        foreach (var (_, partId, part) in Provider.FlightPartsOfVessels())
            if (part != null && Norm(part.name) == Norm(_baseName))
                Note(tag + ".hold." + partId, Where(partId));
        Note(tag + ".vessels", string.Join(" / ", Session!.World.Vessels.Where(v => v.Kind != Periapsis.Sim.World.VesselKind.SpaceObject).Select((v, i) => $"{v.Kind}:{v.Vessel.Name}:{v.Pid?[..6]} parts {v.AssemblyParts?.Count}")));
    }

    /// <summary>Plan 2140 (<c>-kis-relief</c>): the drawn ground's height at 0.5, 1.6 and 3 m north and east of the person, against the ground under the person. Reads only.</summary>
    private void ReliefPhase()
    {
        var personIndex = Enumerable.Range(0, Session!.World.Vessels.Count).FirstOrDefault(i => Session.World.Vessels[i].Kind == Periapsis.Sim.World.VesselKind.Eva, -1);
        var relief = personIndex < 0 ? null : Session.GroundReliefAround(personIndex, new[] { 0.5, 1.6, 3.0 });
        Note("ground.relief", relief is null ? "none" : string.Join(" ; ", relief.Select(r => $"{r.Metres:0.0} m: north {r.NorthMetres:0.000} m, east {r.EastMetres:0.000} m")));
        Note("ground.personAboveGround", Session.VesselAboveGround(personIndex) is { } a ? $"{a.AboveGroundMetres:0.000} m at lat {a.LatitudeDegrees:0.000000} lon {a.LongitudeDegrees:0.000000}" : "none");
    }

    /// <summary>Plan 2140: takes the base item out of the first flight container that holds it, with KIS's drop (the item's own <c>Drop</c>), so it lies in the world.</summary>
    private Task<bool> DropBaseFromContainer()
    {
        var container = Provider!.KisFlightContainerIds().FirstOrDefault();
        if (container is null)
        {
            Note("dropBase", "no flight container");
            return Task.FromResult(false);
        }
        var items = Provider.KisFlightItems(container);
        var line = items.FirstOrDefault(l => l.EndsWith("concreteBase1", StringComparison.Ordinal));
        if (line is null || !int.TryParse(line[..line.IndexOf('=')], out var slot))
        {
            Note("dropBase", "no " + _baseName + " in " + container + ": [" + string.Join(", ", items) + "]");
            return Task.FromResult(false);
        }
        var refused = Provider.KisFlightDrop(container, slot, name => Session!.PartDefinitionByName(name), out var info, out var itemName);
        Note("dropBase", $"slot {slot} ({itemName}): {(refused is null ? "dropped" : "refused: " + refused)}; {info}");
        return Task.FromResult(refused is null);
    }

    private async Task EquipTool()
    {
        if (Provider!.KisFlightKerbalId() is not { } kerbalId)
            return;
        Note("kerbalItems", string.Join(" ; ", Provider.KisFlightItemFlags(kerbalId)));
        // -kis-no-reequip: the owner's path, the tool stays as the load left it (a saved-equipped item must work with no un-equip and equip).
        if (Flag("-kis-no-reequip"))
        {
            Note("heldAtLoad", string.Join(" ; ", Provider.KisFlightEquippedPose()));
            if (Flag("-kis-hand-shot"))
                await HandShot("hand-at-load.png");
            return;
        }
        // The loaded save has the tool marked equipped; two taps of the slot key put it away and in hand again, as the player does. The key is the item's slot's
        // (slot 0 is key 1); the tool of the owner's save sits in slot 1.
        var slot = Provider.KisFlightItemFlags(kerbalId).Select(l => l.StartsWith("slot ", StringComparison.Ordinal) && int.TryParse(l.Split(' ')[1], out var s) ? s : -1).FirstOrDefault(s => s >= 0);
        var key = Flag("-kis-slot-key") ? Godot.Key.Key1 + slot : Godot.Key.Key1;
        await Tap(key, 0.3);
        await Wait(1.5);
        if (Flag("-kis-hand-shot"))
        {
            Note("afterFirstTap", string.Join(" ; ", Provider.KisFlightEquippedPose()));
            await HandShot("hand-after-first-tap.png");
        }
        await Tap(key, 0.3);
        await Wait(1.5);
        Note("afterSlotKeys", string.Join(" ; ", Provider.KisFlightItemFlags(kerbalId)));
        if (Flag("-kis-hand-shot"))
        {
            Note("afterSecondTap", string.Join(" ; ", Provider.KisFlightEquippedPose()));
            await HandShot("hand-after-second-tap.png");
        }
    }

    /// <summary>A close-up of the person's right hand from the person's right side (the camera rides with the hand's place now; one picture).</summary>
    private async Task HandShot(string name)
    {
        if (Flight?.PrimaryCrewFigure is { } person && person.NodeNamed("bn_r_mid_a01") is { } palm && Flight.FlightCamera is { } cam)
        {
            var basis = person.NodeNamed("bn_jetpack01") is { } jetBone ? jetBone.GlobalTransform.Basis.Orthonormalized() * GodotFrames.ModelBasis : person.GetParent<Node3D>().GlobalTransform.Basis * GodotFrames.ModelBasis;
            var up = (basis * Vector3.Up).Normalized();
            cam.SetFreeView(palm.GlobalPosition + basis * new Vector3(0.8f, 0.1f, 0.2f), palm.GlobalPosition, up);
            await Wait(0.6);
        }
        await ShotClean(name);
    }
}
