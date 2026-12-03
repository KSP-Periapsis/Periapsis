// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2125: the engine's trigger messages for the person on EVA. A mod's trigger collider (a Kerbal Attachment System winch's cable connector carries a sphere
/// the person's reach must enter before the person's own module offers "Pickup connector") raises <c>OnTriggerEnter</c> and <c>OnTriggerExit</c> on the objects of
/// both colliders when the person's solid colliders come inside it. Only the controlled person is tested, so nothing is paid while nobody is outside. Generic
/// (ADR-019): nothing here names a mod.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>The (trigger, person's collider) pairs that overlapped at the last step.</summary>
    private HashSet<(Collider Trigger, Collider Solid)> _triggerPairs = new();

    /// <summary>The gap (m) from the controlled person's colliders to the nearest enabled trigger's reach (below zero: inside it), or null with no person outside or no trigger.</summary>
    public double? NearestTriggerGapFromPerson()
    {
        if (FlightGlobals.ActiveVessel is not { isEVA: true } vessel || vessel.rootPart == null)
            return null;
        double? best = null;
        List<Collider> triggers;
        lock (Collider.PeriapsisTriggers)
            triggers = Collider.PeriapsisTriggers.Where(t => t != null && t.enabled && t.gameObject.activeInHierarchy).ToList();
        foreach (var t in triggers)
        {
            var box = t.bounds;
            var radius = (box.extents.x + box.extents.y + box.extents.z) / 3f;
            foreach (var s in vessel.rootPart.GetComponentsInChildren<Collider>(true))
                if (s != null && !s.isTrigger && s.enabled)
                {
                    var gap = (double)((s.ClosestPointOnBounds(box.center) - box.center).magnitude - radius);
                    if (best is null || gap < best)
                        best = gap;
                }
        }
        return best;
    }

    /// <summary>A harness's view of the trigger test: every trigger collider (its part, shape) and the controlled person's solid colliders, and the pairs that overlap now.</summary>
    public IReadOnlyList<string> TriggerDiagnostics()
    {
        var lines = new List<string>();
        lock (Collider.PeriapsisTriggers)
            foreach (var t in Collider.PeriapsisTriggers.ToList())
                if (t != null)
                    lines.Add($"trigger {t.name} part {t.GetComponentInParent<Part>()?.name} enabled {t.enabled} active {t.gameObject.activeInHierarchy} centre {t.bounds.center} extents {t.bounds.extents} transform {t.transform.position} body {(t.attachedRigidbody != null ? t.attachedRigidbody.position.ToString() : "none")} parent {t.transform.parent?.name} root {t.transform.root.name}");
        if (FlightGlobals.ActiveVessel is { isEVA: true } vessel && vessel.rootPart != null)
            foreach (var c in vessel.rootPart.GetComponentsInChildren<Collider>(true))
                lines.Add($"person collider {c.name} trigger {c.isTrigger} enabled {c.enabled} active {c.gameObject.activeInHierarchy} centre {c.bounds.center} extents {c.bounds.extents}");
        foreach (var (v, ground) in _groundBelow)
            if (v != null)
            {
                var worldUp = v.transform.rotation * ground.Up;
                var point = v.transform.position - worldUp * (float)ground.Below;
                lines.Add($"ground of {v.vesselName}: below {ground.Below:F2} m, world up {worldUp}, ground point {point}, vessel at {v.transform.position}");
            }
        lines.Add("overlapping pairs " + _triggerPairs.Count);
        return lines;
    }

    /// <summary>Raises the enter and exit messages for what changed since the last step. Runs once a step, after the free bodies moved.</summary>
    private void PumpTriggers()
    {
        List<Collider> solids = new();
        if (FlightGlobals.ActiveVessel is { isEVA: true } vessel && vessel.rootPart != null)
            foreach (var c in vessel.rootPart.GetComponentsInChildren<Collider>(true))
                if (c != null && !c.isTrigger && c.enabled && c.gameObject.activeInHierarchy)
                    solids.Add(c);
        List<Collider> triggers;
        lock (Collider.PeriapsisTriggers)
        {
            Collider.PeriapsisTriggers.RemoveAll(t => t == null);
            triggers = solids.Count == 0 ? new List<Collider>() : Collider.PeriapsisTriggers.ToList();
        }
        if (solids.Count == 0 && _triggerPairs.Count == 0)
            return;
        var now = new HashSet<(Collider, Collider)>();
        foreach (var t in triggers)
        {
            if (!t.enabled || !t.gameObject.activeInHierarchy)
                continue;
            foreach (var s in solids)
                if (!ReferenceEquals(t.GetComponentInParent<Part>(), s.GetComponentInParent<Part>()) && Overlaps(t, s))
                    now.Add((t, s));
        }
        foreach (var pair in _triggerPairs.Where(p => !now.Contains(p)).ToList())
            Send("OnTriggerExit", pair.Trigger, pair.Solid);
        foreach (var pair in now.Where(p => !_triggerPairs.Contains(p)).ToList())
            Send("OnTriggerEnter", pair.Item1, pair.Item2);
        _triggerPairs = now;
    }

    /// <summary>
    /// Whether a person's collider is inside a trigger: the nearest point of its box to the trigger's centre lies within the trigger's mean half-size [H: the
    /// shapes are the colliders' bounds, a sphere is its box's mean extent].
    /// </summary>
    private static bool Overlaps(Collider trigger, Collider solid)
    {
        var box = trigger.bounds;
        var radius = (box.extents.x + box.extents.y + box.extents.z) / 3f;
        return (solid.ClosestPointOnBounds(box.center) - box.center).magnitude <= radius;
    }

    /// <summary>The message goes to the behaviours of each collider's object (and its body's), the other collider as the argument; a destroyed side is skipped.</summary>
    private void Send(string message, Collider trigger, Collider solid)
    {
        void To(Collider receiver, Collider other)
        {
            if (receiver == null || other == null)
                return;
            receiver.SendMessage(message, other, SendMessageOptions.DontRequireReceiver);
            if (receiver.attachedRigidbody is { } body && body != null && body.gameObject != receiver.gameObject)
                body.SendMessage(message, other, SendMessageOptions.DontRequireReceiver);
        }

        using var installScope = new InstallFolderScope(_installRoot);
        _world?.Runtime.Guard(() =>
        {
            To(trigger, solid);
            To(solid, trigger);
        });
    }
}
