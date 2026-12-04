using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Generation;

public enum PokemonInsertTarget
{
    Box,
    Party,
    Bank,
}

public sealed record GeneratedPokemonPreview(
    PKM NativePokemon,
    PKM? SaveAdaptedPokemon,
    string Title,
    string SpeciesName,
    ushort Species,
    byte Form,
    byte Gender,
    byte Level,
    bool IsShiny,
    bool IsEgg,
    int Generation,
    GameVersion OriginVersion,
    string NatureName,
    string AbilityName,
    string OtSummary,
    string IvSummary,
    IReadOnlyList<string> MoveNames,
    string SpritePath,
    LegalityStatus NativeLegalityStatus,
    IReadOnlyList<string> NativeLegalityIssues,
    LegalityStatus? SaveLegalityStatus,
    IReadOnlyList<string> SaveLegalityIssues,
    bool WasConvertedForSave,
    bool CanInsertToBox,
    bool CanInsertToParty,
    bool CanInsertToBank,
    PokemonSlotRef? SuggestedBoxSlot,
    PokemonSlotRef? SuggestedPartySlot,
    string? SaveIncompatibilityReason)
{
    public LegalityStatus EffectiveLegalityStatus => SaveLegalityStatus ?? NativeLegalityStatus;

    public IReadOnlyList<string> EffectiveLegalityIssues =>
        SaveLegalityStatus.HasValue ? SaveLegalityIssues : NativeLegalityIssues;
}

public sealed record PokemonInsertResult(
    bool Success,
    PokemonInsertTarget Target,
    PokemonSlotRef? Slot,
    long? BankEntryId,
    string Message);
