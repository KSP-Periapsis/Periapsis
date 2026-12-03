// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Collections;
using System.Globalization;
using System.Reflection;
using Periapsis.Sim.World;
using UnityEngine;

namespace Periapsis.ModHost.Native;

/// <summary>
/// Plan 1856: a per-part probe of the DLL propeller and jet engines (Firespitter's <c>FSengine</c> and its subclasses), for a DLL engine that gives no thrust.
/// <c>PERIAPSIS_MODHOST_ENGINE_PROBE=&lt;seconds&gt;</c> (unset or 0: off) logs, every 0.5 s of the first that many seconds of steps, for each such engine:
/// its state fields (ignited, flameout, the throttle it requested, RPM, thrust), the fraction each of its resource requests was met (<c>currentSupply</c>),
/// the throttle the stand-in vessel holds, the air density, the part's own and the vessel pool's amounts of the resources it draws, and the force the host
/// takes from its body after the tick (the force the mod applied, before the host's own filters).
/// The fields are read by reflection, so the probe needs no compile-time reference to the mod's types.
/// </summary>
public sealed partial class NativeModuleProvider
{
    /// <summary>The probe window in seconds of steps (<c>PERIAPSIS_MODHOST_ENGINE_PROBE</c>); 0 is off. Read once.</summary>
    private static readonly double EngineProbeSeconds = ParseEngineProbeSeconds(Environment.GetEnvironmentVariable("PERIAPSIS_MODHOST_ENGINE_PROBE"));

    private double _engineProbeClock;
    private double _engineProbeNext;

    /// <summary>The force each part's body applied this step, before the host's filters (kN, world axes). Filled only while the probe is on.</summary>
    private readonly Dictionary<Part, Vector3> _engineProbeForces = new();

    /// <summary>The probe window from its environment value: the seconds when it is a positive number, else 0 (off).</summary>
    public static double ParseEngineProbeSeconds(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) && s > 0 && !double.IsInfinity(s) ? s : 0.0;

    /// <summary>Records one body's force of this step for the probe (the caller has taken it from the body).</summary>
    private void RecordEngineProbeForce(Rigidbody body, Vector3 force)
    {
        if (EngineProbeSeconds <= 0 || body == null)
            return;
        var part = body.GetComponent<Part>();
        if (part == null)
            return;
        _engineProbeForces.TryGetValue(part, out var sum);
        _engineProbeForces[part] = sum + force;
    }

    /// <summary>Logs the probe lines of this step when the probe window has a tick due; called once a step after the forces are taken.</summary>
    private void ProbeEngines(double seconds)
    {
        if (EngineProbeSeconds <= 0)
            return;
        _engineProbeClock += seconds;
        if (_engineProbeClock > EngineProbeSeconds + 1e-9 || _engineProbeClock + 1e-9 < _engineProbeNext)
        {
            _engineProbeForces.Clear();
            return;
        }
        _engineProbeNext += 0.5;
        foreach (var p in _parts)
        {
            var part = p.Host.Part;
            foreach (var (module, _) in p.Host.Modules)
            {
                if (module is null || !IsDllFirespitterEngine(module))
                    continue;
                Log?.Invoke("Info", EngineProbeLine(p, part, module));
            }
        }
        foreach (var (key, entry) in _flightParts)
            if (entry.Part != null && ColliderWheelOf(entry.Request.Definition) is not null)
                Log?.Invoke("Info", WheelProbeLine(key.Vessel, key.Part, entry.Part));
        _engineProbeForces.Clear();
    }

    /// <summary>Plan 1856: a wheel part's collider as the probe reads it: the torques the sim takes (N m), the contact and the vessel's speed.</summary>
    private string WheelProbeLine(string vesselKey, string partId, Part part)
    {
        var vessel = part.vessel;
        var sb = new System.Text.StringBuilder();
        sb.Append("probe t=").Append(_engineProbeClock.ToString("F1", CultureInfo.InvariantCulture)).Append(" s wheel vessel=").Append(vesselKey)
            .Append(" part=").Append(part.name).Append(" id=").Append(partId).Append(' ');
        foreach (var wheel in part.GetComponentsInChildren<WheelCollider>(true))
        {
            sb.Append("brakeNm=").Append(ProbeText(wheel.brakeTorque * 1000.0)).Append(" motorNm=").Append(ProbeText(wheel.motorTorque * 1000.0))
                .Append(" grounded=").Append(wheel.isGrounded).Append(" rpm=").Append(ProbeText(wheel.rpm))
                .Append(" spring=").Append(ProbeText(wheel.suspensionSpring.spring)).Append(" damper=").Append(ProbeText(wheel.suspensionSpring.damper))
                .Append(" travel=").Append(ProbeText(wheel.suspensionDistance)).Append(" radius=").Append(ProbeText(wheel.radius))
                .Append(' ');
            break;
        }
        sb.Append("srfSpeed=").Append(ProbeText(vessel?.srfSpeed)).Append(" horizontal=").Append(ProbeText(vessel?.horizontalSrfSpeed)).Append(' ');
        object? brakes = null;
        foreach (var module in part.Modules)
            if (ProbeField(module, "brakesEngaged") is { } engaged)
            {
                brakes = engaged;
                break;
            }
        sb.Append("brakesEngaged=").Append(ProbeText(brakes));
        return sb.ToString();
    }

    /// <summary>Whether a DLL module is a Firespitter engine (its class or a base class is named <c>FSengine</c>).</summary>
    public static bool IsDllFirespitterEngine(object module)
    {
        for (var t = module.GetType(); t != null; t = t.BaseType)
            if (t.Name == "FSengine")
                return true;
        return false;
    }

    private string EngineProbeLine(NativePart p, Part part, object module)
    {
        var vessel = part.vessel;
        var force = _engineProbeForces.TryGetValue(part, out var f) ? f : Vector3.zero;
        var supplies = new List<string>();
        if (ProbeField(module, "resourceList") is IEnumerable list)
            foreach (var r in list)
                if (r != null)
                    supplies.Add($"{ProbeText(ProbeField(r, "name"))}={ProbeText(ProbeField(r, "currentSupply"))}");
        var thrustTransforms = ProbeField(module, "thrustTransforms") as Array;
        var sb = new System.Text.StringBuilder();
        sb.Append("probe t=").Append(_engineProbeClock.ToString("F1", CultureInfo.InvariantCulture)).Append(" s ");
        sb.Append("vessel=").Append(p.VesselKey).Append(" part=").Append(part.name).Append(" id=").Append(p.PartId).Append(' ');
        sb.Append(module.GetType().Name).Append(": ");
        foreach (var name in new[]
                 {
                     "EngineIgnited", "flameout", "staged", "requestedThrottle", "maxThrottle", "RPM", "powerProduction", "powerDrain", "engineBrake",
                     "finalThrust", "thrustPerTransform", "thrustInfo", "status", "cause",
                 })
            sb.Append(name).Append('=').Append(ProbeText(ProbeField(module, name))).Append(' ');
        sb.Append("transforms=").Append(thrustTransforms?.Length.ToString(CultureInfo.InvariantCulture) ?? "null").Append(' ');
        sb.Append("supplies=[").Append(string.Join(", ", supplies)).Append("] ");
        sb.Append("throttle(vessel)=").Append(ProbeText(vessel?.ctrlState?.mainThrottle)).Append(' ');
        sb.Append("atmDensity=").Append(ProbeText(vessel?.atmDensity)).Append(' ');
        sb.Append("timeDelta=").Append(ProbeText(TimeWarp.deltaTime)).Append(' ');
        sb.Append("partActive=").Append(part.gameObject.activeInHierarchy).Append(' ');
        foreach (var res in new[] { "LiquidFuel", "IntakeAir" })
        {
            var own = part.Resources[res];
            var pool = vessel != null && _totals.TryGetValue(vessel, out var totals) && totals.TryGetValue(res, out var sum) ? sum : (0.0, 0.0);
            sb.Append(res).Append(" part=").Append(ProbeText(own?.amount)).Append('/').Append(ProbeText(own?.maxAmount))
                .Append(" pool=").Append(ProbeText(pool.Item1)).Append('/').Append(ProbeText(pool.Item2)).Append(' ');
        }
        sb.Append("bodyForceKn=").Append(ProbeText(force.magnitude)).Append(' ');
        sb.Append("bodyForceWorldKn=").Append(ProbeVector(force)).Append(' ');
        // The thrust direction the engine applies (-forward of its first transform), in the world and in the assembly frame the sim reads.
        if (thrustTransforms is { Length: > 0 } && thrustTransforms.GetValue(0) is Transform first && vessel != null)
        {
            var dir = -first.forward;
            sb.Append("thrustDirWorld=").Append(ProbeVector(dir)).Append(" thrustDirAssembly=")
                .Append(ProbeVector(vessel.transform.InverseTransformDirection(dir))).Append(' ');
            sb.Append("transformAt=").Append(ProbeVector(first.position)).Append(' ');
        }
        if (_partLoads.TryGetValue(p.VesselKey, out var load))
        {
            var (x, y, z) = load.ForceAssembly;
            sb.Append("vesselLoadAssemblyKn=").Append(ProbeVector(new Vector3((float)x, (float)y, (float)z))).Append(' ');
        }
        return sb.ToString();
    }

    /// <summary>A field of the object or of its base classes, by reflection; null when it has none.</summary>
    public static object? ProbeField(object target, string name)
    {
        for (var t = target.GetType(); t != null; t = t.BaseType)
        {
            var field = t.GetField(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (field != null)
                return field.GetValue(target);
        }
        return null;
    }

    private static string ProbeVector(Vector3 v) =>
        $"({v.x.ToString("F2", CultureInfo.InvariantCulture)}, {v.y.ToString("F2", CultureInfo.InvariantCulture)}, {v.z.ToString("F2", CultureInfo.InvariantCulture)})";

    public static string ProbeText(object? value) => value switch
    {
        null => "null",
        float f => f.ToString("G5", CultureInfo.InvariantCulture),
        double d => d.ToString("G5", CultureInfo.InvariantCulture),
        IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "null",
    };
}
