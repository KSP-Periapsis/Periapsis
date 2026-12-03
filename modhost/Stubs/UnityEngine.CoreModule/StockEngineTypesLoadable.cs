// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;

// Plan 1803: engine types the job and texture mods name (a job struct implements Unity.Jobs.IJob; a texture loader's fields and base classes name the
// rest). Empty stand-ins, so the types that name them load; their members are not modelled.
namespace Unity.Jobs
{
    public interface IJob
    {
        void Execute();
    }
}

namespace Unity.IO.LowLevel.Unsafe
{
    public struct ReadHandle { }

    /// <summary>Plan 2013: one read of an asynchronous file read (the engine's <c>AsyncReadManager</c> command). KSPTextureLoader's file and bundle readers build
    /// arrays of these and set their fields; the name was missing, and KSPe's type scan (GetTypes over the loaded assemblies) then failed with
    /// <c>Could not load type 'Unity.IO.LowLevel.Unsafe.ReadCommand' from assembly 'UnityEngine.CoreModule'</c>. The fields are the engine's: a buffer
    /// pointer, the file offset and the byte count.</summary>
    public unsafe struct ReadCommand
    {
        public void* Buffer;
        public long Offset;
        public long Size;
    }
}

namespace UnityEngine.Experimental.Rendering
{
    public enum GraphicsFormat
    {
        None = 0,
    }

    /// <summary>Plan 1884: how a texture is created (Kopernicus's biome map makes its uninitialised texture with these; kept, nothing is allocated differently).</summary>
    [System.Flags]
    public enum TextureCreationFlags
    {
        None = 0,
        MipChain = 1,
    }

    /// <summary>Plan 1884: a texture format's graphics format (the stand-in has one format per texture format, so the answer is <c>None</c> [H]).</summary>
    public static partial class GraphicsFormatUtility
    {
        public static GraphicsFormat GetGraphicsFormat(TextureFormat format, bool isSRGB) => GraphicsFormat.None;

        // Plan 1910: the format queries KSPTextureLoader's texture size estimate makes (its IL binds them; `GetTextureSizeInMemory` ran on every texture the
        // loader's GC coroutine visited and threw at the first one). The stand-in has no format, so every answer is the uncompressed RGBA8 one [H].
        public static bool IsCompressedFormat(GraphicsFormat format) => false;

        public static bool IsSRGBFormat(GraphicsFormat format) => false;

        public static TextureFormat GetTextureFormat(GraphicsFormat format) => TextureFormat.RGBA32;

        public static uint GetBlockSize(GraphicsFormat format) => 4u;

        public static uint GetBlockWidth(GraphicsFormat format) => 1u;

        public static uint GetBlockHeight(GraphicsFormat format) => 1u;

        /// <summary>The bytes of a texture's mip chain: the RGBA8 size of its full-size level, a third more when it has more than one level [H].</summary>
        public static uint ComputeMipmapSize(int width, int height, int mipCount, GraphicsFormat format)
        {
            var w = (uint)(width > 0 ? width : 1);
            var h = (uint)(height > 0 ? height : 1);
            var top = w * h * 4u;
            return mipCount > 1 ? top + top / 3u : top;
        }
    }
}

namespace UnityEngine
{
    public partial class WaitForSecondsRealtime : YieldInstruction { }

    public class Texture2DArray : Texture
    {
        /// <summary>Plan 1910: the number of slices (<c>Texture2DArray.get_depth</c>, read by KSPTextureLoader's size estimate). One slice [H]: the stand-in holds no array.</summary>
        public int depth => 1;
    }

    public class Texture3D : Texture
    {
        /// <summary>Plan 1910: the depth in slices (<c>Texture3D.get_depth</c>, read by KSPTextureLoader's size estimate). One slice [H].</summary>
        public int depth => 1;
    }

    /// <summary>
    /// Plan 1833: a cube map (no pixels). The texture loader names it in its static constructor (the type of each texture kind it supports), so the
    /// type must load; a square size is kept so a mod that makes one reads its width and height.
    /// </summary>
    public class Cubemap : Texture
    {
        public Cubemap()
        {
        }

        public Cubemap(int size, TextureFormat format, bool mipChain)
        {
            width = Math.Max(0, size);
            height = Math.Max(0, size);
        }
    }

    /// <summary>Plan 1833: an array of cube maps (no pixels); named in the texture loader's static constructor.</summary>
    public class CubemapArray : Texture
    {
        /// <summary>Plan 1910: the number of cube maps in the array (<c>CubemapArray.get_cubemapCount</c>, read by the texture loader's size estimate). One [H].</summary>
        public int cubemapCount => 1;
    }

    public abstract class PropertyAttribute : Attribute { }
}
