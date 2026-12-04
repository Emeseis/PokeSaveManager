using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class PokemonBankServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public PokemonBankServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"psm_bank_test_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "bank.db");
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup lock races on Windows temp dir.
        }
    }

    [Fact]
    public void AddQueryDeduplicateTagAndDelete_WorksEndToEnd()
    {
        var bank = new PokemonBankService(_dbPath);
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");

        var partyMon = emerald.GetPartySlot(0);
        Assert.True(partyMon.Species > 0);

        Assert.True(bank.TryAddPokemon(partyMon, "Hoenn", "Emerald", skipIfDuplicate: true, out var id));
        Assert.True(id > 0);
        // Duplicate should be skipped when skipIfDuplicate=true.
        Assert.False(bank.TryAddPokemon(partyMon, "Hoenn", "Emerald", skipIfDuplicate: true, out _));
        Assert.Equal(1, bank.GetTotalCount());

        var queried = bank.QuerySummaries(new BankQuery(BoxTag: "Hoenn", Generation: 3));
        Assert.Single(queried);
        Assert.Equal(partyMon.Species, queried[0].Species);

        bank.UpdateTag(id, "Favorites");
        Assert.Empty(bank.QuerySummaries(new BankQuery(BoxTag: "Hoenn")));
        Assert.Single(bank.QuerySummaries(new BankQuery(BoxTag: "Favorites")));

        bank.Delete(id);
        Assert.Equal(0, bank.GetTotalCount());
    }

    [Fact]
    public void CrossGenWithdraw_Gen3ToGen4_ConvertsAndPlacesInBox()
    {
        var bank = new PokemonBankService(_dbPath);
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");
        var platinum = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "platinum.sav");

        var mon = emerald.GetPartySlot(0);
        Assert.True(bank.TryAddPokemon(mon, "Transfer", "Emerald", skipIfDuplicate: false, out var id));

        var preview = bank.PreviewWithdraw(id, platinum);
        Assert.True(preview.CanWithdraw, preview.ErrorMessage);
        Assert.True(preview.WasConverted);
        Assert.NotNull(preview.ConvertedPokemon);
        Assert.Equal(4, preview.ConvertedPokemon!.Format);
        Assert.Equal(mon.Species, preview.ConvertedPokemon.Species);

        var ok = bank.CommitWithdraw(preview, platinum, preferredBox: 0, removeFromBank: true, out var dest, out var err);
        Assert.True(ok, err);
        Assert.Equal(mon.Species, platinum.GetBoxSlot(dest.BoxIndex, dest.SlotIndex).Species);
        Assert.Equal(0, bank.GetTotalCount());
    }

    [Fact]
    public void ExportAndImportJsonBackup_RoundTripsEntries()
    {
        var bank1 = new PokemonBankService(_dbPath);
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");

        var party = Enumerable.Range(0, emerald.PartyCount).Select(i => emerald.GetPartySlot(i)).ToList();
        var bulk = bank1.AddRange(party, "Team", "Emerald", skipDuplicates: true);
        Assert.True(bulk.AddedCount > 0);

        var backupFile = Path.Combine(_tempDir, "bank_backup.json");
        var exported = bank1.ExportBackupJson(backupFile);
        Assert.Equal(bulk.AddedCount, exported);

        var bank2 = new PokemonBankService(Path.Combine(_tempDir, "bank2.db"));
        var imported = bank2.ImportBackupJson(backupFile, skipDuplicates: true);
        Assert.Equal(exported, imported.AddedCount);
        Assert.Equal(0, imported.FailedCount);
        Assert.Equal(exported, bank2.GetTotalCount());
    }

    [Fact]
    public void CrossGenWithdraw_Gen2ToGen3_FailsCleanlyWithoutHanging()
    {
        var bank = new PokemonBankService(_dbPath);
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");

        var pk2 = new PK2
        {
            Species = (ushort)Species.Pikachu,
            CurrentLevel = 25,
            TID16 = 12345,
            OriginalTrainerName = "GOLD",
        };
        pk2.RefreshChecksum();

        Assert.True(bank.TryAddPokemon(pk2, "Johto", "Crystal", skipIfDuplicate: false, out var id));

        var preview = bank.PreviewWithdraw(id, emerald);
        Assert.False(preview.CanWithdraw);
        Assert.False(string.IsNullOrWhiteSpace(preview.ErrorMessage));

        var converted = EntityConverter.ConvertToType(pk2, typeof(PK3), out var convResult);
        Assert.Null(converted);
        Assert.False(convResult.IsSuccess);
    }
}
