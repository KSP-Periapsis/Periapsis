// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Xunit;

namespace Periapsis.Data.Tests;

[Trait("Tier", "Install")]
public sealed class ModFolderReport624Tests
{
    [InstallFact]
    public void ScanLines_counts_parts_and_flags_patch_nodes()
    {
        var (parts, patch) = ModFolderReport.ScanLines(new[]
        {
            "PART", "{", "  name = a", "  MODULE", "  {", "    name = x", "  }", "}",
            "PART {", "  name = b", "}",
            "// PART", "RESOURCE_DEFINITION { name = Foo }",
        });
        Assert.Equal(2, parts);
        Assert.False(patch);

        (parts, patch) = ModFolderReport.ScanLines(new[] { "@PART[a]:NEEDS[Foo]", "{", "  @mass = 2", "}" });
        Assert.Equal(0, parts);
        Assert.True(patch);
    }

    [InstallFact]
    public void Scan_reports_each_top_level_folder_and_marks_stock()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-624-" + Guid.NewGuid().ToString("N"));
        try
        {
            var squad = Directory.CreateDirectory(Path.Combine(root, "Squad", "Parts"));
            File.WriteAllText(Path.Combine(squad.FullName, "a.cfg"), "PART\n{\n name = a\n}\n");
            var mod = Directory.CreateDirectory(Path.Combine(root, "FakeMod", "Parts"));
            File.WriteAllText(Path.Combine(mod.FullName, "m.cfg"), "PART\n{\n name = m1\n}\nPART\n{\n name = m2\n}\n");
            File.WriteAllText(Path.Combine(mod.FullName, "p.cfg"), "@PART[a]\n{\n @mass = 3\n}\n");
            var plugins = Directory.CreateDirectory(Path.Combine(root, "FakeMod", "Plugins"));
            File.WriteAllBytes(Path.Combine(plugins.FullName, "Fake.dll"), new byte[] { 1 });

            Assert.True(ModFolderReport.HasModFolders(root));
            var report = ModFolderReport.Scan(root);

            Assert.Equal(new[] { "FakeMod", "Squad" }, report.Select(r => r.Folder).ToArray());
            var fake = report[0];
            Assert.False(fake.IsStock);
            Assert.Equal((2, 2, 1, 1), (fake.PartCount, fake.CfgFileCount, fake.PatchFileCount, fake.DllCount));
            var stock = report[1];
            Assert.True(stock.IsStock);
            Assert.Equal((1, 0, 0), (stock.PartCount, stock.PatchFileCount, stock.DllCount));
        }
        finally
        {
            Directory.Delete(root, true);
        }
    }

    [InstallFact]
    public void Stock_install_view_keeps_mod_folders_out_of_InstallRoot()
    {
        var real = KspCorpus.RealInstallRoot;
        var view = KspCorpus.InstallRoot;
        if (real == null || view == null)
            return;
        var folders = Directory.EnumerateDirectories(Path.Combine(view, "GameData")).Select(d => Path.GetFileName(d)!).ToArray();
        Assert.All(folders, f => Assert.True(ModFolderReport.IsStockFolder(f), f));
    }
}
