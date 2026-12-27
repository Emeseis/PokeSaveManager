using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Batch;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Encounters;
using PokeSaveManager.Core.Feebas;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.MysteryGifts;
using PokeSaveManager.Core.Records;
using PokeSaveManager.Core.Rtc;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsToolsTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("psm-3ds-tools-").FullName;
    private readonly SearchService _search = new();
    private readonly EncounterService _encounters = new();
    private readonly MysteryGiftService _gifts = new();
    private readonly BatchEditorService _batch = new();

    public ThreeDsToolsTests()
    {
        PkhexRuntimeInfo.EnsureInitialized();
    }

    public void Dispose()
    {
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { Directory.Delete(_root, recursive: true); } catch { }
    }

    private static byte[] Export(SaveFile save)
    {
        var bytes = save.Write().ToArray();
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        return bytes;
    }

    private static SaveSession OpenSynthetic(SaveFile save) =>
        SaveSession.OpenFromBytes(Export(save), "main");

    private static SaveSession OpenFixture(string fileName) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);

    [Fact]
    public void Search_Gen6And7_SupportsExpandedOptionsSaveFixturesAndBank()
    {
        var speciesOptions = SearchService.GetSpeciesOptions();
        Assert.Contains(speciesOptions, o => o.Id == (int)Species.Volcanion);
        Assert.Contains(speciesOptions, o => o.Id == (int)Species.Zeraora);

        var moveOptions = SearchService.GetMoveOptions();
        Assert.Contains(moveOptions, o => o.Id == SearchService.MaxSupportedMoveId);

        var abilityOptions = SearchService.GetAbilityOptions();
        Assert.Contains(abilityOptions, o => o.Id == SearchService.MaxSupportedAbilityId);

        var savX = OpenFixture("x.sav");
        var savMoon = OpenFixture("moon.sav");

        var xItems = SearchService.GetHeldItemOptions(savX.SaveFile);
        var moonItems = SearchService.GetHeldItemOptions(savMoon.SaveFile);
        Assert.Contains(xItems, o => o.Name == "Leftovers");
        Assert.Contains(moonItems, o => o.Name == "Leftovers");

        var xRes = _search.Search(new PokemonSearchCriteria(Scope: SearchScope.Save, Generation: 6), savX, null);
        Assert.True(xRes.TotalScanned > 0);
        Assert.Equal(xRes.TotalScanned, xRes.Results.Count);
        Assert.All(xRes.Results, r => Assert.Equal(6, r.Generation));

        var moonRes = _search.Search(new PokemonSearchCriteria(Scope: SearchScope.Save, Generation: 7), savMoon, null);
        Assert.True(moonRes.TotalScanned > 0);
        Assert.Equal(moonRes.TotalScanned, moonRes.Results.Count);
        Assert.All(moonRes.Results, r => Assert.Equal(7, r.Generation));

        // Bank search filters Gen 6 vs Gen 7 cleanly
        var bank = new PokemonBankService(Path.Combine(_root, "search_bank.db"));
        Assert.True(bank.TryAddPokemon(savX.GetPartySlot(0).Clone(), "Kalos", "X", false, out _));
        Assert.True(bank.TryAddPokemon(savMoon.GetPartySlot(0).Clone(), "Alola", "Moon", false, out _));

        var bankG6 = _search.Search(new PokemonSearchCriteria(Scope: SearchScope.Bank, Generation: 6), null, bank);
        var bankG7 = _search.Search(new PokemonSearchCriteria(Scope: SearchScope.Bank, Generation: 7), null, bank);
        Assert.Single(bankG6.Results);
        Assert.Equal(6, bankG6.Results[0].Generation);
        Assert.Single(bankG7.Results);
        Assert.Equal(7, bankG7.Results[0].Generation);
    }

    [Fact]
    public void Encounters_Gen6And7_SearchGenerateLegalPreviewAndInsert()
    {
        var savX = OpenFixture("x.sav");
        var savMoon = OpenFixture("moon.sav");
        var savOr = OpenSynthetic(new SAV6AO { Version = GameVersion.OR, OT = "MAY", Language = (int)LanguageID.English, Country = 49, Region = 7, ConsoleRegion = 1 });
        var savUs = OpenSynthetic(new SAV7USUM { Version = GameVersion.US, OT = "ELIO", Language = (int)LanguageID.English, Country = 49, Region = 7, ConsoleRegion = 1 });

        // Gen 6 static Xerneas in X
        var xSearch = _encounters.Search(
            new EncounterQuery(new PokemonSearchCriteria(Species: (ushort)Species.Xerneas), EncounterSearchScope.CurrentSaveVersion, EncounterTypeGroup.Static),
            savX.SaveFile,
            maxResults: 10);
        Assert.NotEmpty(xSearch.Items);
        var xPreview = _encounters.GeneratePreview(xSearch.Items[0], savX);
        Assert.Equal(6, xPreview.Generation);
        Assert.Equal(LegalityStatus.Legal, xPreview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, xPreview.SaveLegalityStatus);
        Assert.True(xPreview.CanInsertToBox);

        var boxInsert = PokemonInsertionService.Insert(xPreview, PokemonInsertTarget.Box, savX, null, preferredBox: 0);
        Assert.True(boxInsert.Success, boxInsert.Message);
        Assert.Equal((ushort)Species.Xerneas, savX.GetSlot(boxInsert.Slot!.Value).Species);

        // Gen 6 ORAS static Groudon
        var orSearch = _encounters.Search(
            new EncounterQuery(new PokemonSearchCriteria(Species: (ushort)Species.Groudon), EncounterSearchScope.CurrentSaveVersion, EncounterTypeGroup.Static),
            savOr.SaveFile,
            maxResults: 10);
        Assert.NotEmpty(orSearch.Items);
        Assert.Equal("Omega Ruby", orSearch.Items[0].VersionLabel);

        // Gen 7 Moon static Lunala — verifies 6-digit DisplayTID in OtSummary
        var moonSearch = _encounters.Search(
            new EncounterQuery(new PokemonSearchCriteria(Species: (ushort)Species.Lunala), EncounterSearchScope.CurrentSaveVersion, EncounterTypeGroup.Static),
            savMoon.SaveFile,
            maxResults: 10);
        Assert.NotEmpty(moonSearch.Items);
        var moonPreview = _encounters.GeneratePreview(moonSearch.Items[0], savMoon);
        Assert.Equal(7, moonPreview.Generation);
        Assert.Equal(LegalityStatus.Legal, moonPreview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, moonPreview.SaveLegalityStatus);
        Assert.Contains($"({savMoon.SaveFile.DisplayTID:D6})", moonPreview.OtSummary);

        // Sun/Moon caps species at 802 (Poipole #803 only in US/UM)
        var smPoipole = _encounters.Search(
            new EncounterQuery(new PokemonSearchCriteria(Species: (ushort)Species.Poipole), EncounterSearchScope.CurrentSaveVersion),
            savMoon.SaveFile,
            maxResults: 10);
        Assert.Empty(smPoipole.Items);

        var usPoipole = _encounters.Search(
            new EncounterQuery(new PokemonSearchCriteria(Species: (ushort)Species.Poipole), EncounterSearchScope.CurrentSaveVersion),
            savUs.SaveFile,
            maxResults: 10);
        Assert.NotEmpty(usPoipole.Items);
        var usPreview = _encounters.GeneratePreview(usPoipole.Items[0], savUs);
        Assert.Equal(LegalityStatus.Legal, usPreview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, usPreview.SaveLegalityStatus);

        // Cross-gen forward (Gen 6 -> Gen 7) succeeds; backward (Gen 7 -> Gen 6) is blocked for save but allowed for Bank
        var forward = _encounters.GeneratePreview(xSearch.Items[0], savMoon);
        Assert.True(forward.WasConvertedForSave);
        Assert.IsType<PK7>(forward.SaveAdaptedPokemon);
        Assert.Equal(LegalityStatus.Legal, forward.SaveLegalityStatus);

        var backward = _encounters.GeneratePreview(moonSearch.Items[0], savX);
        Assert.False(backward.CanInsertToBox);
        Assert.False(backward.CanInsertToParty);
        Assert.True(backward.CanInsertToBank);
        Assert.Null(backward.SaveAdaptedPokemon);
    }

    [Fact]
    public void MysteryGift_BuiltInCatalog_LoadsGen6Wc6AndGen7Wc7_AndGeneratesLegalPokemon()
    {
        var all = _gifts.GetAllBuiltInEvents();
        Assert.Equal(838, all.Count(e => e.SourceKind == MysteryEventSourceKind.BuiltInGen6Wc6));
        Assert.Equal(937, all.Count(e => e.SourceKind == MysteryEventSourceKind.BuiltInGen7Wc7));

        var savX = OpenFixture("x.sav");
        var savMoon = OpenFixture("moon.sav");

        var g6Event = _gifts.QueryBuiltInEvents(new MysteryEventQuery(Generation: 6, EntityOnly: true), maxResults: 5)[0];
        var g6Preview = _gifts.GeneratePreviewFromEvent(g6Event, savX);
        Assert.Equal(6, g6Preview.Generation);
        Assert.Equal(LegalityStatus.Legal, g6Preview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, g6Preview.SaveLegalityStatus);

        var g7Event = _gifts.QueryBuiltInEvents(new MysteryEventQuery(Generation: 7, EntityOnly: true), maxResults: 5)[0];
        var g7Preview = _gifts.GeneratePreviewFromEvent(g7Event, savMoon);
        Assert.Equal(7, g7Preview.Generation);
        Assert.Equal(LegalityStatus.Legal, g7Preview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, g7Preview.SaveLegalityStatus);
    }

    [Fact]
    public void MysteryGift_Gen6And7_InjectToggleUsedClearAndSafImportRoundTrip()
    {
        var savX = OpenFixture("x.sav");
        var savOr = OpenSynthetic(new SAV6AO { Version = GameVersion.OR });
        var savMoon = OpenFixture("moon.sav");
        var savUs = OpenSynthetic(new SAV7USUM { Version = GameVersion.US });

        Assert.Equal(SaveWonderCardMode.Gen6MysteryBlock, _gifts.GetCapabilities(savX.SaveFile).Mode);
        Assert.Equal(SaveWonderCardMode.Gen6MysteryBlock, _gifts.GetCapabilities(savOr.SaveFile).Mode);
        Assert.True(_gifts.GetCapabilities(savX.SaveFile).CanImportWc6);
        Assert.Equal(24, _gifts.GetSaveCardSlots(savX.SaveFile).Count);

        Assert.Equal(SaveWonderCardMode.Gen7MysteryBlock, _gifts.GetCapabilities(savMoon.SaveFile).Mode);
        Assert.Equal(SaveWonderCardMode.Gen7MysteryBlock, _gifts.GetCapabilities(savUs.SaveFile).Mode);
        Assert.True(_gifts.GetCapabilities(savMoon.SaveFile).CanImportWc7);
        Assert.Equal(48, _gifts.GetSaveCardSlots(savMoon.SaveFile).Count);

        // Gen 6 round-trip on x.sav
        var wc6 = EncounterEvent.MGDB_G6.First(c => c.IsEntity && !c.IsEgg);
        var slot6 = _gifts.FindFirstEmptyPrimarySlot(savX.SaveFile);
        Assert.True(slot6 >= 0);

        Assert.True(_gifts.InjectCard(savX, wc6, slot6, alsoInjectGen4Pgt: false, markReceivedFlag: true, out var msg6), msg6);
        Assert.False(_gifts.InjectCard(savX, wc6, slot6, alsoInjectGen4Pgt: false, markReceivedFlag: true, out _, allowReplace: false));
        Assert.True(_gifts.ToggleGiftUsed(savX, SaveCardSlotKind.Gen6Wc6, slot6, out var toggle6), toggle6);

        var reloadedX = SaveSession.OpenFromBytes(savX.SerializeForExport(), "main");
        Assert.True(reloadedX.SaveFile.ChecksumsValid);
        var slotInfo6 = _gifts.GetSaveCardSlots(reloadedX.SaveFile)[slot6];
        Assert.False(slotInfo6.IsEmpty);
        Assert.Equal(wc6.Species, slotInfo6.Species);
        Assert.NotEqual(wc6.GiftUsed, slotInfo6.GiftUsed);

        Assert.True(_gifts.ClearSaveCardSlot(reloadedX, SaveCardSlotKind.Gen6Wc6, slot6, out _));
        Assert.True(_gifts.GetSaveCardSlots(reloadedX.SaveFile)[slot6].IsEmpty);

        // Gen 7 round-trip on moon.sav
        var wc7 = EncounterEvent.MGDB_G7.First(c => c.IsEntity && !c.IsEgg);
        var slot7 = _gifts.FindFirstEmptyPrimarySlot(savMoon.SaveFile);
        Assert.True(slot7 >= 0);

        Assert.True(_gifts.InjectCard(savMoon, wc7, slot7, alsoInjectGen4Pgt: false, markReceivedFlag: true, out var msg7), msg7);
        Assert.True(_gifts.ToggleGiftUsed(savMoon, SaveCardSlotKind.Gen7Wc7, slot7, out var toggle7), toggle7);

        var reloadedMoon = SaveSession.OpenFromBytes(savMoon.SerializeForExport(), "main");
        Assert.True(reloadedMoon.SaveFile.ChecksumsValid);
        var slotInfo7 = _gifts.GetSaveCardSlots(reloadedMoon.SaveFile)[slot7];
        Assert.False(slotInfo7.IsEmpty);
        Assert.Equal(wc7.Species, slotInfo7.Species);
        Assert.NotEqual(wc7.GiftUsed, slotInfo7.GiftUsed);

        Assert.True(_gifts.ClearSaveCardSlot(reloadedMoon, SaveCardSlotKind.Gen7Wc7, slot7, out _));
        Assert.True(_gifts.GetSaveCardSlots(reloadedMoon.SaveFile)[slot7].IsEmpty);

        // External file parsing: .wc6, .wc6full, .wc7, .wc7full + cross-gen check + Gen 8 rejection
        var parsedWc6 = _gifts.ParseExternalFile(wc6.Write().ToArray(), "gift.wc6", savX.SaveFile);
        Assert.Null(parsedWc6.ErrorMessage);
        Assert.True(parsedWc6.IsCompatibleWithOpenSave);
        Assert.IsType<WC6>(parsedWc6.Gift);

        var wc6FullBytes = new byte[WC6Full.Size];
        wc6.Data.CopyTo(wc6FullBytes.AsSpan(WC6Full.Size - WC6.Size));
        var parsedWc6Full = _gifts.ParseExternalFile(wc6FullBytes, "gift.wc6full", savMoon.SaveFile);
        Assert.Null(parsedWc6Full.ErrorMessage);
        Assert.False(parsedWc6Full.IsCompatibleWithOpenSave);
        Assert.IsType<WC6>(parsedWc6Full.Gift);

        var wc7FullBytes = new byte[WC7Full.Size];
        wc7.Data.CopyTo(wc7FullBytes.AsSpan(WC7Full.Size - WC7.Size));
        var parsedWc7Full = _gifts.ParseExternalFile(wc7FullBytes, "gift.wc7full", savMoon.SaveFile);
        Assert.Null(parsedWc7Full.ErrorMessage);
        Assert.True(parsedWc7Full.IsCompatibleWithOpenSave);
        Assert.IsType<WC7>(parsedWc7Full.Gift);

        // Wrong extension vs content must be rejected
        var wrongExt = _gifts.ParseExternalFile(wc6.Write().ToArray(), "gift.pgf", savMoon.SaveFile);
        Assert.False(string.IsNullOrWhiteSpace(wrongExt.ErrorMessage));

        // Gen 8 WC8 must be rejected
        var wc8 = new WC8 { CardID = 1, Species = (ushort)Species.Pikachu };
        var rejectedWc8 = _gifts.ParseExternalFile(wc8.Write().ToArray(), "gift.wc8", savMoon.SaveFile);
        Assert.False(string.IsNullOrWhiteSpace(rejectedWc8.ErrorMessage));
    }

    [Fact]
    public async Task BatchEditor_Gen6And7_EnablesLegalityRepairs_SkipsProtectedSlots_AndAppliesWithBackup()
    {
        var selfTest = BatchEditorService.VerifyAdvancedReflectionSelfTest();
        Assert.True(selfTest.Passed, selfTest.Summary);
        Assert.Equal(7, selfTest.TestedFormats);

        var savX = OpenFixture("x.sav");
        var savMoon = OpenFixture("moon.sav");

        // All batch operations including legality repairs are enabled for validated Gen 6 and Gen 7 saves
        foreach (var save in new SaveFile[] { savX.SaveFile, savMoon.SaveFile })
        {
            var ops = BatchEditorService.GetOperationsForSave(save).ToDictionary(o => o.Kind);
            Assert.True(ops[BatchOperationKind.SyncOtToSave].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.SetLevel].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.MaximizeIvs].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.ClearEvs].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.SetHeldItem].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.HealPp].IsSupportedForSave);

            Assert.True(ops[BatchOperationKind.ReLegalize].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.SuggestLegalMetLocation].IsSupportedForSave);
            Assert.True(ops[BatchOperationKind.RemoveInvalidRibbons].IsSupportedForSave);
        }

        // Unsupported formats (Let's Go, ORAS Demo) keep legality repairs disabled
        foreach (var unsupported in new SaveFile[] { new SAV7b(), new SAV6AODemo() })
        {
            var ops = BatchEditorService.GetOperationsForSave(unsupported).ToDictionary(o => o.Kind);
            Assert.False(ops[BatchOperationKind.ReLegalize].IsSupportedForSave);
            Assert.False(ops[BatchOperationKind.SuggestLegalMetLocation].IsSupportedForSave);
            Assert.False(ops[BatchOperationKind.RemoveInvalidRibbons].IsSupportedForSave);
        }

        // Gen 7 language options include CHS and CHT; Gen 6 keeps 7 languages
        Assert.Equal(7, BatchEditorService.GetLanguageOptions(savX.SaveFile).Count);
        Assert.Equal(9, BatchEditorService.GetLanguageOptions(savMoon.SaveFile).Count);

        // Running legality repair rules on an illegal Gen 6 party Pokémon fixes it cleanly in dry-run
        var brokenX = savX.GetPartySlot(0).Clone();
        brokenX.Move1 = (ushort)Move.Judgment;
        if (brokenX is PK6 pk6) pk6.RibbonChampionG3 = true;
        savX.SetPartySlot(0, brokenX, EntityImportSettings.None);

        var repairedDry = await _batch.DryRunAsync(
            savX,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Species: brokenX.Species, Scope: SearchScope.Save),
                [
                    new BatchRule(BatchOperationKind.RemoveInvalidRibbons),
                    new BatchRule(BatchOperationKind.ReLegalize),
                ]));
        Assert.Empty(repairedDry.ValidationErrors);
        Assert.Equal(0, repairedDry.FailedCount);
        Assert.True(repairedDry.ModifiedCount > 0);
        var fixedSlot0 = repairedDry.Previews.First(p => p.Slot == PokemonSlotRef.Party(0)).AfterPokemon;
        var fixedLa0 = LegalityReportService.AnalyzeSlot(savX.SaveFile, fixedSlot0, isParty: true);
        Assert.True(LegalityUiHelper.GetStatus(fixedLa0) == LegalityStatus.Legal, $"{fixedLa0.Report()} (elapsed {repairedDry.ElapsedMs:F0}ms, previews={repairedDry.Previews.Count})");

        // Apply safe batch rules + advanced script on Moon with backup verification
        var backupService = new SaveBackupService(Path.Combine(_root, "backups"));
        var moonDry = await _batch.DryRunAsync(
            savMoon,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.MaxPpUps)],
                AdvancedScript: ".CurrentLevel=75"));
        Assert.Empty(moonDry.ValidationErrors);
        Assert.Equal(0, moonDry.FailedCount);
        Assert.True(moonDry.ModifiedCount > 0);

        var applied = _batch.Apply(savMoon, moonDry, new BatchApplyOptions(backupService));
        Assert.True(applied.Succeeded, applied.ErrorMessage);
        Assert.NotNull(applied.BackupFilePath);
        Assert.True(File.Exists(applied.BackupFilePath));
        Assert.Equal(75, savMoon.GetPartySlot(0).CurrentLevel);
        Assert.Equal(3, savMoon.GetPartySlot(0).Move1_PPUps);

        var reloadedMoon = SaveSession.OpenFromBytes(savMoon.SerializeForExport(), "main");
        Assert.True(reloadedMoon.SaveFile.ChecksumsValid);
        Assert.Equal(75, reloadedMoon.GetPartySlot(0).CurrentLevel);

        // Protected Battle Team Box slot on Gen 7 is skipped by Batch Editor
        var teamSave = new SAV7USUM { Version = GameVersion.US };
        var protectedMon = new PK7 { Species = (ushort)Species.Pikachu, CurrentLevel = 20, EXP = Experience.GetEXP(20, 0) };
        protectedMon.RefreshChecksum();
        teamSave.SetBoxSlotAtIndex(protectedMon, 0, 0);
        teamSave.SetBoxSlotAtIndex(protectedMon.Clone(), 0, 1);
        teamSave.BoxLayout.LoadBattleTeams();
        teamSave.BoxLayout.TeamSlots[0] = 0; // Box 0, Slot 0 locked in Battle Team 1
        teamSave.BoxLayout.SaveBattleTeams();
        teamSave.BoxLayout.SetIsTeamLocked(0, true);

        var teamSession = OpenSynthetic(teamSave);
        Assert.True(teamSession.IsProtected(PokemonSlotRef.Box(0, 0)));
        Assert.False(teamSession.IsProtected(PokemonSlotRef.Box(0, 1)));

        var teamDry = await _batch.DryRunAsync(
            teamSession,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.CurrentBox, CurrentBoxIndex: 0),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.SetLevel, IntValue: 50)]));
        Assert.DoesNotContain(teamDry.Previews, p => p.Slot == PokemonSlotRef.Box(0, 0));
        Assert.Contains(teamDry.Previews, p => p.Slot == PokemonSlotRef.Box(0, 1));
    }

    [Fact]
    public void GenerationUtilities_RtcFeebasAndRecords_RemainDisabledForAll3DsFamilies()
    {
        var rtc = new RtcService();
        var feebas = new FeebasService();
        var records = new RecordsService();

        SaveFile[] threeDsSaves =
        [
            new SAV6XY { Version = GameVersion.X },
            new SAV6AO { Version = GameVersion.OR },
            new SAV7SM { Version = GameVersion.MN },
            new SAV7USUM { Version = GameVersion.US },
        ];

        foreach (var save in threeDsSaves)
        {
            Assert.False(rtc.GetCapabilities(save).IsSupported);
            Assert.False(feebas.GetCapabilities(save).IsSupported);
            Assert.False(records.GetCapabilities(save).IsSupported);
        }
    }
}
