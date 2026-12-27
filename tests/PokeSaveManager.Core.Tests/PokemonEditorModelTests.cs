using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public class PokemonEditorModelTests : IDisposable
{
    private readonly string _tempRoot;

    public PokemonEditorModelTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PokeSaveManager_EditorTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup errors on Windows.
        }
    }

    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    public void EditorModel_EditStatsMovesMetOtAndApply_PersistsAcrossSaveAndReload(string fixtureName)
    {
        var workingPath = Path.Combine(_tempRoot, fixtureName);
        File.Copy(TestFixtures.GetFixturePath(fixtureName), workingPath);
        var backupService = new SaveBackupService(Path.Combine(_tempRoot, "backups"));

        var session = SaveSession.OpenFromFile(workingPath);
        var slot = PokemonSlotRef.Party(0);
        var original = session.GetSlot(slot);
        var originalSpecies = original.Species;

        var editor = new PokemonEditorModel(session.SaveFile, original);
        Assert.False(editor.HasUnsavedChanges);
        Assert.True(editor.SupportsNature);
        Assert.True(editor.SupportsBall);

        // Edit Level, Nature (+Spe/-SpA = Jolly), IVs, EVs, Move, OT
        editor.SetLevel(75);
        editor.SetNature(Nature.Jolly);
        editor.SetAllIvsMax();
        editor.ClearAllEvs();
        editor.SetEvOrStatExp(1, 252); // Atk
        editor.SetEvOrStatExp(5, 252); // Spe
        editor.SetEvOrStatExp(0, 6);   // HP (exceeding 510 should clamp to 6)
        editor.SetEvOrStatExp(2, 100); // Budget is already 510 -> must clamp to 0!
        editor.SetMove(0, (ushort)Move.Tackle);
        editor.SetMovePpUps(0, 3);
        editor.SetOtName("RGDS");
        editor.SetFriendship(255);

        Assert.True(editor.HasUnsavedChanges);
        Assert.Equal(186, editor.GetIvTotal());
        Assert.Equal(510, editor.GetEvTotal());

        var rows = editor.GetStatRows();
        Assert.Equal(6, rows.Count);
        Assert.Equal("Spe", rows[5].Name);
        Assert.Equal(252, rows[5].EvOrStatExp);
        Assert.Equal(1, rows[5].NatureModifier);  // Jolly +Spe
        Assert.Equal("SpA", rows[3].Name);
        Assert.Equal(-1, rows[3].NatureModifier); // Jolly -SpA
        Assert.Equal("Dark • 70", editor.GetHiddenPowerDisplay());

        // Apply to session & save with backup
        session.SetSlot(slot, editor.Pokemon, EntityImportSettings.None);
        session.Save(backupService);

        var reloaded = SaveSession.OpenFromFile(workingPath);
        Assert.True(reloaded.SaveFile.ChecksumsValid);

        var savedPkm = reloaded.GetSlot(slot);
        Assert.Equal(originalSpecies, savedPkm.Species);
        Assert.Equal((byte)75, savedPkm.CurrentLevel);
        Assert.Equal(Nature.Jolly, savedPkm.Nature);
        Assert.Equal(31, savedPkm.IV_SPE);
        Assert.Equal(252, savedPkm.EV_SPE);
        Assert.Equal(6, savedPkm.EV_HP);
        Assert.Equal(0, savedPkm.EV_DEF);
        Assert.Equal((ushort)Move.Tackle, savedPkm.Move1);
        Assert.Equal(3, savedPkm.Move1_PPUps);
        Assert.Equal("RGDS", savedPkm.OriginalTrainerName);
        Assert.Equal((byte)255, savedPkm.CurrentFriendship);
        Assert.True(savedPkm.ChecksumValid);
    }

    [Fact]
    public void EditorModel_Gen2Crystal_UsesDvsAndStatExpAndHidesGen3PlusFeatures()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("PM_CRYSTAL_BXTJ-0.sav"),
            "PM_CRYSTAL_BXTJ-0.sav");

        var slot = PokemonSlotRef.Party(0);
        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(slot));

        Assert.True(editor.IsGen12);
        Assert.False(editor.SupportsNature);
        Assert.False(editor.SupportsAbility);
        Assert.False(editor.SupportsBall);
        Assert.True(editor.SupportsHeldItem);
        Assert.True(editor.SupportsHiddenPower);

        editor.SetIvOrDv(1, 99);       // Clamps to 15
        editor.SetEvOrStatExp(1, 99999); // Clamps to 65535
        editor.SetShiny(true);

        var rows = editor.GetStatRows();
        Assert.Equal(15, rows[1].MaxIvOrDv);
        Assert.Equal(65535, rows[1].MaxEvOrStatExp);
        Assert.Equal(65535, rows[1].EvOrStatExp);
        Assert.True(editor.Pokemon.IsShiny);
    }

    [Fact]
    public void LegalityUiHelperAndFixService_DetectAndFixMovesAndBall()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"),
            "POKEMON EMER_BPEE-0.sav");

        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(PokemonSlotRef.Party(0)));
        editor.SetMove(0, (ushort)Move.RoarofTime); // Illegal on Gen 3!
        editor.SetBall((byte)Ball.Master);

        var illegalLa = editor.AnalyzeLegality();
        Assert.Equal(LegalityStatus.Illegal, LegalityUiHelper.GetStatus(illegalLa));
        Assert.False(string.IsNullOrWhiteSpace(LegalityUiHelper.GetFirstIssue(illegalLa)));
        Assert.NotEmpty(LegalityUiHelper.GetAllCheckLines(illegalLa, editor.Pokemon));
        Assert.Contains("Encounter:", LegalityUiHelper.GetEncounterSummary(illegalLa), StringComparison.Ordinal);

        var movesOutcome = editor.ApplySuggestMoves();
        Assert.True(movesOutcome.Success);
        Assert.NotEqual((ushort)Move.RoarofTime, editor.Pokemon.Move1);

        var ballOutcome = editor.ApplySuggestBall();
        Assert.True(ballOutcome.Success);

        var metOutcome = editor.ApplySuggestMetLocation();
        Assert.True(metOutcome.Changed || !metOutcome.Success);
    }

    [Fact]
    public void EditorModel_SetSpeciesSetFormAndDisplayHelpers_UpdateGenderAbilityAndCacheLegality()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav"),
            "Pokemon Platinum.sav");

        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(PokemonSlotRef.Party(0)));

        var la1 = editor.AnalyzeLegality();
        var la2 = editor.AnalyzeLegality();
        Assert.Same(la1, la2);

        editor.SetSpecies((ushort)Species.Magnemite);
        var la3 = editor.AnalyzeLegality();
        Assert.NotSame(la1, la3);
        Assert.Equal((byte)2, editor.Pokemon.Gender);
        var magnemitePi = editor.Pokemon.PersonalInfo;
        var magnemiteAbilities = Enumerable.Range(0, magnemitePi.AbilityCount)
            .Select(magnemitePi.GetAbilityAtIndex)
            .ToArray();
        Assert.Contains(editor.Pokemon.Ability, magnemiteAbilities);

        editor.SetSpecies((ushort)Species.Giratina);
        editor.SetForm(1); // Origin Forme -> Levitate
        Assert.Equal((int)Ability.Levitate, editor.Pokemon.Ability);
        editor.SetForm(0); // Altered Forme -> Pressure
        Assert.Equal((int)Ability.Pressure, editor.Pokemon.Ability);

        Assert.False(string.IsNullOrWhiteSpace(editor.GetNatureDisplayName()));
        Assert.False(string.IsNullOrWhiteSpace(editor.GetMetLocationDisplayName()));
        Assert.False(string.IsNullOrWhiteSpace(editor.GetLanguageDisplayName()));
    }

    [Theory]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Black - Full Completion.sav")]
    [InlineData("x.sav")]
    [InlineData("moon.sav")]
    public void EditorModel_SetGender_TogglesMaleAndFemaleAcrossAllGenerations(string fixtureName)
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes(fixtureName),
            fixtureName);

        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(PokemonSlotRef.Party(0)));
        editor.SetSpecies((ushort)Species.Pikachu); // 50/50 dual-gender in every generation
        var originalEc = editor.Pokemon.EncryptionConstant;

        editor.SetGender(1);
        Assert.Equal((byte)1, editor.Pokemon.Gender);
        if (editor.Format is 3 or 4 or 5)
        {
            Assert.Equal((byte)1, EntityGender.GetFromPIDAndRatio(editor.Pokemon.PID, editor.Pokemon.PersonalInfo.Gender));
        }
        if (editor.Format >= 6)
        {
            Assert.Equal(originalEc, editor.Pokemon.EncryptionConstant);
        }

        editor.SetGender(0);
        Assert.Equal((byte)0, editor.Pokemon.Gender);
        if (editor.Format is 3 or 4 or 5)
        {
            Assert.Equal((byte)0, EntityGender.GetFromPIDAndRatio(editor.Pokemon.PID, editor.Pokemon.PersonalInfo.Gender));
        }

        editor.SetGender(1);
        Assert.Equal((byte)1, editor.Pokemon.Gender);

        // Genderless species must remain unchanged.
        editor.SetSpecies((ushort)Species.Magnemite);
        var genderBefore = editor.Pokemon.Gender;
        editor.SetGender(0);
        Assert.Equal(genderBefore, editor.Pokemon.Gender);
    }

    [Fact]
    public void EditorModel_Gen2SetGender_PreservesShinyWhenPossible()
    {
        var session = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("PM_CRYSTAL_BXTJ-0.sav"),
            "PM_CRYSTAL_BXTJ-0.sav");

        var editor = new PokemonEditorModel(session.SaveFile, session.GetSlot(PokemonSlotRef.Party(0)));
        editor.SetSpecies((ushort)Species.Pikachu);
        editor.SetShiny(true);
        Assert.True(editor.Pokemon.IsShiny);

        editor.SetGender(1);
        Assert.Equal((byte)1, editor.Pokemon.Gender);
        Assert.True(editor.Pokemon.IsShiny);

        editor.SetGender(0);
        Assert.Equal((byte)0, editor.Pokemon.Gender);
        Assert.True(editor.Pokemon.IsShiny);
    }
}
