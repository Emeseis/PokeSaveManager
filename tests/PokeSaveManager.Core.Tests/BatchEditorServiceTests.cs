using PKHeX.Core;
using PokeSaveManager.Core.Batch;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Core.Tests;

public sealed class BatchEditorServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly BatchEditorService _service = new();

    public BatchEditorServiceTests()
    {
        PkhexRuntimeInfo.EnsureInitialized();
        _tempDir = Path.Combine(Path.GetTempPath(), $"psm_batch_tests_{Guid.NewGuid():N}");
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
            // Ignore temp cleanup errors.
        }
    }

    private static SaveSession OpenFixture(string fileName) =>
        SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes(fileName), fileName);

    [Fact]
    public async Task DryRunAsync_DoesNotMutateSessionBytesRevisionOrDirtyFlag()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var beforeBytes = session.SerializeForExport();
        var beforeRevision = session.Revision;

        var request = new BatchEditRequest(
            Target: new BatchTargetSelection(BatchEditScope.Party),
            Filter: new PokemonSearchCriteria(Scope: SearchScope.Save),
            Rules: [new BatchRule(BatchOperationKind.SetLevel, IntValue: 100)]);

        var dryRun = await _service.DryRunAsync(session, request);

        Assert.Empty(dryRun.ValidationErrors);
        Assert.False(dryRun.WasCancelled);
        Assert.True(dryRun.TotalScanned > 0);
        Assert.True(dryRun.ModifiedCount > 0);
        Assert.True(dryRun.TotalFieldChanges > 0);
        Assert.Equal(beforeRevision, session.Revision);
        Assert.False(session.IsDirty);
        Assert.Equal(beforeBytes, session.SerializeForExport());
    }

    [Fact]
    public async Task Scopes_Party_CurrentBox_AllBoxes_PartyAndCurrentBox_AllSave_AndEggProtection()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");

        // Ensure Box 0 slot 0 and Box 1 slot 0 have occupied Pokémon, plus an Egg in Party slot 1.
        var baseMon = session.GetPartySlot(0).Clone();
        var box0Mon = baseMon.Clone();
        box0Mon.CurrentLevel = 20;
        box0Mon.EXP = Experience.GetEXP(20, box0Mon.PersonalInfo.EXPGrowth);
        session.SetBoxSlot(0, 0, box0Mon, EntityImportSettings.None);

        var box1Mon = baseMon.Clone();
        box1Mon.CurrentLevel = 25;
        box1Mon.EXP = Experience.GetEXP(25, box1Mon.PersonalInfo.EXPGrowth);
        session.SetBoxSlot(1, 0, box1Mon, EntityImportSettings.None);

        var eggMon = baseMon.Clone();
        eggMon.IsEgg = true;
        eggMon.CurrentFriendship = 5;
        session.SetPartySlot(1, eggMon, EntityImportSettings.None);

        var rule = new BatchRule(BatchOperationKind.SetFriendship, IntValue: 255);

        // CurrentBox = 1 should only scan Box 1 (no Party, no Box 0)
        var box1Dry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.CurrentBox, CurrentBoxIndex: 1, IncludeEggs: false),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [rule]));
        Assert.All(box1Dry.Previews, p => Assert.True(p.Slot.IsBox && p.Slot.BoxIndex == 1));
        Assert.Contains(box1Dry.Previews, p => p.Slot == PokemonSlotRef.Box(1, 0));

        // Party with IncludeEggs = false must exclude the Egg at Party 1
        var partyNoEggs = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party, IncludeEggs: false),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [rule]));
        Assert.DoesNotContain(partyNoEggs.Previews, p => p.Slot == PokemonSlotRef.Party(1));

        // Party with IncludeEggs = true must include the Egg at Party 1
        var partyWithEggs = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party, IncludeEggs: true),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [rule]));
        Assert.Contains(partyWithEggs.Previews, p => p.Slot == PokemonSlotRef.Party(1));

        // Explicit Filter.IsEgg = true overrides IncludeEggs = false
        var eggsOnly = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party, IncludeEggs: false),
                new PokemonSearchCriteria(Scope: SearchScope.Save, IsEgg: true),
                [rule]));
        Assert.Single(eggsOnly.Previews);
        Assert.Equal(PokemonSlotRef.Party(1), eggsOnly.Previews[0].Slot);
    }

    [Fact]
    public async Task Filters_ReusePokemonSearchCriteria_RestrictsTargetsAccurately()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var target = session.GetPartySlot(0).Clone();
        target.Species = (ushort)Species.Rayquaza;
        target.CurrentLevel = 70;
        target.EXP = Experience.GetEXP(70, target.PersonalInfo.EXPGrowth);
        target.SetShiny();
        target.HeldItem = 200; // Leftovers in Gen 3
        session.SetPartySlot(0, target, EntityImportSettings.None);

        var criteria = new PokemonSearchCriteria(
            Scope: SearchScope.Save,
            Species: (ushort)Species.Rayquaza,
            IsShiny: true,
            MinLevel: 65,
            MaxLevel: 75,
            HeldItemName: "Leftovers");

        var dryRun = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                criteria,
                [new BatchRule(BatchOperationKind.SetLevel, IntValue: 100)]));

        Assert.Equal(1, dryRun.MatchedCount);
        Assert.Equal(1, dryRun.ModifiedCount);
        Assert.Equal(PokemonSlotRef.Party(0), dryRun.Previews[0].Slot);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav", 1)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", 2)]
    [InlineData("POKEMON EMER_BPEE-0.sav", 3)]
    [InlineData("Pokemon Platinum.sav", 4)]
    [InlineData("Black - Full Completion.sav", 5)]
    public async Task Presets_SyncOtToSave_AcrossGen1To5Fixtures(string fixture, int expectedGen)
    {
        var session = OpenFixture(fixture);
        var pkm = session.GetPartySlot(0).Clone();
        pkm.OriginalTrainerName = "OTHER";
        pkm.TID16 = (ushort)(session.SaveFile.TID16 ^ 0x1234);
        if (expectedGen >= 3)
        {
            pkm.SID16 = (ushort)(session.SaveFile.SID16 ^ 0x4321);
        }
        session.SetPartySlot(0, pkm, EntityImportSettings.None);

        var preset = BatchEditorService.GetPresets().Single(p => p.Id == BatchPresetId.SyncOtToSave);
        var dryRun = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                preset.Rules));

        var preview = Assert.Single(dryRun.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, preview.Outcome);
        Assert.Contains(preview.Changes.Changes, c => c.FieldLabel == "OT Name");
        Assert.Contains(preview.Changes.Changes, c => c.FieldLabel == "TID");
        if (expectedGen >= 3)
        {
            Assert.Contains(preview.Changes.Changes, c => c.FieldLabel == "SID");
        }

        var apply = _service.Apply(session, dryRun, new BatchApplyOptions(new SaveBackupService(_tempDir)));
        Assert.True(apply.Succeeded);

        var stored = session.GetPartySlot(0);
        Assert.Equal(session.SaveFile.OT, stored.OriginalTrainerName);
        Assert.Equal(session.SaveFile.TID16, stored.TID16);
        if (expectedGen >= 3)
        {
            Assert.Equal(session.SaveFile.SID16, stored.SID16);
        }
    }

    [Fact]
    public async Task Presets_MaxFriendship_ClearHeldItems_HealPp_AndPkmDifferVisibility()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var pkm = session.GetPartySlot(0).Clone();
        pkm.CurrentFriendship = 50;
        pkm.HeldItem = 200; // Leftovers (Gen 3)
        pkm.Move1_PP = 1;
        session.SetPartySlot(0, pkm, EntityImportSettings.None);

        var presets = BatchEditorService.GetPresets().ToDictionary(p => p.Id);

        // 1. Heal PP must show Move 1 PP in PkmDiffer
        var healDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                presets[BatchPresetId.HealPp].Rules));
        var healPreview = Assert.Single(healDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, healPreview.Outcome);
        Assert.Contains(healPreview.Changes.Changes, c => c.FieldLabel == "Move 1 PP" && c.OldValue == "1");

        // 2. Clear Held Items must resolve Gen 3 item name "Leftovers" in PkmDiffer
        var itemDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                presets[BatchPresetId.ClearHeldItems].Rules));
        var itemPreview = Assert.Single(itemDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, itemPreview.Outcome);
        Assert.Contains(itemPreview.Changes.Changes, c => c.FieldLabel == "Held Item" && c.OldValue == "Leftovers" && c.NewValue == "—");

        // 3. Max Friendship updates to 255
        var friendDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                presets[BatchPresetId.MaxFriendship].Rules));
        var friendPreview = Assert.Single(friendDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, friendPreview.Outcome);
        Assert.Equal(255, friendPreview.AfterPokemon.CurrentFriendship);
        Assert.Contains(friendPreview.Changes.Changes, c => c.FieldLabel == "OT Friendship" && c.NewValue == "255");
    }

    [Fact]
    public async Task BonusPresets_MaxPpUps_ClearEvs_MaximizeIvs_MakeShiny_CurePokerus_ReLegalize()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var pkm = session.GetPartySlot(0).Clone();
        pkm.EV_HP = 100;
        pkm.IV_HP = 5;
        pkm.PokerusStrain = 0;
        pkm.PokerusDays = 0;
        pkm.Move1_PPUps = 0;
        session.SetPartySlot(0, pkm, EntityImportSettings.None);

        var combinedDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [
                    new BatchRule(BatchOperationKind.MaxPpUps),
                    new BatchRule(BatchOperationKind.ClearEvs),
                    new BatchRule(BatchOperationKind.MaximizeIvs),
                    new BatchRule(BatchOperationKind.SetPokerus, IntValue: (int)BatchPokerusMode.Cured),
                ]));

        var preview = Assert.Single(combinedDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, preview.Outcome);
        Assert.Equal(3, preview.AfterPokemon.Move1_PPUps);
        Assert.Equal(0, preview.AfterPokemon.EV_HP);
        Assert.Equal(31, preview.AfterPokemon.IV_HP);
        Assert.Equal(1, preview.AfterPokemon.PokerusStrain);
        Assert.Equal(0, preview.AfterPokemon.PokerusDays);
        Assert.Contains(preview.Changes.Changes, c => c.FieldLabel == "Pokérus" && c.NewValue == "Cured (S1)");

        // Re-Legalize preset fixes an illegal move
        var illegal = session.GetPartySlot(0).Clone();
        illegal.Move1 = (ushort)Move.Judgment;
        session.SetPartySlot(0, illegal, EntityImportSettings.None);

        var relegalDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save, Legality: LegalityStatus.Illegal),
                [new BatchRule(BatchOperationKind.ReLegalize)]));

        var relegalPreview = Assert.Single(relegalDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(BatchSlotOutcome.Modified, relegalPreview.Outcome);
        var la = LegalityReportService.AnalyzeSlot(session.SaveFile, relegalPreview.AfterPokemon, isParty: true);
        Assert.True(la.Valid, la.Report());
    }

    [Fact]
    public async Task EdgeCases_Gen1To5_UnsupportedOpsSkipCleanly_AndStatCapsEnforced()
    {
        // Gen 1: Ball, SID, Friendship, HeldItem, Shiny, and HP DV must skip cleanly
        var g1 = OpenFixture("POKEMON RED-0.sav");
        var g1Dry = await _service.DryRunAsync(
            g1,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [
                    new BatchRule(BatchOperationKind.SetBall, IntValue: 4),
                    new BatchRule(BatchOperationKind.SetSid, IntValue: 12345),
                    new BatchRule(BatchOperationKind.SetFriendship, IntValue: 255),
                    new BatchRule(BatchOperationKind.ClearHeldItem),
                    new BatchRule(BatchOperationKind.SetShiny, BoolValue: true),
                    new BatchRule(BatchOperationKind.SetStatIv, StatIndex: 0, IntValue: 15),
                ]));

        Assert.Equal(0, g1Dry.ModifiedCount);
        Assert.Equal(0, g1Dry.FailedCount);
        Assert.True(g1Dry.SkippedCount > 0);
        Assert.All(g1Dry.Previews, p =>
        {
            Assert.Equal(BatchSlotOutcome.Skipped, p.Outcome);
            Assert.True(p.Notes.Count >= 6);
        });

        // Gen 3: 510 EV cap enforced & MetDate skipped cleanly
        var g3 = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var mon3 = g3.GetPartySlot(0).Clone();
        mon3.EV_HP = 252;
        mon3.EV_ATK = 252;
        mon3.EV_DEF = 0;
        mon3.EV_SPA = 0;
        mon3.EV_SPD = 0;
        mon3.EV_SPE = 0;
        g3.SetPartySlot(0, mon3, EntityImportSettings.None);

        var g3EvDry = await _service.DryRunAsync(
            g3,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.SetStatEv, StatIndex: 5, IntValue: 252)]));
        var g3Preview = Assert.Single(g3EvDry.Previews, p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(6, g3Preview.AfterPokemon.EV_SPE); // 510 - 504 = 6

        // Gen 4: MetDate applies and diffs cleanly
        var g4 = OpenFixture("Pokemon Platinum.sav");
        var targetDate = new DateOnly(2025, 6, 15);
        var g4Dry = await _service.DryRunAsync(
            g4,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.SetMetDate, DateValue: targetDate)]));
        var g4Preview = g4Dry.Previews.First(p => p.Slot == PokemonSlotRef.Party(0));
        Assert.Equal(targetDate, g4Preview.AfterPokemon.MetDate);
    }

    [Fact]
    public async Task Apply_SafetyGuards_RejectsCancelledAndStaleDryRuns_AndAbortsOnBackupFailure()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var request = new BatchEditRequest(
            new BatchTargetSelection(BatchEditScope.Party),
            new PokemonSearchCriteria(Scope: SearchScope.Save),
            [new BatchRule(BatchOperationKind.SetLevel, IntValue: 99)]);

        // 1. Cancelled dry-run rejected
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var cancelledDry = await _service.DryRunAsync(session, request, cancellationToken: cts.Token);
        Assert.True(cancelledDry.WasCancelled);
        var cancelledApply = _service.Apply(session, cancelledDry);
        Assert.False(cancelledApply.Succeeded);
        Assert.False(session.IsDirty);

        // 2. Stale dry-run rejected when session revision changes
        var validDry = await _service.DryRunAsync(session, request);
        Assert.True(validDry.ModifiedCount > 0);
        session.MarkDirty(); // increments Revision
        var staleApply = _service.Apply(session, validDry, new BatchApplyOptions(new SaveBackupService(_tempDir)));
        Assert.False(staleApply.Succeeded);
        Assert.Contains("changed since the dry-run", staleApply.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // 3. Backup failure aborts BEFORE mutating any slot
        var cleanSession = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var cleanBytes = cleanSession.SerializeForExport();
        var cleanDry = await _service.DryRunAsync(cleanSession, request);
        var badBackupFileAsDir = Path.Combine(_tempDir, "not_a_dir");
        File.WriteAllText(badBackupFileAsDir, "blocker");
        var failingBackupService = new SaveBackupService(badBackupFileAsDir);

        var failedBackupApply = _service.Apply(
            cleanSession,
            cleanDry,
            new BatchApplyOptions(BackupService: failingBackupService));

        Assert.False(failedBackupApply.Succeeded);
        Assert.False(failedBackupApply.RolledBack);
        Assert.Contains("safety backup", failedBackupApply.ErrorMessage, StringComparison.OrdinalIgnoreCase);
        Assert.False(cleanSession.IsDirty);
        Assert.Equal(cleanBytes, cleanSession.SerializeForExport());
    }

    [Fact]
    public async Task Apply_CreatesAutomaticBackup_AndMarksSessionDirty()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var expectedBackupSize = session.SerializeForExport().Length;
        var backupDir = Path.Combine(_tempDir, "backups");
        var backupService = new SaveBackupService(backupDir);

        var dryRun = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.SetLevel, IntValue: 88)]));

        var result = _service.Apply(
            session,
            dryRun,
            new BatchApplyOptions(BackupService: backupService));

        Assert.True(result.Succeeded);
        Assert.False(result.RolledBack);
        Assert.Equal(dryRun.ModifiedCount, result.AppliedCount);
        Assert.True(session.IsDirty);
        Assert.NotNull(result.BackupFilePath);
        Assert.True(File.Exists(result.BackupFilePath));
        Assert.Equal(expectedBackupSize, new FileInfo(result.BackupFilePath!).Length);
        Assert.Equal(88, session.GetPartySlot(0).CurrentLevel);
    }

    [Fact]
    public async Task Apply_PartialWriteFailure_RollsBackAllSlotsByteForByte_AndRestoresCleanState()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        Assert.True(session.PartyCount >= 2);
        Assert.False(session.IsDirty);

        var origSlot0 = session.GetPartySlot(0).Data.ToArray();
        var origSlot1 = session.GetPartySlot(1).Data.ToArray();
        var revision = session.Revision;
        var originalBytes = session.SaveFile.Data.ToArray();
        var originalSaveIdentity = session.SaveFile;
        var boxCount = session.CountOccupiedInBox(0);

        var service = new BatchEditorService();
        var dryRun = await service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                [new BatchRule(BatchOperationKind.SetLevel, IntValue: 77)]));
        Assert.True(dryRun.ModifiedCount >= 2);

        service.OnBeforeWriteSlotForTest = (_, index) =>
        {
            if (index == 1)
            {
                throw new InvalidOperationException("Simulated partial write error on slot 2.");
            }
        };

        var result = service.Apply(session, dryRun, new BatchApplyOptions(new SaveBackupService(_tempDir)));

        Assert.False(result.Succeeded);
        Assert.True(result.RolledBack);
        Assert.Equal(0, result.AppliedCount);
        Assert.NotNull(result.FailedAtSlot);
        Assert.False(session.IsDirty);
        Assert.Equal(origSlot0, session.GetPartySlot(0).Data.ToArray());
        Assert.Equal(origSlot1, session.GetPartySlot(1).Data.ToArray());
        Assert.Equal(revision, session.Revision);
        Assert.Same(originalSaveIdentity, session.SaveFile);
        Assert.Equal(originalBytes, session.SaveFile.Data.ToArray());
        Assert.Equal(boxCount, session.CountOccupiedInBox(0));
    }

    [Fact]
    public void Apply_RequiresOriginalSessionAndBackupAndPreservesPartyCondition()
    {
        var source = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var other = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var mon = source.GetPartySlot(0);
        mon.Stat_HPCurrent = 1;
        mon.Status_Condition = 8;
        source.SetPartySlot(0, mon);
        other.MarkDirty();
        var request = new BatchEditRequest(
            new BatchTargetSelection(BatchEditScope.Party),
            new PokemonSearchCriteria(),
            [new BatchRule(BatchOperationKind.SetLevel, IntValue: 21)]);
        var preview = _service.DryRun(source, request);
        var options = new BatchApplyOptions(new SaveBackupService(_tempDir));

        Assert.False(_service.Apply(other, preview, options).Succeeded);
        Assert.False(_service.Apply(source, preview).Succeeded);
        Assert.False(_service.Apply(source, preview with { FailedCount = 1 }, options).Succeeded);
        Assert.Empty(options.BackupService.ListBackups());

        Assert.True(_service.Apply(source, preview, options).Succeeded);
        Assert.Equal(1, source.GetPartySlot(0).Stat_HPCurrent);
        Assert.Equal(8, source.GetPartySlot(0).Status_Condition);
    }

    [Fact]
    public async Task AdvancedScript_EntityBatchEditor_ReflectionSelfTest_AndScriptExecution()
    {
        var selfTest = BatchEditorService.VerifyAdvancedReflectionSelfTest();
        Assert.True(selfTest.Passed, selfTest.Summary);
        Assert.Equal(5, selfTest.TestedFormats);

        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var dryRun = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                Rules: [],
                AdvancedScript: ".CurrentLevel=65"));

        Assert.Empty(dryRun.ValidationErrors);
        Assert.True(dryRun.ModifiedCount > 0);
        Assert.All(dryRun.Previews.Where(p => p.Outcome == BatchSlotOutcome.Modified), p =>
        {
            Assert.Equal(65, p.AfterPokemon.CurrentLevel);
            Assert.Contains(p.Changes.Changes, c => c.FieldLabel == "Level" && c.NewValue == "65");
        });

        // Invalid script (no mutation instruction) returns validation error
        var invalidDry = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                Rules: [],
                AdvancedScript: "=Species=25"));
        Assert.NotEmpty(invalidDry.ValidationErrors);
    }

    [Fact]
    public async Task AdvancedScript_MathOperatorPrefix_AppliesAdditionInDryRun()
    {
        var session = OpenFixture("POKEMON EMER_BPEE-0.sav");
        var beforeBytes = session.SerializeForExport();
        var beforeRevision = session.Revision;

        var dryRun = await _service.DryRunAsync(
            session,
            new BatchEditRequest(
                new BatchTargetSelection(BatchEditScope.Party),
                new PokemonSearchCriteria(Scope: SearchScope.Save),
                Rules: [],
                AdvancedScript: "+CurrentLevel=5"));

        Assert.Empty(dryRun.ValidationErrors);
        Assert.Equal(0, dryRun.FailedCount);
        Assert.True(dryRun.ModifiedCount > 0);
        Assert.All(dryRun.Previews.Where(p => p.Outcome == BatchSlotOutcome.Modified), p =>
        {
            var expectedLevel = Math.Min(100, p.BeforePokemon.CurrentLevel + 5);
            Assert.Equal(expectedLevel, p.AfterPokemon.CurrentLevel);
        });
        Assert.Equal(beforeRevision, session.Revision);
        Assert.Equal(beforeBytes, session.SerializeForExport());
    }
}
