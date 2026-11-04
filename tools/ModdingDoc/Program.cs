// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Sim.Docs;

// Plan 1446: rewrites (--write) or checks (--check) the generated blocks of docs/42-modding-surface.md from the registries.
// Usage: ModdingDoc --write|--check [path-to-doc]   (default: docs/42-modding-surface.md found upward from the current folder)
var mode = args.Length > 0 ? args[0] : "--check";
// Plan 1477: ModdingDoc --mods-census <copy-root>                      prints the census of a mod test copy (no notes needed)
//            ModdingDoc --mods <copy-root> --write|--check [path-to-doc]   rewrites or checks docs/43-mod-compatibility.md
if (mode == "--mods-census" || mode == "--mods")
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: ModdingDoc --mods-census <copy-root> | --mods <copy-root> --write|--check [path]"); return 2; }
    var census = ModCompatibilityDoc.Census(args[1]);
    if (mode == "--mods-census")
    {
        foreach (var r in census)
            Console.WriteLine($"{r.Folder}\t{r.Name}\t{r.Version}\t{r.Parts}\t{r.PartsWithUnsupported}\t{string.Join(", ", r.UnsupportedModules.Select(m => m.Key + " (" + m.Value + ")"))}");
        return 0;
    }
    var action = args.Length > 2 ? args[2] : "--check";
    var docPath = args.Length > 3 ? args[3] : "";
    if (docPath.Length == 0)
    {
        var d = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (d != null && !File.Exists(Path.Combine(d.FullName, "docs", "43-mod-compatibility.md"))) d = d.Parent;
        if (d == null) { Console.Error.WriteLine("docs/43-mod-compatibility.md not found above the current folder"); return 2; }
        docPath = Path.Combine(d.FullName, "docs", "43-mod-compatibility.md");
    }
    var doc = File.ReadAllText(docPath);
    if (action == "--write")
    {
        File.WriteAllText(docPath, ModCompatibilityDoc.Apply(doc, census));
        Console.WriteLine("rewrote the generated block of " + docPath);
        return 0;
    }
    if (!ModCompatibilityDoc.IsStale(doc, census)) { Console.WriteLine("up to date"); return 0; }
    Console.Error.WriteLine("stale mod table (run tools/modding-doc.ps1 -Mods <copy-root> -Write)");
    return 1;
}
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
