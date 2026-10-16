// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
namespace Periapsis.Mods.Fixtures;

/// <summary>Writes the demo mods under <c>&lt;root&gt;/mods</c> (plan 288). The folder names sort so that failing mods come before and after the good one. (One plugin id is one plugin, so the clash mod loads before the step mod that shares its DLL.)</summary>
public static class ModFixtures
{
    public const string GoodMod = "b-demo";
    public const string GltfFile = "demo-part.gltf";
    public const string ShaderFile = "demo-part.gdshader";

    /// <summary>The text shader of the demo mod: unshaded, one tint uniform (the test reads the tint back from the picture).</summary>
    public const string ShaderText =
        "shader_type spatial;\nrender_mode unshaded;\nuniform vec3 tint : source_color = vec3(0.9, 0.1, 0.1);\nvoid fragment() {\n\tALBEDO = tint;\n}\n";

    /// <summary>Mod folders and the plugin each holds: the folder, the file, whether <c>mode.txt</c> is written (and its text).</summary>
    public static readonly (string Folder, string Dll, string? Mode)[] Plugins =
    {
        ("a-fail-load", "Periapsis.Mods.ThrowingPlugin.dll", "load"),
        (GoodMod, "Periapsis.Mods.DemoPlugin.dll", null),
        ("bb-fail-clash", "Periapsis.Mods.ThrowingPlugin.dll", "clash"),
        ("c-fail-step", "Periapsis.Mods.ThrowingPlugin.dll", "step"),
        ("d-fail-level", "Periapsis.Mods.FuturePlugin.dll", null),
        ("e-fail-corrupt", "Periapsis.Mods.Corrupt.dll", null),
    };

    /// <summary>Writes every mod folder under a fresh <c>mods</c> folder in <paramref name="root"/> and returns its path.</summary>
    public static string Write(string root)
    {
        var mods = Path.Combine(root, "mods");
        if (Directory.Exists(mods))
            Directory.Delete(mods, true);
        var built = Path.GetDirectoryName(typeof(ModFixtures).Assembly.Location)!;
        foreach (var (folder, dll, mode) in Plugins)
        {
            var dir = Path.Combine(mods, folder);
            var plugins = Path.Combine(dir, "plugins");
            Directory.CreateDirectory(plugins);
            if (dll == "Periapsis.Mods.Corrupt.dll")
                File.WriteAllBytes(Path.Combine(plugins, dll), new byte[] { 0x4D, 0x5A, 0x90, 0x00, 1, 2, 3, 4, 5, 6, 7, 8 }); // looks like a PE header, is not a managed assembly
            else
                File.Copy(Path.Combine(built, dll), Path.Combine(plugins, dll));
            if (mode is not null)
                File.WriteAllText(Path.Combine(dir, "mode.txt"), mode);
        }

        var assets = Path.Combine(mods, GoodMod, "assets");
        Directory.CreateDirectory(assets);
        File.WriteAllText(Path.Combine(assets, GltfFile), DemoGltf.CubeJson());
        File.WriteAllText(Path.Combine(assets, ShaderFile), ShaderText);
        return mods;
    }
}
