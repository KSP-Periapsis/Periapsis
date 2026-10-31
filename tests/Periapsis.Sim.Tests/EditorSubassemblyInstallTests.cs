// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using System.Globalization;
using Periapsis.Data.Config;
using Periapsis.Data.Craft;
using Periapsis.Data.Scene;
using Periapsis.Data.Tests;
using Periapsis.Sim.Craft;
using Xunit.Abstractions;

namespace Periapsis.Sim.Tests;

/// <summary>Plan 751: the install's own subassembly files (<c>saves/&lt;game&gt;/Subassemblies/*.craft</c>) load as branches and are written again with the same parts, <c>pos</c> and stage numbers.</summary>
[Trait("Tier", "Install")]
public class EditorSubassemblyInstallTests
{
    private readonly ITestOutputHelper _out;

    public EditorSubassemblyInstallTests(ITestOutputHelper output) => _out = output;

    private static string Key(CraftPart part)
    {
        var pos = part.Position is { Length: 3 } p ? string.Join(",", p.Select(v => System.Math.Round(v, 2).ToString("0.##", CultureInfo.InvariantCulture))) : "";
        return $"{part.GetPartName()}|{pos}|{part.GetFirst("istg")}";
    }

    [InstallFact]
    public void The_installs_subassembly_files_load_and_rewrite_with_the_same_parts_places_and_stage_numbers()
    {
        var root = KspCorpus.InstallRootRequired;
        var (catalogue, _) = InstallCache.PartCatalogueFrom(Path.Combine(root, "GameData"));
        var files = Directory.EnumerateFiles(Path.Combine(root, "saves"), "*.craft", SearchOption.AllDirectories)
            .Where(f => string.Equals(Path.GetFileName(Path.GetDirectoryName(f)), "Subassemblies", StringComparison.OrdinalIgnoreCase)).ToList();
        _out.WriteLine($"install subassembly files: {files.Count}");
        if (files.Count == 0)
            return;
        var failures = new List<string>();
        int blocked = 0, rewrittenOk = 0;
        foreach (var file in files)
        {
            var label = Path.GetRelativePath(root, file);
            var original = CraftDocument.Parse(ConfigParser.ParseFile(file).File!);
            var branch = EditorSubassembly.Instantiate(file, catalogue, out var problem);
            if (branch is null)
            {
                // A file naming a mod part the install lacks (the Rover's phased-array antenna) is refused with the reason, never attached.
                if (problem.Contains("not installed", StringComparison.Ordinal) && SubassemblyLibrary.List(Path.GetDirectoryName(file)!, catalogue).Any(i => i.Path == file && i.Problem == problem))
                {
                    blocked++;
                    _out.WriteLine($"{label}: refused: {problem}");
                    continue;
                }
                failures.Add($"{label}: {problem}");
                continue;
            }
            rewrittenOk++;
            if (branch.Entries.Count != original.Parts.Count)
                failures.Add($"{label}: {branch.Entries.Count} entries of {original.Parts.Count} parts");

            var draft = EditorCraftFiles.Load(file, catalogue, out _, out var error);
            Assert.NotNull(draft);
            var rewritten = EditorSubassembly.Extract(draft!, draft!.RootEntryId!, catalogue, branch.Name, "");
            var before = original.Parts.Select(Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
            var after = rewritten.Parts.Select(Key).OrderBy(k => k, StringComparer.Ordinal).ToList();
            if (!before.SequenceEqual(after))
                failures.Add($"{label}: parts, places or stages differ: {string.Join(" / ", before.Except(after))} -> {string.Join(" / ", after.Except(before))}");
            var maxBefore = original.Parts.Select(p => int.TryParse(p.GetFirst("istg"), out var s) ? s : -1).Max();
            var maxAfter = rewritten.Parts.Select(p => int.TryParse(p.GetFirst("istg"), out var s) ? s : -1).Max();
            if (maxBefore != maxAfter)
                failures.Add($"{label}: highest stage {maxBefore} -> {maxAfter}");
            _out.WriteLine($"{label}: {original.Parts.Count} parts, highest stage {maxBefore}, root {branch.RootPartName}");
        }
        _out.WriteLine($"of {files.Count} files: {rewrittenOk} rewritten with the same parts, places and stages; {blocked} refused for a missing part");
        Assert.True(failures.Count == 0, string.Join("\n", failures));
        Assert.Equal(files.Count, rewrittenOk + blocked);
    }
}
