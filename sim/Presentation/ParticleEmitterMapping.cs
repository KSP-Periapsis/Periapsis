// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Periapsis.Data.Model;

namespace Periapsis.Sim.Presentation;

// The sim has a Periapsis.Sim.Math namespace that would shadow System.Math here.
using Math = System.Math;

/// <summary>One colour key of a particle's life: <see cref="T"/> 0 at birth to 1 at death.</summary>
public readonly record struct ParticleColourKey(double T, double R, double G, double B, double A);

/// <summary>
/// What a head needs to run one model-embedded emitter (plan 1444): the <see cref="MuParticleEmitter"/> record in terms a particle system takes. Vectors are in the
/// emitter object's own axes (the model's, before the head's one reflection); nothing here converts them.
/// </summary>
public sealed record EmitterParticleParams(
    double LifetimeSeconds,
    double RatePerSecondAtFull,
    int Amount,
    (double X, double Y, double Z) Direction,
    double SpeedMin,
    double SpeedMax,
    double SpreadDegrees,
    (double X, double Y, double Z) Force,
    double DampingPerSecond,
    double SizeStart,
    double SizeEnd,
    ParticleColourKey[] Colour,
    bool Additive);

/// <summary>
/// The field mapping of plan 1444, kept small and testable. Field meanings are <c>[P]</c> (docs/02 section 8.8.4): the layout is confirmed, the meanings come from the
/// public description of the format and from plausible values. Decisions where the data gave no certain answer are named constants here with their reason, so a later
/// shipped-game comparison changes one number.
/// </summary>
public static class ParticleEmitterMapping
{
    /// <summary>A cap on live particles per emitter: the CPU particle system's cost is per particle (plan 1444, measured on a many-engine craft).</summary>
    public const int MaxParticlesPerEmitter = 96;

    /// <summary>The shortest life the mapping gives (seconds); a zero life would divide the rate.</summary>
    public const double MinLifetimeSeconds = 0.02;

    /// <summary>
    /// [H] The size growth is capped at this many times the start size. The stored growth reaches 5e5 on an RCS puff (0.05 m start, 0.1 s life, max particle size 0.25);
    /// a literal reading is a particle kilometres wide, and the file's own maximum size says it ends near five times the start.
    /// </summary>
    public const double MaxGrowthFactor = 4.0;

    /// <summary>Steps the head quantises a power-driven value to, so it writes a node only when the value moved a visible amount.</summary>
    public const double QuantiseSteps = 16.0;

    /// <summary>Maps one emitter. <paramref name="additive"/> is the material family (the model's own material: additive or alpha blended).</summary>
    public static EmitterParticleParams Map(MuParticleEmitter e, bool additive)
    {
        var life = Math.Max(MinLifetimeSeconds, 0.5 * (e.EnergyMin + e.EnergyMax));
        var rate = Math.Max(0.0, 0.5 * (e.EmissionMin + e.EmissionMax));
        var amount = (int)Math.Clamp(Math.Ceiling(rate * life), 1, MaxParticlesPerEmitter);

        // Unity's legacy emitter adds a uniform random in +-RandomVelocity per axis to world + local velocity.
        double vx = e.LocalVelocity[0] + e.WorldVelocity[0], vy = e.LocalVelocity[1] + e.WorldVelocity[1], vz = e.LocalVelocity[2] + e.WorldVelocity[2];
        var speed = Math.Sqrt(vx * vx + vy * vy + vz * vz);
        double rx = Math.Abs(e.RandomVelocity[0]), ry = Math.Abs(e.RandomVelocity[1]), rz = Math.Abs(e.RandomVelocity[2]);
        (double X, double Y, double Z) dir;
        double speedMin, speedMax, spread;
        if (speed < 1e-3)
        {
            // Nothing pushes the particles one way: they burst every way at the random speed.
            dir = (0, 1, 0);
            var r = Math.Max(rx, Math.Max(ry, rz));
            speedMin = 0.0;
            speedMax = r;
            spread = 180.0;
        }
        else
        {
            dir = (vx / speed, vy / speed, vz / speed);
            var along = Math.Abs(rx * dir.X) + Math.Abs(ry * dir.Y) + Math.Abs(rz * dir.Z);
            var across = Math.Max(Math.Max(rx * (1 - Math.Abs(dir.X)), ry * (1 - Math.Abs(dir.Y))), rz * (1 - Math.Abs(dir.Z)));
            speedMin = Math.Max(0.0, speed - along);
            speedMax = speed + along;
            spread = Math.Clamp(Math.Atan2(across, speed) * 180.0 / Math.PI, 0.0, 180.0);
        }

        // Damping below 1 is the fraction of speed kept after one second; 1 and above (the files hold values up to 5) damp nothing.
        var damping = e.Damping > 1e-6 && e.Damping < 1.0 ? -Math.Log(e.Damping) : 0.0;

        var startSize = 0.5 * (e.SizeMin + e.SizeMax);
        var grown = Math.Min(Math.Max(0.0, e.SizeGrow) * life, MaxGrowthFactor * startSize);

        return new EmitterParticleParams(
            life, rate, amount, dir, speedMin, speedMax, spread,
            (e.Force[0], e.Force[1], e.Force[2]), damping,
            startSize, startSize + grown, ColourKeys(e), additive);
    }

    /// <summary>The colour over the particle's life: the five animation keys when the emitter animates colour, else its one colour.</summary>
    public static ParticleColourKey[] ColourKeys(MuParticleEmitter e)
    {
        if (!e.AnimateColor || e.ColorAnimation.Length < 20)
            return new[] { new ParticleColourKey(0, e.Color[0], e.Color[1], e.Color[2], e.Color[3]), new ParticleColourKey(1, e.Color[0], e.Color[1], e.Color[2], e.Color[3]) };
        var keys = new ParticleColourKey[5];
        for (var i = 0; i < 5; i++)
            keys[i] = new ParticleColourKey(i / 4.0, e.ColorAnimation[4 * i], e.ColorAnimation[4 * i + 1], e.ColorAnimation[4 * i + 2], e.ColorAnimation[4 * i + 3]);
        return keys;
    }

    /// <summary>
    /// The live share of the emitter's particles at a power: the effect's <c>emission</c> curve (1 with none). Quantised (<see cref="QuantiseSteps"/>) so a head
    /// writes only when it changed; 0 means the emitter is off.
    /// </summary>
    public static double EmissionRatio(ModelEmitterEntry entry, double power, bool firing) =>
        firing ? Quantise(Math.Clamp(ModelEmitterEffects.CurveAt(entry.Emission, power), 0.0, 1.0)) : 0.0;

    /// <summary>The speed scale at a power: the effect's <c>speed</c> curve (1 with none), quantised.</summary>
    public static double SpeedScale(ModelEmitterEntry entry, double power) =>
        Quantise(Math.Clamp(ModelEmitterEffects.CurveAt(entry.Speed, power), 0.0, 4.0));

    /// <summary>Rounds to <see cref="QuantiseSteps"/> steps per unit.</summary>
    public static double Quantise(double value) => Math.Round(value * QuantiseSteps) / QuantiseSteps;
}
