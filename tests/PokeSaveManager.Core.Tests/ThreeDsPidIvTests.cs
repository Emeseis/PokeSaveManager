using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public class ThreeDsPidIvTests
{
    [Fact]
    public async Task CancelledRollDoesNotChangeEditor()
    {
        var session = SaveSession.OpenFromFile(TestFixtures.GetFixturePath("x.sav"));
        var original = session.GetPartySlot(1);
        var editor = new PokemonEditorModel(session.SaveFile, original);
        var live = new PidIvLiveSession(editor);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            live.RollAsync(new(), cancellationToken: new CancellationToken(true)));
        Assert.Equal(0, live.UndoCount);
        Assert.Equal(original.PID, editor.Pokemon.PID);
    }

    [Fact]
    public void EarlierGenerationOriginRequiresOriginalRules()
    {
        var transferred = new PK7 { Version = GameVersion.OR, Species = (ushort)Species.Mudkip };
        var result = PidIvLiveGenerator.Roll(transferred, new());
        Assert.False(result.Succeeded);
        Assert.Contains("Transferred", result.Message);
    }

    [Theory]
    [InlineData("x.sav", 1, ShinyFilterMode.Force)]
    [InlineData("x.sav", 2, ShinyFilterMode.Avoid)]
    [InlineData("moon.sav", 0, ShinyFilterMode.Avoid)]
    public async Task RollValidatesEncounterAndOnlyChangesEditor(string file, int index, ShinyFilterMode mode)
    {
        var session = SaveSession.OpenFromFile(TestFixtures.GetFixturePath(file));
        var original = session.GetPartySlot(index);
        var editor = new PokemonEditorModel(session.SaveFile, original);
        var live = new PidIvLiveSession(editor);
        var before = editor.AnalyzeLegality().EncounterMatch;
        var result = await live.RollAsync(new() { ShinyMode = mode, MinSingleIv = 20, MinTotalIv = 165 });
        Assert.True(result.Succeeded, result.Message);
        var pk = editor.Pokemon;
        Assert.True(editor.AnalyzeLegality().Valid);
        Assert.Equal(before, editor.AnalyzeLegality().EncounterMatch);
        Assert.NotEqual(original.PID, pk.PID);
        Assert.Equal(original.EncryptionConstant, pk.EncryptionConstant);
        Assert.Equal(mode == ShinyFilterMode.Force, pk.IsShiny);
        int[] ivs = new int[6];
        pk.GetIVs(ivs);
        Assert.All(ivs, iv => Assert.InRange(iv, 20, 31));
        Assert.True(ivs.Sum() >= 165);
        if (file == "moon.sav") Assert.True(ivs.Count(iv => iv == 31) >= 3);
        Assert.Equal(original.PID, session.GetPartySlot(index).PID);
        Assert.True(live.Undo());
        Assert.Equal(original.PID, pk.PID);
        Assert.Equal(original.GetIVs(), pk.GetIVs());
    }

    [Fact]
    public async Task SolgaleoRejectsShinyAndAllowsKeepingIvs()
    {
        var session = SaveSession.OpenFromFile(TestFixtures.GetFixturePath("moon.sav"));
        var original = session.GetPartySlot(0);
        var editor = new PokemonEditorModel(session.SaveFile, original);
        var live = new PidIvLiveSession(editor);
        var rejected = await live.RollAsync(new() { ShinyMode = ShinyFilterMode.Force });
        Assert.False(rejected.Succeeded);
        Assert.Contains("shiny-locked", rejected.Message);
        Assert.Equal(0, live.UndoCount);
        Assert.Equal(original.PID, editor.Pokemon.PID);
        var kept = await live.RollAsync(new() { KeepIVs = true });
        Assert.True(kept.Succeeded, kept.Message);
        Assert.Equal(original.GetIVs(), editor.Pokemon.GetIVs());
    }

    [Theory]
    [InlineData("x.sav")]
    [InlineData("moon.sav")]
    public void ReportIncludesPartyAndDetectsInvalidData(string file)
    {
        var session = SaveSession.OpenFromFile(TestFixtures.GetFixturePath(file));
        var report = new LegalityReportService().Scan(session);
        Assert.Contains(report.Entries, e => e.Slot.IsParty);
        if (file == "x.sav") Assert.Contains(report.Entries, e => !e.Slot.IsParty);
        Assert.True(report.LegalCount > 0);
        Assert.True(report.IllegalCount > 0);
    }
}
