// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Config;
using Periapsis.Data.Parts;
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 2119 (slice 4): what a mod does to the world is carried into the flight as intents, not left in the stand-in. KIS makes a part out of an inventory item
/// (<c>ProtoPartSnapshot.Load</c>, answered here with a stand-in part of the item), puts it down with <c>PlaceVessel</c> (<c>Vessel.SetPosition</c>, then
/// <c>SetRotation</c>), moves a part that lies on the ground the same way, and takes a part into an inventory with <c>Part.Die</c>. Each becomes an
/// <see cref="ExternalWorldChange"/> the flight takes at the start of its next step and answers (<see cref="ConfirmWorldChange"/>): a dropped item is made a vessel of
/// the sim, and the stand-in part KIS made is removed (the flight's own host for the new vessel's part takes its place); a vessel that was moved is put there in
/// the sim and the next mirror sets the stand-in's transform to the sim's; a refused change leaves the sim as it was, which the mirror shows the stand-in. Generic (ADR-019).
/// </summary>
public sealed partial class NativeModuleProvider
{
    private Func<string, PartDefinition?>? _definitionOf;

    private readonly List<ExternalWorldChange> _worldChanges = new();
    private int _worldChangeSerial;

    /// <summary>A mod's helmet toggle, until the flight has answered it: the module it was made on and what it asked for.</summary>
    private readonly Dictionary<string, (KerbalEVA Module, bool On)> _helmetChanges = new(StringComparer.Ordinal);

    /// <summary>Sets the seam a mod's helmet toggle (<see cref="KerbalEVA.ToggleHelmetAndNeckRing"/>) is reported through.</summary>
    private void HookHelmet() => KerbalEVA.PeriapsisHelmetToggled = OnHelmetToggled;

    private void OnHelmetToggled(KerbalEVA module, bool on)
    {
        if (module.part == null || !_linkParts.TryGetValue(module.part, out var id))
        {
            // The model is put back by the next step's sync; say so, or the click reads as one that did nothing.
            Console.Error.WriteLine("[external-modules] a mod's helmet toggle on a part the flight has no vessel for was not carried out");
            return;
        }
        var key = NextChangeKey();
        module.PeriapsisHelmetPending = true;
        _helmetChanges[key] = (module, on);
        _worldChanges.Add(new ExternalHelmetChanged(key, id.Vessel, on));
    }

    /// <summary>A part the drop hook made, until the flight has answered for it: the host, the vessel KIS loaded it on (the source of the drop) and its change's key.</summary>
    private sealed class MadePart
    {
        public MadePart(NativePartHost host, Vessel source, string name)
        {
            Host = host;
            Source = source;
            Name = name;
        }

        public NativePartHost Host { get; }

        public Vessel Source { get; }

        public string Name { get; }

        public string? Key { get; set; }
    }

    private readonly List<MadePart> _madeParts = new();

    /// <inheritdoc />
    public void SupplyPartDefinitions(Func<string, PartDefinition?> definitionOf)
    {
        _definitionOf = definitionOf;
        Vessel.PeriapsisPlaced = OnVesselPlaced;
        Part.PeriapsisDied = OnPartDied;
        HookAttach();
    }

    private static bool KisLoaded() => NativeModLoadContext.LiveAssembly("KIS") is not null;

    /// <summary>
    /// Keeps the drop hook of <c>ProtoPartSnapshot.Load</c> in place while KIS is loaded: the harness's direct drops arm their own and clear it, so this puts it back at
    /// the start of the next step. With no hook the engine would answer a part load with nothing.
    /// </summary>
    private void EnsureDropHook()
    {
        // A hook left by another provider (an earlier flight's, in a process that runs more than one) would make the parts of this flight in that provider's world.
        if (_definitionOf is null || (ProtoPartSnapshot.LoadHook is { } current && (current.Target is not NativeModuleProvider other || ReferenceEquals(other, this))) || !KisLoaded())
            return;
        ProtoPartSnapshot.LoadHook = LoadDroppedPart;
    }

    private Part LoadDroppedPart(ProtoPartSnapshot snapshot, Vessel vessel)
    {
        var name = snapshot.partName ?? "";
        var definition = _definitionOf?.Invoke(name) ?? throw new InvalidOperationException("no part definition for " + name + " (the drop is refused)");
        var host = MakeDroppedHost(definition, vessel, snapshot.flightID);
        LinkMadePart(snapshot, vessel, host.Part);
        _madeParts.Add(new MadePart(host, vessel, name));
        return host.Part;
    }

    /// <summary>
    /// A vessel was put somewhere (KIS's <c>PlaceVessel</c>: position, then turn). A lone vessel KIS made from a part the drop hook made is a part put down: a
    /// <see cref="ExternalPartDropped"/>. Another vessel of the flight (not the controlled one) is moved: an <see cref="ExternalVesselPlaced"/> (a later placing of the same
    /// vessel before the flight took the first replaces it).
    /// </summary>
    private void OnVesselPlaced(Vessel vessel)
    {
        if (_world is null || vessel == null)
            return;
        var made = _madeParts.FirstOrDefault(m => m.Host.Part != null && (ReferenceEquals(m.Host.Part.vessel, vessel) || m.Host.Part.gameObject == vessel.gameObject));
        if (made is not null)
        {
            if (made.Key is null)
                EmitDropped(made, vessel);
            return;
        }
        if (ReferenceEquals(vessel, FlightGlobals.ActiveVessel) || _world.KeyOf(vessel) is not { } key)
            return;
        _worldChanges.RemoveAll(c => c is ExternalVesselPlaced p && p.VesselKey == key);
        var p3 = vessel.transform.position;
        var q = vessel.transform.rotation;
        var change = new ExternalVesselPlaced(NextChangeKey(), key, (p3.x, p3.y, p3.z), (q.x, q.y, q.z, q.w));
        _worldChanges.Add(change);
        _placedVessels[change.Key] = vessel;
    }

    /// <summary>
    /// The vessel each placing was made for, by its change's key: a part KIS took off a craft (a decoupling, plan 2118) is a vessel under a provisional key until the flight
    /// splits its own and names it, which is before it takes this placing; the key the flight knows is read when the change is taken.
    /// </summary>
    private readonly Dictionary<string, Vessel> _placedVessels = new();

    private string NextChangeKey() => "#world-change-" + (++_worldChangeSerial).ToString(System.Globalization.CultureInfo.InvariantCulture);

    private void EmitDropped(MadePart made, Vessel lone)
    {
        var sourceKey = _world!.KeyOf(made.Source);
        var sourcePart = sourceKey is null ? null
            : _parts.FirstOrDefault(p => p.VesselKey == sourceKey && p.Host.Part == made.Source.rootPart) ?? _parts.FirstOrDefault(p => p.VesselKey == sourceKey);
        if (sourceKey is null || sourcePart is null)
        {
            Console.Error.WriteLine("[external-modules] a part dropped from a vessel the flight does not hold (" + made.Name + ") stays in the stand-in only");
            return;
        }
        var partTransform = sourcePart.Host.Part.transform;
        var offset = Quaternion.Inverse(made.Source.transform.rotation) * (lone.transform.position - partTransform.position);
        var turn = Quaternion.Inverse(partTransform.rotation) * lone.transform.rotation;
        made.Key = NextChangeKey();
        _worldChanges.Add(new ExternalPartDropped(made.Key, made.Name, sourceKey, sourcePart.PartId, (offset.x, offset.y, offset.z), (turn.x, turn.y, turn.z, turn.w)));
    }

    /// <summary>
    /// KIS's attach of an item to the ground (a base, an anchor): KIS makes the part where its pointer stood, never places the vessel again (the drop path's
    /// <c>PlaceVessel</c>), marks the vessel landed and adds a joint to the world to the part. Nothing told the flight, so the part stayed in the stand-in alone and
    /// the item that left the inventory was lost. A made part whose vessel is landed with a joint on it, and that the flight has not answered for, is a part put
    /// down: the same <see cref="ExternalPartDropped"/> as a drop, at the place KIS made it (the flight rests it on the surface under it).
    /// </summary>
    private readonly HashSet<MadePart> _staticTried = new();

    private void RaiseStaticAttached()
    {
        if (_world is null || _madeParts.Count == 0)
            return;
        foreach (var made in _madeParts.ToList())
        {
            if (made.Key is not null || made.Host.Part is not { } part || part == null || part.vessel is not { } vessel || vessel == null || !vessel.Landed)
                continue;
            if (part.GetComponentsInChildren<Joint>(true).Length == 0 || !_staticTried.Add(made))
                continue;
            EmitDropped(made, vessel);
        }
    }

    /// <summary>A part was destroyed: a part the flight holds that was the whole of its vessel (an item on the ground KIS took into an inventory) is a part consumed.</summary>
    private void OnPartDied(Part part)
    {
        if (_world is null || part == null)
            return;
        var made = _madeParts.FirstOrDefault(m => ReferenceEquals(m.Host.Part, part));
        if (made is not null)
        {
            // A part that never reached the flight (KIS took it back at once): its pending change goes with it.
            _madeParts.Remove(made);
            if (made.Key is not null)
                _worldChanges.RemoveAll(c => c.Key == made.Key);
            return;
        }
        if (!_linkParts.TryGetValue(part, out var id) || part.vessel is not { } vessel || ReferenceEquals(vessel, FlightGlobals.ActiveVessel) || vessel.parts.Count != 1)
            return;
        _worldChanges.Add(new ExternalPartConsumed(NextChangeKey(), id.Vessel, id.PartId));
    }

    /// <summary>
    /// A new flight session starts on this provider: the parts the previous session made, and what mods did to its world, are released. A flight that is left (a
    /// quickload, a revert, the space centre) never disposes its parts one by one, so they stayed in the stand-in world beside the new flight's: a person's KIS
    /// inventory existed twice (the old flight's module and the new one's, both reading the backpack key, so one press opened two windows with different contents).
    /// </summary>
    public void BeginFlightSession()
    {
        if (_world is null || _parts.Count == 0 && _madeParts.Count == 0 && _kisDroppedHosts.Count == 0)
            return;
        using var installScope = new InstallFolderScope(_installRoot);
        foreach (var part in _parts.ToList())
            _world.Runtime.Guard(part.Dispose);
        foreach (var made in _madeParts.ToList())
            if (made.Host.Part != null)
                _world.Runtime.Guard(() => made.Host.Remove(_world));
        foreach (var host in _kisDroppedHosts.ToList())
            if (host.Part != null)
                _world.Runtime.Guard(() => host.Remove(_world));
        _parts.Clear();
        _partsVersion++;
        _madeParts.Clear();
        _staticTried.Clear();
        _madeStates.Clear();
        _kisDroppedHosts.Clear();
        _kisDroppedParts.Clear();
        _placedVessels.Clear();
        _helmetChanges.Clear();
        _worldChanges.Clear();
    }

    /// <inheritdoc />
    public IReadOnlyList<ExternalWorldChange> TakeWorldChanges()
    {
        RaiseStaticAttached();
        if (_worldChanges.Count == 0)
            return Array.Empty<ExternalWorldChange>();
        var taken = _worldChanges.Select(c => c is ExternalVesselPlaced p && _placedVessels.Remove(p.Key, out var vessel) && _world?.KeyOf(vessel) is { } current && current != p.VesselKey
            ? p with { VesselKey = current } : c).ToList();
        _worldChanges.Clear();
        return taken;
    }

    /// <inheritdoc />
    public void ConfirmWorldChange(string provisionalKey, string? vesselKey, string? refusal)
    {
        if (_helmetChanges.Remove(provisionalKey, out var helmet))
        {
            // A refused toggle puts the helmet's model back as it was (the person's helmet stays as the sim has it).
            helmet.Module.PeriapsisHelmetPending = false;
            if (refusal is not null && helmet.Module.part != null)
                _world?.Runtime.Guard(() => helmet.Module.PeriapsisSetHelmet(!helmet.On, !helmet.On));
            return;
        }
        // The stand-in part KIS made for a drop goes either way: on success the flight's own host for the new vessel's part is the part now, on a refusal there is
        // nothing to show (a refused drop puts the item back in no inventory: the part is lost, as the log line of the flight says).
        ConfirmAttachedFree(provisionalKey, vesselKey);
        var made = _madeParts.FirstOrDefault(m => m.Key == provisionalKey);
        if (made is null)
            return;
        _madeParts.Remove(made);
        if (refusal is null && vesselKey is not null)
            KeepStaticAttachedState(made.Host, vesselKey);
        _world?.Runtime.Guard(() => made.Host.Remove(_world));
    }

    /// <summary>The saved module state of a part KIS held to the ground, by the key of the vessel the flight made for it, until the flight makes its own host for it.</summary>
    private readonly Dictionary<string, string> _madeStates = new(StringComparer.Ordinal);

    /// <summary>
    /// A stand-in part KIS attached to the ground (its <c>ModuleKISItem.staticAttached</c>) is replaced by the flight's own host of the part the sim made; the new host has fresh
    /// modules, and KIS's grab and detach read that flag from the module of the part it points at. Keeps the stand-in's saved state for the vessel, so its host starts from it.
    /// </summary>
    private void KeepStaticAttachedState(NativePartHost host, string vesselKey)
    {
        if (_world is null || host.Part == null)
            return;
        var isStatic = host.Part.Modules.Cast<PartModule>().Any(m => m != null && m.GetType().Name == "ModuleKISItem"
            && (m.GetType().GetField("staticAttached", AnyInstance)?.GetValue(m) ?? m.GetType().GetProperty("staticAttached", AnyInstance)?.GetValue(m)) is true);
        if (!isStatic)
            return;
        _world.Runtime.Guard(() =>
        {
            var file = new ConfigFile();
            foreach (var n in host.Save())
                file.Add(NodeConvert.ToData(n));
            _madeStates[vesselKey] = ConfigWriter.WriteToString(file);
        });
    }

    private string? TakeMadeState(string vesselKey) => _madeStates.Remove(vesselKey, out var text) ? text : null;

    /// <inheritdoc />
    public double CarriedMassKg(string vesselKey)
    {
        if (_world is null)
            return 0.0;
        var tonnes = 0.0;
        foreach (var part in _parts)
            if (part.VesselKey == vesselKey && part.Host.Part != null && KisInventoryOf(part) is not null)
                _world.Runtime.Guard(() => tonnes += part.Host.Part.GetModuleMass(0f));
        return Periapsis.Sim.Units.MassUnits.TonnesToKg(tonnes);
    }

    /// <summary>Plan 2119 (slice 8): the vessels whose person has a KIS inventory on their stand-in part, as of the last step.</summary>
    private HashSet<string> _personKitLive = new(StringComparer.Ordinal);

    /// <inheritdoc />
    public bool PersonInventoryLive(string vesselKey) => _personKitLive.Contains(vesselKey);

    /// <inheritdoc />
    public bool GivePersonItem(string vesselKey, string partName)
    {
        if (_world is null || PartLoader.getPartInfoByName(partName)?.partPrefab is not { } prefab)
            return false;
        var owner = _parts.FirstOrDefault(p => p.VesselKey == vesselKey && p.Host.Part != null && p.Host.Part.name == KerbalPartName && KisInventoryOf(p) is not null);
        if (owner is null || KisInventoryOf(owner) is not { } inventory || KisItemsOf(inventory) is not { } items)
            return false;
        var went = false;
        _world.Runtime.Guard(() => went = AddToKisInventory(inventory, items, prefab));
        return went;
    }

    /// <summary>
    /// Plan 2119 (slice 8): one item made from <paramref name="prefab"/> in the first free slot of KIS inventory <paramref name="inventory"/>, when KIS's own volume rule
    /// takes it (<see cref="KisVolumeAllows"/>); an item that still takes the contents over the cap is taken out again. True when it stayed.
    /// </summary>
    internal static bool AddToKisInventory(PartModule inventory, System.Collections.IDictionary items, Part prefab)
    {
        if (!KisVolumeAllows(inventory, prefab))
            return false;
        var type = inventory.GetType();
        var add = type.GetMethod("AddItem", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance, null, new[] { typeof(Part), typeof(int), typeof(int) }, null);
        if (add is null || add.Invoke(inventory, new object[] { prefab, 1, -1 }) is not { } item)
            return false; // no AddItem, or no free slot
        type.GetMethod("RefreshContents", AnyInstance)?.Invoke(inventory, null);
        var total = type.GetProperty("totalContentsVolume", AnyInstance)?.GetValue(inventory) is double d ? d : 0.0;
        var max = type.GetField("maxVolume", AnyInstance)?.GetValue(inventory) is float f ? f : double.MaxValue;
        if (total <= max + 1e-6)
            return true;
        object? slotKey = null;
        foreach (System.Collections.DictionaryEntry e in items)
            if (ReferenceEquals(e.Value, item))
                slotKey = e.Key;
        if (slotKey is not null)
            items.Remove(slotKey);
        type.GetMethod("RefreshContents", AnyInstance)?.Invoke(inventory, null);
        return false;
    }

    /// <summary>
    /// Plan 2137: KIS's own volume rule for an item made from <paramref name="prefab"/>, asked of the module as its drop path asks it:
    /// <c>ModuleKISInventory.VolumeAvailableFor(Part)</c>, which KIS declares non-public. A public-only lookup found nothing, so every host path that added an
    /// item skipped the check and a 2,637 L drill went into a 650 L container. A module without the rule refuses (fails closed). True when KIS takes the item.
    /// </summary>
    internal static bool KisVolumeAllows(PartModule inventory, Part prefab)
    {
        var rule = inventory.GetType().GetMethod("VolumeAvailableFor",
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance, null, new[] { typeof(Part) }, null);
        return rule?.Invoke(inventory, new object[] { prefab }) is true;
    }

    /// <summary>Plan 2119 (slice 4): the size of a person as a rays and reach tests meet them: a capsule on the person's part, on the original's EVA layer [H: the shape].</summary>
    internal static void GiveKerbalCollider(Part part)
    {
        var go = part.gameObject;
        if (go.GetComponent<Collider>() != null)
            return;
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.center = Vector3.zero;
        capsule.radius = 0.3f;
        capsule.height = 0.9f;
        capsule.direction = 1;
        go.layer = KerbalLayer;
    }

    /// <summary>The layer of a person's collider (the original's EVA layer 17 [P]).</summary>
    internal const int KerbalLayer = 17;
}
