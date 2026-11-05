// SPDX-License-Identifier: Apache-2.0
// Copyright 2026 Onack and the Periapsis contributors
using Periapsis.Data.Craft;
using Xunit;

namespace Periapsis.Data.Tests;

/// <summary>Plan 1488: deleting a saved craft from the load list.</summary>
public class CraftDeletionTests
{
    private static string Temp() => Path.Combine(Path.GetTempPath(), "craftdel1488-" + Guid.NewGuid().ToString("N"));

    [Fact]
    public void A_game_craft_is_deleted_with_its_thumbnail_and_a_stock_craft_is_not()
    {
        var root = Temp();
        try
        {
            var vab = Path.Combine(root, "Ships", "VAB");
            var thumbs = Path.Combine(root, "Ships", CraftThumbnails.FolderName, "VAB");
            Directory.CreateDirectory(vab);
            Directory.CreateDirectory(thumbs);
            var craft = Path.Combine(vab, "Mine.craft");
            File.WriteAllText(craft, "ship = Mine");
            File.WriteAllText(Path.Combine(thumbs, "Mine.png"), "x");
            File.WriteAllText(Path.Combine(vab, "Other.craft"), "ship = Other");

            var stock = new CraftListEntry("Stock", Path.Combine(vab, "Other.craft"), CraftSource.Install, CraftFacility.Vab, DateTime.UtcNow);
            Assert.False(CraftDeletion.CanDelete(stock));
            Assert.False(CraftDeletion.Delete(stock));
            Assert.True(File.Exists(stock.Path));

            var own = new CraftListEntry("Mine", craft, CraftSource.Game, CraftFacility.Vab, DateTime.UtcNow);
            Assert.True(CraftDeletion.CanDelete(own));
            Assert.True(CraftDeletion.Delete(own));
            Assert.False(File.Exists(craft));
            Assert.False(File.Exists(Path.Combine(thumbs, "Mine.png")));
            Assert.False(CraftDeletion.Delete(own)); // already gone
        }
        finally
        {
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
