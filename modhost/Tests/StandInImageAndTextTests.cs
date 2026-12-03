// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using UnityEngine;

namespace Periapsis.ModHost.Native.Tests;

/// <summary>
/// Plan 1625 goal 4: the census items added this slice: image conversion (PNG both ways), material textures by name and by id, the text component's
/// label, interior props and modules, and the value types (bounds, the shortest rotation, plane projection).
/// </summary>
[Collection("NativeWorld")]
public sealed class StandInImageAndTextTests
{
    [Fact]
    public void A_texture_survives_a_png_round_trip()
    {
        var t = new Texture2D(3, 2);
        t.SetPixel(0, 0, new Color(1f, 0f, 0f, 1f));
        t.SetPixel(2, 1, new Color(0f, 0f, 1f, 0.5f));
        var png = t.EncodeToPNG();
        Assert.Equal(new byte[] { 137, 80, 78, 71 }, png[..4]);
        var back = new Texture2D(1, 1);
        Assert.True(back.LoadImage(png));
        Assert.Equal(3, back.width);
        Assert.Equal(2, back.height);
        Assert.Equal(new Color32(255, 0, 0, 255), back.GetPixels32()[0]); // bottom left stays bottom left
        Assert.Equal(new Color32(0, 0, 255, 128), back.GetPixels32()[5]);
        Assert.False(back.LoadImage(new byte[] { 1, 2, 3 }));
        Assert.Equal(3, back.width); // unchanged on a refused image
    }

    /// <summary>Plan 1647: a 4-bit palette image with a transparency entry (the screen fonts' format) reads with its palette and alpha.</summary>
    [Fact]
    public void A_four_bit_palette_png_reads()
    {
        // 3 x 2 pixels, indices (top row) 0 1 2, (bottom row) 2 1 0; palette white, red, blue; index 0 transparent.
        var rows = new byte[] { 0, 0x01, 0x20, 0, 0x21, 0x00 }; // filter byte, then two pixels a byte (high nibble first)
        byte[] Chunk(string type, byte[] body)
        {
            var o = new byte[12 + body.Length]; // the reader does not check the CRC, left 0
            System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(o, body.Length);
            System.Text.Encoding.ASCII.GetBytes(type).CopyTo(o, 4);
            body.CopyTo(o, 8);
            return o;
        }
        using var z = new MemoryStream();
        using (var zs = new System.IO.Compression.ZLibStream(z, System.IO.Compression.CompressionLevel.Optimal, true))
            zs.Write(rows);
        var png = new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }
            .Concat(Chunk("IHDR", new byte[] { 0, 0, 0, 3, 0, 0, 0, 2, 4, 3, 0, 0, 0 }))
            .Concat(Chunk("PLTE", new byte[] { 255, 255, 255, 255, 0, 0, 0, 0, 255 }))
            .Concat(Chunk("tRNS", new byte[] { 0 }))
            .Concat(Chunk("IDAT", z.ToArray()))
            .Concat(Chunk("IEND", Array.Empty<byte>())).ToArray();
        var t = new Texture2D(1, 1);
        Assert.True(t.LoadImage(png));
        Assert.Equal(3, t.width);
        Assert.Equal(2, t.height);
        var px = t.GetPixels32(); // bottom row first
        Assert.Equal(new Color32(0, 0, 255, 255), px[0]);
        Assert.Equal(new Color32(255, 0, 0, 255), px[1]);
        Assert.Equal(new Color32(255, 255, 255, 0), px[2]);
        Assert.Equal(new Color32(255, 255, 255, 0), px[3]);
        Assert.Equal(new Color32(0, 0, 255, 255), px[5]);
    }

    [Fact]
    public void Material_textures_and_value_types()
    {
        var m = new Material(Shader.Find("test"));
        var tex = new Texture2D(1, 1) { name = "t" };
        m.SetTexture("_MainTex", tex);
        Assert.Same(tex, m.mainTexture);
        var id = Shader.PropertyToID("_Emissive");
        Assert.Equal(id, Shader.PropertyToID("_Emissive"));
        m.SetTexture(id, tex);
        Assert.Same(tex, m.GetTexture("_Emissive"));
        m.SetTextureOffset("_MainTex", new Vector2(0.5f, 0f));
        Assert.Equal(0.5f, m.GetTextureOffset("_MainTex").x, 6);
        Assert.Equal(1f, m.GetTextureScale("_MainTex").y, 6);

        var b = new Bounds(Vector3.zero, new Vector3(2f, 2f, 2f));
        b.Encapsulate(new Vector3(3f, 0f, 0f));
        Assert.Equal(4f, b.size.x, 5);
        Assert.True(b.Contains(new Vector3(2.5f, 0.5f, 0f)));
        var q = Quaternion.FromToRotation(Vector3.up, Vector3.right);
        var r = q * Vector3.up;
        Assert.Equal(1f, r.x, 5);
        Assert.Equal(0f, r.y, 5);
        var p = Vector3.ProjectOnPlane(new Vector3(1f, 2f, 3f), Vector3.up);
        Assert.Equal(0f, p.y, 6);
        Assert.Equal(0, LayerMask.NameToLayer("Default"));
        Assert.Equal(0.5f, Color.gray.r, 6);
    }

    [Fact]
    public void A_text_component_reads_as_a_label_and_interior_props_find_their_models()
    {
        var go = new GameObject("label");
        var text = go.AddComponent<TMPro.TextMeshProUGUI>();
        text.text = "Hello\nthere";
        text.fontSize = 10f;
        text.alignment = TMPro.TextAlignmentOptions.Center;
        Assert.Equal(24f, text.preferredHeight, 3);
        var label = (Periapsis.ModHost.Native.Gui.IPeriapsisLabel)text;
        Assert.Equal("Hello\nthere", label.PeriapsisText);
        Assert.Equal(4, label.PeriapsisAlignment); // middle centre

        var prop = new GameObject("prop").AddComponent<InternalProp>();
        var child = new GameObject("screen");
        child.transform.SetParent(prop.transform);
        Assert.Same(child.transform, prop.FindModelTransform("screen"));
        Assert.Null(prop.AddModule(new ConfigNode("MODULE")));
    }
}
