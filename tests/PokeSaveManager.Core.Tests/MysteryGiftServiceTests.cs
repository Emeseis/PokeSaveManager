using PKHeX.Core;
using PokeSaveManager.Core.Generation;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.MysteryGifts;
using PokeSaveManager.Core.Saves;
using Xunit;

namespace PokeSaveManager.Core.Tests;

public sealed class MysteryGiftServiceTests
{
    private readonly MysteryGiftService _service = new();

    private static SaveSession OpenFixtureInMemory(string fileName)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fileName);
        return SaveSession.OpenFromBytes(bytes, fileName);
    }

    [Fact]
    public void BuiltInCatalog_LoadsGen1To5Events_WithExpectedMgdbCounts()
    {
        var all = _service.GetAllBuiltInEvents();

        var gen4Count = all.Count(e => e.SourceKind == MysteryEventSourceKind.BuiltInGen4Pcd);
        var gen5Count = all.Count(e => e.SourceKind == MysteryEventSourceKind.BuiltInGen5Pgf);
        var gen1To3Count = all.Count(e => e.SourceKind == MysteryEventSourceKind.BuiltInGen1To3Gift);

        Assert.Equal(590, gen4Count);
        Assert.Equal(709, gen5Count);
        Assert.True(gen1To3Count > 100, $"Expected Gen 1-3 built-in gifts, found {gen1To3Count}");

        var filtered = _service.QueryBuiltInEvents(new MysteryEventQuery(Generation: 5, EntityOnly: true), maxResults: 50);
        Assert.Equal(50, filtered.Count);
        Assert.All(filtered, e =>
        {
            Assert.Equal(5, e.Generation);
            Assert.True(e.IsEntity);
        });
    }

    [Fact]
    public void GeneratePreview_BuiltInEventsGen1To5_IncludingGen5EggPgf_AreLegal()
    {
        var savPt = OpenFixtureInMemory("Pokemon Platinum.sav");
        var savB = OpenFixtureInMemory("Black - Full Completion.sav");

        // Gen 4 entity PCD
        var g4Event = _service.GetAllBuiltInEvents().First(e => e.Generation == 4 && e.IsEntity);
        var g4Preview = _service.GeneratePreviewFromEvent(g4Event, savPt);
        Assert.Equal(LegalityStatus.Legal, g4Preview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, g4Preview.SaveLegalityStatus);

        // Gen 5 Egg PGF (CardID = 29, Axew egg) — verifies MetDate normalization!
        var g5Egg = _service.GetAllBuiltInEvents().First(e => e.Generation == 5 && e.IsEntity && e.IsEgg && e.CardId == 29);
        var g5EggPreview = _service.GeneratePreviewFromEvent(g5Egg, savB);
        Assert.True(g5EggPreview.IsEgg);
        Assert.Equal(LegalityStatus.Legal, g5EggPreview.NativeLegalityStatus);
        Assert.Equal(LegalityStatus.Legal, g5EggPreview.SaveLegalityStatus);
    }

    [Fact]
    public void GetSaveCardSlots_ReadsRealCardsFromGen4AndGen5Fixtures()
    {
        var pearl = OpenFixtureInMemory("Manaphy Pearl.sav");
        var pearlSlots = _service.GetSaveCardSlots(pearl.SaveFile);
        Assert.Equal(11, pearlSlots.Count);
        Assert.Equal(8, pearlSlots.Count(s => s.Kind == SaveCardSlotKind.Gen4Pgt && !s.IsEmpty));

        var pt = OpenFixtureInMemory("Pokemon Platinum.sav");
        var ptSlots = _service.GetSaveCardSlots(pt.SaveFile);
        Assert.Equal(3, ptSlots.Count(s => s.Kind == SaveCardSlotKind.Gen4Pcd && !s.IsEmpty));
        Assert.Equal(3, ptSlots.Count(s => s.Kind == SaveCardSlotKind.Gen4Pgt && !s.IsEmpty));

        var hg = OpenFixtureInMemory("Pokemon Heart Gold  (JP)old.sav");
        var hgSlots = _service.GetSaveCardSlots(hg.SaveFile);
        Assert.Equal(3, hgSlots.Count(s => s.Kind == SaveCardSlotKind.Gen4Pcd && !s.IsEmpty));

        var black = OpenFixtureInMemory("Black - Full Completion.sav");
        var blackSlots = _service.GetSaveCardSlots(black.SaveFile);
        Assert.Equal(12, blackSlots.Count);
        Assert.Equal(11, blackSlots.Count(s => !s.IsEmpty));

        var w2 = OpenFixtureInMemory("Test-Save-White-2.sav");
        var w2Slots = _service.GetSaveCardSlots(w2.SaveFile);
        Assert.Equal(2, w2Slots.Count(s => !s.IsEmpty));
    }

    [Fact]
    public void Gen4_InjectPcdWithPgtAndClear_RoundTripsWithValidChecksums()
    {
        var session = OpenFixtureInMemory("Pokemon Platinum.sav");
        var samplePcd = EncounterEvent.MGDB_G4.First(p => p.IsEntity && p.Species == (ushort)Species.Manaphy);

        var queued = _service.FindFirstEmptyGen4PgtSlot(session.SaveFile);
        var ok = _service.InjectCard(session, samplePcd, targetSlotIndex: 2,
            alsoInjectGen4Pgt: true, markReceivedFlag: true, out var msg, allowReplace: true);
        Assert.True(ok, msg);
        Assert.True(session.IsDirty);
        Assert.True(((SAV4)session.SaveFile).IsMysteryGiftUnlocked);

        var exported = session.SerializeForExport();
        var reloaded = SaveSession.OpenFromBytes(exported, "platinum_roundtrip.sav");
        Assert.True(reloaded.SaveFile.ChecksumsValid);

        var slots = _service.GetSaveCardSlots(reloaded.SaveFile);
        var block = ((SAV4)reloaded.SaveFile).Mystery;
        Assert.True(block.IsDeliveryManActive);
        Assert.Equal(3, block.GetMysteryGiftPGT(queued).Slot);
        var pcd0 = slots.First(s => s.Kind == SaveCardSlotKind.Gen4Pcd && s.SlotIndex == 2);
        Assert.False(pcd0.IsEmpty);
        Assert.Equal((ushort)Species.Manaphy, pcd0.Species);

        // Clear slot 0 and verify
        var cleared = _service.ClearSaveCardSlot(reloaded, SaveCardSlotKind.Gen4Pcd, 2, out var clearMsg);
        Assert.True(cleared, clearMsg);
        var afterClear = _service.GetSaveCardSlots(reloaded.SaveFile)
            .First(s => s.Kind == SaveCardSlotKind.Gen4Pcd && s.SlotIndex == 2);
        Assert.True(afterClear.IsEmpty);
    }

    [Fact]
    public void Gen5_InjectPgfToggleUsedAndClear_RoundTripsWithValidChecksums()
    {
        var session = OpenFixtureInMemory("Test-Save-White-2.sav");
        var samplePgf = EncounterEvent.MGDB_G5.First(p => p.IsEntity && !p.IsEgg);

        var emptySlot = _service.FindFirstEmptyPrimarySlot(session.SaveFile);
        Assert.True(emptySlot >= 0);

        var ok = _service.InjectCard(session, samplePgf, targetSlotIndex: emptySlot, alsoInjectGen4Pgt: false, markReceivedFlag: true, out var msg);
        Assert.True(ok, msg);

        var toggled = _service.ToggleGiftUsed(session, SaveCardSlotKind.Gen5Pgf, emptySlot, out var toggleMsg);
        Assert.True(toggled, toggleMsg);

        var exported = session.SerializeForExport();
        var reloaded = SaveSession.OpenFromBytes(exported, "w2_roundtrip.sav");
        Assert.True(reloaded.SaveFile.ChecksumsValid);

        var slot = _service.GetSaveCardSlots(reloaded.SaveFile)[emptySlot];
        Assert.False(slot.IsEmpty);
        Assert.Equal(samplePgf.Species, slot.Species);

        Assert.True(_service.ClearSaveCardSlot(reloaded, SaveCardSlotKind.Gen5Pgf, emptySlot, out _));
        Assert.True(_service.GetSaveCardSlots(reloaded.SaveFile)[emptySlot].IsEmpty);
    }

    [Fact]
    public void Gen3_Wc3InjectValidateAndClear_WorksOnEmeraldAndRejectsMismatch()
    {
        var emerald = OpenFixtureInMemory("POKEMON EMER_BPEE-0.sav");
        var caps = _service.GetCapabilities(emerald.SaveFile);
        Assert.Equal(SaveWonderCardMode.Gen3WonderCard, caps.Mode);
        Assert.True(caps.CanImportWc3);

        // Create a valid 332-byte INTL WonderCard3
        var rawIntl = new byte[WonderCard3.SIZE];
        var wc3 = new WonderCard3(rawIntl)
        {
            CardID = 7,
            Title = "MYSTICTICKET",
            Subtitle = "Navel Rock",
        };
        wc3.FixChecksum();

        var parsed = _service.ParseExternalFile(wc3.Data.ToArray(), "mystic.wc3", emerald.SaveFile);
        Assert.Null(parsed.ErrorMessage);
        Assert.True(parsed.IsCompatibleWithOpenSave);
        Assert.NotNull(parsed.Gen3Card);

        var injected = _service.InjectGen3WonderCard(
            emerald, parsed.Gen3Card!, parsed.IsGen3Japanese, out var msg, allowReplace: true);
        Assert.True(injected, msg);

        var reloaded = SaveSession.OpenFromBytes(emerald.SerializeForExport(), "emerald_wc3.sav");
        Assert.True(reloaded.SaveFile.ChecksumsValid);
        var wcSlot = _service.GetSaveCardSlots(reloaded.SaveFile).First(s => s.Kind == SaveCardSlotKind.Gen3WonderCard);
        Assert.False(wcSlot.IsEmpty);
        Assert.Equal(7, wcSlot.CardId);
        Assert.True(wcSlot.IsChecksumValid);

        // Language size mismatch (172-byte JPN into INTL Emerald) must fail cleanly
        var jpnWc3 = new WonderCard3(new byte[WonderCard3.SIZE_JAP]);
        Assert.False(_service.InjectGen3WonderCard(reloaded, jpnWc3, isJapaneseCard: true, out var mismatchMsg));
        Assert.Contains("mismatch", mismatchMsg, StringComparison.OrdinalIgnoreCase);

        // Clear
        Assert.True(_service.ClearSaveCardSlot(reloaded, SaveCardSlotKind.Gen3WonderCard, 0, out _));
        var clearedSlot = _service.GetSaveCardSlots(reloaded.SaveFile).First(s => s.Kind == SaveCardSlotKind.Gen3WonderCard);
        Assert.True(clearedSlot.IsEmpty);

        // Ruby (SAV3RS) is read-only MysteryEventOnly; Red (SAV1) is Unsupported
        var ruby = OpenFixtureInMemory("POKEMON RUBY_AXVE-0.sav");
        Assert.Equal(SaveWonderCardMode.Gen3MysteryEventOnly, _service.GetCapabilities(ruby.SaveFile).Mode);

        var red = OpenFixtureInMemory("POKEMON RED-0.sav");
        Assert.Equal(SaveWonderCardMode.Unsupported, _service.GetCapabilities(red.SaveFile).Mode);
    }

    [Fact]
    public void Injection_RejectsEmptyCardsAndFullQueueWithoutMutatingTheSave()
    {
        var white = OpenFixtureInMemory("Test-Save-White-2.sav");
        var oldWhite = white.SerializeForExport();
        Assert.NotNull(_service.ParseExternalFile(new byte[PGF.Size], "empty.pgf", white.SaveFile).ErrorMessage);
        Assert.False(_service.InjectCard(white, new PGF(), 0, false, false, out _, allowReplace: true));
        Assert.Equal(oldWhite, white.SerializeForExport());

        var platinum = OpenFixtureInMemory("Pokemon Platinum.sav");
        var block = ((SAV4)platinum.SaveFile).Mystery;
        var card = EncounterEvent.MGDB_G4.First(p => p.IsEntity && p.CanConvertToPGT);
        for (var i = 0; i < MysteryGiftService.Gen4PgtSlotCount; i++)
            block.SetMysteryGift(i, card.Gift.Clone());
        var oldPlatinum = platinum.SerializeForExport();
        Assert.False(_service.InjectCard(platinum, card, 2, true, true, out var error, allowReplace: true));
        Assert.Contains("queue is full", error);
        Assert.Equal(oldPlatinum, platinum.SerializeForExport());
    }

    [Fact]
    public void ParseExternalFile_HandlesValidPcdPgfAndRejectsInvalidOrGen6()
    {
        var savPt = OpenFixtureInMemory("Pokemon Platinum.sav");
        var samplePcd = EncounterEvent.MGDB_G4.First(p => p.IsEntity);
        var pcdBytes = samplePcd.Write().ToArray();

        var parsedPcd = _service.ParseExternalFile(pcdBytes, "event.pcd", savPt.SaveFile);
        Assert.Null(parsedPcd.ErrorMessage);
        Assert.True(parsedPcd.IsCompatibleWithOpenSave);
        Assert.IsType<PCD>(parsedPcd.Gift);

        // Invalid/corrupt bytes
        var bad = _service.ParseExternalFile([1, 2, 3, 4], "bad.pcd", savPt.SaveFile);
        Assert.False(bad.IsSupportedGen1To5);
        Assert.False(string.IsNullOrWhiteSpace(bad.ErrorMessage));

        // Gen 6 WC6 must be rejected
        var wc6Bytes = new byte[WC6.Size];
        var rejected = _service.ParseExternalFile(wc6Bytes, "gen6.wc6", savPt.SaveFile);
        Assert.False(rejected.IsSupportedGen1To5);
        Assert.False(string.IsNullOrWhiteSpace(rejected.ErrorMessage));
    }
}
