// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Globalization;
using System.Reflection;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1647, for checks (tests and the head's harness): what a flight's mods hold, read from the mods' own objects through reflection on their public
/// and private members by name, and the two player actions the round trip needs (start a scanner, switch a part's subtype). A member that is not there
/// reads as empty; nothing here changes how a mod runs.
/// </summary>
public static class ModStateProbe
{
    /// <summary>
    /// What is compared across a save and a resume: the scanning mod's coverage (percent, sensor bits 1) and whether its scanner scans, the part
    /// switcher's current subtype, the heat sink's saved values, every heat loop of the vessel (id, nominal temperature, members, temperature), and
    /// whether the battery mod's vessel data is built.
    /// </summary>
    public sealed record State(double Coverage, bool Scanning, string Subtype, string SinkSaved, IReadOnlyList<Loop> Loops, bool DbsReady);

    /// <summary>One heat loop: its id, nominal temperature (K), member count and current temperature (K).</summary>
    public sealed record Loop(int Id, double Nominal, int Members, double Temperature);

    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.FlattenHierarchy;

    /// <summary>
    /// The first module of class <paramref name="module"/> on a part whose name starts with <paramref name="partPrefix"/>, on any stand-in vessel of the
    /// provider's world (a part sits on its own vessel, not always the active one: plan 1795); null when none.
    /// </summary>
    public static PartModule? Module(NativeModuleProvider p, string partPrefix, string module) =>
        p.World?.Vessels.SelectMany(v => v.parts).Where(x => x != null && (x.partInfo?.name ?? x.name).StartsWith(partPrefix, StringComparison.Ordinal))
            .SelectMany(x => x.Modules.Cast<PartModule>()).FirstOrDefault(m => m != null && m.GetType().Name == module);

    /// <summary>The stand-in vessel that holds the first part whose name starts with <paramref name="partPrefix"/> (plan 1795: not always the active one); null when none.</summary>
    public static Vessel? VesselWith(NativeModuleProvider p, string partPrefix) =>
        p.World?.Vessels.FirstOrDefault(v => v.parts.Any(x => x != null && (x.partInfo?.name ?? x.name).StartsWith(partPrefix, StringComparison.Ordinal)));

    /// <summary>Starts the scanner on the part (its own start method, as its part-window button does); false when there is none.</summary>
    public static bool StartScan(NativeModuleProvider p, string partPrefix)
    {
        if (Module(p, partPrefix, "SCANsat") is not { } scanner || scanner.GetType().GetMethod("startScan", Any) is not { } start)
            return false;
        return p.World!.Runtime.Guard(() => start.Invoke(scanner, null));
    }

    /// <summary>Switches the part's subtype (the switcher's own method); false when there is none.</summary>
    public static bool SwitchSubtype(NativeModuleProvider p, string partPrefix, string subtype)
    {
        if (Module(p, partPrefix, "ModuleB9PartSwitch") is not { } b9 || b9.GetType().GetMethod("SwitchSubtype", new[] { typeof(string) }) is not { } sw)
            return false;
        return p.World!.Runtime.Guard(() => sw.Invoke(b9, new object[] { subtype }));
    }

    /// <summary>Reads <see cref="State"/> from the flight vessel's parts named by the prefixes.</summary>
    public static State Read(NativeModuleProvider p, string scannerPrefix, string switchPrefix, string sinkPrefix)
    {
        var v = VesselWith(p, scannerPrefix) ?? p.World!.Vessel;
        var scanner = Module(p, scannerPrefix, "SCANsat");
        var b9 = Module(p, switchPrefix, "ModuleB9PartSwitch");
        var sink = Module(p, sinkPrefix, "ModuleSystemHeatSink");
        var sinkSaved = "";
        if (sink is not null)
        {
            var node = new ConfigNode("MODULE");
            p.World!.Runtime.Guard(() => sink.Save(node));
            sinkSaved = string.Join(";", node.values.Cast<ConfigNode.Value>().Where(x => x.name is "loopID" or "storedHeat" or "storageTemperature" or "enabled").Select(x => x.name + "=" + x.value));
        }
        var dbs = NativeWorld.VesselModuleOf(v, "VesselDataManager");
        return new State(Coverage(v.mainBody, 1), scanner is not null && Get(scanner, "scanning") is true,
            b9?.GetType().GetProperty("CurrentSubtypeName")?.GetValue(b9) as string ?? "",
            sinkSaved, Loops(v), dbs is not null && dbs.GetType().GetProperty("Ready")?.GetValue(dbs) is true);
    }

    /// <summary>
    /// Plan 1753, for checks: each part of the editor ship with the class names of its modules (stand-in parts, DLL modules included), as
    /// <c>part: Module, Module</c>. Empty before the layer has built the editor's craft.
    /// </summary>
    public static IReadOnlyList<string> EditorShipModules()
    {
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return Array.Empty<string>();
        return parts.Where(p => p != null).Select(p => (p.partInfo?.name ?? p.name) + ": " + string.Join(", ", p.Modules.Cast<PartModule>()
            .Where(m => m != null).Select(m => m.GetType().FullName))).ToArray();
    }

    /// <summary>
    /// Plan 1821, for checks: the assembly (name, module version id, file) each editor-ship <c>TweakScale.TweakScale</c> module's type comes from, and
    /// the loaded copies of the TweakScale and companion assemblies, so two copies of one DLL (a type identity miss) show as two lines.
    /// </summary>
    public static IReadOnlyList<string> EditorTweakScaleCopies(IEnumerable<Assembly> loaded)
    {
        var lines = new List<string>();
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is not null)
            foreach (var p in parts.Where(p => p != null))
            {
                foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().FullName == "TweakScale.TweakScale"))
                    lines.Add("module " + (p.partInfo?.name ?? p.name) + ": " + Describe(m.GetType().Assembly));
                // Plan 1821: a companion module's OwnerPart must be the part whose list holds the TweakScale module.
                foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().Name.StartsWith("TweakScalerFS", StringComparison.Ordinal)))
                {
                    var owner = m.part;
                    lines.Add("companion " + m.GetType().Name + " on " + (p.partInfo?.name ?? p.name) + ": owner is this part " + ReferenceEquals(owner, p)
                        + ", owner has TweakScale " + (owner?.Modules.Cast<PartModule>().Any(x => x != null && x.GetType().FullName == "TweakScale.TweakScale") ?? false)
                        + ", owner modules " + string.Join("|", (owner?.Modules.Cast<PartModule>() ?? Enumerable.Empty<PartModule>()).Where(x => x != null).Select(x => x.GetType().Name))
                        + ", generic GetModule<TweakScale> " + GenericLookupOf(owner, "TweakScale.TweakScale"));
                }
            }
        foreach (var a in loaded)
            if (a.GetName().Name is { } n && (n.StartsWith("Scale", StringComparison.Ordinal) || n.StartsWith("KSPe", StringComparison.Ordinal)
                || n.StartsWith("TweakScale", StringComparison.Ordinal)))
                lines.Add("loaded: " + Describe(a));
        return lines;
    }

    private static string Describe(Assembly a) => a.GetName().Name + " mvid " + a.ManifestModule.ModuleVersionId + " " + a.Location;

    /// <summary>
    /// Plan 1821 (round 2), for checks: each editor-ship TweakScale module's <c>tweakScale</c> field, its editor control's type and how many callbacks
    /// its <c>onFieldChanged</c> holds (TweakScale binds its rescale there in OnStart; the editor's set runs it).
    /// </summary>
    public static IReadOnlyList<string> EditorTweakScaleSliderCallbacks()
    {
        var lines = new List<string>();
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return lines;
        foreach (var p in parts.Where(p => p != null))
            foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().FullName == "TweakScale.TweakScale"))
            {
                var field = m.Fields["tweakScale"];
                var control = field?.uiControlEditor;
                var callback = control?.GetType().GetField("onFieldChanged")?.GetValue(control) as Delegate;
                lines.Add((p.partInfo?.name ?? p.name) + ": tweakScale field " + (field is null ? "missing" : "present")
                    + ", editor control " + (control?.GetType().Name ?? "none") + ", onFieldChanged subscribers " + (callback?.GetInvocationList().Length ?? 0));
            }
        return lines;
    }

    /// <summary>
    /// Plan 2055, for checks: each editor-ship TweakScale module's scale control (the field <paramref name="fieldName"/>): the steps the control offers
    /// (<c>intervals</c>, the scale factors a mod's tech query filters) and its slide increments, or the control's type when it has no steps.
    /// </summary>
    public static IReadOnlyList<string> EditorTweakScaleIntervals(string fieldName)
    {
        var lines = new List<string>();
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return lines;
        foreach (var p in parts.Where(p => p != null))
            foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().FullName == "TweakScale.TweakScale"))
            {
                var control = m.Fields[fieldName]?.uiControlEditor;
                lines.Add((p.partInfo?.name ?? p.name) + ": " + (control is UI_ScaleEdit scale
                    ? "intervals " + string.Join(",", scale.intervals.Select(v => v.ToString("G", CultureInfo.InvariantCulture)))
                        + " slide " + string.Join(",", scale.incrementSlide.Select(v => v.ToString("G", CultureInfo.InvariantCulture)))
                    : "control " + (control?.GetType().Name ?? "none")));
            }
        return lines;
    }

    /// <summary>
    /// Plan 1821, for checks: the <c>TweakScale.TweakScale</c> type a companion integrator's own fields hold (as the integrator's assembly binds it), with
    /// its module version id, found in the given assemblies' nested <c>Implementation</c> classes. Equal ids as the module's own type mean one copy.
    /// </summary>
    public static IReadOnlyList<string> IntegratorTweakScaleTypes(IEnumerable<Assembly> assemblies)
    {
        var lines = new List<string>();
        foreach (var asm in assemblies)
        {
            Type[] types;
            try { types = asm.GetTypes(); }
            catch (ReflectionTypeLoadException e) { types = e.Types.Where(t => t is not null).ToArray()!; }
            foreach (var t in types.Where(t => t.Name == "Implementation"))
                foreach (var f in t.GetFields(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)
                    .Where(f => f.FieldType.FullName == "TweakScale.TweakScale"))
                    lines.Add(asm.GetName().Name + " " + t.FullName + "." + f.Name + ": " + Describe(f.FieldType.Assembly) + " same as module type: "
                        + (f.FieldType.Assembly.ManifestModule.ModuleVersionId == EditorModuleAssemblyMvid()));
        }
        return lines;
    }

    /// <summary>Plan 1821: what <c>part.Modules.GetModule&lt;T&gt;()</c> answers for the module type named <paramref name="typeName"/> (by reflection).</summary>
    private static string GenericLookupOf(Part? owner, string typeName)
    {
        if (owner is null)
            return "no owner";
        var list = owner.Modules;
        var t = list.Cast<PartModule>().Where(m => m != null && m.GetType().FullName == typeName).Select(m => m.GetType()).FirstOrDefault();
        if (t is null)
            return "no such module";
        var method = list.GetType().GetMethods().FirstOrDefault(m => m.Name == "GetModule" && m.IsGenericMethodDefinition && m.GetParameters().Length == 0);
        if (method is null)
            return "no generic GetModule";
        var found = method.MakeGenericMethod(t).Invoke(list, null);
        return found is null ? "null" : "found " + found.GetType().FullName;
    }

    private static Guid EditorModuleAssemblyMvid()
    {
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return Guid.Empty;
        foreach (var p in parts.Where(p => p != null))
            foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().FullName == "TweakScale.TweakScale"))
                return m.GetType().Assembly.ManifestModule.ModuleVersionId;
        return Guid.Empty;
    }

    /// <summary>
    /// Plan 1822, for checks: each editor-ship part's game object name, its instance id and its modules, each with the part it says it sits on (its
    /// <c>part</c>). A module listed on another part, or a part whose list lacks <c>TweakScale</c>, shows here.
    /// </summary>
    public static IReadOnlyList<string> EditorShipOwners()
    {
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return Array.Empty<string>();
        var lines = new List<string>();
        foreach (var p in parts.Where(p => p != null))
        {
            var modules = p.Modules.Cast<PartModule>().Where(m => m != null).ToList();
            lines.Add(p.name + " instance " + p.GetInstanceID().ToString(CultureInfo.InvariantCulture) + ": modules " + modules.Count
                + ", TweakScale listed " + modules.Any(m => m.GetType().Name == "TweakScale").ToString(CultureInfo.InvariantCulture));
            foreach (var m in modules)
                lines.Add("  " + m.GetType().FullName + " on part " + (ReferenceEquals(m.part, p) ? "this" : "other") + " (" + (m.part?.name ?? "null") + ")");
        }
        return lines;
    }

    /// <summary>
    /// Plan 1826, for checks: each editor-ship part's TweakScale module and its prefab's, with the state a scale change reads: the scaler's class (null
    /// when none), <c>ScaleType</c>, the flags <c>is_duplicate</c>, <c>active</c>, <c>available</c>, <c>enabled</c>, <c>IsScaled</c>, the scale fields, and
    /// what the prefab's <c>GetModule&lt;TweakScale&gt;(0)</c> (the index-0 read <c>IsPartMatchesPrefab</c> makes) returns.
    /// </summary>
    public static IReadOnlyList<string> EditorTweakScaleState()
    {
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return Array.Empty<string>();
        var lines = new List<string>();
        foreach (var p in parts.Where(p => p != null))
        {
            var prefab = p.partInfo?.partPrefab;
            var prefabModules = prefab is null ? new List<PartModule>() : prefab.Modules.Cast<PartModule>().Where(m => m != null).ToList();
            var first = prefabModules.Count == 0 ? "none" : prefabModules[0].GetType().Name;
            lines.Add(p.name + ": prefab modules " + prefabModules.Count + ", index 0 is " + first + ", prefab TweakScale index "
                + prefabModules.FindIndex(m => m.GetType().Name == "TweakScale").ToString(CultureInfo.InvariantCulture));
            foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().Name == "TweakScale"))
                lines.Add("  instance: " + ScaleStateText(m));
            foreach (var m in prefabModules.Where(m => m.GetType().Name == "TweakScale"))
                lines.Add("  prefab: " + ScaleStateText(m));
        }
        return lines;
    }

    private static string ScaleStateText(object m)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var scaler = m.GetType().GetField("scaler", all)?.GetValue(m);
        return "scaler=" + (scaler?.GetType().FullName ?? "null") + ", ScaleType=" + MemberText(m, "ScaleType") + ", is_duplicate=" + MemberText(m, "is_duplicate")
            + ", active=" + MemberText(m, "active") + ", available=" + MemberText(m, "available") + ", enabled=" + MemberText(m, "enabled")
            + ", IsScaled=" + MemberText(m, "IsScaled") + ", isFreeScale=" + MemberText(m, "isFreeScale") + ", tweakScale=" + MemberText(m, "tweakScale")
            + ", currentScale=" + MemberText(m, "currentScale") + ", defaultScale=" + MemberText(m, "defaultScale");
    }

    /// <summary>
    /// Plan 1757, for checks: each editor-ship part's stand-in <c>mass</c> and <c>rescaleFactor</c>, then the named members of its modules of class
    /// <paramref name="moduleClass"/> (fields or properties, any access; <c>?</c> when the class has no such member). Empty before the editor's craft exists.
    /// </summary>
    public static IReadOnlyList<string> EditorShipPartValues(string moduleClass, params string[] members)
    {
        var parts = EditorLogic.fetch?.ship?.parts;
        if (parts is null)
            return Array.Empty<string>();
        var lines = new List<string>();
        foreach (var p in parts.Where(p => p != null))
        {
            var name = p.partInfo?.name ?? p.name;
            lines.Add(name + ": mass=" + MemberText(p, "mass") + " rescaleFactor=" + MemberText(p, "rescaleFactor"));
            foreach (var m in p.Modules.Cast<PartModule>().Where(m => m != null && m.GetType().Name == moduleClass))
                lines.Add(name + " " + moduleClass + ": " + string.Join(", ", members.Select(n => n + "=" + MemberText(m, n))));
        }
        return lines;
    }

    private static string MemberText(object target, string member)
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var type = target.GetType();
        if (type.GetField(member, all) is { } field)
            return Convert.ToString(field.GetValue(target), CultureInfo.InvariantCulture) ?? "null";
        var prop = type.GetProperty(member, all);
        if (prop is not null && prop.GetIndexParameters().Length == 0)
            return Convert.ToString(prop.GetValue(target), CultureInfo.InvariantCulture) ?? "null";
        return "?";
    }

    /// <summary>The scanning mod's coverage of <paramref name="body"/> for sensor bits <paramref name="type"/> (0 to 100) through its public <c>SCANUtil.GetCoverage</c>; 0 without the mod.</summary>
    public static double Coverage(CelestialBody? body, int type)
    {
        var scansat = System.Runtime.Loader.AssemblyLoadContext.All.SelectMany(c => c.Assemblies).LastOrDefault(a => a.GetName().Name == "SCANsat");
        if (body is null || scansat?.GetType("SCANsat.SCANUtil")?.GetMethod("GetCoverage", new[] { typeof(int), typeof(CelestialBody) }) is not { } m)
            return 0;
        return m.Invoke(null, new object[] { type, body }) is double d ? d : 0;
    }

    /// <summary>
    /// The vessel's heat loops, from the heat mod's vessel module: its collection of loops (the first member whose elements carry an <c>ID</c>), each
    /// loop's <c>ID</c>, <c>NominalTemperature</c>, member list count and <c>Temperature</c>, in id order [P: the member names are the mod's, read by
    /// name; a loop whose names differ reads as 0].
    /// </summary>
    public static IReadOnlyList<Loop> Loops(Vessel v)
    {
        var vm = NativeWorld.VesselModuleOf(v, "SystemHeatVessel");
        if (vm is null)
            return Array.Empty<Loop>();
        // The vessel module keeps its loops in its simulator object [C: its fields are simulator, vesselLoaded, dataReady, vessel].
        return LoopsIn(Get(vm, "simulator") ?? vm);
    }

    private static IReadOnlyList<Loop> LoopsIn(object holder)
    {
        foreach (var member in holder.GetType().GetFields(Any).Cast<MemberInfo>().Concat(holder.GetType().GetProperties(Any).Where(x => x.GetIndexParameters().Length == 0)))
        {
            object? value;
            try
            {
                value = member is FieldInfo f ? f.GetValue(member.IsStatic() ? null : holder) : ((PropertyInfo)member).GetValue(holder);
            }
            catch (TargetInvocationException)
            {
                continue;
            }
            var items = value switch
            {
                IDictionary d => d.Values.Cast<object>().ToList(),
                IEnumerable e when value is not string => e.Cast<object>().ToList(),
                _ => null,
            };
            if (items is not { Count: > 0 } || items[0] is null || Get(items[0], "ID") is null)
                continue;
            return items.Select(l => new Loop(Convert.ToInt32(Get(l, "ID") ?? 0, CultureInfo.InvariantCulture), Num(Get(l, "NominalTemperature")),
                    Get(l, "LoopModules") is ICollection c ? c.Count : 0, Num(Get(l, "Temperature"))))
                .OrderBy(l => l.Id).ToList();
        }
        return Array.Empty<Loop>();
    }

    /// <summary>The names of the heat mod's simulator members (for a check that finds no loop).</summary>
    public static string HeatModuleMembers(Vessel v)
    {
        var vm = NativeWorld.VesselModuleOf(v, "SystemHeatVessel");
        var sim = vm is null ? null : Get(vm, "simulator");
        if (vm is not null && sim is null)
            return $"no simulator (enabled {vm.enabled}, activation {vm.GetActivation()}, should {vm.ShouldBeActive()}, vessel loaded {v.loaded}); " + string.Join(",", vm.GetType().GetFields(Any).Select(f => f.Name + "=" + (f.FieldType.IsPrimitive ? f.GetValue(f.IsStatic ? null : vm) : f.GetValue(f.IsStatic ? null : vm) is null ? "null" : "set")));
        return sim is null ? "(none)" : sim.GetType().Name + ": " + string.Join(",", sim.GetType().GetFields(Any).Select(f => f.Name + ":" + f.FieldType.Name));
    }

    /// <summary>Plan 1883: how many screen messages the mods have posted so far (the host's record, never cleared by a check).</summary>
    public static int ScreenMessageCount => Periapsis.ModHost.Native.Game.GameHooks.Messages.Count;

    /// <summary>Plan 1883: the text of the screen messages posted from index <paramref name="from"/> on (a press's own messages, from a count taken before it).</summary>
    public static IReadOnlyList<string> ScreenMessagesFrom(int from) =>
        Periapsis.ModHost.Native.Game.GameHooks.Messages.Skip(from).Select(m => m.message ?? "").ToArray();

    /// <summary>
    /// Plan 1883, for checks: why the heat mod shows no loop on a vessel. One line: the vessel module (present, enabled, its activation and
    /// <c>ShouldBeActive</c>, the vessel's loaded state, whether it is the active vessel), its simulator (null or not, <c>HeatLoops</c> count), and every
    /// part's <c>ModuleSystemHeat</c> (part name, used, loop id, loop temperature, the part window stand-in's visibility the mod's <c>Update</c> needs).
    /// </summary>
    public static string HeatProbe(Vessel? v)
    {
        if (v is null)
            return "no vessel";
        var vm = NativeWorld.VesselModuleOf(v, "SystemHeatVessel");
        var sb = new System.Text.StringBuilder();
        sb.Append($"loaded {v.loaded}, active {FlightGlobals.ActiveVessel == v}, parts {v.parts.Count}; ");
        if (vm is null)
        {
            sb.Append("no SystemHeatVessel on the vessel (modules: " + string.Join(",", v.gameObject.GetComponents<VesselModule>().Select(m => m.GetType().Name)) + ")");
            return sb.ToString();
        }
        var sim = Get(vm, "simulator");
        var loops = sim is null ? null : Get(sim, "HeatLoops") as System.Collections.ICollection;
        sb.Append($"module enabled {vm.enabled}, activation {vm.GetActivation()}, should {vm.ShouldBeActive()}, simulator {(sim is null ? "null" : "set")}, loops {loops?.Count.ToString() ?? "null"}; ");
        var heat = new List<string>();
        foreach (var p in v.parts)
        {
            foreach (var m in p.GetComponents<PartModule>().Where(m => m.GetType().Name == "ModuleSystemHeat"))
            {
                var paw = p.PartActionWindow;
                heat.Add($"{p.partInfo?.name ?? p.name}[used {Get(m, "moduleUsed")}, loop {Get(m, "currentLoopID")}, temp {Get(m, "currentLoopTemperature")}, flux {Get(m, "totalSystemFlux")}, consumed {Get(m, "consumedSystemFlux")}, enabled {((UnityEngine.Behaviour)m).enabled}, paw {(paw is null ? "null" : paw.isActiveAndEnabled.ToString())}]");
            }
            // Plan 1885: the sink's storage state (its FixedUpdate adds the flux only once its heat module is found in Start) and the radiator's own flux and deploy state.
            foreach (var m in p.GetComponents<PartModule>())
            {
                var kind = m.GetType().Name;
                if (kind == "ModuleSystemHeatSink")
                    heat.Add($"{p.partInfo?.name ?? p.name} sink[heatModule {(Get(m, "heatModule") is null ? "null" : "set")}, stored {Get(m, "heatStored")} kJ, storageTemperature {Get(m, "storageTemperature")} K, storageEnabled {Get(m, "storageEnabled")}, maxHeatRate {Get(m, "maxHeatRate")}]");
                else if (kind == "ModuleSystemHeatRadiator")
                {
                    object? dep = Get(m, "_depRad") ?? p.GetComponents<PartModule>().FirstOrDefault(x => x.GetType().Name == "ModuleDeployableRadiator");
                    heat.Add($"{p.partInfo?.name ?? p.name} radiator[cooling {Get(m, "IsCooling")}, radiativeFlux {Get(m, "radiativeFlux")} kW, convectiveFlux {Get(m, "convectiveFlux")} kW, deployState {(dep is null ? "none" : Get(dep, "deployState"))}, heatModule {(Get(m, "heatModule") is null ? "null" : "set")}]");
                }
            }
        }
        sb.Append("parts with ModuleSystemHeat: " + (heat.Count == 0 ? "none" : string.Join(" ", heat)));
        return sb.ToString();
    }

    private static bool IsStatic(this MemberInfo m) => m is FieldInfo { IsStatic: true };

    private static double Num(object? o) => o is IConvertible c ? c.ToDouble(CultureInfo.InvariantCulture) : 0;

    /// <summary>A field or property of <paramref name="o"/> by name, or null.</summary>
    public static object? Get(object o, string name)
    {
        var t = o.GetType();
        try
        {
            return t.GetProperty(name, Any)?.GetValue(o) ?? t.GetField(name, Any)?.GetValue(o);
        }
        catch (TargetInvocationException)
        {
            return null;
        }
    }
}
