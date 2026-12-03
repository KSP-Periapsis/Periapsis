// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Reflection;

namespace Periapsis.ModHost.Native;

/// <summary>
/// A part grabbed in the world with a click (G, then a click on it) is carried by KIS's placement pointer: the grab's release drops it into the pointer and clears
/// KIS's "dragged part". A click on one of KIS's inventory windows with the part in the pointer then reaches two readers: the pointer's own <c>Update</c> (a press
/// is a placement click, and the ray behind the window hits the ground: "too far from target") and the window's slot handler (which stores the part only while
/// the dragged part is set, so it finds nothing). The player who moves the carried part over an empty slot and clicks means the slot. Here the press is turned into
/// what a hold-and-drag release over the window already is (plan 2146): the pointer is stopped through KIS's own <c>StopPointer</c> and the carried part is the
/// dragged part again, so the release that follows goes through KIS's own <c>OnDragReleased</c> and the window's own slot handler. KIS decides what the slot does
/// with the part (its volume and mass rules included, and its messages). Nothing is done when no pointer carries a grabbed part, or the press is not on a window.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>
    /// Whether the left press at (<paramref name="x"/>, <paramref name="y"/>, pixels from the top left) is on a window of a mod while KIS's pointer carries a
    /// grabbed part, and if so makes it the dragged part again and stops the pointer. Returns true when it did.
    /// </summary>
    private bool CarriedPartPressedOnWindow(double x, double y)
    {
        if (_world is null || !_guiWindows.Any(w => !w.Screen && PointerOnWindow(w, x, y)))
            return false;
        var kis = NativeModLoadContext.LiveAssembly("KIS");
        var pointer = kis?.GetType("KIS.KISAddonPointer", throwOnError: false);
        var pickup = kis?.GetType("KIS.KISAddonPickup", throwOnError: false);
        if (pointer is null || pickup is null)
            return false;
        const BindingFlags Static = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        var running = (pointer.GetProperty("isRunning", Static)?.GetValue(null) ?? pointer.GetField("running", Static)?.GetValue(null)) is true;
        var grabbed = pickup.GetField("grabbedPart", Static)?.GetValue(null) as Part;
        var dragged = pickup.GetField("draggedPart", Static);
        if (!running || grabbed == null || dragged is null || dragged.GetValue(null) is Part already && already != null)
            return false;
        var stop = pointer.GetMethod("StopPointer", Static, null, new[] { typeof(bool) }, null);
        var instance = pickup.GetField("instance", Static)?.GetValue(null);
        // KIS's own pick-up of a part (what a hold-and-drag grab calls): it sets the dragged part and the drag's icon and lock that KIS's OnGUI reads while one is dragged.
        var take = pickup.GetMethod("Pickup", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic, null, new[] { typeof(Part) }, null);
        if (stop is null || instance is null || take is null)
            return false;
        _world.Runtime.Guard(() =>
        {
            stop.Invoke(null, new object[] { true });
            take.Invoke(instance, new object[] { grabbed });
        });
        return true;
    }
}
