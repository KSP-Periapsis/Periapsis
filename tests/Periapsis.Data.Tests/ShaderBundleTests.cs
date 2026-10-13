// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;
using Periapsis.Data.Shaders;
using Xunit;
using Xunit.Abstractions;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 216: the runtime shader-bundle builder (docs/27 §3, §5). Synthetic tests cover the decoders and the container
/// writer; corpus tests run against the reference install and write only to a temp directory (docs/27 §7: no extracted
/// bytes or built bundle in the repo, and no fixture containing either).
/// </summary>
public class ShaderBundleTests
{
    private readonly ITestOutputHelper _out;
    public ShaderBundleTests(ITestOutputHelper o) => _out = o;

    private static byte[] LzmaSdkCompress(byte[] input)
    {
        var enc = new SevenZip.Compression.LZMA.Encoder();
        var ms = new MemoryStream();
        enc.WriteCoderProperties(ms);
        enc.Code(new MemoryStream(input), ms, input.Length, -1, null);
        return ms.ToArray();
    }

    private static byte[] LzmaSdkDecode(byte[] src, int off, int len, int outLen)
    {
        var dec = new SevenZip.Compression.LZMA.Decoder();
        dec.SetDecoderProperties(src.AsSpan(off, 5).ToArray());
        var output = new MemoryStream(outLen);
        dec.Code(new MemoryStream(src, off + 5, len - 5), output, len - 5, outLen, null);
        return output.ToArray();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(1000)]
    [InlineData(300_000)]
    public void Lzma_decodes_what_the_reference_encoder_wrote(int size)
    {
        // Compressible but not trivial: repeated phrases, runs, and pseudo-random noise.
        var rng = new Random(size + 7);
        var input = new byte[size];
        for (var i = 0; i < size; i++)
            input[i] = (i / 97 % 3) switch { 0 => (byte)(i % 13), 1 => (byte)rng.Next(256), _ => (byte)'a' };
        if (size == 0) return; // the reference encoder emits nothing to decode for an empty input with a known size
        var packed = LzmaSdkCompress(input);
        var mine = LzmaDecoder.Decode(packed, 0, packed.Length, input.Length);
        Assert.Equal(input, mine);
    }

    [Fact]
    public void Lzma_rejects_a_truncated_stream()
    {
        var input = Encoding.ASCII.GetBytes(string.Concat(Enumerable.Repeat("periapsis apoapsis ", 400)));
        var packed = LzmaSdkCompress(input);
        Assert.Throws<InvalidDataException>(() => LzmaDecoder.Decode(packed, 0, packed.Length / 2, input.Length));
    }

    [Fact]
    public void Lz4_decodes_a_literal_and_an_overlapping_match()
    {
        // token 0x34: 3 literals "abc", match length 4+4 = 8 at offset 3 -> "abcabcabcab"
        var block = new byte[] { 0x34, (byte)'a', (byte)'b', (byte)'c', 0x03, 0x00, 0x10, (byte)'z' };
        var r = Lz4Block.Decode(block, 0, block.Length, 12);
        Assert.Equal("abcabcabcabz", Encoding.ASCII.GetString(r));
    }

    [Fact]
    public void UnityFs_writer_output_reads_back()
    {
        var payload = Enumerable.Range(0, 5000).Select(i => (byte)(i * 31)).ToArray();
        var bundle = UnityFs.Write("2000.1.0f1", "CAB-0123", payload);
        var fb = UnityFs.Read(bundle);
        Assert.Equal(6u, fb.FormatVersion);
        Assert.Equal("2000.1.0f1", fb.UnityVersion);
        var node = Assert.Single(fb.Nodes);
        Assert.Equal("CAB-0123", node.Path);
        Assert.Equal(4u, node.Flags);
        Assert.Equal(payload, node.Data);
        Assert.Equal(new[] { 0u }, fb.BlockCompression);
    }

    [Fact]
    public void Common_string_table_is_found_by_its_signature_and_stops_at_binary()
    {
        var bytes = new List<byte> { 0xFF, 0x00, 0x13 };
        var start = bytes.Count;
        bytes.AddRange(Encoding.ASCII.GetBytes("AABB\0AnimationClip\0m_Name\0"));
        bytes.AddRange(new byte[] { 0x01, 0x02, 0x00 });
        var t = CommonStringTable.FromEngineBinary(bytes.ToArray());
        Assert.NotNull(t);
        Assert.Equal(3, t!.Count);
        Assert.True(t.TryGet(0, out var a) && a == "AABB");
        Assert.True(t.TryGet(5, out var b) && b == "AnimationClip");
        Assert.True(t.TryGet(19, out var c) && c == "m_Name");
        Assert.Null(CommonStringTable.FromEngineBinary(new byte[] { 1, 2, 3 }));
        _ = start;
    }

    // ---- corpus ----

    /// <summary>
    /// Bounded for suite time: bundles smallest first until <see cref="SweepBudgetBytes"/> of decoded data. The full
    /// sweep (233 of 233 LZMA bundles, 2,229,769,525 bytes, all identical) was run once for plan 216 and is recorded there.
    /// </summary>
    private const long SweepBudgetBytes = 200_000_000;

    [Fact]
    public void Lzma_agrees_with_the_reference_decoder_on_install_lzma_blocks()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        int blocks = 0, files = 0, candidates = 0;
        long bytes = 0;
        foreach (var bf in InstallLayout.BundleCandidatesSmallestFirst(root))
        {
            candidates++;
            if (bytes >= SweepBudgetBytes) continue;
            var b = File.ReadAllBytes(bf);
            var any = false;
            foreach (var blk in UnityFs.RawBlocks(b).Where(x => x.Compression == 1))
            {
                var mine = LzmaDecoder.Decode(b, blk.Offset, blk.Compressed, blk.Uncompressed);
                var theirs = LzmaSdkDecode(b, blk.Offset, blk.Compressed, blk.Uncompressed);
                Assert.True(mine.AsSpan().SequenceEqual(theirs), $"{bf}: LZMA block at {blk.Offset} differs");
                blocks++;
                bytes += blk.Uncompressed;
                any = true;
            }
            if (any) files++;
        }
        _out.WriteLine($"LZMA blocks identical: {blocks} in {files} of {candidates} bundles, {bytes:N0} bytes");
        Assert.True(blocks > 0, "the install has LZMA blocks (docs/27 §3.1)");
    }

    /// <summary>
    /// Bundles smallest first within <see cref="SweepBudgetBytes"/>, which takes in the template (docs/27 §5 step 1)
    /// and other bundles from the player's own engine version. The full sweep (234 of 234 SerializedFiles, 59,355
    /// objects, all exact and byte-identical) was run once for plan 216 and is recorded in docs/27 §3.4.
    /// </summary>
    [Fact]
    public void Bundle_objects_with_a_tree_round_trip_exactly()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var common = InstallLayout.LoadCommonStrings(root);
        Assert.NotNull(common);
        var (_, _, playerVersion) = ShaderBundleBuilder.ReadPlayerShaderIdentity(root);
        int total = 0, same = 0, sfiles = 0, playerVersionFiles = 0;
        long budget = 0;
        foreach (var bf in InstallLayout.BundleCandidatesSmallestFirst(root))
        {
            var isPlayerVersion = UnityFs.ReadHeaderUnityVersion(bf) == playerVersion;
            if (budget >= SweepBudgetBytes) continue;
            foreach (var n in UnityFs.Read(bf).Nodes)
            {
                budget += n.Data.Length;
                if (n.Path.EndsWith(".resS") || n.Path.EndsWith(".resource")) continue;
                var sf = SerializedFileReader.Read(n.Data, n.Path, common!);
                if (!sf.HasTypeTrees) continue;
                sfiles++;
                if (isPlayerVersion) playerVersionFiles++;
                foreach (var o in sf.Objects)
                {
                    var t = sf.Types[o.TypeIndex];
                    if (t.Root == null) continue;
                    total++;
                    var start = sf.ObjectStart(o);
                    var rd = new TypeTree.Reader(sf.Bytes, start, start + (int)o.Size);
                    var v = rd.Read(t.Root);
                    Assert.Equal((int)o.Size, rd.Consumed);
                    var skip = new TypeTree.Reader(sf.Bytes, start, start + (int)o.Size) { MaxValueDepth = 0 };
                    skip.Read(t.Root);
                    Assert.Equal((int)o.Size, skip.Consumed);
                    Assert.Equal(rd.PPtrs.Count, skip.PPtrs.Count);
                    var w = new TypeTree.Writer();
                    w.Write(t.Root, v);
                    if (w.ToArray().AsSpan().SequenceEqual(sf.ObjectBytes(o))) same++;
                }
            }
        }
        _out.WriteLine($"SerializedFiles with trees: {sfiles} ({playerVersionFiles} from {playerVersion}); objects: {total}; rewritten byte-identical: {same}");
        Assert.Equal(total, same);
        Assert.True(playerVersionFiles > 0, "the sweep covers bundles from the player's engine version");
    }

    [Fact]
    public void Player_shader_identity_is_read_from_metadata()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var (hash, files, version) = ShaderBundleBuilder.ReadPlayerShaderIdentity(root);
        Assert.Equal("2019.4.18f1", version);
        Assert.Equal("ED2A06CE7FB8203F6EFB5AB5E0CE20D5", hash); // docs/27 §3.5
        Assert.Equal(7, files.Count);                             // docs/27 §1.1
    }

    [Fact]
    public void Builder_packs_every_player_shader_exactly_as_section_5_says()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var r = ShaderBundleBuilder.Build(root);
        _out.WriteLine($"template {r.TemplatePath}; unity {r.UnityVersion}; {r.ShaderCount} shaders from {r.SourceFileCount} files; " +
                       $"PPtrs {r.PPtrsRepointed} re-pointed, {r.PPtrsNulled} nulled, {r.PPtrsAlreadyNull} already null; {r.Bundle.Length:N0} bytes");
        _out.WriteLine($"ms: prepare {r.PrepareMilliseconds}, template {r.TemplateMilliseconds}, read {r.ReadMilliseconds}, write {r.WriteMilliseconds}");

        Assert.Equal(243, r.ShaderCount);       // docs/27 §1.1
        Assert.Equal(7, r.SourceFileCount);
        Assert.Equal(88, r.PPtrsRepointed);     // docs/27 §3.5 / §5
        Assert.Equal(219, r.PPtrsNulled);
        Assert.Equal("2019.4.18f1", r.UnityVersion);

        // Byte-match literals: a loader must match these names (docs/06 exception).
        Assert.Contains("KSP/Bumped Specular (Mapped)", r.ShaderNames);
        Assert.Contains("KSP/Emissive/Bumped Specular", r.ShaderNames);
        Assert.Contains("KSP/Alpha/Cutoff", r.ShaderNames);
        Assert.Equal(242, r.ShaderNames.Distinct().Count()); // one name occurs twice

        // Plan 218: every index entry names its source file and path id.
        Assert.Equal(243, r.Index.Count);
        Assert.All(r.Index, e => { Assert.False(string.IsNullOrEmpty(e.SourceFile)); Assert.NotEqual(0, e.SourcePathId); });

        // The result reads back: one node, 244 objects (243 shaders + the AssetBundle), every one consumed exactly.
        var fb = UnityFs.Read(r.Bundle);
        var node = Assert.Single(fb.Nodes);
        Assert.StartsWith("CAB-", node.Path);
        var sf = SerializedFileReader.Read(node.Data, node.Path, InstallLayout.LoadCommonStrings(root)!);
        Assert.Equal(244, sf.Objects.Count);
        Assert.Equal(243, sf.Objects.Count(o => sf.ClassOf(o) == ShaderBundleBuilder.ShaderClassId));
        Assert.Equal(1, sf.Objects.Count(o => sf.ClassOf(o) == ShaderBundleBuilder.AssetBundleClassId));
    }

    [Fact]
    public void Cache_builds_once_then_hits_and_clears_stale_bundles()
    {
        var root = KspCorpus.InstallRoot;
        if (root == null) return;
        var cacheRoot = Path.Combine(Path.GetTempPath(), "periapsis-shader-cache-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var stale = Path.Combine(cacheRoot, ShaderBundleCache.Subdirectory, "part-shaders-0000000000000000.bundle");
            Directory.CreateDirectory(Path.GetDirectoryName(stale)!);
            File.WriteAllBytes(stale, new byte[] { 1 });

            var cold = ShaderBundleCache.GetOrBuild(root, cacheRoot);
            Assert.True(cold.Built);
            Assert.True(File.Exists(cold.BundlePath));
            Assert.False(File.Exists(stale));
            Assert.StartsWith(Path.GetFullPath(cacheRoot), Path.GetFullPath(cold.BundlePath));

            var warm = ShaderBundleCache.GetOrBuild(root, cacheRoot);
            Assert.False(warm.Built);
            Assert.Equal(cold.BundlePath, warm.BundlePath);
            Assert.Equal(cold.Key, warm.Key);
            Assert.Equal(243, warm.Index.Count);
            Assert.Equal(cold.Index, warm.Index);
            Assert.Contains(warm.Index, e => e.Name == "KSP/Bumped Specular (Mapped)");
            Assert.All(warm.Index, e => { Assert.False(string.IsNullOrEmpty(e.SourceFile)); Assert.NotEqual(0, e.SourcePathId); });
            Assert.Equal(243, warm.Index.Select(e => (e.SourceFile.ToLowerInvariant(), e.SourcePathId)).Distinct().Count());
            Assert.Equal(2, ShaderBundleCache.FormatVersion);
            _out.WriteLine($"cold {cold.ElapsedMilliseconds} ms, warm {warm.ElapsedMilliseconds} ms, {new FileInfo(cold.BundlePath).Length:N0} bytes");
        }
        finally
        {
            if (Directory.Exists(cacheRoot)) Directory.Delete(cacheRoot, true);
        }
    }
}
