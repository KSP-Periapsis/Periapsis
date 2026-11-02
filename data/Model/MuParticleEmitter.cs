// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Data.Model;

/// <summary>
/// One tag-31 particle emitter of a model (docs/02 §8.8.4): 290 payload bytes after the tag word, 294 with it. Field order and sizes are
/// the community's published description of the format (the Blender importer io_object_mu, class MuParticles) and were checked against the
/// bytes of the shipped and the modded files (every emitter ends exactly where the next record begins). Names are ours. Vectors are
/// stored in the model's own axes; nothing here converts them.
/// </summary>
public sealed class MuParticleEmitter
{
    /// <summary>Payload bytes after the tag word.</summary>
    public const int PayloadBytes = 290;

    public bool Emit { get; init; }
    public int Shape { get; init; }
    public float[] Shape3D { get; init; } = new float[3];
    public float[] Shape2D { get; init; } = new float[2];
    public float Shape1D { get; init; }
    public float[] Color { get; init; } = new float[4];
    public bool WorldSpace { get; init; }
    public float SizeMin { get; init; }
    public float SizeMax { get; init; }
    public float EnergyMin { get; init; }
    public float EnergyMax { get; init; }
    public int EmissionMin { get; init; }
    public int EmissionMax { get; init; }
    public float[] WorldVelocity { get; init; } = new float[3];
    public float[] LocalVelocity { get; init; } = new float[3];
    public float[] RandomVelocity { get; init; } = new float[3];
    public float EmitterVelocityScale { get; init; }
    public float AngularVelocity { get; init; }
    public float RandomAngularVelocity { get; init; }
    public bool RandomRotation { get; init; }
    public bool AnimateColor { get; init; }
    /// <summary>Five RGBA keys, 20 floats.</summary>
    public float[] ColorAnimation { get; init; } = new float[20];
    public float[] WorldRotationAxis { get; init; } = new float[3];
    public float[] LocalRotationAxis { get; init; } = new float[3];
    public float SizeGrow { get; init; }
    public float[] RandomForce { get; init; } = new float[3];
    public float[] Force { get; init; } = new float[3];
    public float Damping { get; init; }
    public bool CastShadows { get; init; }
    public bool ReceiveShadows { get; init; }
    public float LengthScale { get; init; }
    public float VelocityScale { get; init; }
    public float MaxParticleSize { get; init; }
    public int RenderMode { get; init; }
    public int UvTilesX { get; init; }
    public int UvTilesY { get; init; }
    public int UvCycles { get; init; }
    public int Count { get; init; }

    /// <summary>Moves past one emitter payload (the tag word already read) without decoding it.</summary>
    internal static void Skip(MuBinaryReader r) => r.Skip(PayloadBytes);

    /// <summary>Decodes one emitter payload (the tag word already read).</summary>
    public static MuParticleEmitter Read(MuBinaryReader r)
    {
        static float[] V(MuBinaryReader rr, int n)
        {
            var a = new float[n];
            for (var i = 0; i < n; i++)
                a[i] = rr.ReadSingle();
            return a;
        }

        return new MuParticleEmitter
        {
            Emit = r.ReadByte() != 0,
            Shape = r.ReadInt32(),
            Shape3D = V(r, 3),
            Shape2D = V(r, 2),
            Shape1D = r.ReadSingle(),
            Color = V(r, 4),
            WorldSpace = r.ReadByte() != 0,
            SizeMin = r.ReadSingle(),
            SizeMax = r.ReadSingle(),
            EnergyMin = r.ReadSingle(),
            EnergyMax = r.ReadSingle(),
            EmissionMin = r.ReadInt32(),
            EmissionMax = r.ReadInt32(),
            WorldVelocity = V(r, 3),
            LocalVelocity = V(r, 3),
            RandomVelocity = V(r, 3),
            EmitterVelocityScale = r.ReadSingle(),
            AngularVelocity = r.ReadSingle(),
            RandomAngularVelocity = r.ReadSingle(),
            RandomRotation = r.ReadByte() != 0,
            AnimateColor = r.ReadByte() != 0,
            ColorAnimation = V(r, 20),
            WorldRotationAxis = V(r, 3),
            LocalRotationAxis = V(r, 3),
            SizeGrow = r.ReadSingle(),
            RandomForce = V(r, 3),
            Force = V(r, 3),
            Damping = r.ReadSingle(),
            CastShadows = r.ReadByte() != 0,
            ReceiveShadows = r.ReadByte() != 0,
            LengthScale = r.ReadSingle(),
            VelocityScale = r.ReadSingle(),
            MaxParticleSize = r.ReadSingle(),
            RenderMode = r.ReadInt32(),
            UvTilesX = r.ReadInt32(),
            UvTilesY = r.ReadInt32(),
            UvCycles = r.ReadInt32(),
            Count = r.ReadInt32(),
        };
    }
}
