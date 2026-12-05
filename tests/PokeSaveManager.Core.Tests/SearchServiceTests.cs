using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Core.Tests;

public sealed class SearchServiceTests : IDisposable
{
    private readonly SearchService _search = new();
    private readonly string _tempDir;

    public SearchServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), $"psm_search_tests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Ignore cleanup lock on Windows SQLite WAL files.
        }
    }

    private static SaveSession OpenFixture(string fileName) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);

    [Fact]
    public void BankSearch_StopsReadingAtTheLimitAndObservesCancellationInsideTheCursor()
    {
        var bank = new PokemonBankService(Path.Combine(_tempDir, "stream.db"));
        var pokemon = new PK3 { Species = (ushort)Species.Pikachu };
        for (var i = 0; i < 40; i++)
            Assert.True(bank.TryAddPokemon(pokemon, "test", null, false, out _));

        var result = _search.Search(new PokemonSearchCriteria(Scope: SearchScope.Bank), null, bank, maxResults: 3);
        Assert.Equal(3, result.Results.Count);
        Assert.True(result.WasTruncated);
        Assert.Equal(4, result.TotalScanned);

        using var cancellation = new CancellationTokenSource();
        using var cursor = bank.EnumerateDetails(null, null, null, null, false, cancellation.Token).GetEnumerator();
        Assert.True(cursor.MoveNext());
        Assert.Empty(cursor.Current.Summary.SpritePath);
        cancellation.Cancel();
        Assert.Throws<OperationCanceledException>(() => cursor.MoveNext());
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav", 1)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", 2)]
    [InlineData("POKEMON EMER_BPEE-0.sav", 3)]
    [InlineData("Pokemon Platinum.sav", 4)]
    [InlineData("Black - Full Completion.sav", 5)]
    public void Search_PartyAndBoxes_AcrossGen1To5Fixtures_ReturnsExpectedSlots(string fixture, int expectedGen)
    {
        var session = OpenFixture(fixture);
        var criteria = new PokemonSearchCriteria(Scope: SearchScope.Save, Generation: expectedGen);

        var exec = _search.Search(criteria, session, bankService: null);

        Assert.True(exec.TotalScanned > 0);
        Assert.Equal(exec.TotalScanned, exec.Results.Count);
        Assert.All(exec.Results, r =>
        {
            Assert.Equal(expectedGen, r.Generation);
            Assert.NotNull(r.Slot);
            Assert.Null(r.BankEntryId);
        });
    }

    [Fact]
    public void Search_CombinedCriteria_SpeciesShinyMovesAbilityNatureHeldItem_MatchesAccurately()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var pkm = session.GetPartySlot(0).Clone();
        pkm.Species = (ushort)Species.Rayquaza;
        pkm.SetPIDNature(Nature.Adamant);
        pkm.SetShiny();
        pkm.Move1 = (ushort)Move.DragonClaw;
        pkm.Move2 = (ushort)Move.Earthquake;
        pkm.HeldItem = 200; // Leftovers in Gen 3
        pkm.IV_ATK = 31;
        pkm.IV_SPE = 31;
        pkm.RefreshChecksum();
        session.SetPartySlot(0, pkm, EntityImportSettings.None);

        var criteria = new PokemonSearchCriteria(
            Scope: SearchScope.Party,
            Species: (ushort)Species.Rayquaza,
            IsShiny: true,
            Nature: Nature.Adamant,
            AbilityId: pkm.Ability,
            MoveIds: [(ushort)Move.DragonClaw, (ushort)Move.Earthquake],
            HeldItemName: "Leftovers",
            MinIvAtk: 31,
            MinIvSpe: 31);

        var exec = _search.Search(criteria, session, bankService: null);
        Assert.Single(exec.Results);
        Assert.Equal(SearchResultSource.Party, exec.Results[0].Source);
        Assert.Equal(0, exec.Results[0].Slot!.Value.SlotIndex);
        Assert.Equal("Leftovers", exec.Results[0].HeldItemName);
    }

    [Fact]
    public void Search_IvAndDvFilters_SupportsGen12DvsAndGen35Ivs()
    {
        // Gen 2 DVs (max 15)
        var g2 = OpenFixture("PM_CRYSTAL_BXTJ-0.sav");
        var pk2 = g2.GetPartySlot(0).Clone();
        pk2.IV_ATK = 15;
        pk2.IV_DEF = 15;
        pk2.IV_SPE = 15;
        pk2.IV_SPA = 15;
        pk2.IV_SPD = 15;
        g2.SetPartySlot(0, pk2, EntityImportSettings.None);

        var dvExec = _search.Search(
            new PokemonSearchCriteria(Scope: SearchScope.Party, MinPerfectIvCount: 4, MinIvTotal: 60),
            g2,
            bankService: null);
        Assert.Contains(dvExec.Results, r => r.Slot == Core.Editing.PokemonSlotRef.Party(0) &&
            r.MaxIvPerStat == 15 && r.PerfectIvCount == 4);
        Assert.False(_search.Matches(pk2, new PokemonSearchCriteria(MinPerfectIvCount: 5),
            g2.SaveFile, true, out _));

        foreach (PKM classic in new PKM[] { new PK1(), new PK2() })
        {
            classic.Species = (ushort)Species.Pikachu;
            classic.IV_ATK = 1;
            classic.IV_DEF = 2;
            classic.IV_SPE = 3;
            classic.IV_SPA = 4;
            Assert.Equal(10, Core.Editing.PokemonStatValues.IvTotal(classic));
            Assert.Equal(10, classic.IV_HP);
            Assert.Equal(classic.IV_SPA, classic.IV_SPD);
            Assert.False(_search.Matches(classic, new PokemonSearchCriteria(MinIvTotal: 11), null, true, out _));
        }

        // Gen 4 IVs (max 31)
        var g4 = OpenFixture("Pokemon Platinum.sav");
        var pk4 = g4.GetPartySlot(0).Clone();
        pk4.IV_HP = 31;
        pk4.IV_ATK = 31;
        pk4.IV_DEF = 31;
        pk4.IV_SPA = 31;
        pk4.IV_SPD = 31;
        pk4.IV_SPE = 31;
        g4.SetPartySlot(0, pk4, EntityImportSettings.None);

        var ivExec = _search.Search(
            new PokemonSearchCriteria(Scope: SearchScope.Party, MinPerfectIvCount: 6, MinIvTotal: 186),
            g4,
            bankService: null);
        Assert.Contains(ivExec.Results, r => r.Slot == Core.Editing.PokemonSlotRef.Party(0) && r.PerfectIvCount == 6);
    }

    [Fact]
    public void Search_LegalityFilter_SeparatesLegalAndIllegalPokemon()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var illegal = session.GetPartySlot(0).Clone();
        illegal.Move1 = (ushort)Move.HydroCannon; // Impossible move on non-eligible species / forced illegal
        illegal.MetLevel = 100;
        illegal.CurrentLevel = 5;
        illegal.RefreshChecksum();
        session.SetPartySlot(0, illegal, EntityImportSettings.None);

        var illegalExec = _search.Search(
            new PokemonSearchCriteria(Scope: SearchScope.Party, Legality: LegalityStatus.Illegal),
            session,
            bankService: null);

        Assert.Contains(illegalExec.Results, r => r.Slot == Core.Editing.PokemonSlotRef.Party(0) && r.Legality == LegalityStatus.Illegal);
    }

    [Fact]
    public void Search_BankScope_WorksWithoutOpenSave_AndMatchesCrossGenHeldItemName()
    {
        var dbPath = Path.Combine(_tempDir, "bank.db");
        var bank = new PokemonBankService(dbPath);

        var g3 = OpenFixture("POKEMON EMER_BPEE-0.sav").GetPartySlot(0).Clone();
        g3.HeldItem = 200; // Leftovers (Gen 3 ID)
        g3.RefreshChecksum();

        var g5 = OpenFixture("Black - Full Completion.sav").GetPartySlot(0).Clone();
        g5.HeldItem = 234; // Leftovers (Gen 5 ID)
        g5.RefreshChecksum();

        bank.TryAddPokemon(g3, "Competitive", "Emerald", skipIfDuplicate: false, out var id3);
        bank.TryAddPokemon(g5, "Competitive", "Black", skipIfDuplicate: false, out var id5);

        // Search with NO open save (saveSession == null)
        var exec = _search.Search(
            new PokemonSearchCriteria(Scope: SearchScope.All, HeldItemName: "Leftovers"),
            saveSession: null,
            bankService: bank);

        Assert.Equal(2, exec.Results.Count);
        Assert.All(exec.Results, r =>
        {
            Assert.Equal(SearchResultSource.Bank, r.Source);
            Assert.NotNull(r.BankEntryId);
            Assert.Equal("Leftovers", r.HeldItemName);
        });
        Assert.Contains(exec.Results, r => r.BankEntryId == id3);
        Assert.Contains(exec.Results, r => r.BankEntryId == id5);
    }

    [Fact]
    public void PokemonSearchCriteria_ActiveFilterCountAndSummary_FormatCleanly()
    {
        var empty = new PokemonSearchCriteria();
        Assert.False(empty.HasAnyFilter);
        Assert.Equal(0, empty.ActiveFilterCount);
        Assert.Equal("All Pokémon", empty.BuildSummary());

        var filtered = new PokemonSearchCriteria(
            Species: (ushort)Species.Pikachu,
            IsShiny: true,
            Generation: 4,
            MinPerfectIvCount: 5);
        Assert.True(filtered.HasAnyFilter);
        Assert.Equal(4, filtered.ActiveFilterCount);
        Assert.Contains("Pikachu", filtered.BuildSummary());
        Assert.Contains("Shiny", filtered.BuildSummary());
        Assert.Contains("Gen 4", filtered.BuildSummary());
    }
}
