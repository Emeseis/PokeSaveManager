using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Generation;

public static class PokemonInsertionService
{
    private static readonly GameVersion[] Gen1Versions = [GameVersion.RD, GameVersion.BU, GameVersion.GN, GameVersion.YW];
    private static readonly GameVersion[] Gen2Versions = [GameVersion.GD, GameVersion.SI, GameVersion.C];
    private static readonly GameVersion[] Gen3Versions = [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG];
    private static readonly GameVersion[] Gen4Versions = [GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS];
    private static readonly GameVersion[] Gen5Versions = [GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2];

    public static GameVersion[] GetMainlineVersionsForGeneration(int generation) => generation switch
    {
        1 => Gen1Versions,
        2 => Gen2Versions,
        3 => Gen3Versions,
        4 => Gen4Versions,
        5 => Gen5Versions,
        _ => [],
    };

    public static GameVersion ResolveSingleVersion(int generation, GameVersion encounterVersion, SaveFile? save)
    {
        var candidates = GetMainlineVersionsForGeneration(generation);

        if (encounterVersion == GameVersion.CXD && generation == 3)
        {
            return GameVersion.CXD;
        }

        if (candidates.Contains(encounterVersion))
        {
            return encounterVersion;
        }

        // If encounterVersion is lumped (e.g., DP, RB, GS, RSE, FRLG, HGSS, BW, B2W2, Any),
        // prefer the open save's concrete version if it is contained in the encounter version.
        if (save is not null && save.Generation == generation)
        {
            foreach (var v in candidates)
            {
                if (save.Version.Contains(v) && (encounterVersion == GameVersion.Any || encounterVersion.Contains(v)))
                {
                    return v;
                }
            }
        }

        foreach (var v in candidates)
        {
            if (encounterVersion == GameVersion.Any || encounterVersion.Contains(v))
            {
                return v;
            }
        }

        return candidates.Length > 0 ? candidates[0] : GameVersion.E;
    }

    public static ITrainerInfo CreateTrainerInfoForEncounter(
        SaveFile? save,
        int encounterGeneration,
        GameVersion encounterVersion,
        out GameVersion resolvedSingleVersion)
    {
        resolvedSingleVersion = ResolveSingleVersion(encounterGeneration, encounterVersion, save);

        if (save is not null &&
            save.Generation == encounterGeneration &&
            save.Version.Contains(resolvedSingleVersion))
        {
            return save;
        }

        return save is not null
            ? new SimpleTrainerInfo(save, resolvedSingleVersion)
            : new SimpleTrainerInfo(resolvedSingleVersion);
    }

    public static void NormalizeGen5EggIfNeeded(PKM pokemon)
    {
        if (!pokemon.IsEgg || pokemon.Format != 5)
        {
            return;
        }

        var la = new LegalityAnalysis(pokemon);
        if (la.Valid)
        {
            return;
        }

        if (pokemon.MetDate.HasValue)
        {
            pokemon.MetDate = null;
            pokemon.RefreshChecksum();
        }
    }

    public static GeneratedPokemonPreview BuildPreview(
        PKM nativePokemon,
        string title,
        SaveSession? saveSession,
        int preferredBox = 0)
    {
        ArgumentNullException.ThrowIfNull(nativePokemon);
        PkhexRuntimeInfo.EnsureInitialized();

        var native = nativePokemon.Clone();
        if (native.Species > 0)
        {
            native.RefreshChecksum();
        }

        if (saveSession is not null)
        {
            ParseSettings.InitFromSaveFileData(saveSession.SaveFile);
        }

        var nativeLa = new LegalityAnalysis(native);
        var nativeStatus = LegalityUiHelper.GetStatus(nativeLa);
        var nativeIssues = ExtractTopIssues(nativeLa);

        PKM? saveAdapted = null;
        LegalityStatus? saveStatus = null;
        IReadOnlyList<string> saveIssues = [];
        var wasConverted = false;
        string? incompatibilityReason = null;
        PokemonSlotRef? suggestedBox = null;
        PokemonSlotRef? suggestedParty = null;
        var canInsertBox = false;
        var canInsertParty = false;

        if (saveSession is not null)
        {
            var destSave = saveSession.SaveFile;
            var candidate = native.Clone();

            if (candidate.GetType() != destSave.PKMType)
            {
                if (!EntityConverter.IsConvertibleToFormat(candidate, destSave.Generation))
                {
                    incompatibilityReason =
                        $"Cannot transfer Gen {candidate.Format} Pokémon into a Gen {destSave.Generation} save. You can still store it in Bank.";
                }
                else
                {
                    var converted = EntityConverter.ConvertToType(candidate, destSave.PKMType, out var convResult);
                    if (converted is null || !convResult.IsSuccess)
                    {
                        incompatibilityReason = convResult.GetDisplayString(candidate, destSave.PKMType);
                    }
                    else
                    {
                        candidate = converted;
                        wasConverted = true;
                    }
                }
            }

            if (incompatibilityReason is null)
            {
                if (!destSave.Personal.IsPresentInGame(candidate.Species, candidate.Form))
                {
                    var spName = GetSpeciesName(candidate.Species);
                    incompatibilityReason = $"{spName} is not present in {destSave.Version}. You can still store it in Bank.";
                }
                else
                {
                    destSave.AdaptToSaveFile(candidate, isParty: false);
                    candidate.RefreshChecksum();

                    ParseSettings.InitFromSaveFileData(destSave);
                    var saveLa = new LegalityAnalysis(candidate);
                    saveAdapted = candidate;
                    saveStatus = LegalityUiHelper.GetStatus(saveLa);
                    saveIssues = ExtractTopIssues(saveLa);

                    if (saveSession.TryFindFirstEmptyBoxSlot(preferredBox, out var boxSlot))
                    {
                        suggestedBox = boxSlot;
                        canInsertBox = true;
                    }

                    if (saveSession.TryFindFirstEmptyPartySlot(out var partySlot))
                    {
                        suggestedParty = partySlot;
                        canInsertParty = true;
                    }

                    if (!canInsertBox && !canInsertParty)
                    {
                        incompatibilityReason = "Party and all Boxes in the open save are full. You can still store it in Bank.";
                    }
                }
            }
        }
        else
        {
            incompatibilityReason = "No save open. Insert into Bank or open a save first.";
        }

        var displayPkm = saveAdapted ?? native;
        var speciesName = GetSpeciesName(displayPkm.Species);
        var natureName = displayPkm.Format >= 3 ? GetNatureName(displayPkm.Nature) : "N/A";
        var abilityName = displayPkm.Format >= 3 ? GetAbilityName(displayPkm.Ability) : "N/A";
        var otName = string.IsNullOrWhiteSpace(displayPkm.OriginalTrainerName) ? "(None)" : displayPkm.OriginalTrainerName;
        var otSummary = $"{otName} ({displayPkm.TID16:D5})";
        var ivSummary = displayPkm.Format <= 2
            ? $"DVs {displayPkm.IV_HP}/{displayPkm.IV_ATK}/{displayPkm.IV_DEF}/{displayPkm.IV_SPA}/{displayPkm.IV_SPE}"
            : $"IVs {displayPkm.IV_HP}/{displayPkm.IV_ATK}/{displayPkm.IV_DEF}/{displayPkm.IV_SPA}/{displayPkm.IV_SPD}/{displayPkm.IV_SPE}";

        var moveNames = new List<string>(4);
        var movesList = GameInfo.Strings.movelist;
        for (var i = 0; i < 4; i++)
        {
            var m = displayPkm.GetMove(i);
            if (m == 0)
            {
                continue;
            }

            moveNames.Add(m < movesList.Length && !string.IsNullOrWhiteSpace(movesList[m])
                ? movesList[m]
                : $"Move #{m}");
        }

        return new GeneratedPokemonPreview(
            NativePokemon: native,
            SaveAdaptedPokemon: saveAdapted,
            Title: title,
            SpeciesName: speciesName,
            Species: displayPkm.Species,
            Form: displayPkm.Form,
            Gender: displayPkm.Gender,
            Level: displayPkm.CurrentLevel,
            IsShiny: displayPkm.IsShiny,
            IsEgg: displayPkm.IsEgg,
            Generation: native.Format,
            OriginVersion: native.Version,
            NatureName: natureName,
            AbilityName: abilityName,
            OtSummary: otSummary,
            IvSummary: ivSummary,
            MoveNames: moveNames,
            SpritePath: SpritePaths.GetPokemonSprite(displayPkm),
            NativeLegalityStatus: nativeStatus,
            NativeLegalityIssues: nativeIssues,
            SaveLegalityStatus: saveStatus,
            SaveLegalityIssues: saveIssues,
            WasConvertedForSave: wasConverted,
            CanInsertToBox: canInsertBox,
            CanInsertToParty: canInsertParty,
            CanInsertToBank: native.Species > 0,
            SuggestedBoxSlot: suggestedBox,
            SuggestedPartySlot: suggestedParty,
            SaveIncompatibilityReason: incompatibilityReason);
    }

    public static PokemonInsertResult Insert(
        GeneratedPokemonPreview preview,
        PokemonInsertTarget target,
        SaveSession? saveSession,
        PokemonBankService? bankService,
        int preferredBox = 0,
        string bankTag = "Generated",
        string? sourceLabel = null)
    {
        ArgumentNullException.ThrowIfNull(preview);

        switch (target)
        {
            case PokemonInsertTarget.Box:
                if (saveSession is null)
                {
                    return new PokemonInsertResult(false, target, null, null, "No save is currently open.");
                }

                if (preview.SaveAdaptedPokemon is null)
                {
                    return new PokemonInsertResult(
                        false,
                        target,
                        null,
                        null,
                        preview.SaveIncompatibilityReason ?? "This Pokémon is not compatible with the open save.");
                }

                if (!saveSession.TryFindFirstEmptyBoxSlot(preferredBox, out var boxSlot))
                {
                    return new PokemonInsertResult(false, target, null, null, "All Boxes in the open save are full.");
                }

                var boxClone = preview.SaveAdaptedPokemon.Clone();
                saveSession.SaveFile.AdaptToSaveFile(boxClone, isParty: false);
                saveSession.SetBoxSlot(boxSlot.BoxIndex, boxSlot.SlotIndex, boxClone, EntityImportSettings.None);
                return new PokemonInsertResult(
                    true,
                    target,
                    boxSlot,
                    null,
                    $"Inserted {preview.SpeciesName} into {boxSlot.DisplayLabel}.");

            case PokemonInsertTarget.Party:
                if (saveSession is null)
                {
                    return new PokemonInsertResult(false, target, null, null, "No save is currently open.");
                }

                if (preview.SaveAdaptedPokemon is null)
                {
                    return new PokemonInsertResult(
                        false,
                        target,
                        null,
                        null,
                        preview.SaveIncompatibilityReason ?? "This Pokémon is not compatible with the open save.");
                }

                if (!saveSession.TryFindFirstEmptyPartySlot(out var partySlot))
                {
                    return new PokemonInsertResult(false, target, null, null, "Party is full (6/6).");
                }

                var partyClone = preview.SaveAdaptedPokemon.Clone();
                saveSession.SaveFile.AdaptToSaveFile(partyClone, isParty: true);
                saveSession.SetPartySlot(partySlot.SlotIndex, partyClone, EntityImportSettings.None);
                return new PokemonInsertResult(
                    true,
                    target,
                    partySlot,
                    null,
                    $"Inserted {preview.SpeciesName} into {partySlot.DisplayLabel}.");

            case PokemonInsertTarget.Bank:
                if (bankService is null)
                {
                    return new PokemonInsertResult(false, target, null, null, "Pokémon Bank service is unavailable.");
                }

                var added = bankService.TryAddPokemon(
                    preview.NativePokemon.Clone(),
                    boxTag: bankTag,
                    sourceSave: sourceLabel ?? preview.Title,
                    skipIfDuplicate: false,
                    out var entryId);

                return added
                    ? new PokemonInsertResult(true, target, null, entryId, $"Stored {preview.SpeciesName} in Bank ({bankTag}).")
                    : new PokemonInsertResult(false, target, null, null, "Could not store Pokémon in Bank.");

            default:
                return new PokemonInsertResult(false, target, null, null, "Unsupported insert target.");
        }
    }

    private static IReadOnlyList<string> ExtractTopIssues(LegalityAnalysis la)
    {
        var lines = new List<string>(5);
        var ctx = LegalityLocalizationContext.Create(la);

        foreach (var r in la.Results)
        {
            if (r.Judgement == Severity.Invalid)
            {
                lines.Add(LegalityUiHelper.GetDisplayMessage(ctx, in r));
                if (lines.Count >= 5)
                {
                    return lines;
                }
            }
        }

        if (!MoveResult.AllValid(la.Info.Moves))
        {
            lines.Add("Invalid move detected.");
        }

        if (!MoveResult.AllValid(la.Info.Relearn))
        {
            lines.Add("Invalid relearn move detected.");
        }

        if (lines.Count == 0)
        {
            foreach (var r in la.Results)
            {
                if (r.Judgement == Severity.Fishy)
                {
                    lines.Add(LegalityUiHelper.GetDisplayMessage(ctx, in r));
                    if (lines.Count >= 3)
                    {
                        break;
                    }
                }
            }
        }

        return lines;
    }

    private static string GetSpeciesName(ushort species)
    {
        var list = GameInfo.Strings.specieslist;
        return species < list.Length && !string.IsNullOrWhiteSpace(list[species])
            ? list[species]
            : $"#{species}";
    }

    private static string GetNatureName(Nature nature)
    {
        var list = GameInfo.Strings.natures;
        return (uint)nature < (uint)list.Length ? list[(int)nature] : nature.ToString();
    }

    private static string GetAbilityName(int ability)
    {
        var list = GameInfo.Strings.abilitylist;
        return (uint)ability < (uint)list.Length && !string.IsNullOrWhiteSpace(list[ability])
            ? list[ability]
            : $"Ability #{ability}";
    }
}
