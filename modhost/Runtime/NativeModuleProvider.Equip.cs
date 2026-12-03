// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2119 (slice 7): what a person holds. KIS equips an item by finding a bone of the kerbal's model under the part's transform (<c>KISAddonConfig.FindEquipBone</c>,
/// by the alias table of its settings: <c>**/bn_r_mid_a01</c> is the right palm) and putting the item's model there, kept in place every frame by a coroutine
/// (<c>AlignEquippedPart</c>). The stand-in kerbal has no model, so <see cref="EnsureKerbalRig"/> gives its part those bones at rest poses and a helmet transform;
/// the head, which has the figure the player sees, sends the bones' poses every frame (<see cref="SetBonePoses"/>) and draws what is equipped
/// (<see cref="EquippedObjects"/>). Generic: no KIS names beyond the bone names its settings file lists.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>
    /// The bones of the kerbal's figure that a mod's settings name, with a rest pose in the part's own model axes (+Y up, +Z facing, +X the person's right; the part
    /// origin is the person's centre, the feet 0.35 m below). The rest pose is where a bone stays until the head sends the figure's own, so an item is held at about
    /// the right place even in a run with no figure drawn. [H]
    /// </summary>
    internal static readonly (string Name, Vector3 Local)[] KerbalBones =
    {
        ("bn_r_mid_a01", new Vector3(0.30f, -0.02f, 0.18f)),
        ("bn_l_mid_a01", new Vector3(-0.30f, -0.02f, 0.18f)),
        ("bn_r_elbow_a01", new Vector3(0.26f, 0.08f, 0.02f)),
        ("bn_l_elbow_a01", new Vector3(-0.26f, 0.08f, 0.02f)),
        ("bn_jetpack01", new Vector3(0f, 0.10f, -0.22f)),
        ("bn_helmet01", new Vector3(0f, 0.52f, 0.02f)),
        ("bn_upperJaw01", new Vector3(0f, 0.42f, 0.08f)),
    };

    /// <summary>
    /// The alias table KIS finds a bone by (<c>KISAddonConfig.equipAliases</c>: <c>aliasRightPalm,**/bn_r_mid_a01</c>, one text per line of the <c>EquipAliases</c> node of its
    /// settings file). The loading screen's pass that fills it does not run here, so it is filled from the node once, when it is still empty.
    /// </summary>
    private static void LoadEquipAliases(Type inventoryType, Func<string, IReadOnlyList<Periapsis.Data.Config.ConfigPair>?>? settingsNode)
    {
        var field = inventoryType.Assembly.GetType("KIS.KISAddonConfig", throwOnError: false)?.GetField("equipAliases", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        if (field?.GetValue(null) is not List<string> { Count: 0 } aliases || settingsNode?.Invoke("EquipAliases") is not { } pairs)
            return;
        foreach (var pair in pairs)
            if (string.Equals(pair.Key, "alias", StringComparison.Ordinal))
                aliases.Add(pair.Value);
    }

    /// <summary>The name of the helmet transform the stock module reports: an object under the helmet bone with the pieces of the helmet as its children.</summary>
    internal const string HelmetTransformName = "helmetTransform";

    /// <summary>
    /// Gives a kerbal's stand-in part its bones (flat under the part's transform, at their rest poses) and its helmet transform (<c>KerbalEVA.helmetTransform</c>, with
    /// one child standing for the helmet's mesh: KIS hides the children when a helmet item is put on). Idempotent.
    /// </summary>
    internal static void EnsureKerbalRig(Part part)
    {
        var root = part.transform;
        foreach (var (name, local) in KerbalBones)
        {
            if (root.Find(name) != null)
                continue;
            var bone = new GameObject(name);
            bone.transform.SetParent(root, false);
            bone.transform.localPosition = local;
            bone.transform.localRotation = Quaternion.identity;
        }
        if (part.FindModuleImplementing<KerbalEVA>() is { } module && module.helmetTransform == null)
        {
            var helmet = new GameObject(HelmetTransformName);
            helmet.transform.SetParent(root.Find("bn_helmet01"), false);
            var mesh = new GameObject("helmetMesh");
            mesh.transform.SetParent(helmet.transform, false);
            module.helmetTransform = helmet.transform;
        }
    }

    /// <inheritdoc />
    public void SetBonePoses(IReadOnlyList<ExternalBonePose> bones)
    {
        if (_world is null || bones.Count == 0 || FlightGlobals.ActiveVessel is not { isEVA: true, rootPart: { } root } || root == null)
            return;
        ApplyBonePoses(root, bones);
    }

    /// <summary>Writes the poses to the bones of <paramref name="person"/>'s part, by name; a name the part has no bone of is skipped. Returns how many bones moved.</summary>
    internal static int ApplyBonePoses(Part person, IReadOnlyList<ExternalBonePose> bones)
    {
        var moved = 0;
        foreach (var pose in bones)
        {
            if (person.transform.Find(pose.Name) is not { } bone)
                continue;
            bone.localPosition = new Vector3((float)pose.Position.X, (float)pose.Position.Y, (float)pose.Position.Z);
            bone.localRotation = new Quaternion((float)pose.Rotation.X, (float)pose.Rotation.Y, (float)pose.Rotation.Z, (float)pose.Rotation.W);
            moved++;
        }
        return moved;
    }

    /// <summary>
    /// Plan 2119 (slice 7, harness): the world place of the person's stand-in bone <paramref name="boneName"/> in the sim's axes relative to the controlled vessel (the
    /// frame <see cref="ExternalWorldObject.Position"/> uses), with the local pose the head sent; null when there is no such bone. Reads only.
    /// </summary>
    public ((double X, double Y, double Z) World, (double X, double Y, double Z) Local, (double X, double Y, double Z, double W) PartTurn, (double X, double Y, double Z) PartAt)? KisFlightBone(string boneName)
    {
        if (FlightGlobals.ActiveVessel is not { isEVA: true, rootPart: { } root } || root == null || root.transform.Find(boneName) is not { } bone)
            return null;
        var p = bone.position;
        var l = bone.localPosition;
        var q = root.transform.rotation;
        var r = root.transform.position;
        return ((p.x, p.z, p.y), (l.x, l.y, l.z), (q.x, q.y, q.z, q.w), (r.x, r.z, r.y));
    }

    private System.Reflection.PropertyInfo? _equippedProperty;
    private System.Reflection.FieldInfo? _equippedObjectField;

    /// <summary>
    /// The items the controlled person holds, as objects the head draws as they are: for each item of the person's KIS inventories that is equipped, its part's model at
    /// the pose of the object KIS keeps on the bone. Empty when nothing is equipped.
    /// </summary>
    private IReadOnlyList<ExternalWorldObject> EquippedObjects()
    {
        if (FlightGlobals.ActiveVessel is not { isEVA: true, rootPart: { } root } || root == null)
            return Array.Empty<ExternalWorldObject>();
        List<ExternalWorldObject>? list = null;
        foreach (var inventory in root.FindModulesImplementing<PartModule>().Where(m => m.GetType().Name == "ModuleKISInventory"))
        {
            if (inventory.GetType().GetField("items", AnyMember)?.GetValue(inventory) is not System.Collections.IDictionary items)
                continue;
            foreach (System.Collections.DictionaryEntry entry in items)
            {
                var item = entry.Value;
                if (item is null)
                    continue;
                _equippedProperty ??= item.GetType().GetProperty("equipped", AnyMember);
                if (_equippedProperty?.GetValue(item) is not true)
                    continue;
                _equippedObjectField ??= item.GetType().GetField("equippedGameObj", AnyMember);
                if (_equippedObjectField?.GetValue(item) is not GameObject obj || obj == null)
                    continue;
                var name = KisItemName(item);
                var p = obj.transform.position;
                var q = obj.transform.rotation;
                (list ??= new()).Add(new ExternalWorldObject("kis-equip-" + entry.Key, name, (p.x, p.z, p.y), (q.x, q.y, q.z, q.w), (1f, 1f, 1f, 1f), Tinted: false));
            }
        }
        return list ?? (IReadOnlyList<ExternalWorldObject>)Array.Empty<ExternalWorldObject>();
    }

    /// <inheritdoc />
    public IReadOnlyList<ExternalWorldObject> WorldObjects()
    {
        var pointer = PointerObjects();
        var held = EquippedObjects();
        if (held.Count == 0)
            return pointer;
        if (pointer.Count == 0)
            return held;
        return pointer.Concat(held).ToList();
    }
}

public sealed partial class NativeModuleProvider
{
    /// <summary>
    /// Harness (plan 2136): for each equipped item of the controlled person, what KIS holds it by: its bone, the item's <c>equipDir</c> and <c>equipMode</c>, and the world rotation
    /// of the bone, of the held object and of the object's children, so a check can compare the held pose with bone times equipDir. Reads only.
    /// </summary>
    private static string Q(Quaternion q) => $"({q.x:F3},{q.y:F3},{q.z:F3},{q.w:F3})";

    private static string AngleToBoneDir(GameObject obj, object? module)
    {
        var name = module?.GetType().GetField("equipBoneName", AnyMember)?.GetValue(module) as string ?? "";
        var dir = module?.GetType().GetField("equipDir", AnyMember)?.GetValue(module) is Vector3 d ? d : Vector3.zero;
        var root = obj.transform.parent;
        var bone = root.Find("bn_r_mid_a01");
        if (bone == null) return "no bone";
        return $"{Quaternion.Angle(obj.transform.rotation, bone.rotation * Quaternion.Euler(dir)):F1} deg from bone*Euler(dir) (alias {name}); bone rot {Q(bone.rotation)}";
    }

    public IReadOnlyList<string> KisFlightEquippedPose()
    {
        var lines = new List<string>();
        if (FlightGlobals.ActiveVessel is not { isEVA: true, rootPart: { } root } || root == null)
            return lines;
        // What the person's pickup module allows (an equipped attach tool changes it: the tool's values replace the pickup's own while it is held).
        if (root.FindModulesImplementing<PartModule>().FirstOrDefault(m => m.GetType().Name == "ModuleKISPickup") is { } pickup)
            lines.Add("pickup: " + string.Join(", ", new[] { "allowPartAttach", "allowStaticAttach", "allowPartStack" }.Select(n => n + "=" + pickup.GetType().GetField(n, AnyMember)?.GetValue(pickup))));
        foreach (var inventory in root.FindModulesImplementing<PartModule>().Where(m => m.GetType().Name == "ModuleKISInventory"))
        {
            if (inventory.GetType().GetField("items", AnyMember)?.GetValue(inventory) is not System.Collections.IDictionary items)
                continue;
            foreach (System.Collections.DictionaryEntry entry in items)
            {
                var item = entry.Value;
                if (item is null || (item.GetType().GetProperty("equipped", AnyMember)?.GetValue(item) is not true && item.GetType().GetProperty("carried", AnyMember)?.GetValue(item) is not true))
                    continue;
                var held = item.GetType().GetProperty("equippedPart", AnyMember)?.GetValue(item) as Part;
                lines.Add($"{KisItemName(item)}: equipped {item.GetType().GetProperty("equipped", AnyMember)?.GetValue(item)} carried {item.GetType().GetProperty("carried", AnyMember)?.GetValue(item)} equippedGameObj {(item.GetType().GetField("equippedGameObj", AnyMember)?.GetValue(item) as GameObject != null ? "set" : "null")} equippedPart {(held == null ? "null" : held.name + " at " + held.transform.position + " parent " + held.transform.parent?.name + " renderers " + held.GetComponentsInChildren<Renderer>().Length)}");
                lines.Add("fields: " + string.Join(", ", item.GetType().GetFields(AnyMember).Where(x => !x.IsStatic).Select(x => { object? v = null; try { v = x.GetValue(item); } catch { } return x.Name + "=" + (v is UnityEngine.Object uo ? (uo == null ? "null" : uo.name) : v ?? "null"); })));
                var module = item.GetType().GetProperty("prefabModule", AnyMember)?.GetValue(item);
                object? F(string n) => module?.GetType().GetField(n, AnyMember)?.GetValue(module);
                var obj = item.GetType().GetField("equippedGameObj", AnyMember)?.GetValue(item) as GameObject;
                if (obj == null)
                    continue;
                var parent = obj.transform.parent;
                var q = obj.transform.rotation;
                var local = obj.transform.localRotation;
                var children = string.Join(", ", Enumerable.Range(0, obj.transform.childCount).Select(i => obj.transform.GetChild(i)).Select(c => $"{c.name} local euler {c.localEulerAngles} local pos {c.localPosition}"));
                lines.Add($"{KisItemName(item)}: mode {F("equipMode")} bone '{F("equipBoneName")}' pos {F("equipPos")} dir {F("equipDir")} scale {F("equipScale")}; parent '{parent?.name}' world rot {Q(parent == null ? Quaternion.identity : parent.rotation)}; bone-or-part*dir angle {AngleToBoneDir(obj, module)}; "
                    + $"object world rot {Q(q)} local rot {Q(local)} local pos {obj.transform.localPosition} scale {obj.transform.localScale}; children [{children}]");
            }
        }
        return lines;
    }

    /// <summary>Harness (plan 2136): calls KIS's own <c>Equip()</c> on the item in <paramref name="slot"/> of a flight inventory (what its Equip button and its slot key call). Returns what the item says after.</summary>
    public string KisFlightEquipSlot(string partId, int slot)
    {
        if (KisInventoryPart(partId) is not { } owner || KisInventoryOf(owner) is not { } inventory || KisItemsOf(inventory) is not { } items || !items.Contains(slot))
            return "no item";
        var item = items[slot]!;
        _world!.Runtime.Guard(() => item.GetType().GetMethod("Equip", AnyMember, null, Type.EmptyTypes, null)?.Invoke(item, null));
        return $"equipped {item.GetType().GetProperty("equipped", AnyMember)?.GetValue(item)} gameObj {(item.GetType().GetField("equippedGameObj", AnyMember)?.GetValue(item) as GameObject != null ? "set" : "null")}";
    }
}
