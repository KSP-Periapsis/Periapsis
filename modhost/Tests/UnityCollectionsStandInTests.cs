// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using UnityEngine;
using Xunit;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1884: the <c>Unity.Collections</c> members Kopernicus's biome map (<c>KopernicusCBAttributeMapSO.CreateMap</c>) uses. The map converts a pinned
/// managed array to a native array with <c>ConvertExistingDataToNativeArray</c> and runs a job that writes the native array; the write must reach the
/// managed array the caller keeps, so the stand-in array reads and writes the pinned memory.
/// </summary>
[Collection("NativeWorld")]
public sealed unsafe class UnityCollectionsStandInTests
{
    [Fact]
    public void The_type_resolves_under_the_engine_assembly_name_the_mod_binds_to()
    {
        // Plan 1879's load error: "Could not load type 'Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility' from assembly 'UnityEngine.CoreModule'".
        var type = Type.GetType("Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility, UnityEngine.CoreModule");
        Assert.NotNull(type);
        Assert.NotNull(Type.GetType("Unity.Collections.NativeArray`1, UnityEngine.CoreModule"));
        Assert.NotNull(Type.GetType("Unity.Collections.DeallocateOnJobCompletionAttribute, UnityEngine.CoreModule"));
    }

    [Fact]
    public void Writes_through_a_converted_pointer_reach_the_pinned_managed_array()
    {
        var data = new byte[8];
        fixed (byte* p = data)
        {
            var native = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<byte>(p, data.Length, Allocator.Temp);
            Assert.Equal(8, native.Length);
            Assert.True(native.IsCreated);
            native[3] = 7;
            Assert.Equal(7, native[3]);
        }
        Assert.Equal(7, data[3]);
    }

    [Fact]
    public void Reads_through_a_converted_pointer_see_the_managed_array()
    {
        var colours = new Color32[] { new Color32(1, 2, 3, 4), new Color32(5, 6, 7, 8) };
        fixed (Color32* p = colours)
        {
            var native = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<Color32>(p, colours.Length, Allocator.Temp);
            Assert.Equal(new Color32(5, 6, 7, 8), native[1]);
        }
    }

    [Fact]
    public void A_pointer_backed_index_outside_its_length_throws_like_an_array()
    {
        var data = new byte[4];
        fixed (byte* p = data)
        {
            var native = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<byte>(p, 2, Allocator.Temp);
            Assert.Equal(2, native.Length);
            Assert.Throws<IndexOutOfRangeException>(() => native[2]);
            Assert.Throws<IndexOutOfRangeException>(() => native[-1]);
        }
    }

    [Fact]
    public void A_managed_native_array_is_zeroed_and_bounds_checked()
    {
        var array = new NativeArray<int>(3, Allocator.Temp, NativeArrayOptions.ClearMemory);
        Assert.Equal(3, array.Length);
        Assert.Equal(0, array[2]);
        array[1] = 9;
        Assert.Equal(9, array[1]);
        Assert.Throws<IndexOutOfRangeException>(() => array[3]);
    }

    [Fact]
    public void CopyFrom_copies_every_element_between_managed_and_pointer_backed_arrays()
    {
        var source = new NativeArray<int>(new[] { 4, 5, 6 }, Allocator.Temp);
        var target = new NativeArray<int>(3, Allocator.Temp);
        target.CopyFrom(source);
        Assert.Equal(new[] { 4, 5, 6 }, target.ToArray());

        var pinned = new int[3];
        fixed (int* p = pinned)
        {
            var view = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<int>(p, 3, Allocator.Temp);
            view.CopyFrom(source);
        }
        Assert.Equal(new[] { 4, 5, 6 }, pinned);
    }

    private struct WriteFive : IJob
    {
        public NativeArray<int> Output;

        public void Execute() => Output[0] = 5;
    }

    [Fact]
    public void A_single_job_scheduled_on_the_stand_in_runs_and_its_native_writes_land()
    {
        var output = new NativeArray<int>(2, Allocator.Temp);
        var handle = new WriteFive { Output = output }.Schedule();
        handle.Complete();
        Assert.Equal(5, output[0]);
        Assert.True(handle.IsCompleted);
    }

    [Fact]
    public void Dispose_releases_the_managed_array_and_leaves_the_callers_memory_alone()
    {
        var data = new byte[] { 1, 2, 3 };
        fixed (byte* p = data)
        {
            var view = NativeArrayUnsafeUtility.ConvertExistingDataToNativeArray<byte>(p, 3, Allocator.Temp);
            view.Dispose();
            Assert.False(view.IsCreated);
            Assert.Equal(0, view.Length);
        }
        Assert.Equal(new byte[] { 1, 2, 3 }, data);

        var managed = new NativeArray<byte>(2, Allocator.Temp);
        var handle = managed.Dispose(default);
        Assert.False(managed.IsCreated);
        Assert.True(handle.IsCompleted);
    }

    /// <summary>
    /// Plan 1919: the buffer pointer of a managed-backed native array is the address of its first element (the engine's
    /// <c>GetUnsafeBufferPointerWithoutChecks</c>, which KSPTextureLoader's large-array copy takes), and the copy helpers the loader names read and
    /// write that memory. Without them each on-demand map failed with a missing-method exception.
    /// </summary>
    [Fact]
    public void Buffer_pointer_of_a_managed_native_array_addresses_its_elements_and_the_copy_helpers_move_them()
    {
        var source = new int[] { 7, 8, 9, 10 };
        var native = new NativeArray<int>(source, Allocator.Temp);
        var pointer = (int*)NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(native);
        var viaGetUnsafePtr = (int*)NativeArrayUnsafeUtility.GetUnsafePtr(native);
        Assert.NotEqual(IntPtr.Zero, (IntPtr)pointer);
        Assert.Equal((IntPtr)pointer, (IntPtr)viaGetUnsafePtr);
        Assert.Equal(9, pointer[2]);

        var copy = new int[4];
        fixed (int* dst = copy)
            UnsafeUtility.MemCpy(dst, pointer, sizeof(int) * 4);
        Assert.Equal(source, copy);

        fixed (int* dst = copy)
            UnsafeUtility.MemClear(dst, sizeof(int) * 2);
        Assert.Equal(new[] { 0, 0, 9, 10 }, copy);

        Assert.Equal(sizeof(int), UnsafeUtility.SizeOf<int>());
        Assert.True(UnsafeUtility.IsUnmanaged<int>());
        Assert.False(UnsafeUtility.IsUnmanaged(typeof(string)));
        native.Dispose();
    }

    /// <summary>
    /// Plan 1919: a texture's raw data is its pixels as bytes (RGBA32: four bytes a pixel), or the base level the bundle stores for a DXT texture.
    /// KSPTextureLoader's CPU path sizes its copy from the texture's format.
    /// </summary>
    [Fact]
    public void A_textures_raw_data_is_its_pixels_or_its_stored_base_level()
    {
        var texture = new Texture2D(4, 2, TextureFormat.RGBA32, false);
        var raw = texture.GetRawTextureData<byte>();
        Assert.Equal(4 * 2 * 4, raw.Length);
        raw.Dispose();

        var stored = new Texture2D(4, 4, TextureFormat.DXT5, false) { PeriapsisStoredBytes = new byte[16] };
        var storedRaw = stored.GetRawTextureData<byte>();
        Assert.Equal(16, storedRaw.Length);
        storedRaw.Dispose();
    }
}
