using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trade;

namespace PokeSaveManager.Core.Tests;

public sealed class TradeServiceTests
{
    [Fact]
    public void TimeCapsule_UsesBothDirectionsAndRejectsEggsMovesAndIncompatibleLanguage()
    {
        var gen1 = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("POKEMON RED-0.sav"), "red.sav");
        var gen2 = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon - Silver Version (UE) [C][!].sav"), "silver.sav");
        var classic = new PK1 { Species = (ushort)Species.Pikachu, Move1 = (ushort)Move.ThunderShock };
        var modern = (PK2)classic.ConvertToPK2();

        Assert.True(TradeService.CheckEligibility(classic, gen1.SaveFile, gen2.SaveFile).CanTransfer);
        Assert.True(TradeService.CheckEligibility(modern, gen2.SaveFile, gen1.SaveFile).CanTransfer);

        modern.IsEgg = true;
        Assert.False(TradeService.CheckEligibility(modern, gen2.SaveFile, gen1.SaveFile).CanTransfer);
        modern.IsEgg = false;
        modern.Move1 = (ushort)Move.Return;
        Assert.False(TradeService.CheckEligibility(modern, gen2.SaveFile, gen1.SaveFile).CanTransfer);

        var japanese = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("PM_CRYSTAL_BXTJ-0.sav"), "crystal.sav");
        Assert.False(TradeService.CheckEligibility(classic, gen1.SaveFile, japanese.SaveFile).CanTransfer);
    }

    [Fact]
    public void CommitTrade_RejectsStalePreviewAndPreservesBothSessions()
    {
        var a = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"), "emerald.sav");
        var b = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("POKEMON SAPP_AXPE-0.sav"), "sapphire.sav");
        var slot = PokemonSlotRef.Party(0);
        var plan = TradeService.PrepareTrade(a, slot, b, slot);
        Assert.True(plan.CanExecute, plan.ErrorMessage);

        var replacement = a.GetSlot(slot);
        replacement.CurrentLevel = replacement.CurrentLevel == 19 ? (byte)20 : (byte)19;
        a.SetSlot(slot, replacement);
        var expectedA = a.SerializeForExport();
        var expectedB = b.SerializeForExport();

        Assert.Throws<InvalidOperationException>(() => TradeService.CommitTrade(plan));
        Assert.Equal(expectedA, a.SerializeForExport());
        Assert.Equal(expectedB, b.SerializeForExport());
        Assert.False(b.IsDirty);
    }

    [Fact]
    public void PrepareTrade_RejectsReplacingLastBattleReadyPokemonWithEgg()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var a = SaveSession.OpenFromBytes((byte[])bytes.Clone(), "emerald-a.sav");
        var b = SaveSession.OpenFromBytes(bytes, "emerald-b.sav");
        while (a.PartyCount > 1)
            a.ClearPartySlot(a.PartyCount - 1);
        var egg = b.GetPartySlot(0);
        egg.IsEgg = true;
        b.SetBoxSlot(0, 0, egg);

        var plan = TradeService.PrepareTrade(a, PokemonSlotRef.Party(0), b, PokemonSlotRef.Box(0, 0));
        Assert.False(plan.CanExecute);
        Assert.Contains("Party", plan.ErrorMessage);
        Assert.Throws<InvalidOperationException>(() => a.ClearPartySlot(0));
        Assert.Throws<InvalidOperationException>(() => a.SetPartySlot(0, egg));
        Assert.False(a.GetPartySlot(0).IsEgg);
    }

    [Fact]
    public void SameGenTrade_KadabraEvolvesToAlakazam_AndRespectsOptOut()
    {
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");
        var fireRed = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON FIRE_BPRE-0.sav"),
            "firered.sav");

        // Place a Kadabra in Emerald Box 0 Slot 0.
        var kadabra = new PK3
        {
            Species = (ushort)Species.Kadabra,
            CurrentLevel = 30,
            Language = (int)LanguageID.English,
            Nickname = "KADABRA",
            IsNicknamed = false,
            OriginalTrainerName = emerald.SaveFile.OT,
        };
        kadabra.RefreshChecksum();
        emerald.SetBoxSlot(0, 0, kadabra, EntityImportSettings.None);

        var slotA = PokemonSlotRef.Box(0, 0);
        var slotB = PokemonSlotRef.Box(0, 0);

        var plan = TradeService.PrepareTrade(emerald, slotA, fireRed, slotB);
        Assert.True(plan.CanExecute, plan.ErrorMessage);
        Assert.True(plan.IsSameGeneration);
        Assert.NotNull(plan.EvolutionA);
        Assert.Equal((ushort)Species.Alakazam, plan.EvolutionA!.ToSpecies);
        Assert.False(plan.EvolutionA.ConsumesHeldItem);

        // Commit with evolution enabled.
        TradeService.CommitTrade(plan, evolveA: true, evolveB: true);
        var evolved = fireRed.GetBoxSlot(0, 0);
        Assert.Equal((ushort)Species.Alakazam, evolved.Species);
        Assert.Equal("ALAKAZAM", evolved.Nickname.ToUpperInvariant());
    }

    [Fact]
    public void SameGenTrade_ScytherWithMetalCoatEvolvesAndConsumesItem_EverstoneBlocks()
    {
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");
        var fireRed = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON FIRE_BPRE-0.sav"),
            "firered.sav");

        var itemStrings = GameInfo.Strings.GetItemStrings(EntityContext.Gen3, GameVersion.E);
        var metalCoatId = Array.FindIndex(itemStrings, s => s.Equals("Metal Coat", StringComparison.OrdinalIgnoreCase));
        var everstoneId = Array.FindIndex(itemStrings, s => s.Equals("Everstone", StringComparison.OrdinalIgnoreCase));
        Assert.True(metalCoatId > 0);
        Assert.True(everstoneId > 0);

        var scyther = new PK3
        {
            Species = (ushort)Species.Scyther,
            CurrentLevel = 25,
            HeldItem = metalCoatId,
            Language = (int)LanguageID.English,
            Nickname = "Slasher",
            IsNicknamed = true,
        };
        emerald.SetBoxSlot(0, 1, scyther, EntityImportSettings.None);

        var plan = TradeService.PrepareTrade(emerald, PokemonSlotRef.Box(0, 1), fireRed, PokemonSlotRef.Box(0, 1));
        Assert.True(plan.CanExecute, plan.ErrorMessage);
        Assert.NotNull(plan.EvolutionA);
        Assert.Equal((ushort)Species.Scizor, plan.EvolutionA!.ToSpecies);
        Assert.True(plan.EvolutionA.ConsumesHeldItem);

        TradeService.CommitTrade(plan, evolveA: true, evolveB: true);
        var scizor = fireRed.GetBoxSlot(0, 1);
        Assert.Equal((ushort)Species.Scizor, scizor.Species);
        Assert.Equal(0, scizor.HeldItem);
        Assert.Equal("Slasher", scizor.Nickname); // Nickname preserved!

        // Everstone blocks trade evolution.
        var kadabraEverstone = new PK3
        {
            Species = (ushort)Species.Kadabra,
            CurrentLevel = 30,
            HeldItem = everstoneId,
        };
        Assert.Null(TradeEvolutionService.Evaluate(kadabraEverstone, null, emerald.SaveFile));
    }

    [Fact]
    public void Gen5Trade_KarrablastAndShelmet_BothEvolve()
    {
        var black = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Black - Full Completion.sav"),
            "black.sav");
        var white2 = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Test-Save-White-2.sav"),
            "white2.sav");

        black.SetBoxSlot(0, 0, new PK5 { Species = (ushort)Species.Karrablast, CurrentLevel = 20, Language = 2 }, EntityImportSettings.None);
        white2.SetBoxSlot(0, 0, new PK5 { Species = (ushort)Species.Shelmet, CurrentLevel = 20, Language = 2 }, EntityImportSettings.None);

        var plan = TradeService.PrepareTrade(black, PokemonSlotRef.Box(0, 0), white2, PokemonSlotRef.Box(0, 0));
        Assert.True(plan.CanExecute, plan.ErrorMessage);
        Assert.Equal((ushort)Species.Escavalier, plan.EvolutionA?.ToSpecies);
        Assert.Equal((ushort)Species.Accelgor, plan.EvolutionB?.ToSpecies);

        TradeService.CommitTrade(plan, evolveA: true, evolveB: true);
        Assert.Equal((ushort)Species.Escavalier, white2.GetBoxSlot(0, 0).Species);
        Assert.Equal((ushort)Species.Accelgor, black.GetBoxSlot(0, 0).Species);
    }

    [Fact]
    public void CrossGenTransfer_Gen3ToGen4_ConvertsAndReturnsHeldItemToSourceBag()
    {
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "emerald.sav");
        var platinum = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "platinum.sav");

        var itemStrings = GameInfo.Strings.GetItemStrings(EntityContext.Gen3, GameVersion.E);
        var potionId = Array.FindIndex(itemStrings, s => s.Equals("Potion", StringComparison.OrdinalIgnoreCase));
        Assert.True(potionId > 0);

        var mon = emerald.GetPartySlot(0).Clone();
        mon.HeldItem = potionId;
        emerald.SetBoxSlot(0, 2, mon, EntityImportSettings.None);
        platinum.ClearBoxSlot(0, 2);

        var plan = TradeService.PrepareTrade(emerald, PokemonSlotRef.Box(0, 2), platinum, PokemonSlotRef.Box(0, 2));
        Assert.True(plan.CanExecute, plan.ErrorMessage);
        Assert.False(plan.IsSameGeneration);
        Assert.Equal((ushort)potionId, plan.StrippedItemFromA);
        Assert.NotNull(plan.ConvertedAToB);
        Assert.Equal(4, plan.ConvertedAToB!.Format);

        TradeService.CommitTrade(plan);
        Assert.Equal(mon.Species, platinum.GetBoxSlot(0, 2).Species);
        Assert.Equal(0, platinum.GetBoxSlot(0, 2).HeldItem);
        Assert.Equal(0, emerald.GetBoxSlot(0, 2).Species);
    }
}
