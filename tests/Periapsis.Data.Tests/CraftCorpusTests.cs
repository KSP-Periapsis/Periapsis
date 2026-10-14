// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;

namespace Periapsis.Data.Tests;

public class CraftCorpusTests
{
    [Fact]
    public void ValidateAll_temp_root_pass_and_fail()
    {
        var root = Path.Combine(Path.GetTempPath(), "periapsis-craft-corpus-" + Guid.NewGuid().ToString("N"));
        try
        {
            var ships = Path.Combine(root, "Ships", "VAB");
            Directory.CreateDirectory(ships);
            File.WriteAllText(Path.Combine(ships, "good.craft"), """
                ship = Good
                PART
                {
                	part = foo_1
                }
                """);
            File.WriteAllText(Path.Combine(ships, "bad.craft"), """
                ship = Bad
                PART
                {
                	pos = 0,0,0
                }
                """);

            var results = CraftCorpus.ValidateAll(root);
            var (total, pass, fail, totalParts) = CraftCorpus.Summarize(results);

            Assert.Equal(2, total);
            Assert.Equal(1, pass);
            Assert.Equal(1, fail);
            Assert.Equal(1, totalParts);
            Assert.Contains(results, r => r.Success && r.PartCount == 1);
            Assert.Contains(results, r => !r.Success && r.Error is not null);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best effort */ }
        }
    }
}
