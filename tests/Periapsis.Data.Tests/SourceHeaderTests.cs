// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Text;

namespace Periapsis.Data.Tests;

/// <summary>
/// Plan 243: every project-authored source file starts with the SPDX and copyright lines that match <c>NOTICE</c>
/// (<c>AGENTS.md</c>, Hard rules). Third-party content and the temporary analysis tools are excluded.
/// </summary>
public class SourceHeaderTests
{
    private const string Spdx = "SPDX-License-Identifier: Apache-2.0";
    private const string Copyright = "Copyright 2026 Onack and the Periapsis contributors";

    private static readonly string[] Roots = { "sim", "data", "tests", "tools", "unity", ".githooks" };
    private static readonly string[] Extensions = { ".cs", ".shader", ".cginc", ".hlsl", ".ps1", ".sh", ".py" };
    private static readonly string[] SkippedSegments =
    {
        "/bin/", "/obj/", "/unity/Library/", "/unity/Temp/", "/unity/Logs/", "/unity/Assets/TextMesh Pro/",
        "/docs/analysis-tools/",
    };

    [Fact]
    public void EveryProjectSourceFile_StartsWithTheLicenceHeader()
    {
        var root = FindRepoRoot();
        var checkedCount = 0;
        var missing = new List<string>();
        foreach (var top in Roots)
        {
            var dir = Path.Combine(root, top);
            if (!Directory.Exists(dir)) continue;
            foreach (var path in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                var rel = "/" + Path.GetRelativePath(root, path).Replace('\\', '/');
                if (SkippedSegments.Any(s => rel.Contains(s, StringComparison.Ordinal))) continue;
                var isHook = rel.StartsWith("/.githooks/", StringComparison.Ordinal);
                if (!isHook && !Extensions.Contains(Path.GetExtension(path).ToLowerInvariant())) continue;
                checkedCount++;
                if (!HasHeader(path)) missing.Add(rel.TrimStart('/'));
            }
        }

        Assert.True(checkedCount > 0, "no source files found under " + root);
        Assert.True(missing.Count == 0,
            $"{missing.Count} of {checkedCount} files lack the header:\n" + string.Join("\n", missing.Take(50)));
    }

    private static bool HasHeader(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var start = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF ? 3 : 0;
        // Latin-1 keeps every byte, so files in a legacy encoding still read; the header itself is ASCII.
        var text = Encoding.Latin1.GetString(bytes, start, Math.Min(bytes.Length - start, 1024));
        var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        if (lines.Count > 0 && lines[0].StartsWith("#!", StringComparison.Ordinal)) lines.RemoveAt(0);
        return lines.Count >= 2
            && lines[0].EndsWith(Spdx, StringComparison.Ordinal) && IsComment(lines[0])
            && lines[1].EndsWith(Copyright, StringComparison.Ordinal) && IsComment(lines[1]);
    }

    private static bool IsComment(string line)
        => line.StartsWith("// ", StringComparison.Ordinal) || line.StartsWith("# ", StringComparison.Ordinal);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "Periapsis.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("Periapsis.sln not found above " + AppContext.BaseDirectory);
    }
}
