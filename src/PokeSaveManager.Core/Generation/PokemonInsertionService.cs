using PKHeX.Core;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Runtime;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Generation;

public static class PokemonInsertionService
{
    private static readonly GameVersion[] Gen1Versions = [GameVersion.RD, GameVersion.BU, GameVersion.GN, GameVersion.YW];
    private static readonly GameVersion[] Gen2Versions = [GameVersion.GD, GameVersion.SI, GameVersion.C];
    private static readonly GameVersion[] Gen3Versions = [GameVersion.R, GameVersion.S, GameVersion.E, GameVersion.FR, GameVersion.LG];
    private static readonly GameVersion[] Gen4Versions = [GameVersion.D, GameVersion.P, GameVersion.Pt, GameVersion.HG, GameVersion.SS];
    private static readonly GameVersion[] Gen5Versions = [GameVersion.B, GameVersion.W, GameVersion.B2, GameVersion.W2];
    private static readonly GameVersion[] Gen6Versions = [GameVersion.X, GameVersion.Y, GameVersion.OR, GameVersion.AS];
    private static readonly GameVersion[] Gen7Versions = [GameVersion.SN, GameVersion.MN, GameVersion.US, GameVersion.UM];

    public static GameVersion[] GetMainlineVersionsForGeneration(int generation) => generation switch
    {
        1 => Gen1Versions,
        2 => Gen2Versions,
        3 => Gen3Versions,
        4 => Gen4Versions,
        5 => Gen5Versions,
        6 => Gen6Versions,
        7 => Gen7Versions,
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

        var la = PkhexLegalityContext.AnalyzeActive(pokemon);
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
        int preferredBox = 0,
        PokemonSearchCriteria? criteria = null)
    {
        ArgumentNullException.ThrowIfNull(nativePokemon);
        criteria = criteria is null ? null : criteria with { TextQuery = null, Generation = null, MoveIds = criteria.MoveIds?.ToArray() };
        PkhexRuntimeInfo.EnsureInitialized();

        var native = nativePokemon.Clone();
        if (native.Species > 0)
        {
            native.RefreshChecksum();
        }

        var trainerContext = saveSession?.SaveFile is { } sourceSave && sourceSave.Generation == native.Format
            ? sourceSave
            : null;
        var nativeLa = LegalityReportService.AnalyzePokemon(native, trainerContext);
        var nativeStatus = LegalityUiHelper.GetStatus(nativeLa);
        var nativeIssues = ExtractTopIssues(nativeLa);
        var nativeError = GetGenerationError(native, nativeStatus, criteria);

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
            if (PokemonTransferService.TryConvert(native, destSave, out var candidate, out incompatibilityReason) &&
                candidate is not null)
            {
                wasConverted = candidate.GetType() != native.GetType();
                destSave.AdaptToSaveFile(candidate, isParty: false);
                candidate.RefreshChecksum();
                var saveLa = LegalityReportService.AnalyzePokemon(candidate, destSave);
                saveAdapted = candidate;
                saveStatus = LegalityUiHelper.GetStatus(saveLa);
                saveIssues = ExtractTopIssues(saveLa);

                incompatibilityReason = GetGenerationError(candidate, saveStatus.Value, criteria);
                if (incompatibilityReason is null)
                {
                    if (saveSession.TryFindFirstEmptyBoxSlot(preferredBox, out var boxSlot))
                        suggestedBox = boxSlot;
                    if (saveSession.TryFindFirstEmptyPartySlot(out var partySlot))
                        suggestedParty = partySlot;

                    canInsertBox = suggestedBox.HasValue;
                    canInsertParty = suggestedParty.HasValue;
                    if (!canInsertBox && !canInsertParty)
                        incompatibilityReason = "Party and all Boxes in the open save are full.";
                }
            }
        }
        else
        {
            incompatibilityReason = nativeError ?? "No save open. Insert into Bank or open a save first.";
        }

        var displayPkm = saveAdapted ?? native;
        var speciesName = GetSpeciesName(displayPkm.Species);
        var natureName = displayPkm.Format >= 3 ? GetNatureName(displayPkm.Nature) : "N/A";
        var abilityName = displayPkm.Format >= 3 ? GetAbilityName(displayPkm.Ability) : "N/A";
        var otName = string.IsNullOrWhiteSpace(displayPkm.OriginalTrainerName) ? "(None)" : displayPkm.OriginalTrainerName;
        var otSummary = displayPkm.Format >= 7
            ? $"{otName} ({displayPkm.DisplayTID:D6})"
            : $"{otName} ({displayPkm.TID16:D5})";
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
            CanInsertToBank: nativeError is null,
            SuggestedBoxSlot: suggestedBox,
            SuggestedPartySlot: suggestedParty,
            SaveIncompatibilityReason: incompatibilityReason)
        {
            TargetSession = saveSession,
            TargetRevision = saveSession?.Revision ?? 0,
            Criteria = criteria,
        };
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

        if (target is PokemonInsertTarget.Box or PokemonInsertTarget.Party &&
            (!ReferenceEquals(preview.TargetSession, saveSession) || preview.TargetRevision != saveSession?.Revision))
            return new PokemonInsertResult(false, target, null, null, "The save changed. Generate a new preview.");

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
                if (GetInsertError(boxClone, saveSession.SaveFile, preview.Criteria, isParty: false) is { } boxError)
                    return new PokemonInsertResult(false, target, null, null, boxError);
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
                if (GetInsertError(partyClone, saveSession.SaveFile, preview.Criteria, isParty: true) is { } partyError)
                    return new PokemonInsertResult(false, target, null, null, partyError);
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

                var native = preview.NativePokemon.Clone();
                var nativeStatus = LegalityUiHelper.GetStatus(LegalityReportService.AnalyzePokemon(native, preview.TargetSession?.SaveFile is { } source && source.Generation == native.Format ? source : null));
                if (GetGenerationError(native, nativeStatus, preview.Criteria) is { } error)
                    return new PokemonInsertResult(false, target, null, null, error);
                var added = bankService.TryAddPokemon(
                    native,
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

    private static string? GetInsertError(PKM pokemon, SaveFile save, PokemonSearchCriteria? criteria, bool isParty)
    {
        if (PokemonTransferService.GetDestinationError(pokemon, save) is { } error)
            return error;
        var status = LegalityUiHelper.GetStatus(LegalityReportService.AnalyzeSlot(save, pokemon, isParty));
        return GetGenerationError(pokemon, status, criteria);
    }

    private static string? GetGenerationError(PKM pokemon, LegalityStatus status, PokemonSearchCriteria? criteria)
    {
        if (pokemon.Species == 0 || status == LegalityStatus.Illegal)
            return "The generated Pokémon failed legality validation.";
        if (criteria is null)
            return null;
        if (criteria.MinLevel is { } minimum && pokemon.CurrentLevel < minimum)
            return $"The generated Pokémon is level {pokemon.CurrentLevel}. The filter requires at least level {minimum}.";
        if (criteria.MaxLevel is { } maximum && pokemon.CurrentLevel > maximum)
            return $"The generated Pokémon is level {pokemon.CurrentLevel}. The filter allows at most level {maximum}.";
        if (criteria.Legality is { } requested && requested != status ||
            !new SearchService().Matches(pokemon, criteria with { Legality = null }, null, false, out _))
            return $"The generated Pokémon does not satisfy the requested filters ({criteria.BuildSummary()}).";
        return null;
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
