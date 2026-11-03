// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Docs;

// Plan 1446: rewrites (--write) or checks (--check) the generated blocks of docs/42-modding-surface.md from the registries.
// Usage: ModdingDoc --write|--check [path-to-doc]   (default: docs/42-modding-surface.md found upward from the current folder)
var mode = args.Length > 0 ? args[0] : "--check";
string path;
if (args.Length > 1) path = args[1];
else
{
    var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
    while (dir != null && !File.Exists(Path.Combine(dir.FullName, "docs", "42-modding-surface.md"))) dir = dir.Parent;
    if (dir == null) { Console.Error.WriteLine("docs/42-modding-surface.md not found above the current folder"); return 2; }
    path = Path.Combine(dir.FullName, "docs", "42-modding-surface.md");
}
var text = File.ReadAllText(path);
switch (mode)
{
    case "--write":
        File.WriteAllText(path, ModdingSurfaceDoc.Apply(text));
        Console.WriteLine("rewrote the generated blocks of " + path);
        return 0;
    case "--check":
        var stale = ModdingSurfaceDoc.Stale(text);
        if (stale.Count == 0) { Console.WriteLine("up to date"); return 0; }
        Console.Error.WriteLine("stale blocks: " + string.Join(", ", stale) + " (run tools/modding-doc.sh --write)");
        return 1;
    default:
        Console.Error.WriteLine("usage: ModdingDoc --write|--check [path]");
        return 2;
}
