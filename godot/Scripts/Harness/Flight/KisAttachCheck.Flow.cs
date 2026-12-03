// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Periapsis.GodotHead.Ui;
using Periapsis.ModHost.Native;
using Periapsis.Sim.Presentation;
using Periapsis.Sim.Save;
using Periapsis.Sim.World;

namespace Periapsis.GodotHead;

public sealed partial class KisAttachCheck
{
    // Plan 2140: a valueless flag is present wherever it stands; FlowCheckInput.Arg needs a token after it, so a flag last on the line read as absent.
    private static bool Flag(string name) => Array.Exists(Godot.OS.GetCmdlineUserArgs(), a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Holds a real W key for 2.5 s and reports how far the controlled person moved (metres), whether a ladder is held, the claim and the mod's locks. The walk
    /// is real input (key events), the way the player steers: the head's own keys must not stand aside for a mod whose pointer is gone.
    /// </summary>
    private async Task<double> WalkProbe(string tag)
    {
        Flight!.ExternalInput.Script = null; // the keyboard is the real one (key events), as the player's
        var claim = Provider?.InputClaim();
        Note(tag + ".before", $"held ladder {Session!.EvaHeld}, claim {(claim is null ? "none" : "pointer " + claim.PointerRunning)}, kas {Provider?.KasLinkDiagnostic()}");
        // The person's place relative to the craft nearest the pad (the inertial frame turns with the planet).
        var craftIndex = Session.World.Vessels.Select((v, i) => (v, i)).First(t => t.v.Kind == VesselKind.Craft).i;
        Periapsis.Sim.Math.Vec3 Rel() => Session.TryVesselInertialPosition(DemoFreePlaySession.PrimaryVesselIndex, out var p) && Session.TryVesselInertialPosition(craftIndex, out var c)
            ? p - c : default;
        var before = Rel();
        Note(tag + ".kisModes", Provider?.KisFlightModes());
        Note(tag + ".pointer", Provider?.KisFlightPointer());
        FlowCheckInput.PhysicalKey(Godot.Key.W, Godot.Key.W, true);
        await Wait(2.5);
        FlowCheckInput.PhysicalKey(Godot.Key.W, Godot.Key.W, false);
        await Wait(0.5);
        var moved = (Rel() - before).Magnitude;
        Note(tag + ".moved", moved.ToString("0.000"));
        Note(tag + ".after", $"held ladder {Session.EvaHeld}, claim {(Provider?.InputClaim() is { } c ? "pointer " + c.PointerRunning : "none")}");
        await ShotClean(tag + ".png");
        return moved;
    }

    private async Task Run()
    {
        _flow.StartFlight(new BootRequest(_install, _flow.SavesRoot, _slug, _point, null, HudText.LoadedMessage, null, RewindCareer: true));
        // Plan 2140: bounded, so a save that never reaches a ready flight fails with the state it stopped in instead of idling past the guard.
        for (var waited = 0.0; Flight is not { SceneReady: true } || Session is null || Provider is null; waited += 0.5)
        {
            if (waited >= 90.0)
            {
                _failures.Add($"the flight never became ready within 90 s: flight {(Flight is null ? "null" : "present")}, SceneReady {Flight?.SceneReady}, session {(Session is null ? "null" : "present")}, provider {(Provider is null ? "null" : "present")}");
                return;
            }
            await Wait(0.5);
        }
        await Wait(Arg("-kis-wait") is { } waitText && double.TryParse(waitText, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var waitSeconds) ? waitSeconds : 8.0);
        Arm();
        var part = PartIdOf(_partName);
        var bas = PartIdOf(_baseName);
        // Plan 2140: the base lies in a container (the owner's save keeps the CB1 item in its cargo container's KIS inventory): KIS's own drop puts it on the ground first.
        if (bas is null && Flag("-kis-drop-base") && await DropBaseFromContainer())
        {
            await Wait(5.0);
            DumpSim("afterBaseDrop");
            bas = PartIdOf(_baseName);
        }
        // The owner's quicksave was written with KAS's linking mode up: Escape ends it first, so the run starts from a free person.
        if (Flag("-kis-cancel-link"))
        {
            await Tap(Godot.Key.Escape, 0.3);
            await Wait(1.5);
            Note("cancelLink.claim", Provider?.InputClaim() is { } cc ? "pointer " + cc.PointerRunning : "none");
        }
        Note("allParts", AllParts());
        Note("partId", part);
        Note("baseId", bas);
        DumpSim("initial");
        // Owner bug (KIS place, then WASD dead): the person walks with a real W key; the move is read before and after.
        if (Flag("-kis-walk-only"))
        {
            await WalkProbe("walk0");
            // Escape cancels a mod's waiting mode (KAS linking); then the walk must work, unless the person still holds the ladder.
            if (Flag("-kis-escape-first"))
            {
                FlowCheckInput.PhysicalKey(Godot.Key.Escape, Godot.Key.Escape, true);
                await Wait(0.3);
                Note("escape.forwardedDown", Flight?.ExternalInput.Last is { } l ? $"keys [{string.Join(",", l.KeysDown)}]" : "none");
                FlowCheckInput.PhysicalKey(Godot.Key.Escape, Godot.Key.Escape, false);
                await Wait(1.0);
                Note("afterEscape.claim", Provider?.InputClaim() is { } c ? "pointer " + c.PointerRunning : "none");
                Check("walkAfterEscapeMoves", await WalkProbe("walk0b") > 0.1);
            }
            return;
        }
        // Plan 2140: the drawn ground's relief around the person, read where the person stands (no grab).
        if (Flag("-kis-relief"))
        {
            ReliefPhase();
            return;
        }
        // Plan 2140: the base in hand from its container, the pointer over the ground (no placing click).
        if (Flag("-kis-ground-hand"))
        {
            await GroundHandPhase();
            if (!Flag("-kis-place") || _failures.Count > 0)
                return;
            // Plan 2149 (<c>-kis-place</c>): the placing click puts the anchor on the ground as a vessel of its own; then the loose part is attached to it (the owner's path).
            DumpSim("p0-hand");
            // -kis-hold-h: KIS's attach mode (H held) with the item in hand, then the click on the ground (the owner's "attach it to the ground").
            if (Flag("-kis-hold-h"))
            {
                Key(Godot.Key.H, true);
                await Wait(0.8);
                DumpSim("p0-hand-h");
                Note("p0-hand-h.detail", Provider!.KisFlightPlacementDetail());
                await ShotClean("p0-hand-h.png");
            }
            // The drawn preview just before the click: what the player sees, to be read against the part that ends up there (origin and bottom node).
            Note("preview.recorded", Provider!.KisFlightRecordPreview());
            await ClickLeft(0.3);
            if (Flag("-kis-hold-h"))
            {
                await Wait(1.0);
                StaticReport("p0-click-1s");
                Key(Godot.Key.H, false);
            }
            await Wait(4.0);
            DumpSim("p1-placed");
            Note("p1-placed.report", string.Join(" || ", Provider!.KisFlightPlacedReport(_baseName)));
            await ShotClean("p1-placed.png");
            // The placed anchor is a vessel of its own: where the sim says it sits against the surface under it, and how long it has been settling.
            await Wait(3.0);
            Note("p2-settled.report", string.Join(" || ", Provider.KisFlightPlacedReport(_baseName)));
            await ShotClean("p2-settled.png");
            if (Provider.KisFlightKerbalId() is { } previewKid)
                Note("preview.vsPlaced", Provider.KisFlightPreviewVsPlaced(_baseName, previewKid, _basesAtStart));
            if (Flag("-kis-quick"))
                return;
            // The anchor after 15 and 30 s: static, not sliding or falling; and a picture aimed at it.
            if (Flag("-kis-hold-h"))
            {
                StaticReport("p3-after-click");
                if (StaticBaseId() is { } anchor)
                {
                    await Look(anchor, 3.0f, 1.5f, 1.2f);
                    await ShotClean("p3-anchor-close.png");
                }
                if (Flag("-kis-grab-placed"))
                {
                    await GrabPlacedBase();
                    return;
                }
                await Wait(11.0);
                StaticReport("p4-15s");
                await Wait(15.0);
                StaticReport("p5-30s");
                if (StaticBaseId() is { } anchor30)
                {
                    await Look(anchor30, 3.0f, 1.5f, 1.2f);
                    await ShotClean("p5-anchor-30s.png");
                }
                if (Flag("-kis-tab"))
                    await TabCheck("tab-after-static");
            }
            if (Flag("-kis-spot-only"))
                return;
            // The container's and the person's windows the ground-hand phase opened stay up and take the grab click: close them.
            if (Provider!.KisFlightKerbalId() is { } kidOpen)
                Provider.KisFlightCloseWindow(kidOpen);
            foreach (var containerId in Provider.KisFlightContainerIds().ToList())
                Provider.KisFlightCloseWindow(containerId);
            await Wait(1.0);
            Arm(); // the ground-hand phase scripted the pointer from its own variable; the attach phases read the mouse the other way
            // Owner bug: after the place the person must still walk (a real W key), and the mod's locks must be gone.
            if (Flag("-kis-walk-after"))
            {
                Check("walkAfterPlaceMoves", await WalkProbe("walk1") > 0.1);
                return;
            }
            bas = PartIdOf(_baseName);
            part = PartIdOf(_partName);
            Note("placedBaseId", bas);
            if (part is null || bas is null)
            {
                _failures.Add("the placed base or the loose part is not held by the provider");
                return;
            }
            // The loose part of the save hangs on the craft: KIS's detach lets it go (the first bug), then it is grabbed and attached to the anchor (the second).
            if (Flag("-kis-detach-first"))
            {
                await LookPair(part, part);
                await EquipTool();
                DumpSim("p1b-tool");
                await DetachPhase();
                DumpSim("p2-detached");
                Key(Godot.Key.H, false);
                await Wait(1.0);
            }
            await AttachPhase(part, bas);
            DumpSim("p9-final");
            // -kis-quicksave: the quicksave key (a real key event) writes the attached state; a second run with -kis-reloaded loads it and reads the poses again.
            if (Flag("-kis-quicksave"))
            {
                await TapReal(Godot.Key.F5);
                await Wait(2.5);
                File.Copy(Path.Combine(_flow.SavesRoot, _slug, "quicksave.sfs"), Path.Combine(_outDir, "quicksave-after-attach.sfs"), true);
                return;
            }
            if (Flag("-kis-walk-after-attach"))
            {
                Key(Godot.Key.H, false);
                await Wait(1.0);
                // Negative control: while KIS's pointer is up the keys are the mod's, so W does not walk; Escape ends the pointer and then it does.
                var held = await WalkProbe("walk2");
                if (Provider?.InputClaim() is { PointerRunning: true })
                {
                    Check("walkWhilePointerUpDoesNothing", held < 0.1);
                    Flight!.ExternalInput.Script = null;
                    FlowCheckInput.PhysicalKey(Godot.Key.Escape, Godot.Key.Escape, true);
                    await Wait(0.3);
                    FlowCheckInput.PhysicalKey(Godot.Key.Escape, Godot.Key.Escape, false);
                    await Wait(1.5);
                    Check("walkAfterPointerEscapeMoves", await WalkProbe("walk2b") > 0.1);
                }
                else
                    Check("walkAfterAttachMoves", held > 0.1);
                return;
            }
            // The part now hangs on the anchor (a vessel of two parts); KIS's detach cuts it off again, which splits the anchor's vessel.
            if (Flag("-kis-detach-after"))
            {
                Key(Godot.Key.H, false);
                await Wait(1.0);
                await LookPair(part, bas);
                await EquipTool();
                DumpSim("p10-before-redetach");
                await DetachPhase();
                DumpSim("p11-redetached");
            }
            return;
        }
        // Plan 2149: KIS's detach on a part already attached to the craft (H over it, a click), the vessels' turns read before and after.
        if (Flag("-kis-detach-only") && part is not null)
        {
            // -kis-quickload: the quickload key (a real key event) reloads the same save point in this process, as the player's F9; the detach runs on the second flight.
            if (Flag("-kis-quickload"))
            {
                HarnessRunGuard.MarkRunning(); // the old flight's panels log an exception while the new flight builds: count it, do not end the run
                await TapReal(Godot.Key.F9);
                await Wait(12.0);
                Arm();
                part = PartIdOf(_partName);
                Note("quickloadPart", part);
                if (part is null)
                {
                    _failures.Add("the part is gone after the quickload");
                    return;
                }
            }
            await LookPair(part, part);
            if (Flag("-kis-tool"))
                await GiveScrewdriverByMenu();
            await EquipTool();
            DumpSim("d0-before");
            await ShotClean("d0-before.png");
            await DetachPhase();
            DumpSim("d9-final");
            return;
        }
        if (part is null || bas is null)
        {
            _failures.Add("the loose part or the base is not held by the provider");
            return;
        }
        // Plan 2143: the grab of the part alone (G held, a click over it, G released), the turns read before, during and after.
        if (Flag("-kis-grab-only"))
        {
            await GrabOnlyPhase(part);
            return;
        }
        if (Flag("-kis-static"))
        {
            await RunStatic(part, bas);
            return;
        }
        if (!Flag("-kis-reloaded"))
        {
            await AttachPhase(part, bas);
            // The quicksave key (a real key event): the next run loads this save point as the quickload does.
            await TapReal(Godot.Key.F5);
            await Wait(2.5);
            File.Copy(Path.Combine(_flow.SavesRoot, _slug, "quicksave.sfs"), Path.Combine(_outDir, "quicksave-after-attach.sfs"), true);
            if (Flag("-kis-save-only"))
                return;
        }
        else
        {
            await LookPair(part, bas);
            await ShotClean("5b-after-reload.png");
            await Wait(4.0);
            DumpSim("afterReload4s");
            await ShotClean("5c-after-reload-4s.png");
            await EquipTool();
        }
        if (Flag("-kis-connector"))
        {
            await ConnectorPhase();
            return;
        }
        await DetachPhase();
    }

    /// <summary>
    /// Plan 2143: the electric screwdriver into the person's KIS backpack, equipped the way kis-equip does it (the backpack key, a real right click on the slot, a real
    /// click on the menu's Equip button). A direct call to the item's Equip leaves it unequipped (measured, run r18).
    /// </summary>
    private async Task GiveScrewdriverByMenu()
    {
        var kerbal = Provider?.KisFlightKerbalId();
        if (kerbal is null || Flight?.PartDefinitionNamed("KIS_electricScrewdriver") is not { } def)
        {
            _failures.Add("no kerbal inventory or no definition of KIS_electricScrewdriver");
            return;
        }
        Note("screwdriverSlot", Provider!.KisFlightGiveItem(kerbal, def));
        FlowCheckInput.PhysicalKey(Godot.Key.Tab, Godot.Key.Tab, true);
        await Wait(0.3);
        FlowCheckInput.PhysicalKey(Godot.Key.Tab, Godot.Key.Tab, false);
        await Wait(1.5);
        if (GroundWindowOf(kerbal) is null)
            Provider.KisFlightOpenWindow(kerbal);
        await Wait(1.0);
        if (GroundWindowOf(kerbal) is not { } win || GroundSlotPixels(win) is not { Count: > 0 } slots)
        {
            _failures.Add("no backpack window with a slot: " + string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner} id {w.Id}")));
            return;
        }
        var view = Flight!.PickerNode!.GetViewport();
        view.PushInput(new InputEventMouseMotion { Position = slots[0], GlobalPosition = slots[0] });
        await Wait(0.2);
        view.PushInput(new InputEventMouseButton { Position = slots[0], GlobalPosition = slots[0], ButtonIndex = MouseButton.Right, Pressed = true, ButtonMask = MouseButtonMask.Right });
        view.PushInput(new InputEventMouseButton { Position = slots[0], GlobalPosition = slots[0], ButtonIndex = MouseButton.Right, Pressed = false });
        await Wait(1.5);
        var equip = Provider.GuiWindows().SelectMany(w => w.Elements.Select(e => (Window: w, Element: e)))
            .FirstOrDefault(p => p.Element.Kind == ExternalGuiKind.Button && p.Element.Text.Trim().Equals("Equip", StringComparison.OrdinalIgnoreCase));
        if (equip.Element is null)
        {
            _failures.Add("the item menu has no Equip button");
            return;
        }
        var at = new Vector2((float)(equip.Window.X + equip.Element.X + equip.Element.Width / 2), (float)(equip.Window.Y + equip.Element.Y + equip.Element.Height / 2));
        FlowCheckInput.Click(view, at);
        await Wait(1.5);
        Note("screwdriverEquipped", Provider.KisFlightItemFlags(kerbal).FirstOrDefault(l => l.Contains("KIS_electricScrewdriver", StringComparison.Ordinal)));
        Note("windowsAfterEquip", string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner.Split('.').Last()} '{w.Title}' id {w.Id} at {w.X:0},{w.Y:0} {w.Width:0}x{w.Height:0}")));
        // The backpack stays open after the menu and covers the part under the pointer: close it by its own close control (a button named x, close or the cross).
        if (GroundWindowOf(kerbal) is { } open)
        {
            Note("backpackButtons", string.Join(" | ", open.Elements.Where(e => e.Kind == ExternalGuiKind.Button).Select(e => $"'{e.Text}' at {e.X:0},{e.Y:0} {e.Width:0}x{e.Height:0}")));
            if (open.Elements.FirstOrDefault(e => e.Kind == ExternalGuiKind.Button && e.Text.Trim().ToLowerInvariant() is "x" or "close" or "×") is { } close)
            {
                var closeAt = new Vector2((float)(open.X + close.X + close.Width / 2), (float)(open.Y + close.Y + close.Height / 2));
                FlowCheckInput.Click(view, closeAt);
                await Wait(1.0);
            }
        }
        Note("windowsAfterClose", string.Join(" | ", Provider.GuiWindows().Select(w => $"{w.Owner.Split('.').Last()} '{w.Title}' id {w.Id}")));
    }

    /// <summary>Plan 2143: G held and a click over the part (its grab), G released; the part's turn and the pointer's are read before, during and after.</summary>
    private async Task GrabOnlyPhase(string part)
    {
        // Plan 2143 (diagnostic): the methods of KIS's pick-up and pointer, and the IL of the ones named on the command line (-kis-il Type:Method, repeatable).
        var il = new System.Text.StringBuilder();
        il.AppendLine(Provider?.KisFlightIl("KIS.KISAddonPickup", "__list__"));
        il.AppendLine(Provider?.KisFlightIl("KIS.KISAddonPointer", "__list__"));
        foreach (var arg in Godot.OS.GetCmdlineUserArgs())
            if (arg.StartsWith("KIS.", StringComparison.Ordinal) && arg.Contains(':'))
            {
                var at = arg.IndexOf(':');
                il.AppendLine(Provider?.KisFlightIl(arg[..at], arg[(at + 1)..]));
            }
        File.WriteAllText(Path.Combine(_outDir, "kis-il.txt"), il.ToString());
        await Look(part, 2.2f, 1.0f, 0.8f);
        await ShotClean("g0-before.png");
        await MouseOver(part);
        DumpSim("g0-before");
        Key(Godot.Key.G, true);
        await Wait(0.4);
        await ClickLeft(0.3);
        await Wait(0.6);
        DumpSim("g1-held");
        await ShotClean("g1-held.png");
        Key(Godot.Key.G, false);
        await Wait(1.5);
        DumpSim("g2-released");
        await ShotClean("g2-released.png");
    }

    /// <summary>
    /// <c>-kis-grab-placed</c> (after <c>-kis-hold-h</c>): the base the person just attached to the ground with H is pointed at with the screwdriver put away and in hand again
    /// (the slot key twice), and KIS's grab (G, then a click) is tried on it. Reads what the hover resolves, what KIS says (cursor text, screen messages), and whether the
    /// base is in hand, with the base's own static-attach flag before and after.
    /// </summary>
    private async Task GrabPlacedBase()
    {
        Key(Godot.Key.H, false);
        if (Provider!.KisFlightKerbalId() is { } kidOpen)
            Provider.KisFlightCloseWindow(kidOpen);
        await Wait(1.0);
        Arm();
        if (StaticBaseId() is not { } baseId)
        {
            _failures.Add("no base attached to the ground to grab");
            return;
        }
        await EquipTool();
        await Look(baseId, 3.0f, 1.5f, 1.2f);
        await MouseOver(baseId);
        await Wait(0.8);
        Note("grabPlaced.base", Where(baseId));
        Note("grabPlaced.hold", Provider.KisFlightPartHold(baseId));
        Note("grabPlaced.hover", Provider.KisFlightHover());
        Note("grabPlaced.modes", Provider.KisFlightModes());
        await ShotClean("g2-hover-placed-base.png");
        Key(Godot.Key.G, true);
        await Wait(0.4);
        Note("grabPlaced.gHeld.hover", Provider.KisFlightHover());
        await ClickLeft(0.3);
        await Wait(1.0);
        Note("grabPlaced.afterClick.inHand", Provider.KisFlightInHand());
        Note("grabPlaced.afterClick.modes", Provider.KisFlightModes());
        Note("grabPlaced.afterClick.hold", Provider.KisFlightPartHold(baseId));
        Note("grabPlaced.afterClick.screenMessages", string.Join(" / ", Session!.ExternalScreenMessages()));
        Key(Godot.Key.G, false);
        await Wait(0.8);
        await ShotClean("g3-after-grab-click.png");
        Note("grabPlaced.afterG.base", Where(baseId));
    }

    private async Task AttachPhase(string part, string bas)
    {
        await LookPair(part, bas);
        await ShotClean("1-initial-close.png");
        // Plan 2143: -kis-tool gives the person an electric screwdriver and equips it (KIS's attach needs a tool in hand); the same provider calls the kis-equip scenario makes.
        if (Flag("-kis-tool"))
            await GiveScrewdriverByMenu();
        // The slot key 1 puts the tool of the person's slot 0 in hand (the owner's tool: KIS's attach needs one).
        await EquipTool();
        // G held and a click over the loose part: KIS's grab.
        await MouseOver(part);
        DumpSim("beforeG");
        Key(Godot.Key.G, true);
        await Wait(0.4);
        DumpSim("gHeld");
        await ClickLeft(0.3);
        await Wait(0.4);
        DumpSim("gHeldClicked");
        Key(Godot.Key.G, false);
        await Wait(0.8);
        DumpSim("afterG");
        await ShotClean("2-after-g.png");
        // H held with the mouse over the base: KIS's attach mode, then a left click.
        Key(Godot.Key.H, true);
        await Wait(0.3);
        // The person's reach (KIS's maxDistance, 3 m) may be widened for the run (-kis-reach <m>): the ground the stand-in world gives the base is not always within it.
        if (FlowCheckInput.Arg(Godot.OS.GetCmdlineUserArgs(), "-kis-reach") is { } reach && float.TryParse(reach, System.Globalization.CultureInfo.InvariantCulture, out var metres)
            && Provider?.KisFlightKerbalId() is { } person)
            Note("reachBefore", Provider.KisFlightSetPickupReach(person, metres));
        await MouseOver(bas);
        // -kis-aim dx,dy: the pointer a number of pixels off the base's middle (an angled side face rather than the top).
        if (FlowCheckInput.Arg(Godot.OS.GetCmdlineUserArgs(), "-kis-aim") is { } aim && aim.Split(',') is { Length: 2 } xy
            && float.TryParse(xy[0], System.Globalization.CultureInfo.InvariantCulture, out var dx) && float.TryParse(xy[1], System.Globalization.CultureInfo.InvariantCulture, out var dy))
        {
            MouseTo(_mouse + new Vector2(dx, dy));
            await Wait(0.5);
        }
        await Wait(0.8);
        DumpSim("hOverBase");
        await ShotClean("3-h-over-base.png");
        await ClickLeft(0.3);
        await Wait(1.5);
        DumpSim("afterAttachClick");
        await ShotClean("4-after-attach-click.png");
        Key(Godot.Key.H, false);
        await Wait(3.0);
        DumpSim("afterAttach3s");
        await ShotClean("5-after-attach-3s.png");
        // Close pictures of the base from two sides, so the part drawn on (or off) it can be judged against the preview of the pointer.
        if (PartIdOf(_baseName) is { } baseId)
        {
            await Look(baseId, 2.2f, 1.0f, 1.2f);
            await ShotClean("5b-close-a.png");
            await Look(baseId, 2.2f, 1.0f, -1.2f);
            await ShotClean("5c-close-b.png");
            await Look(baseId, 9f, 5f, 3f);
            await ShotClean("5d-wide.png");
            if (PartIdOf(_partName) is { } tjId)
            {
                await Look(tjId, 2.2f, 1.0f, 1.2f);
                await ShotClean("5e-part-close.png");
            }
        }
    }

    /// <summary>Detach: H held with the mouse over the attached part (KIS's hint reads "detach"), a left click.</summary>
    private async Task DetachPhase()
    {
        var part = PartIdOf(_partName)!;
        Key(Godot.Key.H, true);
        await Wait(0.3);
        await MouseOver(part);
        await Wait(0.6);
        DumpSim("hOverAttached");
        await ShotClean("6-h-over-attached.png");
        await ClickLeft(0.3);
        await Wait(1.5);
        Key(Godot.Key.H, false);
        DumpSim("afterDetachClick");
        await ShotClean("7-after-detach-click.png");
        await Wait(3.0);
        DumpSim("afterDetach3s");
        await ShotClean("8-after-detach-3s.png");
    }
}
