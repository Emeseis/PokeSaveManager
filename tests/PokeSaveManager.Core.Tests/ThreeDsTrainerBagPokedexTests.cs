using PKHeX.Core;
using PokeSaveManager.Core.Bag;
using PokeSaveManager.Core.Pokedex;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trainer;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsTrainerBagPokedexTests
{
    private readonly PokedexService _pokedex = new();

    private static SaveSession OpenFixture(string fixture) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fixture), "main");

    private static SaveSession OpenSynthetic(SaveFile save)
    {
        var bytes = save.Write().ToArray();
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        return SaveSession.OpenFromBytes(bytes, "main");
    }

    private static SaveSession CreateOmegaRubySession()
    {
        var save = new SAV6AO { Version = GameVersion.OR, OT = "MAY", Gender = 1, TID16 = 11111, SID16 = 22222, Language = (int)LanguageID.English };
        var starter = new PK6
        {
            Species = (ushort)Species.Mudkip,
            CurrentLevel = 10,
            OriginalTrainerName = "MAY",
            OriginalTrainerGender = 1,
            TID16 = 11111,
            SID16 = 22222,
            PID = 0x12345678,
            Language = (int)LanguageID.English,
        };
        starter.RefreshChecksum();
        save.SetPartySlotAtIndex(starter, 0, EntityImportSettings.None);
        return OpenSynthetic(save);
    }

    private static SaveSession CreateUltraSunSession()
    {
        var save = new SAV7USUM { Version = GameVersion.US, OT = "ELIO", Gender = 0, Language = (int)LanguageID.English };
        save.ID32 = 1234_654321u;
        var pk = new PK7
        {
            Species = (ushort)Species.Lycanroc,
            Form = 2, // Dusk
            CurrentLevel = 35,
            OriginalTrainerName = "ELIO",
            OriginalTrainerGender = 0,
            TID16 = save.TID16,
            SID16 = save.SID16,
            PID = 0x12345678,
            Language = (int)LanguageID.English,
        };
        pk.RefreshChecksum();
        save.SetPartySlotAtIndex(pk, 0, EntityImportSettings.None);
        return OpenSynthetic(save);
    }

    [Fact]
    public void Trainer_XY_KalosBadgesMaisonBpAndTsvRoundTrip()
    {
        var session = OpenFixture("x.sav");
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);

        Assert.False(snap.UsesSevenDigitId);
        Assert.False(snap.UsesAlolaStamps);
        Assert.Equal("GYM BADGES", snap.ProgressTitle);
        Assert.Equal(8, snap.Badges.Count);
        Assert.Equal("Bug", snap.Badges[0].Name);
        Assert.Equal("Iceberg", snap.Badges[7].Name);
        Assert.Equal("Battle Maison BP", snap.ExtraCurrencyLabel);
        Assert.Equal(999, snap.MaxPlayedHours);
        Assert.Equal((uint)(session.SaveFile.SID16 ^ session.SaveFile.TID16) >> 4, snap.TrainerShinyValue);

        TrainerInfoService.SetMoney(session, 9_999_999);
        TrainerInfoService.SetExtraCurrency(session, 1234);
        TrainerInfoService.SetPlaytime(session, 1500, 70, 99);
        TrainerInfoService.SetAllBadges(session, false);
        TrainerInfoService.ToggleBadge(session, 0);
        TrainerInfoService.ToggleBadge(session, 7);

        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        var after = TrainerInfoService.GetSnapshot(reloaded.SaveFile);

        Assert.Equal(9_999_999u, after.Money);
        Assert.Equal(1234u, after.ExtraCurrencyValue);
        Assert.Equal(999, after.PlayedHours);
        Assert.Equal(59, after.PlayedMinutes);
        Assert.Equal(59, after.PlayedSeconds);
        Assert.True(after.Badges[0].IsEarned);
        Assert.False(after.Badges[1].IsEarned);
        Assert.True(after.Badges[7].IsEarned);
    }

    [Fact]
    public void Trainer_ORAS_HoennBadgesAndSyncOwnedRoundTrip()
    {
        var session = CreateOmegaRubySession();
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);

        Assert.Equal(8, snap.Badges.Count);
        Assert.Equal("Stone", snap.Badges[0].Name);
        Assert.Equal("badges/17.png", snap.Badges[0].SpritePath);
        Assert.Equal("Battle Maison BP", snap.ExtraCurrencyLabel);

        var synced = TrainerInfoService.SetOtName(session, "BRENDAN", syncOwnedPokemon: true);
        Assert.Equal(1, synced);
        TrainerInfoService.SetAllBadges(session, true);
        TrainerInfoService.SetExtraCurrency(session, 4321);

        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        var after = TrainerInfoService.GetSnapshot(reloaded.SaveFile);
        Assert.Equal("BRENDAN", after.OtName);
        Assert.Equal("BRENDAN", reloaded.GetPartySlot(0).OriginalTrainerName);
        Assert.Equal(4321u, after.ExtraCurrencyValue);
        Assert.All(after.Badges, b => Assert.True(b.IsEarned));
    }

    [Fact]
    public void Trainer_Gen7_SixDigitIdAlolaStampsAndBattleTreeBpRoundTrip()
    {
        var session = CreateUltraSunSession();
        var snap = TrainerInfoService.GetSnapshot(session.SaveFile);

        Assert.True(snap.UsesSevenDigitId);
        Assert.True(snap.UsesAlolaStamps);
        Assert.Equal("ALOLA STAMPS", snap.ProgressTitle);
        Assert.Equal(654321u, snap.DisplayTid);
        Assert.Equal(1234u, snap.DisplaySid);
        Assert.Equal(15, snap.Badges.Count);
        Assert.Equal("Battle Tree BP", snap.ExtraCurrencyLabel);
        Assert.Equal((uint)(session.SaveFile.SID16 ^ session.SaveFile.TID16) >> 4, snap.TrainerShinyValue);

        var syncedTid = TrainerInfoService.SetDisplayTid(session, 777777u, syncOwnedPokemon: true);
        var syncedSid = TrainerInfoService.SetDisplaySid(session, 2026u, syncOwnedPokemon: true);
        Assert.Equal(1, syncedTid);
        Assert.Equal(1, syncedSid);

        TrainerInfoService.SetExtraCurrency(session, 2500);
        TrainerInfoService.SetAllBadges(session, false);
        TrainerInfoService.ToggleBadge(session, 0);
        TrainerInfoService.ToggleBadge(session, 14);

        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        var after = TrainerInfoService.GetSnapshot(reloaded.SaveFile);
        var owned = reloaded.GetPartySlot(0);

        Assert.Equal(777777u, after.DisplayTid);
        Assert.Equal(2026u, after.DisplaySid);
        Assert.Equal(reloaded.SaveFile.ID32, owned.ID32);
        Assert.Equal(2500u, after.ExtraCurrencyValue);
        Assert.True(after.Badges[0].IsEarned);
        Assert.False(after.Badges[1].IsEarned);
        Assert.True(after.Badges[14].IsEarned);
    }

    [Fact]
    public void Bag_AllFourThreeDsFamilies_EditAndRespectSingleUnitPouches()
    {
        SaveSession[] sessions =
        [
            OpenFixture("x.sav"),
            CreateOmegaRubySession(),
            OpenFixture("moon.sav"),
            CreateUltraSunSession(),
        ];

        foreach (var session in sessions)
        {
            var pouches = BagService.GetPouches(session.SaveFile);
            Assert.NotEmpty(pouches);

            var itemsIdx = pouches.ToList().FindIndex(p => p.Type == InventoryType.Items);
            Assert.True(itemsIdx >= 0);
            var options = BagService.GetValidItemOptions(session.SaveFile, itemsIdx);
            Assert.NotEmpty(options);
            var ultraBall = options.First(o => o.Name.Contains("Ultra Ball", StringComparison.OrdinalIgnoreCase));

            Assert.True(BagService.TryAddItem(session, itemsIdx, ultraBall.Id, 25, out var addErr), addErr);
            var entry = Assert.Single(BagService.GetItems(session.SaveFile, itemsIdx), i => i.ItemId == ultraBall.Id);
            BagService.SetItemCount(session, itemsIdx, entry.SlotIndex, 77);
            BagService.SortPouch(session, itemsIdx, BagSortMode.Name);

            var medicineIdx = pouches.ToList().FindIndex(p => p.Type == InventoryType.Medicine);
            Assert.True(medicineIdx >= 0);
            var medOptions = BagService.GetValidItemOptions(session.SaveFile, medicineIdx);
            var rareCandy = medOptions.First(o => o.Name.Contains("Rare Candy", StringComparison.OrdinalIgnoreCase));
            Assert.True(BagService.TryAddItem(session, medicineIdx, rareCandy.Id, 10, out var medErr), medErr);

            var keyIdx = pouches.ToList().FindIndex(p => p.IsKeyItems);
            Assert.True(keyIdx >= 0);
            Assert.True(pouches[keyIdx].IsSingleUnit);
            Assert.False(BagService.TrySetAllExistingCounts(session, keyIdx, 99, out _));

            var tmIdx = pouches.ToList().FindIndex(p => p.Type == InventoryType.TMHMs);
            Assert.True(tmIdx >= 0);
            Assert.True(pouches[tmIdx].IsSingleUnit);
            Assert.False(BagService.TrySetAllExistingCounts(session, tmIdx, 99, out _));

            var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
            var reloadedItem = Assert.Single(BagService.GetItems(reloaded.SaveFile, itemsIdx), i => i.ItemId == ultraBall.Id);
            Assert.Equal(77, reloadedItem.Count);
            var reloadedCandy = Assert.Single(BagService.GetItems(reloaded.SaveFile, medicineIdx), i => i.ItemId == rareCandy.Id);
            Assert.True(reloadedCandy.Count >= 10);
        }

        var usum = CreateUltraSunSession();
        var usumPouches = BagService.GetPouches(usum.SaveFile);
        var zIdx = usumPouches.ToList().FindIndex(p => p.Type == InventoryType.ZCrystals);
        Assert.True(zIdx >= 0);
        Assert.Equal("Z-Crystals", usumPouches[zIdx].DisplayName);
        Assert.True(usumPouches[zIdx].IsSingleUnit);

        var zOptions = BagService.GetValidItemOptions(usum.SaveFile, zIdx);
        Assert.NotEmpty(zOptions);
        var crystal = zOptions[0];
        Assert.True(BagService.TryAddItem(usum, zIdx, crystal.Id, 5, out var zErr), zErr);
        Assert.False(BagService.TryAddItem(usum, zIdx, crystal.Id, 1, out _));

        var usumReloaded = SaveSession.OpenFromBytes(usum.SerializeForExport(), "main");
        var zItem = Assert.Single(BagService.GetItems(usumReloaded.SaveFile, zIdx), i => i.ItemId == crystal.Id);
        Assert.Equal(1, zItem.Count);
    }

    [Fact]
    public void Pokedex_Gen6_XYAndORAS_EditGenderShinyFormsSevenLanguagesSpindaAndNatDex()
    {
        var xy = OpenFixture("x.sav");
        var xyCaps = _pokedex.GetCapabilities(xy.SaveFile);
        Assert.Equal(PokedexGenerationMode.Gen6Zukan, xyCaps.Mode);
        Assert.Equal((ushort)721, xyCaps.MaxSpecies);
        Assert.True(xyCaps.SupportsNationalDex);
        Assert.True(xyCaps.SupportsSpindaPid);

        Assert.True(_pokedex.SetNationalDex(xy, true));
        _pokedex.ClearAll(xy);
        Assert.Equal(0, xy.SaveFile.SeenCount);
        Assert.True(((SAV6XY)xy.SaveFile).Zukan.IsNationalDexUnlocked);

        var pika = _pokedex.SetGenderShinyFlags(xy, (ushort)Species.Pikachu, true, false, false, true);
        Assert.True(pika.SeenMale);
        Assert.False(pika.SeenFemale);
        Assert.False(pika.SeenShinyMale);
        Assert.True(pika.SeenShinyFemale);

        // Toggle all 7 Gen 6 languages including Korean (bit 6).
        Assert.Equal(7, pika.Languages.Count);
        foreach (var lang in pika.Languages)
        {
            _pokedex.SetLanguageFlag(xy, (ushort)Species.Pikachu, lang.BitIndex, lang.LanguageId, true);
        }

        var vivillon = _pokedex.SetFormSeen(xy, (ushort)Species.Vivillon, formIndex: 5, seenNormal: true, seenShiny: true);
        Assert.Equal(20, vivillon.Forms.Count);
        Assert.True(vivillon.Forms[5].SeenNormal);
        Assert.True(vivillon.Forms[5].SeenShiny);

        var spinda = _pokedex.SetSpindaPid(xy, 0xCAFEBABEu);
        Assert.Equal(0xCAFEBABEu, spinda.SpindaPid);

        var reloadedXy = SaveSession.OpenFromBytes(xy.SerializeForExport(), "main");
        var reloadedPika = _pokedex.GetEntryDetail(reloadedXy, (ushort)Species.Pikachu);
        Assert.All(reloadedPika.Languages, l => Assert.True(l.IsSet));
        Assert.Contains(reloadedPika.Languages, l => l.LanguageId == LanguageID.Korean && l.IsSet);
        Assert.Equal(0xCAFEBABEu, _pokedex.GetEntryDetail(reloadedXy, (ushort)Species.Spinda).SpindaPid);

        var oras = CreateOmegaRubySession();
        var synced = _pokedex.SyncFromOwned(oras);
        Assert.Equal(1, synced.AffectedCount);
        Assert.True(oras.SaveFile.GetCaught((ushort)Species.Mudkip));
        var caughtAll = _pokedex.MarkCaughtAll(oras, includeShiny: false, allLanguages: true);
        Assert.Equal(721, caughtAll.CaughtCount);
        Assert.All(_pokedex.GetEntryDetail(oras, (ushort)Species.Mudkip).Languages, l => Assert.True(l.IsSet));
    }

    [Fact]
    public void Pokedex_Gen7_MoonAndUSUM_EditGenderShinyFormsNineLanguagesAndBatchRoundTrip()
    {
        var moon = OpenFixture("moon.sav");
        var moonCaps = _pokedex.GetCapabilities(moon.SaveFile);
        Assert.Equal(PokedexGenerationMode.Gen7Zukan, moonCaps.Mode);
        Assert.Equal((ushort)802, moonCaps.MaxSpecies);
        Assert.False(moonCaps.SupportsNationalDex);
        Assert.False(moonCaps.SupportsSpindaPid);

        var cleared = _pokedex.ClearAll(moon);
        Assert.Equal(0, cleared.SeenCount);
        Assert.Equal(0, cleared.CaughtCount);

        var pika = _pokedex.SetGenderShinyFlags(moon, (ushort)Species.Pikachu, true, false, false, true);
        Assert.True(pika.SeenMale);
        Assert.False(pika.SeenFemale);
        Assert.False(pika.SeenShinyMale);
        Assert.True(pika.SeenShinyFemale);
        Assert.Equal(9, pika.Languages.Count);

        foreach (var lang in pika.Languages)
        {
            _pokedex.SetLanguageFlag(moon, (ushort)Species.Pikachu, lang.BitIndex, lang.LanguageId, true);
        }

        var raichu = _pokedex.SetFormSeen(moon, (ushort)Species.Raichu, formIndex: 1, seenNormal: true, seenShiny: true);
        Assert.Equal(2, raichu.Forms.Count);
        Assert.True(raichu.Forms[1].SeenNormal);
        Assert.True(raichu.Forms[1].SeenShiny);

        var reloadedMoon = SaveSession.OpenFromBytes(moon.SerializeForExport(), "main");
        var reloadedPika = _pokedex.GetEntryDetail(reloadedMoon, (ushort)Species.Pikachu);
        Assert.All(reloadedPika.Languages, l => Assert.True(l.IsSet));
        Assert.Contains(reloadedPika.Languages, l => l.LanguageId == LanguageID.ChineseS && l.IsSet);
        Assert.Contains(reloadedPika.Languages, l => l.LanguageId == LanguageID.ChineseT && l.IsSet);
        var reloadedRaichu = _pokedex.GetEntryDetail(reloadedMoon, (ushort)Species.Raichu);
        Assert.True(reloadedRaichu.Forms[1].SeenNormal);
        Assert.True(reloadedRaichu.Forms[1].SeenShiny);

        var usum = CreateUltraSunSession();
        Assert.Equal((ushort)807, _pokedex.GetCapabilities(usum.SaveFile).MaxSpecies);
        var synced = _pokedex.SyncFromOwned(usum);
        Assert.Equal(1, synced.AffectedCount);
        var lycanroc = _pokedex.GetEntryDetail(usum, (ushort)Species.Lycanroc);
        Assert.True(lycanroc.Caught);
        Assert.True(lycanroc.Forms.Count >= 3);
        Assert.True(lycanroc.Forms[2].SeenNormal);

        var caughtAll = _pokedex.MarkCaughtAll(usum, includeShiny: false, allLanguages: true);
        Assert.Equal(807, caughtAll.CaughtCount);
        var usumReloaded = SaveSession.OpenFromBytes(usum.SerializeForExport(), "main");
        Assert.Equal(807, usumReloaded.SaveFile.CaughtCount);
    }
}
