using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trade;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsBankAndTradeTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("psm-3ds-bt-").FullName;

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

    private string WriteMain(string folder, byte[] bytes)
    {
        var dir = Path.Combine(_root, folder);
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, "main");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    [Fact]
    public void Bank_Gen6And7_DepositQueryJsonBackupAndRejectUnknownFormats()
    {
        var bank = new PokemonBankService(Path.Combine(_root, "bank.db"));
        var pk6 = new PK6
        {
            Species = (ushort)Species.Pikachu,
            Form = 1, // ORAS Cosplay Pikachu
            CurrentLevel = 25,
            OriginalTrainerName = "MAY",
            TID16 = 12345,
            PID = 0x11223344,
            Language = (int)LanguageID.English,
        };
        pk6.RefreshChecksum();

        var pk7 = new PK7
        {
            Species = (ushort)Species.Raichu,
            Form = 1, // Alolan Raichu
            CurrentLevel = 40,
            OriginalTrainerName = "ELIO",
            TID16 = 23456,
            PID = 0x55667788,
            Language = (int)LanguageID.English,
        };
        pk7.RefreshChecksum();

        Assert.True(bank.TryAddPokemon(pk6, "Hoenn", "OR", skipIfDuplicate: true, out var id6));
        Assert.False(bank.TryAddPokemon(pk6, "Hoenn", "OR", skipIfDuplicate: true, out _));
        Assert.True(bank.TryAddPokemon(pk7, "Alola", "US", skipIfDuplicate: true, out var id7));

        // Reject out-of-scope formats.
        Assert.False(bank.TryAddPokemon(new PB7 { Species = (ushort)Species.Pikachu }, "LGPE", null, true, out _));
        Assert.False(bank.TryAddPokemon(new PK8 { Species = (ushort)Species.Grookey }, "SWSH", null, true, out _));
        Assert.False(bank.TryAddPokemon(new PK9 { Species = (ushort)Species.Sprigatito }, "SV", null, true, out _));

        var g6 = Assert.Single(bank.QuerySummaries(new BankQuery(Generation: 6)));
        Assert.Equal(id6, g6.Id);
        Assert.Equal("a/a_25-1c.png", g6.SpritePath);

        var g7 = Assert.Single(bank.QuerySummaries(new BankQuery(Generation: 7)));
        Assert.Equal(id7, g7.Id);
        Assert.Equal("a/a_26-1.png", g7.SpritePath);

        var jsonPath = Path.Combine(_root, "bank_backup.json");
        Assert.Equal(2, bank.ExportBackupJson(jsonPath));

        var restoredBank = new PokemonBankService(Path.Combine(_root, "bank2.db"));
        var import = restoredBank.ImportBackupJson(jsonPath, skipDuplicates: true);
        Assert.Equal(2, import.AddedCount);
        Assert.Equal(0, import.FailedCount);
        Assert.Equal(2, restoredBank.GetTotalCount());
    }

    [Fact]
    public void Bank_ProgressiveWithdraw_5To6To7_AndBlockBackwardAndVc()
    {
        var bank = new PokemonBankService(Path.Combine(_root, "bank.db"));
        var white2 = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("Test-Save-White-2.sav"), "white2.sav");
        var savX = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("x.sav"), "main");
        var savMoon = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("moon.sav"), "main");

        var pk5 = white2.GetPartySlot(0).Clone();
        pk5.HeldItem = 17; // Potion
        pk5.RefreshChecksum();
        Assert.True(bank.TryAddPokemon(pk5, "Transfer", "White 2", skipIfDuplicate: false, out var id5));

        // Gen 5 -> Gen 6
        var p56 = bank.PreviewWithdraw(id5, savX);
        Assert.True(p56.CanWithdraw, p56.ErrorMessage);
        Assert.True(p56.WasConverted);
        Assert.Equal(6, p56.ConvertedPokemon!.Format);
        Assert.False(string.IsNullOrEmpty(p56.StrippedHeldItemName));
        Assert.Equal(0, p56.ConvertedPokemon.HeldItem);

        // Gen 5 -> Gen 7
        var p57 = bank.PreviewWithdraw(id5, savMoon);
        Assert.True(p57.CanWithdraw, p57.ErrorMessage);
        Assert.Equal(7, p57.ConvertedPokemon!.Format);

        // Gen 6 -> Gen 7 succeeds; Gen 6 -> Gen 5 blocked
        var pk6 = savX.GetPartySlot(1);
        Assert.True(bank.TryAddPokemon(pk6, "Kalos", "X", skipIfDuplicate: false, out var id6));
        var p67 = bank.PreviewWithdraw(id6, savMoon);
        Assert.True(p67.CanWithdraw, p67.ErrorMessage);
        Assert.Equal(7, p67.ConvertedPokemon!.Format);
        Assert.False(bank.PreviewWithdraw(id6, white2).CanWithdraw);

        // Gen 7 -> Gen 6 blocked
        var pk7 = savMoon.GetPartySlot(0);
        Assert.True(bank.TryAddPokemon(pk7, "Alola", "Moon", skipIfDuplicate: false, out var id7));
        Assert.False(bank.PreviewWithdraw(id7, savX).CanWithdraw);

        // Gen 1 -> Gen 7 (Virtual Console) stays blocked for now
        var pk1 = new PK1 { Species = (ushort)Species.Pikachu, CurrentLevel = 15, Move1 = (ushort)Move.ThunderShock };
        pk1.RefreshChecksum();
        Assert.True(bank.TryAddPokemon(pk1, "Kanto", "Red", skipIfDuplicate: false, out var id1));
        Assert.False(bank.PreviewWithdraw(id1, savMoon).CanWithdraw);
    }

    [Fact]
    public void Bank_MoveAndSave_OnThreeDsMain_RecoversWithoutLosingEntry()
    {
        var bank = new PokemonBankService(Path.Combine(_root, "bank.db"));
        var target = WriteMain("oras", TestFixtures.ReadFixtureBytes("x.sav"));
        var backups = new SaveBackupService(Path.Combine(_root, "backups"));
        var session = SaveSession.OpenFromFile(target);

        var pk6 = new PK6
        {
            Species = (ushort)Species.Froakie,
            CurrentLevel = 12,
            OriginalTrainerName = "BANK",
            TID16 = 54321,
            PID = 0x12345678,
            Language = (int)LanguageID.English,
        };
        pk6.RefreshChecksum();
        Assert.True(bank.TryAddPokemon(pk6, "Transfer", null, skipIfDuplicate: false, out var id));
        var preview = bank.PreviewWithdraw(id, session);
        Assert.True(preview.CanWithdraw, preview.ErrorMessage);

        Assert.Throws<IOException>(() => bank.MoveAndSave(preview, session, 0, backups,
            () => throw new IOException("Simulated interruption after 3DS save.")));
        Assert.Equal(1, bank.GetTotalCount());

        var reopenedBank = new PokemonBankService(Path.Combine(_root, "bank.db"));
        Assert.Equal(0, reopenedBank.RecoverPendingWithdrawals());
        Assert.Equal(0, reopenedBank.GetTotalCount());
        Assert.Single(backups.ListBackups());
        Assert.True(SaveSession.OpenFromFile(target).SaveFile.ChecksumsValid);
    }

    [Fact]
    public void SameGen3dsTrade_RejectsVersionExclusiveSpeciesFormsMovesAbilitiesAndItems()
    {
        var savX = OpenSynthetic(new SAV6XY { Version = GameVersion.X, OT = "CALEM" });
        var savOr = OpenSynthetic(new SAV6AO { Version = GameVersion.OR, OT = "MAY" });
        var savSm = OpenSynthetic(new SAV7SM { Version = GameVersion.SN, OT = "SUN" });
        var savUsum = OpenSynthetic(new SAV7USUM { Version = GameVersion.US, OT = "ELIO" });

        // ORAS -> XY checks
        var cosplay = new PK6 { Species = (ushort)Species.Pikachu, Form = 1, CurrentLevel = 20 };
        Assert.False(TradeService.CheckEligibility(cosplay, savOr.SaveFile, savX.SaveFile).CanTransfer);

        var dragonAscent = new PK6 { Species = (ushort)Species.Rayquaza, Move1 = (ushort)Move.DragonAscent, CurrentLevel = 70 };
        Assert.False(TradeService.CheckEligibility(dragonAscent, savOr.SaveFile, savX.SaveFile).CanTransfer);

        var deltaStream = new PK6 { Species = (ushort)Species.Rayquaza, Ability = (int)Ability.DeltaStream, CurrentLevel = 70 };
        Assert.False(TradeService.CheckEligibility(deltaStream, savOr.SaveFile, savX.SaveFile).CanTransfer);

        var sceptilite = new PK6 { Species = (ushort)Species.Sceptile, HeldItem = 752, CurrentLevel = 50 };
        Assert.False(TradeService.CheckEligibility(sceptilite, savOr.SaveFile, savX.SaveFile).CanTransfer);

        // USUM -> SM checks
        var zeraora = new PK7 { Species = (ushort)Species.Zeraora, CurrentLevel = 50 };
        Assert.False(TradeService.CheckEligibility(zeraora, savUsum.SaveFile, savSm.SaveFile).CanTransfer);

        var duskLycanroc = new PK7 { Species = (ushort)Species.Lycanroc, Form = 2, CurrentLevel = 30 };
        Assert.False(TradeService.CheckEligibility(duskLycanroc, savUsum.SaveFile, savSm.SaveFile).CanTransfer);

        var photonGeyser = new PK7 { Species = (ushort)Species.Necrozma, Move1 = (ushort)Move.PhotonGeyser, CurrentLevel = 65 };
        Assert.False(TradeService.CheckEligibility(photonGeyser, savUsum.SaveFile, savSm.SaveFile).CanTransfer);

        var neuroforce = new PK7 { Species = (ushort)Species.Necrozma, Ability = (int)Ability.Neuroforce, CurrentLevel = 65 };
        Assert.False(TradeService.CheckEligibility(neuroforce, savUsum.SaveFile, savSm.SaveFile).CanTransfer);

        var ultranecroziumZ = new PK7 { Species = (ushort)Species.Necrozma, HeldItem = 923, CurrentLevel = 65 };
        Assert.False(TradeService.CheckEligibility(ultranecroziumZ, savUsum.SaveFile, savSm.SaveFile).CanTransfer);
    }

    [Fact]
    public void ThreeDsTradeEvolutions_PreservePumpkabooSizeAndAlolanFormAndConsumeItem()
    {
        var savX = OpenSynthetic(new SAV6XY { Version = GameVersion.X, OT = "CALEM" });
        var savOr = OpenSynthetic(new SAV6AO { Version = GameVersion.OR, OT = "MAY" });

        var itemStrings6 = GameInfo.Strings.GetItemStrings(EntityContext.Gen6, GameVersion.X);
        var sachetId = Array.FindIndex(itemStrings6, s => s.Equals("Sachet", StringComparison.OrdinalIgnoreCase));
        Assert.True(sachetId > 0);

        var pumpkabooSuper = new PK6
        {
            Species = (ushort)Species.Pumpkaboo,
            Form = 3, // Super Size
            CurrentLevel = 25,
            Language = (int)LanguageID.English,
            Nickname = "Pumpkaboo",
            IsNicknamed = false,
            OriginalTrainerName = "CALEM",
        };
        pumpkabooSuper.RefreshChecksum();
        savX.SetBoxSlot(0, 0, pumpkabooSuper, EntityImportSettings.None);

        var spritzee = new PK6
        {
            Species = (ushort)Species.Spritzee,
            HeldItem = sachetId,
            CurrentLevel = 20,
            Language = (int)LanguageID.English,
            Nickname = "Spritzee",
            IsNicknamed = false,
            OriginalTrainerName = "MAY",
        };
        spritzee.RefreshChecksum();
        savOr.SetBoxSlot(0, 0, spritzee, EntityImportSettings.None);

        var plan6 = TradeService.PrepareTrade(savX, PokemonSlotRef.Box(0, 0), savOr, PokemonSlotRef.Box(0, 0));
        Assert.True(plan6.CanExecute, plan6.ErrorMessage);
        Assert.Equal((ushort)Species.Gourgeist, plan6.EvolutionA?.ToSpecies);
        Assert.Equal((ushort)Species.Aromatisse, plan6.EvolutionB?.ToSpecies);
        Assert.True(plan6.EvolutionB?.ConsumesHeldItem);

        TradeService.CommitTrade(plan6, evolveA: true, evolveB: true);
        var gourgeist = savOr.GetBoxSlot(0, 0);
        Assert.Equal((ushort)Species.Gourgeist, gourgeist.Species);
        Assert.Equal((byte)3, gourgeist.Form);
        Assert.Equal("MAY", gourgeist.HandlingTrainerName);

        var aromatisse = savX.GetBoxSlot(0, 0);
        Assert.Equal((ushort)Species.Aromatisse, aromatisse.Species);
        Assert.Equal(0, aromatisse.HeldItem);

        // Gen 7 Alolan Graveler -> Alolan Golem
        var savSm = OpenSynthetic(new SAV7SM { Version = GameVersion.SN, OT = "SUN" });
        var savUsum = OpenSynthetic(new SAV7USUM { Version = GameVersion.US, OT = "ELIO" });
        var graveler = new PK7
        {
            Species = (ushort)Species.Graveler,
            Form = 1,
            CurrentLevel = 30,
            Language = (int)LanguageID.English,
            Nickname = "Graveler",
            IsNicknamed = false,
            OriginalTrainerName = "SUN",
        };
        graveler.RefreshChecksum();
        savSm.SetBoxSlot(0, 0, graveler, EntityImportSettings.None);

        var plan7 = TradeService.PrepareTrade(savSm, PokemonSlotRef.Box(0, 0), savUsum, PokemonSlotRef.Box(0, 0));
        Assert.True(plan7.CanExecute, plan7.ErrorMessage);
        Assert.Equal((ushort)Species.Golem, plan7.EvolutionA?.ToSpecies);
        Assert.Equal((byte)1, plan7.EvolutionA?.ToForm);

        TradeService.CommitTrade(plan7, evolveA: true, evolveB: true);
        var golem = savUsum.GetBoxSlot(0, 0);
        Assert.Equal((ushort)Species.Golem, golem.Species);
        Assert.Equal((byte)1, golem.Form);
    }

    [Fact]
    public void TradeSaveTransaction_TwoThreeDsMainFiles_CommitsAndRollsBackCleanly()
    {
        var pathA = WriteMain("saveA", TestFixtures.ReadFixtureBytes("x.sav"));
        var pathB = WriteMain("saveB", TestFixtures.ReadFixtureBytes("moon.sav"));
        var backups = new SaveBackupService(Path.Combine(_root, "backups"));
        var privDir = Path.Combine(_root, "private");
        Directory.CreateDirectory(privDir);

        var originalA = File.ReadAllBytes(pathA);
        var originalB = File.ReadAllBytes(pathB);

        // Cross-gen transfer X -> Moon (one-way from X Box/Party to empty Moon Box slot)
        var sessionA = SaveSession.OpenFromFile(pathA);
        var sessionB = SaveSession.OpenFromFile(pathB);
        Assert.True(sessionB.TryFindFirstEmptyBoxSlot(0, out var emptyInB));

        var slotA = PokemonSlotRef.Box(0, 0);
        if (sessionA.GetSlot(slotA).Species == 0)
        {
            var transferMon = new PK6
            {
                Species = (ushort)Species.Chespin,
                CurrentLevel = 10,
                OriginalTrainerName = sessionA.SaveFile.OT,
                TID16 = sessionA.SaveFile.TID16,
                SID16 = sessionA.SaveFile.SID16,
                PID = 0x22334455,
                Language = (int)LanguageID.English,
            };
            transferMon.RefreshChecksum();
            sessionA.SetSlot(slotA, transferMon, EntityImportSettings.None);
        }

        var movedSpecies = sessionA.GetSlot(slotA).Species;
        var plan = TradeService.PrepareTrade(sessionA, slotA, sessionB, emptyInB);
        Assert.True(plan.CanExecute, plan.ErrorMessage);
        TradeService.CommitTrade(plan);

        // Simulate crash between writing A and writing B -> must roll back both files.
        Assert.Throws<IOException>(() => TradeSaveTransaction.Save(privDir, sessionA, sessionB, backups, checkpoint =>
        {
            if (checkpoint == TradeSaveCheckpoint.WroteA)
                throw new IOException("Simulated power loss after writing Save A.");
        }));
        Assert.Equal(originalA, File.ReadAllBytes(pathA));
        Assert.Equal(originalB, File.ReadAllBytes(pathB));

        // Now save both cleanly.
        TradeSaveTransaction.Save(privDir, sessionA, sessionB, backups);
        var reopenedA = SaveSession.OpenFromFile(pathA);
        var reopenedB = SaveSession.OpenFromFile(pathB);
        Assert.True(reopenedA.SaveFile.ChecksumsValid);
        Assert.True(reopenedB.SaveFile.ChecksumsValid);
        Assert.Equal(0, reopenedA.GetSlot(slotA).Species);
        Assert.Equal(movedSpecies, reopenedB.GetSlot(emptyInB).Species);
    }
}
