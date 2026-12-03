// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors

// Plan 1635: the engine members Contract Configurator binds that were still missing (the load census). Behaviour is the engine vendor's public script
// reference as far as the stand-in keeps it; enum numbers are [P] (the reference's order).
namespace UnityEngine
{
    /// <summary>How a sprite's mesh is made. Values [P].</summary>
    public enum SpriteMeshType
    {
        FullRect = 0,
        Tight = 1,
    }

    public partial class Sprite
    {
        /// <summary>Plan 1635: the long form (pixels per unit, extrusion, mesh type and border are kept nowhere [H]).</summary>
        public static Sprite Create(Texture2D texture, Rect rect, Vector2 pivot, float pixelsPerUnit, uint extrude, SpriteMeshType meshType, Vector4 border) =>
            Create(texture, rect, pivot);
    }

    public partial class Texture2D
    {
        /// <summary>Plan 1635: raw texture bytes (a compressed DDS body). The stand-in decodes none of them: the bytes are kept, the pixels unchanged [H].</summary>
        public void LoadRawTextureData(byte[] data) => PeriapsisRawData = data;

        /// <summary>Plan 1635 (host side): the last raw bytes given.</summary>
        public byte[] PeriapsisRawData { get; private set; }

        /// <summary>Plan 1663: GPU compression (the pixels are kept as they are [H]).</summary>
        public void Compress(bool highQuality)
        {
        }
    }
}
