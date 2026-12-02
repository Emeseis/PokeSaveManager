using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class LegalizationServiceTests
{
    public LegalizationServiceTests()
    {
        PkhexRuntimeInfo.InitializeAndProbe();
    }

    [Fact]
    public void PkmDiffer_ReturnsEmptyForNullOrIdentical_AndReportsAllExpectedDiffs()
    {
        Assert.True(PkmDiffer.Diff(null, null).IsEmpty);
        var ray = new PK3 { Species = (ushort)Species.Rayquaza, Move1 = (ushort)Move.DragonClaw, IV_HP = 10, Ball = (byte)Ball.Ultra };
        Assert.True(PkmDiffer.Diff(ray, ray.Clone()).IsEmpty);

        var modified = ray.Clone();
        modified.Move1 = (ushort)Move.Outrage;
        modified.IV_HP = 31;
        modified.EV_ATK = 252;
        modified.Ball = (byte)Ball.Master;
        modified.PID = 0x12345678u;
        modified.RibbonChampionG3 = true;
        modified.RibbonArtist = true;

        var diff = PkmDiffer.Diff(ray, modified);
        Assert.Contains(diff.Changes, c => c.Category == LegalizationChangeCategory.Battle && c.FieldLabel == "Move 1");
        Assert.Contains(diff.Changes, c => c.Category == LegalizationChangeCategory.Stats && c.FieldLabel == "HP IV" && c.OldValue == "10" && c.NewValue == "31");
        Assert.Contains(diff.Changes, c => c.Category == LegalizationChangeCategory.Stats && c.FieldLabel == "Atk EV");
        Assert.Contains(diff.Changes, c => c.Category == LegalizationChangeCategory.Origin && c.FieldLabel == "Ball");
        Assert.Contains(diff.Changes, c => c.Category == LegalizationChangeCategory.Internal && c.FieldLabel == "PID");
        var ribbonDiff = Assert.Single(diff.Changes, c => c.FieldLabel == "Ribbons");
        Assert.Equal("+2 / -0", ribbonDiff.NewValue);
    }

    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav", 0)]
    [InlineData("Pokemon Platinum.sav", 0)]
    public async Task LegalizeAsync_PreserveMode_FixesIllegalMoveAndBallPreservingIdentity(string fixtureName, int partySlot)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fixtureName);
        var session = SaveSession.OpenFromBytes(bytes, fixtureName);
        var original = session.GetSlot(PokemonSlotRef.Party(partySlot)).Clone();
        var broken = original.Clone();
        broken.Move1 = (ushort)Move.Judgment;
        broken.Ball = (byte)Ball.Cherish; // Ilegal em Gen 3/4 normal

        var service = new LegalizationService();
        var outcome = await service.LegalizeAsync(broken, session.SaveFile);

        var success = Assert.IsType<LegalizationSuccess>(outcome);
        Assert.True(success.UsedPreserveMode);
        Assert.Equal(original.Species, success.Pokemon.Species);
        Assert.Equal(original.OriginalTrainerName, success.Pokemon.OriginalTrainerName);
        Assert.Equal(original.TID16, success.Pokemon.TID16);
        Assert.Equal(LegalityStatus.Legal, LegalityUiHelper.GetStatus(LegalityReportService.AnalyzeSlot(session.SaveFile, success.Pokemon, isParty: true)));
        Assert.Contains(success.Changes.Changes, c => c.FieldLabel == "Move 1");
        Assert.Contains(success.Changes.Changes, c => c.FieldLabel == "Ball");
    }

    [Fact]
    public async Task LegalizeAsync_RebuildFallback_LegalizesSeverelyInvalidGen3Pokemon()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var session = SaveSession.OpenFromBytes(bytes, "POKEMON EMER_BPEE-0.sav");

        // Pokémon severamente inválido sem encontro correspondente (MetLocation + PID/IV + golpes).
        var broken = new PK3
        {
            Species = (ushort)Species.Swampert,
            Version = GameVersion.E,
            CurrentLevel = 50,
            MetLocation = 250,
            MetLevel = 80,
            Move1 = (ushort)Move.Aeroblast,
            Move2 = (ushort)Move.SacredFire,
            PID = 0x11111111u,
            IV_HP = 31,
            IV_ATK = 31,
            IV_DEF = 31,
            IV_SPA = 31,
            IV_SPD = 31,
            IV_SPE = 31,
            Language = (int)LanguageID.English,
            OriginalTrainerName = "MAYCON",
            TID16 = 12345,
        };
        broken.SetDefaultNickname();

        var service = new LegalizationService();
        var outcome = await service.LegalizeAsync(broken, session.SaveFile);

        var success = Assert.IsType<LegalizationSuccess>(outcome);
        Assert.False(success.UsedPreserveMode);
        var la = LegalityReportService.AnalyzeSlot(session.SaveFile, success.Pokemon, isParty: false);
        Assert.True(la.Valid, la.Report());
        Assert.NotEqual(LegalityStatus.Illegal, LegalityUiHelper.GetStatus(la));
        Assert.False(success.Changes.IsEmpty);
    }

    [Fact]
    public async Task LegalizeAsync_Gen5_FixesIllegalMove()
    {
        var bytes = TestFixtures.ReadFixtureBytes("Test-Save-White-2.sav");
        var session = SaveSession.OpenFromBytes(bytes, "Test-Save-White-2.sav");
        var latias = session.GetSlot(PokemonSlotRef.Party(0)).Clone();
        latias.Move1 = (ushort)Move.Judgment;

        var outcome = await new LegalizationService().LegalizeAsync(latias, session.SaveFile);
        var success = Assert.IsType<LegalizationSuccess>(outcome);
        var la = LegalityReportService.AnalyzeSlot(session.SaveFile, success.Pokemon, isParty: true);
        Assert.True(la.Valid, la.Report());
    }

    [Fact]
    public async Task LegalizeAsync_CancelledTokenDoesNotMutateInputOrSave()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var session = SaveSession.OpenFromBytes(bytes, "POKEMON EMER_BPEE-0.sav");
        var ray = session.GetSlot(PokemonSlotRef.Party(0)).Clone();
        ray.Move1 = (ushort)Move.Judgment;
        var beforeData = ray.Data.ToArray();

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () =>
            await new LegalizationService().LegalizeAsync(ray, session.SaveFile, ct: cts.Token));

        Assert.Equal(beforeData, ray.Data.ToArray());
        Assert.False(session.IsDirty);
    }

    [Fact]
    public async Task LegalizeBatchAsync_FixesOnlyNonLegalSlotsAndRecordsDiff()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var session = SaveSession.OpenFromBytes(bytes, "POKEMON EMER_BPEE-0.sav");

        var slotLegal = PokemonSlotRef.Party(0);
        var slotIllegal = PokemonSlotRef.Party(1);
        var origLegalBytes = session.GetSlot(slotLegal).Data.ToArray();

        var hacked = session.GetSlot(slotIllegal).Clone();
        hacked.Move1 = (ushort)Move.Judgment;
        session.SetSlot(slotIllegal, hacked, EntityImportSettings.None);

        var scan = await new LegalityReportService().ScanAsync(session);
        var entriesSubset = scan.Entries.Where(e => e.Slot == slotLegal || e.Slot == slotIllegal).ToList();

        var batchResult = await new LegalizationService().LegalizeBatchAsync(session, entriesSubset);

        Assert.Equal(1, batchResult.TargetCount);
        Assert.Equal(1, batchResult.LegalizedCount);
        Assert.Equal(0, batchResult.FailedCount);
        Assert.False(batchResult.WasCancelled);
        Assert.True(batchResult.ChangesBySlot.ContainsKey(slotIllegal));
        Assert.False(batchResult.ChangesBySlot.ContainsKey(slotLegal));

        // Slot originalmente legal não deve ter sido alterado.
        Assert.Equal(origLegalBytes, session.GetSlot(slotLegal).Data.ToArray());

        // Slot ilegal re-lido do save deve estar Legal.
        var stored = session.GetSlot(slotIllegal);
        Assert.Equal(LegalityStatus.Legal, LegalityUiHelper.GetStatus(LegalityReportService.AnalyzeSlot(session.SaveFile, stored, isParty: true)));
    }
}
