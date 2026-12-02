using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class PidIvLiveGeneratorTests
{
    [Theory]
    [InlineData(PIDType.Method_1)]
    [InlineData(PIDType.Method_2)]
    [InlineData(PIDType.Method_4)]
    public void ClassicGenerateForIVs_RecoversOriginalPairsAcrossSeeds(PIDType method)
    {
        foreach (var seed in new uint[] { 0u, 1u, 0x12345678u, 0x92345678u, uint.MaxValue })
        {
            var original = ClassicPidIvGenerator.Generate(method, seed);
            var pairs = ClassicPidIvGenerator.GenerateForIVs(method, original.Ivs);

            Assert.Contains(original, pairs);
            Assert.All(pairs, p => Assert.Equal(original.Ivs, p.Ivs));
            Assert.Equal(pairs.Length, pairs.Distinct().Count());
        }
    }

    [Fact]
    public void ClassicGenerate_ProducesExpectedCorrelationAndRejectsInvalidMethod()
    {
        foreach (var method in new[] { PIDType.Method_1, PIDType.Method_2, PIDType.Method_4 })
        {
            var pair = ClassicPidIvGenerator.Generate(method, 0x12345678u);
            var pk3 = new PK3 { Species = (ushort)Species.Pidgeot, Version = GameVersion.FR, PID = pair.Pid };
            pk3.SetIVs(pair.Ivs);
            Assert.Equal(method, MethodFinder.Analyze(pk3).Type);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicPidIvGenerator.Generate(PIDType.None, 0u));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClassicPidIvGenerator.GenerateForIVs(PIDType.None, 0u));
    }

    [Fact]
    public void MatchesEncounterRng_AcceptsRealWildGen3_AndDoesNotMutateOriginal()
    {
        var pidgeot = LoadPokemon("POKEMON FIRE_BPRE-0.sav", PokemonSlotRef.Party(2));
        Assert.Equal((ushort)Species.Pidgeot, pidgeot.Species);

        var originalBytes = pidgeot.Data.ToArray();
        var currentPair = new ClassicPidIvGenerator.PidIvPair(pidgeot.PID, pidgeot.GetIVs());

        Assert.True(ClassicPidIvGenerator.MatchesEncounterRng(pidgeot, currentPair));
        Assert.Equal(originalBytes, pidgeot.Data.ToArray());

        Assert.False(ClassicPidIvGenerator.MatchesEncounterRng(new PK3(), ClassicPidIvGenerator.Generate(PIDType.Method_1, 0x12345678u)));
    }

    [Fact]
    public void SuggestMethod_DetectsExpectedMethodsAcrossGenerations()
    {
        var emeraldRayquaza = LoadPokemon("POKEMON EMER_BPEE-0.sav", PokemonSlotRef.Party(0));
        var fireredPidgeot = LoadPokemon("POKEMON FIRE_BPRE-0.sav", PokemonSlotRef.Party(2));
        var fireredExeggcute = LoadPokemon("POKEMON FIRE_BPRE-0.sav", PokemonSlotRef.Box(0, 2));
        var platinumChimchar = LoadPokemon("Pokemon Platinum.sav", PokemonSlotRef.Party(0));
        var white2Excadrill = LoadPokemon("Test-Save-White-2.sav", PokemonSlotRef.Party(5));
        var blueSnorlax = LoadPokemon("POKEMON RED-0.sav", PokemonSlotRef.Party(0));

        Assert.Equal(PIDType.Method_1, PidIvLiveGenerator.SuggestMethod(emeraldRayquaza).Method);
        Assert.Equal(PIDType.Method_2, PidIvLiveGenerator.SuggestMethod(fireredPidgeot).Method);
        Assert.Equal(PIDType.Method_4, PidIvLiveGenerator.SuggestMethod(fireredExeggcute).Method);
        Assert.Equal(PIDType.Method_1, PidIvLiveGenerator.SuggestMethod(platinumChimchar).Method);
        Assert.Equal(PIDType.None, PidIvLiveGenerator.SuggestMethod(white2Excadrill).Method);
        Assert.Equal(PIDType.None, PidIvLiveGenerator.SuggestMethod(blueSnorlax).Method);
    }

    [Theory]
    [InlineData("POKEMON EMER_BPEE-0.sav", 0, PIDType.Method_1)]
    [InlineData("POKEMON FIRE_BPRE-0.sav", 2, PIDType.Method_2)]
    [InlineData("Pokemon Platinum.sav", 0, PIDType.Method_1)]
    public void Roll_Gen3AndGen4_ProducesLegalEncounterCorrelatedResult(string saveFileName, int partyIndex, PIDType method)
    {
        var pkm = LoadPokemon(saveFileName, PokemonSlotRef.Party(partyIndex));
        var origNature = pkm.Nature;
        var origGender = pkm.Gender;
        var origAbilityNum = pkm.AbilityNumber;

        var result = PidIvLiveGenerator.Roll(pkm, new PidIvRollOptions
        {
            Method = method,
            KeepNature = true,
            KeepGender = true,
            KeepAbility = true,
            ShinyMode = ShinyFilterMode.Avoid,
        });

        Assert.True(result.Succeeded, result.Message);
        Assert.NotNull(result.Snapshot);
        Assert.Equal(LegalityStatus.Legal, result.Snapshot!.LegalityStatus);
        Assert.Equal(origNature, result.Snapshot.Nature);
        Assert.Equal(origGender, result.Snapshot.Gender);
        Assert.Equal(origAbilityNum, result.Snapshot.AbilityNumber);
        Assert.False(result.Snapshot.IsShiny);
        Assert.Equal(6, result.Snapshot.CalculatedStats.Length);
        Assert.True(result.Snapshot.CalculatedStats[0] > 0);
        Assert.False(string.IsNullOrWhiteSpace(result.Snapshot.HiddenPowerDisplay));
    }

    [Fact]
    public void Roll_Gen3AndGen4_ForceShiny_GeneratesLegalShinyViaReversal()
    {
        var emeraldRayquaza = LoadPokemon("POKEMON EMER_BPEE-0.sav", PokemonSlotRef.Party(0));
        var platinumChimchar = LoadPokemon("Pokemon Platinum.sav", PokemonSlotRef.Party(0));

        foreach (var mon in new[] { emeraldRayquaza, platinumChimchar })
        {
            var result = PidIvLiveGenerator.Roll(mon, new PidIvRollOptions
            {
                Method = PIDType.Method_1,
                KeepNature = true,
                KeepGender = true,
                KeepAbility = true,
                ShinyMode = ShinyFilterMode.Force,
            });

            Assert.True(result.Succeeded, result.Message);
            Assert.NotNull(result.Snapshot);
            Assert.True(result.Snapshot!.IsShiny);
            Assert.Equal(mon.Nature, result.Snapshot.Nature);
            Assert.Equal(mon.Gender, result.Snapshot.Gender);
            Assert.Equal(LegalityStatus.Legal, result.Snapshot.LegalityStatus);
        }
    }

    [Fact]
    public void Roll_Gen3_KeepIVs_PreservesExactIVsAndFailsGracefullyWhenImpossible()
    {
        var rayquaza = LoadPokemon("POKEMON EMER_BPEE-0.sav", PokemonSlotRef.Party(0));
        var expectedIvs = new[]
        {
            rayquaza.IV_HP,
            rayquaza.IV_ATK,
            rayquaza.IV_DEF,
            rayquaza.IV_SPA,
            rayquaza.IV_SPD,
            rayquaza.IV_SPE,
        };

        // KeepNature=false, KeepAbility=false, Shiny=Any permite localizar todos os seeds Method 1 dos IVs exatos.
        var ok = PidIvLiveGenerator.Roll(rayquaza, new PidIvRollOptions
        {
            Method = PIDType.Method_1,
            KeepNature = false,
            KeepGender = false,
            KeepAbility = false,
            KeepIVs = true,
            ShinyMode = ShinyFilterMode.Any,
        });

        Assert.True(ok.Succeeded, ok.Message);
        Assert.NotNull(ok.Snapshot);
        Assert.Equal(expectedIvs, ok.Snapshot!.IvsOrDvs);

        // Impossível: manter esses IVs exatos não-shiny E exigir Shiny == Force ao mesmo tempo.
        var snapshotBytesBefore = rayquaza.Data.ToArray();
        var impossible = PidIvLiveGenerator.Roll(rayquaza, new PidIvRollOptions
        {
            Method = PIDType.Method_1,
            KeepNature = true,
            KeepGender = true,
            KeepAbility = true,
            KeepIVs = true,
            ShinyMode = ShinyFilterMode.Force,
        });

        Assert.False(impossible.Succeeded);
        Assert.Null(impossible.Snapshot);
        Assert.Equal(snapshotBytesBefore, rayquaza.Data.ToArray());
    }

    [Fact]
    public void Roll_Gen3_RespectsMinSingleIvAndMinTotalIv()
    {
        var emeraldRayquaza = LoadPokemon("POKEMON EMER_BPEE-0.sav", PokemonSlotRef.Party(0));

        var result = PidIvLiveGenerator.Roll(emeraldRayquaza, new PidIvRollOptions
        {
            Method = PIDType.Method_1,
            KeepNature = true,
            KeepGender = true,
            KeepAbility = true,
            ShinyMode = ShinyFilterMode.Any,
            MinSingleIv = 12,
            MinTotalIv = 105,
        });

        Assert.True(result.Succeeded, result.Message);
        Assert.NotNull(result.Snapshot);
        Assert.All(result.Snapshot!.IvsOrDvs, iv => Assert.True(iv >= 12));
        Assert.True(result.Snapshot.IvOrDvTotal >= 105);
        Assert.Equal(LegalityStatus.Legal, result.Snapshot.LegalityStatus);
    }

    [Fact]
    public void Roll_RespectsCancellationToken()
    {
        var rayquaza = LoadPokemon("POKEMON EMER_BPEE-0.sav", PokemonSlotRef.Party(0));
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        Assert.ThrowsAny<OperationCanceledException>(() =>
            PidIvLiveGenerator.Roll(rayquaza, new PidIvRollOptions(), cancellationToken: cts.Token));
    }

    [Fact]
    public void Roll_Gen5_PreservesIvsAndConstraints_AndSupportsShiny()
    {
        var excadrill = LoadPokemon("Test-Save-White-2.sav", PokemonSlotRef.Party(5));
        var origIvs = new[]
        {
            excadrill.IV_HP, excadrill.IV_ATK, excadrill.IV_DEF,
            excadrill.IV_SPA, excadrill.IV_SPD, excadrill.IV_SPE,
        };

        var result = PidIvLiveGenerator.Roll(excadrill, new PidIvRollOptions
        {
            KeepNature = true,
            KeepGender = true,
            KeepAbility = true,
            ShinyMode = ShinyFilterMode.Force,
        });

        Assert.True(result.Succeeded, result.Message);
        Assert.NotNull(result.Snapshot);
        Assert.True(result.Snapshot!.IsShiny);
        Assert.Equal(origIvs, result.Snapshot.IvsOrDvs);
        Assert.Equal(excadrill.Nature, result.Snapshot.Nature);
        Assert.Equal(excadrill.Gender, result.Snapshot.Gender);
        Assert.Equal(excadrill.AbilityNumber, result.Snapshot.AbilityNumber);

        var applied = excadrill.Clone();
        PidIvLiveGenerator.ApplySnapshot(applied, result.Snapshot);
        Assert.True(new LegalityAnalysis(applied).Valid);
        Assert.NotEqual(LegalityStatus.Illegal, result.Snapshot.LegalityStatus);
    }

    [Fact]
    public void Roll_Gen1AndGen2_PresetsGenerateExpectedDvsAndHiddenPower()
    {
        var chikorita = LoadPokemon("PM_CRYSTAL_BXTJ-0.sav", PokemonSlotRef.Party(0));
        var shinyRoll = PidIvLiveGenerator.Roll(chikorita, new PidIvRollOptions
        {
            Gen12Preset = Gen12DvPreset.ShinyGen2,
        });
        Assert.True(shinyRoll.Succeeded);
        Assert.True(shinyRoll.Snapshot!.IsShiny);
        Assert.Equal(10, shinyRoll.Snapshot.IvsOrDvs[2]); // DEF = 10
        Assert.Equal(10, shinyRoll.Snapshot.IvsOrDvs[5]); // SPE = 10
        Assert.Equal(10, shinyRoll.Snapshot.IvsOrDvs[3]); // SPA = 10

        var snorlax = LoadPokemon("POKEMON RED-0.sav", PokemonSlotRef.Party(0));
        var maxRoll = PidIvLiveGenerator.Roll(snorlax, new PidIvRollOptions
        {
            Gen12Preset = Gen12DvPreset.MaxDvs,
        });
        Assert.True(maxRoll.Succeeded);
        Assert.All(maxRoll.Snapshot!.IvsOrDvs, dv => Assert.Equal(15, dv));
        Assert.Equal("N/A (Gen 1)", maxRoll.Snapshot.HiddenPowerDisplay);
    }

    [Fact]
    public async Task PidIvLiveSession_MaintainsBoundedUndoHistoryOf15_AndRestoresStates()
    {
        var (save, pkm) = LoadSaveAndPokemon("Pokemon Platinum.sav", PokemonSlotRef.Party(0));
        var editor = new PokemonEditorModel(save, pkm);
        var session = new PidIvLiveSession(editor);

        var initialPid = editor.Pokemon.PID;
        var initialIvs = editor.Pokemon.GetIVs();
        var rolledPids = new List<uint>();

        var opts = new PidIvRollOptions
        {
            Method = PIDType.Method_1,
            KeepNature = false,
            KeepGender = false,
            KeepAbility = false,
            ShinyMode = ShinyFilterMode.Avoid,
        };

        // 17 rolls => histórico deve ficar limitado a 15
        for (var i = 0; i < 17; i++)
        {
            var r = await session.RollAsync(opts);
            Assert.True(r.Succeeded);
            rolledPids.Add(editor.Pokemon.PID);
        }

        Assert.Equal(PidIvLiveSession.MaxUndoHistory, session.UndoCount);
        Assert.True(session.CanUndo);
        Assert.True(editor.HasUnsavedChanges);

        // Desfaz 1 passo e confere que voltou exatamente para o penúltimo roll (índice 15 -> 16º roll).
        Assert.True(session.Undo());
        Assert.Equal(rolledPids[^2], editor.Pokemon.PID);
        Assert.Equal(PidIvLiveSession.MaxUndoHistory - 1, session.UndoCount);

        while (session.Undo())
        {
        }

        Assert.False(session.CanUndo);
        Assert.Equal(0, session.UndoCount);
        // Após 17 rolls com limite 15, o undo mais antigo guardado foi o estado após o 2º roll (rolledPids[1]), não o inicial.
        Assert.Equal(rolledPids[1], editor.Pokemon.PID);
        Assert.NotEqual(initialPid, rolledPids[0]);
        _ = initialIvs;
    }

    private static PKM LoadPokemon(string fixtureFileName, PokemonSlotRef slot) =>
        LoadSaveAndPokemon(fixtureFileName, slot).Pokemon;

    private static (SaveFile Save, PKM Pokemon) LoadSaveAndPokemon(string fixtureFileName, PokemonSlotRef slot)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fixtureFileName);
        var ok = SaveFileLoader.TryLoad(bytes, fixtureFileName, out var save);
        Assert.True(ok);
        Assert.NotNull(save);

        var session = SaveSession.OpenFromBytes(bytes, fixtureFileName);
        return (save!, session.GetSlot(slot));
    }
}
