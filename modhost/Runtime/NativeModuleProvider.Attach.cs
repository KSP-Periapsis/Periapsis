// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2119 (slice 5): a part a mod joined to a craft (KIS's attach). KIS makes the part on the target's vessel with its parent set (<c>CreatePart</c> with a couple
/// target: <see cref="LoadDroppedPart"/> answers the load and links the parent) and, once it is ready, raises <c>onPartCouple</c>; a part that lay free is moved onto a
/// craft with <c>Part.Couple</c> (which raises the same event and merges the stand-in vessels). Either is an <see cref="ExternalPartAttached"/> intent the flight carries out
/// with the rules of its own part attaching (plan 1460) and answers (<see cref="ConfirmWorldChange"/>): the stand-in part of the mod is replaced by the flight's own host
/// for the part it made. Generic (ADR-019).
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>A free part joined to a craft, until the flight answers: its host (taken away once the sim has the part on the craft) and the vessel it lay in.</summary>
    private readonly Dictionary<string, NativePartHost> _attachedFree = new();

    private bool _attachHooked;

    private void HookAttach()
    {
        if (_attachHooked)
            return;
        _attachHooked = true;
        GameEvents.onPartCouple.Add(OnPartCoupled);
    }

    /// <summary>Links the part a drop hook made to the part it is coupled to (the snapshot's parent index in the vessel's list), as the original's load does.</summary>
    private static void LinkMadePart(ProtoPartSnapshot snapshot, Vessel vessel, Part part)
    {
        if (!snapshot.attached || snapshot.parentIdx < 0 || vessel == null || snapshot.parentIdx >= vessel.parts.Count)
            return;
        var parent = vessel.parts[snapshot.parentIdx];
        if (parent == null || parent == part)
            return;
        part.parent = parent;
        part.attachMode = snapshot.attachMode == 1 ? AttachModes.SRF_ATTACH : AttachModes.STACK;
        if (part.attachMode == AttachModes.SRF_ATTACH && part.srfAttachNode != null)
            part.srfAttachNode.attachedPart = parent;
        if (!parent.children.Contains(part))
            parent.children.Add(part);
        // A part loaded as a child of another is started when it loads (the original starts the parts of a vessel with it); KIS's coupling waits for that (the lone path
        // below is promoted by KIS itself).
        part.started = true;
    }

    private void OnPartCoupled(GameEvents.FromToAction<Part, Part> pair)
    {
        var child = pair.from;
        var target = pair.to;
        if (_world is null || child == null || target == null)
            return;
        var made = _madeParts.FirstOrDefault(m => ReferenceEquals(m.Host.Part, child));
        if (!_linkParts.TryGetValue(target, out var targetId) || target.vessel == null)
        {
            if (made is not null)
                Console.Error.WriteLine("[external-modules] a part a mod made (" + made.Name + ") was coupled to a part the flight does not hold: it stays in the stand-in only");
            return;
        }
        var targetVessel = target.vessel;
        // Plan 2119 (slice 7): a part coupled to a person is what the person holds (KIS's equip makes a part on the kerbal for the items that are parts, such as the
        // backpack container): it is the stand-in's alone, drawn on the bone, and never a part of the sim's person vessel.
        if (targetVessel.isEVA)
            return;
        if (made is not null)
        {
            if (made.Key is not null)
                return;
            made.Key = NextChangeKey();
            _worldChanges.Add(Attached(made.Key, made.Name, null, child, target, targetId, targetVessel));
            return;
        }
        // A part of the flight that lay free (alone in its vessel) put on a craft. The pairs the provider itself raises when it links a loaded craft are of one vessel.
        // A part coupled back onto the parent it was cut off (plan 2120's winch re-dock) is merged by that plan's couple request, not made an attach.
        if (child.PeriapsisRedocking || !_linkParts.TryGetValue(child, out var childId) || childId.Vessel == targetId.Vessel || ReferenceEquals(FlightGlobals.ActiveVessel, child.vessel))
            return;
        if (child.vessel is not { } own || own.parts.Count != 1 || _parts.FirstOrDefault(p => ReferenceEquals(p.Host.Part, child)) is not { } host)
        {
            Console.Error.WriteLine("[external-modules] a mod coupled a part of several to a craft; only a single free part is carried into the flight");
            return;
        }
        var key = NextChangeKey();
        _attachedFree[key] = host.Host;
        var name = _flightParts.TryGetValue((childId.Vessel, childId.PartId), out var flight) ? flight.Request.Definition.Name : "";
        _worldChanges.Add(Attached(key, name, childId.Vessel, child, target, targetId, targetVessel));
    }

    /// <summary>
    /// Plan 2119 (slice 5, harness): KIS's placement pointer as text: the pick-up's pointer mode, the pointer's target kind, whether it allows a part, the attach node
    /// it is on and the tint of its model. Reads only.
    /// </summary>
    public string KisFlightPointer()
    {
        var kis = NativeModLoadContext.LiveAssembly("KIS");
        var pickupType = kis?.GetType("KIS.KISAddonPickup", throwOnError: false);
        var pointerType = kis?.GetType("KIS.KISAddonPointer", throwOnError: false);
        if (pickupType is null || pointerType is null)
            return "no KIS";
        const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;
        object? Read(Type t, string name, object? on)
        {
            try
            {
                return t.GetProperty(name, any)?.GetValue(on) ?? t.GetField(name, any)?.GetValue(on);
            }
            catch (Exception e)
            {
                return "threw " + (e.InnerException ?? e).GetType().Name;
            }
        }
        var addon = pickupType.GetField("instance", any)?.GetValue(null);
        var node = Read(pointerType, "currentAttachNode", null);
        var nodeId = node?.GetType().GetField("id")?.GetValue(node);
        var hovered = Read(pointerType, "hoveredPart", null) as Part;
        var hit = Read(pointerType, "hit", null);
        var hitPoint = hit is RaycastHit rh ? rh.point : Vector3.zero;
        var person = FlightGlobals.ActiveVessel?.transform.position ?? Vector3.zero;
        var renderers = Read(pointerType, "allModelRenderers", null) as System.Collections.IList;
        var colour = renderers is { Count: > 0 } && renderers[0] is Renderer r0 && r0 != null && r0.material != null ? r0.material.color.ToString() : "no renderer";
        return $"pointer running {Read(pointerType, "isRunning", null)}, mode {(addon is null ? "?" : Read(pickupType, "pointerMode", addon))}, target {Read(pointerType, "pointerTarget", null)}, "
            + $"allowPart {Read(pointerType, "allowPart", null)}, allowStack {Read(pointerType, "allowStack", null)}, useAttachRules {Read(pointerType, "useAttachRules", null)}, node {nodeId ?? "none"}, "
            + $"hovered part {(hovered == null ? "none" : hovered.name + " allowSrfAttach " + hovered.attachRules.allowSrfAttach)}, maxDist {Read(pointerType, "maxDist", null)}, "
            + $"person to hit {(person - hitPoint).magnitude:0.00} m, model colour {colour}";
    }

    private const System.Reflection.BindingFlags AnyMember = System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Instance;

    private System.Reflection.FieldInfo? _pointerField, _pointerRenderersField, _grabbedPartField, _draggedItemField;
    private System.Reflection.PropertyInfo? _pointerRunning;
    private bool _pointerReflected;

    /// <summary>
    /// Plan 2119 (slice 5): the object KIS draws while its placement pointer runs: the part in hand (an item of an inventory, or a part grabbed off the world) at the pose
    /// the pointer gives it, tinted by the colour KIS sets on the pointer's model (green where it can be put, yellow out of reach, red where not). KIS makes the pointer
    /// of stand-in objects the head cannot draw; the head draws the part's own model there instead (design E of plan 2119). Empty while no pointer runs.
    /// </summary>
    private IReadOnlyList<ExternalWorldObject> PointerObjects()
    {
        if (_world is null || !KisLoaded())
            return Array.Empty<ExternalWorldObject>();
        if (!_pointerReflected)
        {
            _pointerReflected = true;
            var kis = NativeModLoadContext.LiveAssembly("KIS");
            var pointerType = kis?.GetType("KIS.KISAddonPointer", throwOnError: false);
            var pickupType = kis?.GetType("KIS.KISAddonPickup", throwOnError: false);
            _pointerField = pointerType?.GetField("pointer", AnyMember);
            _pointerRenderersField = pointerType?.GetField("allModelRenderers", AnyMember);
            _pointerRunning = pointerType?.GetProperty("isRunning", AnyMember);
            _grabbedPartField = pickupType?.GetField("grabbedPart", AnyMember);
            _draggedItemField = pickupType?.GetField("draggedItem", AnyMember);
        }
        try
        {
            if (_pointerRunning?.GetValue(null) is not true || _pointerField?.GetValue(null) is not GameObject pointer || pointer == null)
                return Array.Empty<ExternalWorldObject>();
            string? name = null;
            if (_grabbedPartField?.GetValue(null) is Part grabbed && grabbed != null)
                name = _linkParts.TryGetValue(grabbed, out var id) && _flightParts.TryGetValue((id.Vessel, id.PartId), out var flight) ? flight.Request.Definition.Name : grabbed.partInfo?.name;
            else if (_draggedItemField?.GetValue(null) is { } item)
                name = KisItemName(item);
            if (string.IsNullOrEmpty(name))
                return Array.Empty<ExternalWorldObject>();
            var tint = (R: 0.2f, G: 1f, B: 0.2f, A: 0.5f);
            if (_pointerRenderersField?.GetValue(null) is System.Collections.IList { Count: > 0 } renderers && renderers[0] is Renderer first && first != null && first.material != null)
            {
                var c = first.material.color;
                tint = (c.r, c.g, c.b, c.a <= 0f ? 0.5f : System.Math.Min(c.a, 0.6f));
            }
            var p = pointer.transform.position;
            var q = pointer.transform.rotation;
            _lastPointerPose = (p, q);
            // The sim's axes: the provider's world with the second and third swapped.
            return new[] { new ExternalWorldObject("kis-pointer", name!, (p.x, p.z, p.y), (q.x, q.y, q.z, q.w), tint) };
        }
        catch (Exception e)
        {
            Console.Error.WriteLine("[external-modules] the placement pointer could not be read: " + (e.InnerException ?? e).GetType().Name);
            return Array.Empty<ExternalWorldObject>();
        }
    }

    /// <summary>
    /// Plan 2119 (slice 5, harness only): sets the reach of the pick-up module of the person <paramref name="partId"/> (KIS's <c>maxDistance</c>, 3 m in its settings). The
    /// harness's person comes out of the craft 8 m from the part the check puts an item on, and walking there is the player's path; the check widens the reach instead.
    /// Returns the value before, or null when the part has no pick-up.
    /// </summary>
    public float? KisFlightSetPickupReach(string partId, float metres)
    {
        var host = _parts.FirstOrDefault(p => p.PartId == partId)?.Host;
        var pickup = host?.Modules.Select(m => m.Module).FirstOrDefault(m => m.GetType().Name == "ModuleKISPickup");
        var field = pickup?.GetType().GetField("maxDistance", AnyMember);
        if (pickup is null || field is null)
            return null;
        var before = (float)field.GetValue(pickup)!;
        field.SetValue(pickup, metres);
        // The pointer copies it when it starts; one that runs already takes the new reach as well.
        pickup.GetType().Assembly.GetType("KIS.KISAddonPointer", throwOnError: false)?.GetField("maxDist", AnyMember)?.SetValue(null, metres);
        return before;
    }

    /// <summary>
    /// Plan 2136 (harness): what the stand-in says of how part <paramref name="partId"/> is held: the KIS item's <c>staticAttached</c>, the joints on the part (each with
    /// whether it is connected to a body or to the world) and whether its rigid body is kinematic. Reads only.
    /// </summary>
    public string KisFlightPartHold(string partId)
    {
        var part = _parts.FirstOrDefault(p => p.PartId == partId)?.Host.Part;
        if (part == null)
            return "not held";
        var item = part.Modules.Select(m => (object)m).FirstOrDefault(m => m.GetType().Name.StartsWith("ModuleKISItem", StringComparison.Ordinal));
        var isStatic = item?.GetType().GetField("staticAttached", AnyMember)?.GetValue(item) ?? item?.GetType().GetProperty("staticAttached", AnyMember)?.GetValue(item);
        var joints = part.GetComponentsInChildren<Joint>(true).Select(j => j.GetType().Name + (j.connectedBody == null ? "->world" : "->body")).ToArray();
        var body = part.GetComponent<Rigidbody>();
        var components = string.Join(",", part.GetComponents<Component>().Select(c => c.GetType().Name));
        var siblings = part.transform.parent == null ? "" : string.Join(",", part.transform.parent.GetComponents<Component>().Select(c => c.GetType().Name));
        return $"staticAttached {isStatic ?? "n/a"}, joints [{string.Join(",", joints)}], rigid body {(body == null ? "none" : body.isKinematic ? "kinematic" : "dynamic")}, significance {part.physicalSignificance}, "
            + $"components [{components}], parent object {part.transform.parent?.name} [{siblings}]";
    }

    private string _lastAttachText = "none";
    private (string TargetPart, Vector3 Local, Quaternion Turn)? _lastAttachPose;
    private (Vector3 Position, Quaternion Rotation)? _lastPointerPose;

    /// <summary>Plan 2119 (slice 5, harness): the last attach a mod made as the flight was told (the part, the nodes, the offset), or "none". Reads only.</summary>
    public string KisFlightLastAttach() => _lastAttachText;

    /// <summary>
    /// Plan 2143 (harness): the turns that meet in a grab, as text: the placement pointer's own turn, the grabbed part's stand-in turn (its local turn and its parent),
    /// and the turn the head draws the part in hand at (<see cref="PointerObjects"/>). Reads only.
    /// </summary>
    public string KisFlightGrabTurns()
    {
        var kis = NativeModLoadContext.LiveAssembly("KIS");
        var pointerType = kis?.GetType("KIS.KISAddonPointer", throwOnError: false);
        var pickupType = kis?.GetType("KIS.KISAddonPickup", throwOnError: false);
        var pointer = pointerType?.GetField("pointer", AnyMember)?.GetValue(null) as GameObject;
        var grabbed = pickupType?.GetField("grabbedPart", AnyMember)?.GetValue(null) as Part;
        var pointerText = pointer == null ? "pointer none" : $"pointer turn {Q(pointer.transform.rotation)}";
        var partText = grabbed == null
            ? "grabbed none"
            : $"grabbed {grabbed.name} turn {Q(grabbed.transform.rotation)} local {Q(grabbed.transform.localRotation)} parent {grabbed.transform.parent?.name ?? "none"}"
              + (grabbed.transform.parent == null ? "" : $" parentTurn {Q(grabbed.transform.parent.rotation)}");
        var drawn = PointerObjects();
        var drawnText = drawn.Count == 0 ? "drawn none" : $"drawn {drawn[0].PartName} turn {Q(new Quaternion((float)drawn[0].Rotation.X, (float)drawn[0].Rotation.Y, (float)drawn[0].Rotation.Z, (float)drawn[0].Rotation.W))}";
        // The pointer's model: its renderers and the child of the pointer that carries them (what KIS draws, at its own turn).
        var renderers = pointer == null ? null : pointerType?.GetField("allModelRenderers", AnyMember)?.GetValue(null) as System.Collections.IList;
        var modelText = "model none";
        if (pointer != null && renderers is { Count: > 0 } && renderers[0] is Renderer first && first != null)
        {
            var top = first.transform;
            while (top.parent != null && top.parent != pointer.transform)
                top = top.parent;
            modelText = $"model {top.name} turn {Q(top.rotation)} local {Q(top.localRotation)} pos {top.position} pointerLocal {Q(pointer.transform.localRotation)}";
        }
        // What KIS aligns the pointer by (UpdatePointer: MoveAlign of the pointer's node transform to the hit normal, or to the hovered node's transform).
        var hit = pointerType?.GetField("hit", AnyMember)?.GetValue(null) is RaycastHit h
            ? $"hit point {h.point} normal {h.normal} collider {(h.collider == null ? "none" : h.collider.GetType().Name + " on " + h.collider.transform.name + " turn " + Q(h.collider.transform.rotation))} hit transform {(h.transform == null ? "none" : h.transform.name + " up " + h.transform.TransformDirection(Vector3.up))} normal in its frame {(h.transform == null ? "-" : h.transform.InverseTransformDirection(h.normal).ToString())}"
            : "hit none";
        var target = pointerType?.GetField("pointerTarget", AnyMember)?.GetValue(null)?.ToString() ?? "?";
        var hovered = pointerType?.GetField("hoveredNode", AnyMember)?.GetValue(null);
        var hoveredTransform = hovered?.GetType().GetField("nodeTransform", AnyMember)?.GetValue(hovered) as Transform;
        var nodeTransform = pointerType?.GetField("pointerNodeTransform", AnyMember)?.GetValue(null) as Transform;
        var nodeText = $"pointerTarget {target}, {hit}, hovered node transform {(hoveredTransform == null ? "none" : hoveredTransform.name + " turn " + Q(hoveredTransform.rotation))}, pointer node transform {(nodeTransform == null ? "none" : nodeTransform.name + " turn " + Q(nodeTransform.rotation) + " local " + Q(nodeTransform.localRotation))}";
        return $"{pointerText}; {partText}; {drawnText}; {modelText}; {nodeText}";
    }

    /// <summary>
    /// Plan 2119 (slice 5, harness): the part id of the parent of flight part <paramref name="partId"/> in the stand-in world (the link the mod reads), or null. Reads only.
    /// </summary>
    public string? KisFlightParentOf(string partId)
    {
        var host = _parts.FirstOrDefault(p => p.PartId == partId)?.Host.Part;
        return host != null && host.parent != null && _linkParts.TryGetValue(host.parent, out var id) ? id.PartId : null;
    }

    /// <summary>
    /// Plan 2119 (slice 5, harness): how far part <paramref name="partId"/> (the part the flight made of the attach) is now from where the mod put its stand-in, in metres
    /// (both taken in the frame of the part it was put on, so the craft's own motion is not counted), and the angle between the two turns, degrees. Null before an attach.
    /// </summary>
    public (double Metres, double Degrees)? KisFlightAttachDrift(string partId)
    {
        var host = _parts.FirstOrDefault(p => p.PartId == partId)?.Host.Part;
        if (host == null || host.parent == null || _lastAttachPose is not { } pose)
            return null;
        var local = host.parent.transform.InverseTransformPoint(host.transform.position);
        var turn = Quaternion.Inverse(host.parent.transform.rotation) * host.transform.rotation;
        return ((local - pose.Local).magnitude, Quaternion.Angle(turn, pose.Turn));
    }

    private static string Vec3Text(Vector3 v) => $"({v.x:0.000},{v.y:0.000},{v.z:0.000})";

    private ExternalPartAttached Attached(string key, string partName, string? freeVessel, Part child, Part target, (string Vessel, string PartId) targetId, Vessel targetVessel)
    {
        var surface = child.attachMode == AttachModes.SRF_ATTACH;
        var childNode = surface ? "srfAttach" : child.attachNodes.FirstOrDefault(n => n.attachedPart == target)?.id ?? "";
        var targetNode = surface ? "" : target.attachNodes.FirstOrDefault(n => n.attachedPart == child)?.id ?? "";
        var offset = Quaternion.Inverse(targetVessel.transform.rotation) * (child.transform.position - target.transform.position);
        var turn = Quaternion.Inverse(target.transform.rotation) * child.transform.rotation;
        _lastAttachText = $"{partName} on {targetId.PartId} node '{targetNode}' by its '{childNode}'{(surface ? " (surface)" : "")}, offset {offset.x:0.000},{offset.y:0.000},{offset.z:0.000}{(freeVessel is null ? "" : ", a free part")}"
            + $"; part at {Vec3Text(child.transform.position)}, target at {Vec3Text(target.transform.position)}, pointer last at {(_lastPointerPose is { } lp ? Vec3Text(lp.Position) + " (" + (lp.Position - child.transform.position).magnitude.ToString("0.000") + " m, " + Quaternion.Angle(lp.Rotation, child.transform.rotation).ToString("0.0") + " deg from the part)" : "none")}";
        _lastAttachPose = (targetId.PartId, target.transform.InverseTransformPoint(child.transform.position), Quaternion.Inverse(target.transform.rotation) * child.transform.rotation);
        return new ExternalPartAttached(key, partName, freeVessel, targetId.Vessel, targetId.PartId, targetNode, childNode, surface, (offset.x, offset.y, offset.z),
            (turn.x, turn.y, turn.z, turn.w));
    }

    /// <summary>The flight's answer to an attach: a part that lay free is replaced by the flight's own host of the part it became (the sim made it a part of the craft's list).</summary>
    private void ConfirmAttachedFree(string provisionalKey, string? vesselKey)
    {
        if (!_attachedFree.Remove(provisionalKey, out var host))
            return;
        if (vesselKey is not null)
            _world?.Runtime.Guard(() => host.Remove(_world));
    }
}
