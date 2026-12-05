using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Encounters;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;
using Xunit;

namespace PokeSaveManager.Core.Tests;

public sealed class EncounterServiceTests
{
    [Fact]
    public void Search_PreservesDistinctSlotsWithTheSameLabelAndStopsAtTheLimit()
    {
        var criteria = new PokemonSearchCriteria(Species: (ushort)Species.Sandshrew, Generation: 3);
        var query = new EncounterQuery(criteria, EncounterSearchScope.AllGen1To5,
            Groups: EncounterTypeGroup.Slot, SpecificVersion: GameVersion.E);
        var result = _service.Search(query, null, maxResults: 100);
        var grouped = result.Items.GroupBy(item =>
            (item.EncounterName, item.LocationName, item.LevelMin, item.LevelMax));
        Assert.Contains(grouped, group => group.Select(item => item.Encounter).Distinct().Count() > 1);

        var limited = _service.Search(query, null, maxResults: 1);
        Assert.Single(limited.Items);
        Assert.True(limited.Truncated);
    }

    private readonly EncounterService _service = new();

    private static SaveSession OpenFixtureInMemory(string fileName)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fileName);
        return SaveSession.OpenFromBytes(bytes, fileName);
    }

    [Fact]
    public void Search_LumpedSaveVersion_ManaphyPearl_ExpandsWithoutThrowing()
    {
        var session = OpenFixtureInMemory("Manaphy Pearl.sav");
        Assert.Equal(GameVersion.DP, session.SaveFile.Version);

        var query = new EncounterQuery(
            new PokemonSearchCriteria(Species: (ushort)Species.Palkia),
            EncounterSearchScope.CurrentSaveVersion);

        var result = _service.Search(query, session.SaveFile);

        Assert.NotEmpty(result.Items);
        Assert.Contains(result.Items, e => e.Species == (ushort)Species.Palkia && e.Generation == 4);
    }

    [Fact]
    public void Search_AllFiveEncounterGroups_ReturnResultsAcrossGen1To5()
    {
        var session = OpenFixtureInMemory("Pokemon Platinum.sav");

        foreach (var group in new[]
        {
            EncounterTypeGroup.Slot,
            EncounterTypeGroup.Static,
            EncounterTypeGroup.Mystery,
            EncounterTypeGroup.Trade,
            EncounterTypeGroup.Egg,
        })
        {
            var query = new EncounterQuery(
                new PokemonSearchCriteria(),
                EncounterSearchScope.AllGen1To5,
                Groups: group);

            var result = _service.Search(query, session.SaveFile, maxResults: 25);
            Assert.True(result.Items.Count > 0, $"Expected encounters for group {group}");
            Assert.All(result.Items, item => Assert.Equal(group, item.Group));
        }
    }

    [Fact]
    public void Search_ReusesPokemonSearchCriteria_FiltersBySpeciesMoveAndLevel()
    {
        var session = OpenFixtureInMemory("Pokemon Platinum.sav");

        var query = new EncounterQuery(
            new PokemonSearchCriteria(
                Species: (ushort)Species.Pikachu,
                MoveIds: [(ushort)Move.Thunderbolt],
                MinLevel: 15,
                MaxLevel: 30),
            EncounterSearchScope.CurrentSaveVersion);

        var result = _service.Search(query, session.SaveFile, maxResults: 50);

        Assert.NotEmpty(result.Items);
        Assert.All(result.Items, item =>
        {
            Assert.Equal((ushort)Species.Pikachu, item.Species);
            Assert.True(item.LevelMax >= 15 && item.LevelMin <= 30);
        });
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav", (ushort)Species.Pikachu, 1)]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav", (ushort)Species.Lugia, 2)]
    [InlineData("POKEMON EMER_BPEE-0.sav", (ushort)Species.Rayquaza, 3)]
    [InlineData("Pokemon Platinum.sav", (ushort)Species.Giratina, 4)]
    [InlineData("Black - Full Completion.sav", (ushort)Species.Reshiram, 5)]
    public void GeneratePreview_SameGenFixtures_ProducesLegalPokemonMatchingSave(
        string fixtureName,
        ushort species,
        int expectedGen)
    {
        var session = OpenFixtureInMemory(fixtureName);
        var query = new EncounterQuery(
            new PokemonSearchCriteria(Species: species),
            EncounterSearchScope.CurrentSaveVersion);

        var search = _service.Search(query, session.SaveFile, maxResults: 10);
        Assert.NotEmpty(search.Items);

        var preview = _service.GeneratePreview(search.Items[0], session);

        Assert.Equal(expectedGen, preview.Generation);
        Assert.Equal(species, preview.Species);
        Assert.Equal(LegalityStatus.Legal, preview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, preview.SaveLegalityStatus);
        Assert.False(preview.WasConvertedForSave);
    }

    [Fact]
    public void GeneratePreview_CrossGenForward_Gen3ToGen5_ProducesLegalPk5()
    {
        var sav5 = OpenFixtureInMemory("Black - Full Completion.sav");
        var query = new EncounterQuery(
            new PokemonSearchCriteria(Species: (ushort)Species.Rayquaza, Generation: 3),
            EncounterSearchScope.AllGen1To5,
            Groups: EncounterTypeGroup.Static,
            SpecificVersion: GameVersion.E);

        var search = _service.Search(query, sav5.SaveFile, maxResults: 5);
        Assert.NotEmpty(search.Items);

        var preview = _service.GeneratePreview(search.Items[0], sav5);

        Assert.Equal(3, preview.Generation);
        Assert.True(preview.WasConvertedForSave);
        Assert.NotNull(preview.SaveAdaptedPokemon);
        Assert.IsType<PK5>(preview.SaveAdaptedPokemon);
        Assert.Equal(LegalityStatus.Legal, preview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, preview.SaveLegalityStatus);
    }

    [Fact]
    public void GeneratePreview_CrossGenDownward_Gen5ToGen3_BlocksSaveAllowsBank()
    {
        var sav3 = OpenFixtureInMemory("POKEMON EMER_BPEE-0.sav");
        var query = new EncounterQuery(
            new PokemonSearchCriteria(Species: (ushort)Species.Zekrom, Generation: 5),
            EncounterSearchScope.AllGen1To5,
            Groups: EncounterTypeGroup.Static);

        var search = _service.Search(query, sav3.SaveFile, maxResults: 5);
        Assert.NotEmpty(search.Items);

        var preview = _service.GeneratePreview(search.Items[0], sav3);

        Assert.False(preview.CanInsertToBox);
        Assert.False(preview.CanInsertToParty);
        Assert.True(preview.CanInsertToBank);
        Assert.Null(preview.SaveAdaptedPokemon);
        Assert.False(string.IsNullOrWhiteSpace(preview.SaveIncompatibilityReason));
    }

    [Fact]
    public void Insert_RejectsDifferentDestinationAndMismatchedFilters()
    {
        var session = OpenFixtureInMemory("Pokemon Platinum.sav");
        var other = OpenFixtureInMemory("Pokemon Platinum.sav");
        var criteria = new PokemonSearchCriteria(Species: (ushort)Species.Pikachu);
        var entry = _service.Search(new EncounterQuery(criteria, EncounterSearchScope.CurrentSaveVersion),
            session.SaveFile, maxResults: 1).Items[0];
        var preview = _service.GeneratePreview(entry, session, criteria);
        Assert.False(PokemonInsertionService.Insert(preview, PokemonInsertTarget.Box, other, null).Success);
        Assert.False(other.IsDirty);

        var impossible = _service.GeneratePreview(entry, session, criteria with { MaxLevel = 1, MoveIds = [559] });
        Assert.False(impossible.CanInsertToBox);
        Assert.False(impossible.CanInsertToBank);
        Assert.False(PokemonInsertionService.Insert(impossible, PokemonInsertTarget.Box, session, null).Success);
        Assert.False(session.IsDirty);
    }

    [Fact]
    public void Insert_BoxPartyAndBank_WorksSafelyAndRejectsFullParty()
    {
        var session = OpenFixtureInMemory("Pokemon Platinum.sav");
        var query = new EncounterQuery(
            new PokemonSearchCriteria(Species: (ushort)Species.Pikachu),
            EncounterSearchScope.CurrentSaveVersion);

        var entry = _service.Search(query, session.SaveFile, maxResults: 5).Items[0];
        var preview = _service.GeneratePreview(entry, session);

        // 1. Insert into Box
        var boxRes = PokemonInsertionService.Insert(preview, PokemonInsertTarget.Box, session, null, preferredBox: 0);
        Assert.True(boxRes.Success, boxRes.Message);
        Assert.NotNull(boxRes.Slot);
        Assert.Equal((ushort)Species.Pikachu, session.GetSlot(boxRes.Slot!.Value).Species);
        Assert.True(session.IsDirty);

        // 2. Insert into Party (make sure at least 1 slot is free first, then fill to 6 and verify rejection)
        if (session.PartyCount >= 6)
        {
            session.ClearPartySlot(5);
        }

        var previewForParty = _service.GeneratePreview(entry, session);
        Assert.True(previewForParty.CanInsertToParty);
        var partyRes = PokemonInsertionService.Insert(previewForParty, PokemonInsertTarget.Party, session, null);
        Assert.True(partyRes.Success, partyRes.Message);

        // Fill remaining party slots if needed
        while (session.PartyCount < 6)
        {
            var next = _service.GeneratePreview(entry, session);
            Assert.True(PokemonInsertionService.Insert(next, PokemonInsertTarget.Party, session, null).Success);
        }

        var fullPartyPreview = _service.GeneratePreview(entry, session);
        Assert.False(fullPartyPreview.CanInsertToParty);
        var fullPartyRes = PokemonInsertionService.Insert(fullPartyPreview, PokemonInsertTarget.Party, session, null);
        Assert.False(fullPartyRes.Success);

        // 3. Insert into isolated temp Bank
        var tempDb = Path.Combine(Path.GetTempPath(), $"psm_enc_test_{Guid.NewGuid():N}.db");
        try
        {
            var bank = new PokemonBankService(tempDb);
            var bankRes = PokemonInsertionService.Insert(preview, PokemonInsertTarget.Bank, session, bank, bankTag: "Encounters");
            Assert.True(bankRes.Success, bankRes.Message);
            Assert.True(bankRes.BankEntryId > 0);
            Assert.Equal(1, bank.GetTotalCount());
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (File.Exists(tempDb)) File.Delete(tempDb);
            if (File.Exists(tempDb + "-wal")) File.Delete(tempDb + "-wal");
            if (File.Exists(tempDb + "-shm")) File.Delete(tempDb + "-shm");
        }
    }
}
