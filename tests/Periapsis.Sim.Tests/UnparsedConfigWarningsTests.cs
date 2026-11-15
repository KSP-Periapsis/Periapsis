// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Content;
using Periapsis.Data.Tests;
using Periapsis.Sim.Presentation;
using Xunit;

namespace Periapsis.Sim.Tests;

/// <summary>
/// Plan 1711: a config file that does not parse is named at boot (file and the parser's message) and left out of the database, never tolerated.
/// The three broken files of the modded corpus (an unclosed node at end of file in each) are the real cases; this fixture is their shape.
/// </summary>
public sealed class UnparsedConfigWarningsTests
{
    [Fact]
    public void Each_unparsed_file_is_named_with_its_error_and_good_files_are_not()
    {
        var root = Path.Combine(TestTemp.Root, "periapsis-1711-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "ModA"));
            File.WriteAllText(Path.Combine(root, "ModA", "good.cfg"), "PART\n{\n  name = good\n}\n");
            File.WriteAllText(Path.Combine(root, "ModA", "broken.cfg"), "PART\n{\n  name = broken\n  MODULE\n  {\n    name = ModuleX\n  }\n");
            var database = ConfigDatabase.Build(root, applyPatches: false);

            var lines = BootstrapData.UnparsedFileWarnings(database);

            var line = Assert.Single(lines);
            Assert.StartsWith("[Periapsis] Config file not loaded (parse error): ModA/broken.cfg: ", line, StringComparison.Ordinal);
            Assert.Contains("Unclosed node 'PART'", line, StringComparison.Ordinal);
            Assert.DoesNotContain("good.cfg", string.Join("\n", lines), StringComparison.Ordinal);
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public void A_clean_database_has_no_unparsed_warnings()
    {
        var root = Path.Combine(TestTemp.Root, "periapsis-1711-clean-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "a.cfg"), "PART\n{\n  name = a\n}\n");
            Assert.Empty(BootstrapData.UnparsedFileWarnings(ConfigDatabase.Build(root, applyPatches: false)));
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
