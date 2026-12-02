using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class LegalityReportServiceTests
{
    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("POKEMON LEAF_BPGE-0.sav")]
    public async Task ScanAsync_AuditsAllOccupiedSlotsQuicklyAndAccurately(string fixtureName)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fixtureName);
        var session = SaveSession.OpenFromBytes(bytes, fixtureName);
        var service = new LegalityReportService();
        var reportedBoxes = new List<int>();
        var progress = new Progress<LegalityScanProgress>(p => reportedBoxes.Add(p.CurrentBox));

        var summary = await service.ScanAsync(session, progress);

        Assert.NotEmpty(summary.Entries);
        Assert.Equal(summary.Entries.Count, summary.LegalCount + summary.FishyCount + summary.IllegalCount);
        Assert.True(summary.ElapsedMs < 2000, $"Scan de {fixtureName} demorou {summary.ElapsedMs:F1} ms.");

        foreach (var entry in summary.Entries)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.SpeciesName));
            Assert.False(string.IsNullOrWhiteSpace(entry.Location));
            Assert.False(string.IsNullOrWhiteSpace(entry.SpritePath));

            if (entry.Status == LegalityStatus.Legal)
            {
                Assert.Equal(string.Empty, entry.FirstIssue);
            }
            else
            {
                Assert.False(string.IsNullOrWhiteSpace(entry.FirstIssue));
            }
        }
    }

    [Fact]
    public async Task ScanAsync_DetectsCorruptedPokemonAsIllegal()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var session = SaveSession.OpenFromBytes(bytes, "POKEMON EMER_BPEE-0.sav");

        var hacked = session.GetSlot(PokemonSlotRef.Party(0)).Clone();
        hacked.Move1 = (ushort)Move.Judgment;
        hacked.EV_HP = 252;
        hacked.EV_ATK = 252;
        hacked.EV_SPE = 252; // Total = 756 > 510
        session.SetSlot(PokemonSlotRef.Party(0), hacked, EntityImportSettings.None);

        var summary = await new LegalityReportService().ScanAsync(session);
        var party0 = Assert.Single(summary.Entries, static e => e.Slot == PokemonSlotRef.Party(0));

        Assert.Equal(LegalityStatus.Illegal, party0.Status);
        Assert.False(string.IsNullOrWhiteSpace(party0.FirstIssue));
        Assert.True(summary.IllegalCount >= 1);
    }

    [Fact]
    public async Task ScanAsync_RespectsCancellationToken()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var session = SaveSession.OpenFromBytes(bytes, "POKEMON EMER_BPEE-0.sav");
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new LegalityReportService().ScanAsync(session, cancellationToken: cts.Token));
    }
}
