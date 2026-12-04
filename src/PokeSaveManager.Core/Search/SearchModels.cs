using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Search;

public enum SearchResultSource
{
    Party = 0,
    Box = 1,
    Bank = 2,
}

public sealed record PokemonSearchResult(
    SearchResultSource Source,
    PokemonSlotRef? Slot,
    long? BankEntryId,
    string LocationLabel,
    PKM Pokemon,
    ushort Species,
    string SpeciesName,
    string Nickname,
    int Level,
    bool IsShiny,
    bool IsEgg,
    int Generation,
    string NatureName,
    string AbilityName,
    string HeldItemName,
    int IvTotal,
    int PerfectIvCount,
    int MaxIvPerStat,
    LegalityStatus? Legality,
    string SpritePath);

public sealed record SearchExecutionResult(
    IReadOnlyList<PokemonSearchResult> Results,
    int TotalScanned,
    double ElapsedMs,
    bool WasTruncated);
