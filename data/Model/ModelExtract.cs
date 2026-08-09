using Periapsis.Data.Texture;

namespace Periapsis.Data.Model;

/// <summary>One triangle submesh (docs/02 §8.5).</summary>
public sealed class SubmeshData
{
    public SubmeshData(int[] indices) => Indices = indices ?? throw new ArgumentNullException(nameof(indices));
    public int[] Indices { get; }
}

/// <summary>
/// Neutral mesh DTO (no Unity types). Positions are xyz float triples interleaved.
/// </summary>
public sealed class MeshData
{
    public MeshData(
        float[] positions,
        IReadOnlyList<SubmeshData> submeshes,
        float[]? normals = null,
        float[]? tangents = null,
        float[]? uv0 = null,
        float[]? uv1 = null)
    {
        Positions = positions ?? throw new ArgumentNullException(nameof(positions));
        Submeshes = submeshes ?? throw new ArgumentNullException(nameof(submeshes));
        Normals = normals;
        Tangents = tangents;
        Uv0 = uv0;
        Uv1 = uv1;
    }

    /// <summary>Interleaved xyz (length = vertexCount × 3).</summary>
    public float[] Positions { get; }
    public float[]? Normals { get; }
    /// <summary>Interleaved xyzw (vertexCount × 4) when present.</summary>
    public float[]? Tangents { get; }
    public float[]? Uv0 { get; }
    public float[]? Uv1 { get; }
    public IReadOnlyList<SubmeshData> Submeshes { get; }

    public int VertexCount => Positions.Length / 3;
    public int IndexCount => Submeshes.Sum(s => s.Indices.Length);
}

/// <summary>Material property kinds from docs/02 §7.1 type tags.</summary>
public enum MaterialPropertyKind
{
    Color = 0,
    ScalarEnum = 2,
    Scalar = 3,
    Texture = 4,
    Unknown = -1,
}

/// <summary>One material property (shader property list for format v4–5).</summary>
public sealed class MaterialProperty
{
    public MaterialProperty(string name, MaterialPropertyKind kind, float[]? floats = null, int? textureIndex = null)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Kind = kind;
        Floats = floats;
        TextureIndex = textureIndex;
    }

    public string Name { get; }
    public MaterialPropertyKind Kind { get; }
    public float[]? Floats { get; }
    public int? TextureIndex { get; }
}

/// <summary>Neutral material DTO.</summary>
public sealed class MaterialData
{
    public MaterialData(
        string? name,
        string? shaderName,
        IReadOnlyList<MaterialProperty> properties,
        int? shaderIndex = null)
    {
        Name = name;
        ShaderName = shaderName;
        Properties = properties ?? Array.Empty<MaterialProperty>();
        ShaderIndex = shaderIndex;
    }

    public string? Name { get; }
    public string? ShaderName { get; }
    /// <summary>Old-format shader index (v0–3) when name string absent.</summary>
    public int? ShaderIndex { get; }
    public IReadOnlyList<MaterialProperty> Properties { get; }

    /// <summary>Texture table index bound to <c>_MainTex</c> when present.</summary>
    public int? MainTexIndex
    {
        get
        {
            foreach (var p in Properties)
            {
                if (p.Kind == MaterialPropertyKind.Texture
                    && string.Equals(p.Name, "_MainTex", StringComparison.Ordinal)
                    && p.TextureIndex is int i)
                    return i;
            }

            return null;
        }
    }
}

/// <summary>Extracted model: meshes, materials, texture table strings.</summary>
public sealed class ModelExtract
{
    public ModelExtract(
        string? modelName,
        uint version,
        IReadOnlyList<MeshData> meshes,
        IReadOnlyList<MaterialData> materials,
        IReadOnlyList<string> textureRefs)
    {
        ModelName = modelName;
        Version = version;
        Meshes = meshes ?? Array.Empty<MeshData>();
        Materials = materials ?? Array.Empty<MaterialData>();
        TextureRefs = textureRefs ?? Array.Empty<string>();
    }

    public string? ModelName { get; }
    public uint Version { get; }
    public IReadOnlyList<MeshData> Meshes { get; }
    public IReadOnlyList<MaterialData> Materials { get; }
    /// <summary>Raw texture table filenames (order = index).</summary>
    public IReadOnlyList<string> TextureRefs { get; }

    public int TotalVertices => Meshes.Sum(m => m.VertexCount);
    public int TotalIndices => Meshes.Sum(m => m.IndexCount);

    /// <summary>
    /// Resolve texture refs and fill <see cref="ResolvedTexturePaths"/> via <see cref="TextureResolver"/>.
    /// </summary>
    public IReadOnlyList<TextureResolveResult> ResolveTextures(string modelDirectory)
    {
        ArgumentException.ThrowIfNullOrEmpty(modelDirectory);
        var list = new List<TextureResolveResult>(TextureRefs.Count);
        foreach (var r in TextureRefs)
            list.Add(TextureResolver.Resolve(modelDirectory, r));
        return list;
    }

    /// <summary>Main texture ref string for a material, if table index is valid.</summary>
    public string? MainTextureRef(MaterialData material)
    {
        ArgumentNullException.ThrowIfNull(material);
        if (material.MainTexIndex is not int i || i < 0 || i >= TextureRefs.Count)
            return null;
        return TextureRefs[i];
    }
}
