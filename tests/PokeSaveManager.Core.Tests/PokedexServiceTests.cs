using PKHeX.Core;
using PokeSaveManager.Core.Pokedex;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class PokedexServiceTests
{
    private readonly PokedexService _service = new();

    private static SaveSession OpenFixture(string fileName) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);

    [Theory]
    [InlineData("POKEMON RED-0.sav", PokedexGenerationMode.Gen12Simple, (ushort)151, false, false, false)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", PokedexGenerationMode.Gen12Simple, (ushort)251, false, false, false)]
    [InlineData("POKEMON EMER_BPEE-0.sav", PokedexGenerationMode.Gen3Classic, (ushort)386, true, true, false)]
    [InlineData("Pokemon Platinum.sav", PokedexGenerationMode.Gen4Zukan, (ushort)493, true, false, true)]
    [InlineData("Black - Full Completion.sav", PokedexGenerationMode.Gen5Zukan, (ushort)649, true, false, true)]
    public void GetCapabilities_DetectsCorrectMode_AcrossGen1To5(
        string fixture,
        PokedexGenerationMode expectedMode,
        ushort expectedMaxSpecies,
        bool expectedNatDex,
        bool expectedUnownPid,
        bool expectedForms)
    {
        var session = OpenFixture(fixture);
        var caps = _service.GetCapabilities(session.SaveFile);

        Assert.Equal(expectedMode, caps.Mode);
        Assert.Equal(expectedMaxSpecies, caps.MaxSpecies);
        Assert.Equal(expectedNatDex, caps.SupportsNationalDex);
        Assert.Equal(expectedUnownPid, caps.SupportsUnownPid);
        Assert.Equal(expectedForms, caps.SupportsForms);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    public void SetSpeciesState_Gen1AndGen2_EnforcesCaughtImpliesSeen_AndMarksDirty(string fixture)
    {
        var session = OpenFixture(fixture);
        Assert.False(session.IsDirty);

        var caughtDetail = _service.SetSpeciesState(session, (ushort)Species.Pikachu, seen: false, caught: true);
        Assert.True(caughtDetail.Seen);
        Assert.True(caughtDetail.Caught);
        Assert.True(session.IsDirty);

        var uncaughtDetail = _service.ToggleCaught(session, (ushort)Species.Pikachu);
        Assert.True(uncaughtDetail.Seen);
        Assert.False(uncaughtDetail.Caught);

        var clearedDetail = _service.SetSpeciesState(session, (ushort)Species.Pikachu, seen: false, caught: false);
        Assert.False(clearedDetail.Seen);
        Assert.False(clearedDetail.Caught);
    }

    [Fact]
    public void Gen3_UnownFormPid_RoundTripsAll28Forms_AndSpindaPidPersists()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");

        for (byte form = 0; form < 28; form++)
        {
            var pid = PokedexService.BuildGen3UnownPid(form);
            Assert.Equal(form, EntityPID.GetUnownForm3(pid));
        }

        var unownDetail = _service.SetGen3UnownForm(session, 27); // '?'
        Assert.True(unownDetail.HasUnownPid);
        Assert.Equal((byte)27, unownDetail.UnownForm);
        Assert.True(unownDetail.Seen);

        var spindaDetail = _service.SetSpindaPid(session, 0x12345678u);
        Assert.True(spindaDetail.HasSpindaPid);
        Assert.Equal(0x12345678u, spindaDetail.SpindaPid);

        Assert.False(_service.SetNationalDex(session, false));
        Assert.True(_service.SetNationalDex(session, true));

        var exported = session.SerializeForExport();
        var reloaded = SaveSession.OpenFromBytes(exported, "reloaded.sav");
        var reloadedUnown = _service.GetEntryDetail(reloaded, (ushort)Species.Unown);
        var reloadedSpinda = _service.GetEntryDetail(reloaded, (ushort)Species.Spinda);
        Assert.Equal((byte)27, reloadedUnown.UnownForm);
        Assert.Equal(0x12345678u, reloadedSpinda.SpindaPid);
    }

    [Fact]
    public void Gen4_Zukan4_EditsGenderFormsAndAll6Languages_RespectsDpVsPtHasLanguage()
    {
        var dp = OpenFixture("Manaphy Pearl.sav");
        var dpBulbasaur = _service.GetEntryDetail(dp, (ushort)Species.Bulbasaur);
        var dpPikachu = _service.GetEntryDetail(dp, (ushort)Species.Pikachu);
        Assert.False(dpBulbasaur.SupportsLanguages);
        Assert.True(dpPikachu.SupportsLanguages);

        var pt = OpenFixture("Pokemon Platinum.sav");
        var pikachu = _service.SetGenderShinyFlags(pt, (ushort)Species.Pikachu, seenMale: true, seenFemale: true);
        Assert.True(pikachu.Seen);
        Assert.True(pikachu.SeenMale);
        Assert.True(pikachu.SeenFemale);

        // Toggle all 6 Gen 4 languages including Spanish (bit 5)
        foreach (var lang in pikachu.Languages)
        {
            _service.SetLanguageFlag(pt, (ushort)Species.Pikachu, lang.BitIndex, lang.LanguageId, true);
        }

        var updatedPikachu = _service.GetEntryDetail(pt, (ushort)Species.Pikachu);
        Assert.Equal(6, updatedPikachu.Languages.Count);
        Assert.All(updatedPikachu.Languages, l => Assert.True(l.IsSet));

        // Edit Deoxys forms in Gen 4
        var deoxys = _service.SetFormSeen(pt, (ushort)Species.Deoxys, formIndex: 2, seenNormal: true);
        Assert.Equal(4, deoxys.Forms.Count);
        Assert.True(deoxys.Forms[2].SeenNormal);
        Assert.False(deoxys.Forms[1].SeenNormal);
    }

    [Theory]
    [InlineData("Black - Full Completion.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void Gen5_RefreshesDisplayedVariantAndPersistsSeenForBulkCaught(string fixture)
    {
        const ushort species = (ushort)Species.Pikachu;
        var session = OpenFixture(fixture);
        _service.ClearAll(session);
        _service.SetGenderShinyFlags(session, species, true, false);
        _service.SetGenderShinyFlags(session, species, false, false, seenShinyFemale: true);

        var copy = SaveSession.OpenFromBytes(session.SerializeForExport(), "copy.sav");
        var save = Assert.IsAssignableFrom<SAV5>(copy.SaveFile);
        Assert.False(save.Zukan.GetDisplayed(species, 0, false));
        Assert.True(save.Zukan.GetDisplayed(species, 1, true));

        _service.ClearAll(copy);
        Assert.False(save.Zukan.GetDisplayedAny(species));
        _service.MarkCaughtAll(copy);
        Assert.True(save.Zukan.GetCaught(species));
        Assert.True(save.Zukan.GetSeen(species));
        Assert.False(save.Zukan.GetSeen(species, 1, true));
    }

    [Fact]
    public void Gen5_SyncOwnedMarksTheActualFormSeen()
    {
        var session = OpenFixture("Test-Save-White-2.sav");
        var unown = new PK5 { Species = (ushort)Species.Unown, Form = 4, CurrentLevel = 20 };
        session.SetBoxSlot(0, 0, unown, EntityImportSettings.None);
        _service.ClearAll(session);
        _service.SyncFromOwned(session);

        var copy = SaveSession.OpenFromBytes(session.SerializeForExport(), "copy.sav");
        var save = Assert.IsAssignableFrom<SAV5>(copy.SaveFile);
        var (start, _) = save.Zukan.GetFormIndex(unown.Species);
        Assert.True(save.Zukan.GetFormSeen(start + 4, unown.IsShiny));
    }

    [Fact]
    public void Gen5_Zukan5_EditsGenderShinyFormsAndLanguages_AndClearPreservesNationalDex()
    {
        var bw = OpenFixture("Black - Full Completion.sav");
        var sav5 = Assert.IsAssignableFrom<SAV5>(bw.SaveFile);
        Assert.True(sav5.Zukan.IsNationalDexUnlocked);

        // Gender x Shiny flags
        var pikachu = _service.SetGenderShinyFlags(
            bw,
            (ushort)Species.Pikachu,
            seenMale: true,
            seenFemale: false,
            seenShinyMale: false,
            seenShinyFemale: true);
        Assert.True(pikachu.SeenMale);
        Assert.False(pikachu.SeenFemale);
        Assert.False(pikachu.SeenShinyMale);
        Assert.True(pikachu.SeenShinyFemale);
        Assert.True(sav5.Zukan.GetDisplayedAny((ushort)Species.Pikachu));

        // Forms (Normal + Shiny)
        var rotom = _service.SetFormSeen(bw, (ushort)Species.Rotom, formIndex: 1, seenNormal: true, seenShiny: true);
        Assert.Equal(6, rotom.Forms.Count);
        Assert.True(rotom.Forms[1].SeenNormal);
        Assert.True(rotom.Forms[1].SeenShiny);

        // Languages: <= 493 supported (6 Gen 5 Pokédex languages), > 493 unsupported
        var pikachuLang = _service.SetLanguageFlag(bw, (ushort)Species.Pikachu, 5, LanguageID.Spanish, true);
        Assert.True(pikachuLang.SupportsLanguages);
        Assert.Equal(6, pikachuLang.Languages.Count);
        Assert.Contains(pikachuLang.Languages, l => l.LanguageId == LanguageID.Spanish && l.IsSet);

        var snivy = _service.GetEntryDetail(bw, (ushort)Species.Snivy);
        Assert.False(snivy.SupportsLanguages);

        // ClearAll MUST preserve IsNationalDexUnlocked
        var cleared = _service.ClearAll(bw);
        Assert.Equal(0, cleared.SeenCount);
        Assert.Equal(0, cleared.CaughtCount);
        Assert.True(sav5.Zukan.IsNationalDexUnlocked);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void BatchActions_WorkAndRoundTripAcrossAllGenerations(string fixture)
    {
        var session = OpenFixture(fixture);
        var max = session.SaveFile.MaxSpeciesID;

        var cleared = _service.ClearAll(session);
        Assert.Equal(0, cleared.SeenCount);
        Assert.Equal(0, cleared.CaughtCount);

        var synced = _service.SyncFromOwned(session);
        Assert.True(synced.AffectedCount > 0);
        Assert.True(synced.CaughtCount > 0);
        Assert.True(synced.SeenCount >= synced.CaughtCount);

        var seenAll = _service.MarkSeenAll(session);
        Assert.Equal(max, seenAll.SeenCount);

        var caughtAll = _service.MarkCaughtAll(session);
        Assert.Equal(max, caughtAll.SeenCount);
        Assert.Equal(max, caughtAll.CaughtCount);

        var exported = session.SerializeForExport();
        var reloaded = SaveSession.OpenFromBytes(exported, fixture);
        Assert.Equal(max, reloaded.SaveFile.SeenCount);
        Assert.Equal(max, reloaded.SaveFile.CaughtCount);
    }

    [Fact]
    public void FilterEntries_FiltersByStatusAndTextOrDexNumber()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var overview = _service.GetOverview(session);

        var pikachuByName = _service.FilterEntries(overview.Entries, PokedexFilterStatus.All, "pikachu");
        Assert.Single(pikachuByName);
        Assert.Equal((ushort)Species.Pikachu, pikachuByName[0].Species);

        var pikachuByNum = _service.FilterEntries(overview.Entries, PokedexFilterStatus.All, "025");
        Assert.Single(pikachuByNum);
        Assert.Equal((ushort)Species.Pikachu, pikachuByNum[0].Species);

        var caughtOnly = _service.FilterEntries(overview.Entries, PokedexFilterStatus.Caught, null);
        Assert.Equal(overview.CaughtCount, caughtOnly.Count);
        Assert.All(caughtOnly, e => Assert.True(e.Caught));
    }
}
