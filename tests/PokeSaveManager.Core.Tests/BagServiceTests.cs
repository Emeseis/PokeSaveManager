using PKHeX.Core;
using PokeSaveManager.Core.Bag;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class BagServiceTests
{
    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void AllGen1To5Saves_ExposePouchesAndValidOptions(string fileName)
    {
        var session = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);
        var pouches = BagService.GetPouches(session.SaveFile);

        Assert.NotEmpty(pouches);
        var firstPouchOptions = BagService.GetValidItemOptions(session.SaveFile, 0);
        Assert.NotEmpty(firstPouchOptions);
    }

    [Fact]
    public void Emerald_AddAdjustSortRemove_PersistsThroughRoundTrip()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");

        var pouches = BagService.GetPouches(session.SaveFile);
        var ballsIndex = pouches.ToList().FindIndex(p => p.Type == InventoryType.Balls);
        Assert.True(ballsIndex >= 0);

        var validBalls = BagService.GetValidItemOptions(session.SaveFile, ballsIndex);
        var ultraBall = validBalls.First(o => o.Name.Contains("Ultra Ball", StringComparison.OrdinalIgnoreCase));

        var added = BagService.TryAddItem(session, ballsIndex, ultraBall.Id, 15, out var error);
        Assert.True(added, error);
        Assert.True(session.IsDirty);

        var itemsAfterAdd = BagService.GetItems(session.SaveFile, ballsIndex);
        var entry = Assert.Single(itemsAfterAdd, i => i.ItemId == ultraBall.Id);
        Assert.True(entry.Count >= 15);

        BagService.SetItemCount(session, ballsIndex, entry.SlotIndex, 42);
        BagService.SortPouch(session, ballsIndex, BagSortMode.Name, descending: false);

        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "emerald.sav");
        var reloadedItems = BagService.GetItems(reloaded.SaveFile, ballsIndex);
        var reloadedUltra = Assert.Single(reloadedItems, i => i.ItemId == ultraBall.Id);
        Assert.Equal(42, reloadedUltra.Count);

        BagService.RemoveSlot(reloaded, ballsIndex, reloadedUltra.SlotIndex);
        Assert.DoesNotContain(BagService.GetItems(reloaded.SaveFile, ballsIndex), i => i.ItemId == ultraBall.Id);
    }

    [Fact]
    public void Platinum_KeyItemsPouch_RejectsBulkMaxCounts()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "platinum.sav");

        var pouches = BagService.GetPouches(session.SaveFile);
        var keyIndex = pouches.ToList().FindIndex(p => p.IsKeyItems);
        Assert.True(keyIndex >= 0);

        var ok = BagService.TrySetAllExistingCounts(session, keyIndex, 99, out var error);
        Assert.False(ok);
        Assert.NotNull(error);
    }
}
