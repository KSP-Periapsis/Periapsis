// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.ModHost.Native;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

public sealed partial class KisAttachCheck
{
    private Vector2 _groundPointer;

    /// <summary>
    /// Plan 2140 (<c>-kis-ground-hand</c>): the owner's path. The base item is in the container's slot; the container's window is open. A press and release in the
    /// slot picks it up (KIS puts it in hand), then the pointer glides over the ground beside the person without a click. KIS's placement pointer then runs with the
    /// item in hand; <c>KisFlightPlacement</c> reads the preview against the hit. The mouse is fed as real viewport events for the windows, and the scripted state
    /// for the forwarder, as <see cref="KisDropCheck"/> does.
    /// </summary>
    private async Task GroundHandPhase()
    {
        var f = Flight!;
        await TurnPersonIfAsked();
        foreach (var (_, partId, part) in Provider!.FlightPartsOfVessels())
            if (part != null && Norm(part.name) == Norm(_baseName))
                _basesAtStart.Add(partId);
        var kid = Provider!.KisFlightKerbalId();
        var container = Provider.KisFlightContainerIds().FirstOrDefault();
        // -kis-carried: the base is a carried item of the person's own backpack (KIS's carriable item, "Carried" in its slot), not an item of a container.
        if (Flag("-kis-carried") && kid is not null)
        {
            if (f.PartDefinitionNamed("kis_concreteBase1") is not { } baseDef)
            {
                _failures.Add("no definition of kis_concreteBase1");
                return;
            }
            // The player's CB1 is a carried item that KIS's volume rule did not stop (about 400 L against the backpack's 110 L): the volume check is skipped, then KIS's own Equip carries it.
            var carriedSlot = Provider.KisFlightItems(kid).FirstOrDefault(l => l.EndsWith("concreteBase1", StringComparison.Ordinal)) is { } held && int.TryParse(held[..held.IndexOf('=')], out var heldSlot)
                ? heldSlot : Provider.KisFlightGiveItem(kid, baseDef, ignoreVolume: true);
            Note("carried.slot", carriedSlot);
            Note("carried.give", Provider.KisFlightGiveNote);
            if (carriedSlot >= 0 && !Flag("-kis-no-equip"))
            {
                Note("carried.equip", Provider.KisFlightEquipSlot(kid, carriedSlot));
                await Wait(1.5);
            }
            await Wait(2.0);
            Note("carried.flags", string.Join(" ; ", Provider.KisFlightItemFlags(kid)));
            Note("carried.pose", string.Join(" || ", Provider.KisFlightEquippedPose()));
            container = kid;
        }
        if (kid is null || container is null)
        {
            _failures.Add("no person or container in the flight");
            return;
        }
        var line = Provider.KisFlightItems(container).FirstOrDefault(l => l.EndsWith("concreteBase1", StringComparison.Ordinal));
        if (line is null || !int.TryParse(line[..line.IndexOf('=')], out var slot))
        {
            Note("groundHand", "no base item in " + container + ": [" + string.Join(", ", Provider.KisFlightItems(container)) + "]");
            _failures.Add("no base item in the container");
            return;
        }
        Note("groundHand.slot", slot);
        f.ExternalInput.Script = () => new ExternalKeyState(_keys.ToArray(), _groundPointer.X, _groundPointer.Y, _buttons) { PointerOverUi = GroundOverWindow(_groundPointer) };
        Provider.KisFlightOpenWindow(container);
        Provider.KisFlightOpenWindow(kid);
        await Wait(2.0);
        var win = GroundWindowOf(container);
        var slots = win is null ? new List<Vector2>() : GroundSlotPixels(win);
        if (win is null || slots.Count == 0)
        {
            _failures.Add("no container window with slots");
            Note("groundHand.windows", string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner} id {w.Id} at {w.X:0},{w.Y:0} {w.Width:0}x{w.Height:0}")));
            return;
        }
        var topLeft = slots.OrderBy(s => s.Y).ThenBy(s => s.X).First();
        _groundPointer = new Vector2(topLeft.X + 53f * (slot % 3), topLeft.Y + 52.5f * (slot / 3));
        Note("groundHand.slotPixel", _groundPointer);
        MovePointer(f);
        await Wait(0.5);
        // A point on the ground beside the person, 1.6 m out; the pointer glides there without a button.
        var metres = Arg("-kis-spot-metres") is { } m && float.TryParse(m, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var mv) ? mv : 1.6f;
        var bearing = Arg("-kis-spot-bearing") is { } b && float.TryParse(b, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var bv) ? bv : 0f;
        var ground = Provider.KisFlightGroundPointNear(kid, metres, bearing);
        if (ground is not { } g)
        {
            _failures.Add("no ground point near the person");
            return;
        }
        var target = f.FlightCamera!.UnprojectPosition(new Vector3(g.X, g.Y, -g.Z) + GodotFrames.SceneOrigin);
        // The release must be over the world, not over the inventory window: when the asked bearing falls under the window, the next bearing that does not is used.
        for (var step = 1; step < 12 && GroundOverWindow(target); step++)
        {
            bearing += 30f;
            if (Provider.KisFlightGroundPointNear(kid, metres, bearing) is { } g2)
                target = f.FlightCamera!.UnprojectPosition(new Vector3(g2.X, g2.Y, -g2.Z) + GodotFrames.SceneOrigin);
        }
        Note("groundHand.bearingUsed", bearing);
        Note("groundHand.targetPixel", target);
        Note("groundHand.targetOverWindow", GroundOverWindow(target));
        // A drag, as the owner does it: a press in the slot, the pointer glides to the ground with the button held, and the release is on the ground. KIS takes the
        // item out of the container and its placement pointer starts with the item in hand (the release over the world, not over a window).
        GroundPush(true);
        await Wait(0.4);
        Note("groundHand.inHandWhileHeld", Provider.KisFlightInHand());
        for (var i = 1; i <= 30; i++)
        {
            _groundPointer = _groundPointer + (target - _groundPointer) * (1f / (31 - i));
            MovePointer(f);
            await Wait(0.02);
        }
        await Wait(0.4);
        GroundPush(false);
        await Wait(1.5);
        Note("groundHand.inHand", Provider.KisFlightInHand());
        Note("groundHand.placement", Provider.KisFlightPlacement(kid));
        Note("groundHand.pointer", Provider.KisFlightPointer());
        Note("groundHand.detail", Provider.KisFlightPlacementDetail());
        await ShotClean("g1-hand-over-ground.png");
    }

    /// <summary>
    /// <c>-kis-turn-person &lt;seconds&gt;</c>: the person turns on the spot (the real D key held that long), so a placing is read at another facing of the person. The
    /// scripted keyboard is put back by the caller (<see cref="Arm"/> or the ground-hand phase's own script).
    /// </summary>
    private async Task TurnPersonIfAsked()
    {
        if (Arg("-kis-turn-person") is not { } text || !double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var seconds) || seconds <= 0)
            return;
        Flight!.ExternalInput.Script = null;
        FlowCheckInput.PhysicalKey(Godot.Key.D, Godot.Key.D, true);
        await Wait(seconds);
        FlowCheckInput.PhysicalKey(Godot.Key.D, Godot.Key.D, false);
        await Wait(1.0);
        Arm();
    }

    private static string? Arg(string name)
    {
        var args = Godot.OS.GetCmdlineUserArgs();
        var i = Array.FindIndex(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private void MovePointer(Boot f)
    {
        if (f.PickerNode?.GetViewport() is { } vp)
            FlowCheckInput.Motion(vp, _groundPointer);
    }

    private void GroundPush(bool down)
    {
        _buttons = down ? 1 : 0;
        if (Flight?.PickerNode?.GetViewport() is { } vp)
            vp.PushInput(new InputEventMouseButton { Position = _groundPointer, GlobalPosition = _groundPointer, ButtonIndex = MouseButton.Left, Pressed = down, ButtonMask = down ? MouseButtonMask.Left : (MouseButtonMask)0 });
    }

    private ExternalGuiWindow? GroundWindowOf(string partId) =>
        Provider?.GuiWindows().FirstOrDefault(w => w.Owner.EndsWith("ModuleKISInventory", StringComparison.Ordinal) && w.Id == Provider.KisFlightInventoryWindowId(partId));

    private bool GroundOverWindow(Vector2 p) =>
        Provider?.GuiWindows().Any(w => p.X >= w.X && p.X < w.X + w.Width && p.Y >= w.Y && p.Y < w.Y + w.Height) == true;

    /// <summary>The centres of a window's slots, row by row (as <see cref="KisDropCheck"/> reads them).</summary>
    private static List<Vector2> GroundSlotPixels(ExternalGuiWindow win) =>
        win.Elements.Where(e => (e.Kind == ExternalGuiKind.Texture && e.Width >= 12 && e.Width <= 96 && e.Height >= 12 && e.Height <= 96)
            || (e.Kind == ExternalGuiKind.Box && e.Width == 50 && e.Height == 50)).OrderBy(e => e.Y).ThenBy(e => e.X)
            .Select(e => new Vector2((float)(win.X + e.X + e.Width / 2), (float)(win.Y + e.Y + e.Height / 2))).ToList();
}
