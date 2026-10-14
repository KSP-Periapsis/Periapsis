// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 189: a built player only contains shaders referenced by build scenes or listed in
/// <c>GraphicsSettings.asset</c> <c>m_AlwaysIncludedShaders</c>. Any <c>Shader.Find("name")</c> in code for a
/// shader that is not listed returns null in a player (the player crashed on load because of this). This test
/// collects every literal <c>Shader.Find</c> name under unity/Assets and requires the shader to be listed.
/// </summary>
public class AlwaysIncludedShadersTests
{
    private const string BuiltInGuid = "0000000000000000f000000000000000";

    private static readonly Dictionary<string, int> BuiltIns = new(StringComparer.Ordinal)
    {
        ["Diffuse"] = 7,
        ["Legacy Shaders/Particles/Additive"] = 200,
        ["Skybox/6 Sided"] = 104,
        ["Sprites/Default"] = 10753,
        ["Standard"] = 46,
        ["Unlit/Color"] = 10755,
        ["Unlit/Texture"] = 10752,
        ["Unlit/Transparent"] = 10750,
    };

    private static string FindUnityDir()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, "unity");
            if (File.Exists(Path.Combine(candidate, "ProjectSettings", "GraphicsSettings.asset")))
                return candidate;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("could not locate unity/ProjectSettings from " + AppContext.BaseDirectory);
    }

    [Fact]
    public void EveryShaderFindName_IsInAlwaysIncludedShaders()
    {
        var unity = FindUnityDir();
        var assets = Path.Combine(unity, "Assets");

        // 1. literal names passed to Shader.Find
        var findRegex = new Regex("Shader\\s*\\.\\s*Find\\s*\\(\\s*\"([^\"]+)\"");
        var names = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var cs in Directory.EnumerateFiles(assets, "*.cs", SearchOption.AllDirectories))
            foreach (Match m in findRegex.Matches(File.ReadAllText(cs)))
                names.Add(m.Groups[1].Value);

        // project shaders: declared name -> guid
        var declRegex = new Regex("^\\s*Shader\\s+\"([^\"]+)\"", RegexOptions.Multiline);
        var guidRegex = new Regex("guid:\\s*([0-9a-f]{32})");
        var projectShaders = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var sh in Directory.EnumerateFiles(assets, "*.shader", SearchOption.AllDirectories))
        {
            var decl = declRegex.Match(File.ReadAllText(sh));
            var metaPath = sh + ".meta";
            if (!decl.Success || !File.Exists(metaPath)) continue;
            var guid = guidRegex.Match(File.ReadAllText(metaPath));
            if (guid.Success) projectShaders[decl.Groups[1].Value] = guid.Groups[1].Value;
        }

        var settings = File.ReadAllText(Path.Combine(unity, "ProjectSettings", "GraphicsSettings.asset"));
        var listed = new HashSet<(int FileId, string Guid)>();
        var entryRegex = new Regex("-\\s*\\{fileID:\\s*(\\d+),\\s*guid:\\s*([0-9a-f]{32}),\\s*type:\\s*\\d+\\}");
        var start = settings.IndexOf("m_AlwaysIncludedShaders:", StringComparison.Ordinal);
        Assert.True(start >= 0, "m_AlwaysIncludedShaders not found");
        var end = settings.IndexOf("m_PreloadedShaders", start, StringComparison.Ordinal);
        if (end < 0) end = settings.Length;
        foreach (Match m in entryRegex.Matches(settings.Substring(start, end - start)))
            listed.Add((int.Parse(m.Groups[1].Value), m.Groups[2].Value));

        var missing = new List<string>();
        var unknown = new List<string>();
        foreach (var name in names)
        {
            if (projectShaders.TryGetValue(name, out var guid))
            {
                if (!listed.Contains((4800000, guid))) missing.Add($"{name} (project shader, guid {guid})");
            }
            else if (BuiltIns.TryGetValue(name, out var fileId))
            {
                if (!listed.Contains((fileId, BuiltInGuid))) missing.Add($"{name} (built-in, fileID {fileId})");
            }
            else
            {
                unknown.Add(name);
            }
        }

        Assert.True(missing.Count == 0,
            "Shader.Find names missing from GraphicsSettings m_AlwaysIncludedShaders: " + string.Join("; ", missing));
        Assert.True(unknown.Count == 0,
            "Shader.Find names that are neither a project shader nor in the built-in table (add to the table deliberately): "
            + string.Join("; ", unknown));
    }
}
