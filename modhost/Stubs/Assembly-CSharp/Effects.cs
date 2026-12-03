// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

// Plan 1630: the part effect stand-ins SmokeScreen binds (the load census; names and signatures from its metadata, modsigs: the fields, constructors and the
// virtual methods its own effect classes override). Nothing of ours raises a part's effect events yet, so these let its types load and keep what they
// are given [H: the original drives an effect behaviour from the part's EFFECTS node].

/// <summary>
/// Plan 1761: the multi-emitter particle effect of a model (KSP's <c>ModelMultiParticleFX</c>), which TweakScale's emitter updater names as a type. The
/// stand-in has no emitters: a part's effects are not drawn by this layer yet, so a scan for them finds none [H].
/// </summary>
public class ModelMultiParticleFX : MonoBehaviour
{
}

/// <summary>Plan 1761: the single-emitter particle effect of a model (KSP's <c>ModelParticleFX</c>), named by TweakScale's emitter updater like the multi one.</summary>
public class ModelParticleFX : MonoBehaviour
{
}

/// <summary>Marks an effect behaviour class with the config node name that makes it (SmokeScreen's <c>MODEL_MULTI_SHURIKEN_PERSIST</c>).</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = true)]
public class EffectDefinition : Attribute
{
    public string nodeName;

    public EffectDefinition(string nodeName) => this.nodeName = nodeName;
}

/// <summary>One effect of a part (a sound, a particle emitter): named, owned by a part, driven by events with a power value.</summary>
public class EffectBehaviour : MonoBehaviour
{
    public string effectName = "";
    public string instanceName = "";
    public Part hostPart;

    public virtual void OnInitialize()
    {
    }

    public virtual void OnEvent()
    {
    }

    public virtual void OnEvent(float power)
    {
    }

    /// <summary>An event with a power and a transform index [H: the index picks one of several emitter transforms].</summary>
    public virtual void OnEvent(float power, int transformIdx)
    {
        OnEvent(power);
    }

    public virtual void OnLoad(ConfigNode node)
    {
    }

    public virtual void OnSave(ConfigNode node)
    {
    }
}

/// <summary>
/// A value curve read from config values of one name: one number is a constant (<see cref="evalSingle"/>); several values of "time value [in out]" are the
/// keys of <see cref="fCurve"/> [P: the format of the corpus's EFFECTS nodes, e.g. <c>power = 0.0 0.0</c> lines].
/// </summary>
public class FXCurve
{
    public string valueName;
    public bool evalSingle;
    public float value;
    public AnimationCurve fCurve = new AnimationCurve();

    public FXCurve(string valueName, float defaultValue)
    {
        this.valueName = valueName;
        value = defaultValue;
        evalSingle = true;
    }

    public float Value(float input) => evalSingle ? value : fCurve.Evaluate(input);

    public void Load(string name, ConfigNode node)
    {
        valueName = name;
        var lines = node?.GetValues(name) ?? Array.Empty<string>();
        if (lines.Length == 0)
            return;
        var keys = new List<Keyframe>();
        foreach (var line in lines)
        {
            var parts = line.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
            var n = new float[parts.Length];
            for (var i = 0; i < parts.Length; i++)
                float.TryParse(parts[i], NumberStyles.Float, CultureInfo.InvariantCulture, out n[i]);
            if (n.Length == 1)
            {
                value = n[0];
                evalSingle = true;
                return;
            }
            if (n.Length >= 2)
                keys.Add(n.Length >= 4 ? new Keyframe(n[0], n[1], n[2], n[3]) : new Keyframe(n[0], n[1]));
        }
        fCurve = new AnimationCurve(keys.ToArray());
        evalSingle = false;
    }

    public void Save(ConfigNode node)
    {
        if (node == null)
            return;
        if (evalSingle)
        {
            node.AddValue(valueName, value);
            return;
        }
        foreach (var k in fCurve.keys)
            node.AddValue(valueName, string.Format(CultureInfo.InvariantCulture, "{0} {1} {2} {3}", k.time, k.value, k.inTangent, k.outTangent));
    }
}

/// <summary>The game's particle emitter component (settings only; nothing is emitted by the stand-in [H]).</summary>
public partial class KSPParticleEmitter : MonoBehaviour
{
    /// <summary>The emitter's volume. Numbers [H].</summary>
    public enum EmissionShape
    {
        Point = 0,
        Line = 1,
        Ellipsoid = 2,
        Ellipse = 3,
        Sphere = 4,
        Cuboid = 5,
        Plane = 6,
        Ring = 7,
    }

    public bool emit = true;
    public bool doesAnimateColor;
    public bool rndRotation;
    public int minEmission;
    public int maxEmission;
    public float minEnergy;
    public float maxEnergy;
    public float minSize;
    public float maxSize;
    public float angularVelocity;
    public float rndAngularVelocity;
    public float shape1D;
    public Vector2 shape2D;
    public Vector3 shape3D;
    public EmissionShape shape;
    public Color color = Color.white;
    public Color[] colorAnimation = Array.Empty<Color>();
    public Vector3 force;
    public Vector3 rndForce;
    public Vector3 localVelocity;
    public Vector3 rndVelocity;
    public Vector3 worldVelocity;

    /// <summary>Applies the fields to the emitter (nothing to apply in the stand-in).</summary>
    public void SetupProperties()
    {
    }
}

/// <summary>The floating origin: shifts the world when the active craft moves far from it. The layer never shifts, so a registered particle system is only
/// listed [H].</summary>
public partial class FloatingOrigin : MonoBehaviour
{
    private static readonly HashSet<ParticleSystem> Systems = new HashSet<ParticleSystem>();

    public static bool RegisterParticleSystem(ParticleSystem system) => system != null && Systems.Add(system);

    public static bool UnregisterParticleSystem(ParticleSystem system) => system != null && Systems.Remove(system);
}

/// <summary>Vector helpers.</summary>
public static partial class VectorExtensions
{
    /// <summary>True when every component is exactly zero [P: the name].</summary>
    public static bool IsZero(this Vector3 v) => v.x == 0f && v.y == 0f && v.z == 0f;
}

public partial class CelestialBody
{
    /// <summary>The surface gravity's numerator, m³/s² (a field, modsigs) [P: the same as <see cref="gravParameter"/>; set with it].</summary>
    public double gMagnitudeAtCenter;
}

public partial class FlightGlobals
{
    /// <summary>Air density, kg/m³, from a pressure (kPa) and temperature (K) [P: the ideal gas law with the body's molar mass, as <see cref="CelestialBody.GetDensity"/>].</summary>
    public static double getAtmDensity(double pressure, double temperature, CelestialBody body) =>
        body != null ? body.GetDensity(pressure, temperature) : 0.0;

    /// <summary>Static pressure at a world position, kPa.</summary>
    public static double getStaticPressure(Vector3d position, CelestialBody body) =>
        body != null ? body.GetPressure(body.GetAltitude(position)) : 0.0;

    /// <summary>Air temperature at a world position, K [H: the altitude's temperature, no latitude or sun term].</summary>
    public static double getExternalTemperature(Vector3d position, CelestialBody body) =>
        body != null ? body.GetTemperature(body.GetAltitude(position)) : 0.0;
}
