// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Model;

namespace Periapsis.Data.Scene;

/// <summary>
/// The skin of one figure mesh (plan 348, docs/30 section 3): per-vertex bone indices and weights from the mesh's stream-2 channels (12 BlendWeight, 13 BlendIndices),
/// and one bind pose per bone. A channel pair of dimension 4 is four (weight, index) pairs per vertex, dimension 2 two, and dimension 1 with no weight channel a rigid binding
/// to one bone with weight 1 (docs/30 section 3). The result is in the shape <see cref="SkinData"/> has for a <c>.mu</c> skin: four pairs per vertex, one row-major 4x4 bind pose per bone (translation in the last column).
/// </summary>
public static class CrewFigureSkin
{
    private const int BlendWeightChannel = 12;
    private const int BlendIndicesChannel = 13;

    /// <summary>The skin, or null when the mesh carries no bone indices or its bind poses do not match <paramref name="boneNames"/>.</summary>
    public static SkinData? Build(SceneMesh mesh, SceneMeshGeometry geometry, string[] boneNames)
    {
        var bindBytes = mesh.BindPose;
        if (bindBytes.Length != boneNames.Length * 64 || boneNames.Length == 0)
            return null;
        if (!geometry.Channels.TryGetValue(BlendIndicesChannel, out var indices) || indices.Values.Length == 0)
            return null;
        geometry.Channels.TryGetValue(BlendWeightChannel, out var weightsChannel);

        var vertexCount = (int)geometry.VertexCount;
        var dim = indices.ComponentCount;
        var weights = new float[vertexCount * 4];
        var bones = new int[vertexCount * 4];
        var hasWeights = weightsChannel is { Values.Length: > 0 };
        for (var v = 0; v < vertexCount; v++)
        {
            var count = Math.Min(dim, 4);
            for (var k = 0; k < count; k++)
            {
                bones[v * 4 + k] = (int)indices.Values[v * dim + k];
                weights[v * 4 + k] = hasWeights ? weightsChannel!.Values[v * weightsChannel.ComponentCount + k] : (k == 0 ? 1f : 0f);
            }
        }

        // The stored bind pose is row-major with the translation in the last column: element (row, column) of bone b is at 16 b + 4 row + column. The same order as a <c>.mu</c>
        // skin's, so the values are copied as they are (docs/30 section 3, open question 2: the world-transform oracle in CrewFigure348Tests, rotation part within 2.4e-5 on 77 bones).
        var bind = new float[boneNames.Length * 16];
        for (var i = 0; i < bind.Length; i++)
            bind[i] = BitConverter.ToSingle(bindBytes, i * 4);
        return new SkinData(boneNames, weights, bones, bind);
    }
}
