using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsLegalityRepairTests
{
    public ThreeDsLegalityRepairTests()
    {
        PkhexRuntimeInfo.InitializeAndProbe();
    }

    private static SaveSession OpenFixture(string fixture) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fixture), "main");

    private static SaveSession OpenSynthetic(SaveFile save)
    {
        var bytes = save.Write().ToArray();
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        return SaveSession.OpenFromBytes(bytes, "main");
    }

    [Fact]
    public void SupportsSaveAndEntity_AllowsMainlineGen1To7_RejectsDemosLetsGoAndLater()
    {
        Assert.True(LegalizationService.SupportsSave(new SAV1()));
        Assert.True(LegalizationService.SupportsSave(new SAV2()));
        Assert.True(LegalizationService.SupportsSave(new SAV3E()));
        Assert.True(LegalizationService.SupportsSave(new SAV4Pt()));
        Assert.True(LegalizationService.SupportsSave(new SAV5B2W2()));
        Assert.True(LegalizationService.SupportsSave(new SAV6XY { Version = GameVersion.X }));
        Assert.True(LegalizationService.SupportsSave(new SAV6AO { Version = GameVersion.OR }));
        Assert.True(LegalizationService.SupportsSave(new SAV7SM { Version = GameVersion.MN }));
        Assert.True(LegalizationService.SupportsSave(new SAV7USUM { Version = GameVersion.US }));

        Assert.False(LegalizationService.SupportsSave(new SAV6AODemo()));
        Assert.False(LegalizationService.SupportsSave(new SAV7b()));
        Assert.False(LegalizationService.SupportsSave(new SAV8SWSH()));

        Assert.True(LegalizationService.SupportsEntity(new PK6()));
        Assert.True(LegalizationService.SupportsEntity(new PK7()));
        Assert.False(LegalizationService.SupportsEntity(new PB7()));
        Assert.False(LegalizationService.SupportsEntity(new PK8()));
    }

    [Theory]
    [InlineData("x.sav")]
    [InlineData("moon.sav")]
    public async Task AutoLegalize_PreserveMode_FixesIllegalMoveBallRibbonAndEcOn3dsFixtures(string fixtureName)
    {
        var session = OpenFixture(fixtureName);
        var slot = PokemonSlotRef.Party(0);
        var original = session.GetSlot(slot).Clone();
        var originalEc = original.EncryptionConstant;
        var originalPid = original.PID;

        var broken = original.Clone();
        broken.Move1 = (ushort)Move.Judgment;
        broken.Ball = (byte)Ball.Cherish;
        if (broken is PK6 pk6) pk6.RibbonChampionG3 = true;
        if (broken is PK7 pk7) pk7.RibbonChampionG3 = true;
        broken.RefreshChecksum();

        var beforeLa = LegalityReportService.AnalyzeSlot(session.SaveFile, broken, isParty: true);
        Assert.Equal(LegalityStatus.Illegal, LegalityUiHelper.GetStatus(beforeLa));

        var outcome = await new LegalizationService().LegalizeAsync(broken, session.SaveFile);
        if (outcome is LegalizationFailure fail)
        {
            Assert.Fail($"{fail.Reason}\n{new LegalityAnalysis(fail.Pokemon).Report()}");
        }
        var success = Assert.IsType<LegalizationSuccess>(outcome);

        Assert.True(success.UsedPreserveMode);
        Assert.Equal(original.Species, success.Pokemon.Species);
        Assert.Equal(original.OriginalTrainerName, success.Pokemon.OriginalTrainerName);
        Assert.Equal(original.ID32, success.Pokemon.ID32);
        Assert.Equal(originalEc, success.Pokemon.EncryptionConstant);
        Assert.Equal(originalPid, success.Pokemon.PID);

        var afterLa = LegalityReportService.AnalyzeSlot(session.SaveFile, success.Pokemon, isParty: true);
        Assert.True(afterLa.Valid, afterLa.Report());
        Assert.Equal(LegalityStatus.Legal, LegalityUiHelper.GetStatus(afterLa));
        Assert.Contains(success.Changes.Changes, c => c.FieldLabel == "Move 1");
        Assert.Contains(success.Changes.Changes, c => c.FieldLabel == "Ball");
        Assert.Contains(success.Changes.Changes, c => c.FieldLabel == "Ribbons");

        // Round-trip through save export & reload.
        session.SetSlot(slot, success.Pokemon, EntityImportSettings.None);
        var reloaded = SaveSession.OpenFromBytes(session.SerializeForExport(), "main");
        Assert.True(reloaded.SaveFile.ChecksumsValid);
        var savedLa = LegalityReportService.AnalyzeSlot(reloaded.SaveFile, reloaded.GetSlot(slot), isParty: true);
        Assert.True(savedLa.Valid, savedLa.Report());
    }

    [Theory]
    [InlineData(GameVersion.OR, (ushort)Species.Mudkip)]
    [InlineData(GameVersion.AS, (ushort)Species.Torchic)]
    [InlineData(GameVersion.US, (ushort)Species.Rowlet)]
    [InlineData(GameVersion.UM, (ushort)Species.Litten)]
    public async Task AutoLegalize_RebuildFallback_LegalizesSeverelyInvalidOrasAndUsumPokemon(
        GameVersion version,
        ushort species)
    {
        SaveFile save = version is GameVersion.OR or GameVersion.AS
            ? new SAV6AO { Version = version, OT = "MAY", Gender = 1, TID16 = 12345, SID16 = 54321, Language = (int)LanguageID.English }
            : new SAV7USUM { Version = version, OT = "ELIO", Gender = 0, ID32 = 1234_654321u, Language = (int)LanguageID.English };

        var session = OpenSynthetic(save);
        var broken = session.SaveFile.BlankPKM;
        broken.Species = species;
        broken.Version = version;
        broken.CurrentLevel = 50;
        broken.MetLocation = 9999; // Invalid location
        broken.MetLevel = 99;      // Higher than current level
        broken.Move1 = (ushort)Move.Judgment;
        broken.Move2 = (ushort)Move.RoarofTime;
        broken.Ball = (byte)Ball.Cherish;
        broken.EncryptionConstant = 0; // Invalid EC
        broken.Language = (int)LanguageID.English;
        broken.OriginalTrainerName = save.OT;
        broken.SetDefaultNickname();
        broken.RefreshChecksum();

        var outcome = await new LegalizationService().LegalizeAsync(broken, session.SaveFile);
        if (outcome is LegalizationFailure fail)
        {
            Assert.Fail($"{fail.Reason}\n{new LegalityAnalysis(fail.Pokemon).Report()}");
        }
        var success = Assert.IsType<LegalizationSuccess>(outcome);

        Assert.False(success.UsedPreserveMode);
        Assert.NotEqual(0u, success.Pokemon.EncryptionConstant);
        var la = LegalityReportService.AnalyzeSlot(session.SaveFile, success.Pokemon, isParty: false);
        Assert.True(la.Valid, la.Report());
        Assert.NotEqual(LegalityStatus.Illegal, LegalityUiHelper.GetStatus(la));
        Assert.False(success.Changes.IsEmpty);
    }

    [Theory]
    [InlineData("x.sav")]
    [InlineData("moon.sav")]
    public void QuickFixes_WorkOnGen6AndGen7EditorModel(string fixtureName)
    {
        var session = OpenFixture(fixtureName);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetPartySlot(0));

        editor.SetMove(0, (ushort)Move.Judgment);
        editor.SetBall((byte)Ball.Cherish);
        if (editor.Pokemon is PK6 pk6) pk6.RibbonChampionG3 = true;
        if (editor.Pokemon is PK7 pk7) pk7.RibbonChampionG3 = true;

        var movesRes = editor.ApplySuggestMoves();
        Assert.True(movesRes.Success);
        Assert.NotEqual((ushort)Move.Judgment, editor.Pokemon.Move1);

        var ballRes = editor.ApplySuggestBall();
        Assert.True(ballRes.Success);
        Assert.NotEqual((byte)Ball.Cherish, editor.Pokemon.Ball);

        var metRes = editor.ApplySuggestMetLocation();
        Assert.True(metRes.Success || !metRes.Changed);

        var ribbonRes = editor.ApplyRemoveInvalidRibbons();
        Assert.True(ribbonRes.Success);
        if (editor.Pokemon is PK6 after6) Assert.False(after6.RibbonChampionG3);
        if (editor.Pokemon is PK7 after7) Assert.False(after7.RibbonChampionG3);
    }

    [Fact]
    public async Task LegalizeBatchAsync_Gen7_SkipsProtectedBattleTeamSlotAndFixesUnprotectedSlot()
    {
        var save = new SAV7USUM { Version = GameVersion.US, OT = "ELIO", Gender = 0, ID32 = 1234_654321u, Language = (int)LanguageID.English };
        var illegal = new PK7
        {
            Species = (ushort)Species.Pikachu,
            Version = GameVersion.US,
            CurrentLevel = 25,
            EXP = Experience.GetEXP(25, PersonalTable.USUM.GetFormEntry((ushort)Species.Pikachu, 0).EXPGrowth),
            MetLocation = 9999,
            MetLevel = 50,
            Move1 = (ushort)Move.Judgment,
            Language = (int)LanguageID.English,
            OriginalTrainerName = "ELIO",
        };
        illegal.SetDefaultNickname();
        illegal.RefreshChecksum();

        save.SetBoxSlotAtIndex(illegal.Clone(), 0, 0, EntityImportSettings.None);
        save.SetBoxSlotAtIndex(illegal.Clone(), 0, 1, EntityImportSettings.None);
        save.BoxLayout.LoadBattleTeams();
        save.BoxLayout.TeamSlots[0] = 0; // Lock Box 0, Slot 0 in Battle Team 1
        save.BoxLayout.SaveBattleTeams();
        save.BoxLayout.SetIsTeamLocked(0, true);

        var session = OpenSynthetic(save);
        var protectedSlot = PokemonSlotRef.Box(0, 0);
        var editableSlot = PokemonSlotRef.Box(0, 1);
        Assert.True(session.IsProtected(protectedSlot));
        Assert.False(session.IsProtected(editableSlot));

        var protectedBeforeBytes = session.GetSlot(protectedSlot).Data.ToArray();
        var scan = await new LegalityReportService().ScanAsync(session);

        var result = await new LegalizationService().LegalizeBatchAsync(session, scan.Entries);
        Assert.Equal(1, result.TargetCount);
        Assert.Equal(1, result.LegalizedCount + result.StillFishyCount);
        Assert.Equal(0, result.FailedCount);
        Assert.False(result.ChangesBySlot.ContainsKey(protectedSlot));
        Assert.True(result.ChangesBySlot.ContainsKey(editableSlot));

        // Protected Battle Team slot must remain byte-for-byte untouched.
        Assert.Equal(protectedBeforeBytes, session.GetSlot(protectedSlot).Data.ToArray());

        // Unprotected slot must be legalized.
        var fixedLa = LegalityReportService.AnalyzeSlot(session.SaveFile, session.GetSlot(editableSlot), isParty: false);
        Assert.True(fixedLa.Valid, fixedLa.Report());
    }

    [Fact]
    public void PkmDiffer_ReportsGen7SixDigitIdsAndGen6To7HandlingTrainerDiffs()
    {
        var before = new PK7
        {
            Species = (ushort)Species.Rowlet,
            ID32 = 1234_654321u,
            CurrentHandler = 0,
            HandlingTrainerName = string.Empty,
            HandlingTrainerGender = 0,
        };
        var after = before.Clone();
        after.ID32 = 2026_777888u;
        after.CurrentHandler = 1;
        after.HandlingTrainerName = "SELENE";
        after.HandlingTrainerGender = 1;

        var diff = PkmDiffer.Diff(before, after);
        Assert.Contains(diff.Changes, c => c.FieldLabel == "TID" && c.OldValue == "654321" && c.NewValue == "777888");
        Assert.Contains(diff.Changes, c => c.FieldLabel == "SID" && c.OldValue == "1234" && c.NewValue == "2026");
        Assert.Contains(diff.Changes, c => c.FieldLabel == "Handler" && c.OldValue == "OT" && c.NewValue == "HT");
        Assert.Contains(diff.Changes, c => c.FieldLabel == "HT Name" && c.OldValue == "—" && c.NewValue == "SELENE");
        Assert.Contains(diff.Changes, c => c.FieldLabel == "HT Gender" && c.OldValue == "♂" && c.NewValue == "♀");
    }

    [Fact]
    public async Task AutoLegalize_RejectsUnsupportedFormatsWithoutMutating()
    {
        var pb7 = new PB7 { Species = (ushort)Species.Pikachu, CurrentLevel = 20 };
        var sav7b = new SAV7b();
        var outcome = await new LegalizationService().LegalizeAsync(pb7, sav7b);
        Assert.IsType<LegalizationFailure>(outcome);
    }
}
