using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Core.Bank;

public enum BankSortMode
{
    AddedDesc = 0,
    SpeciesAsc = 1,
    LevelDesc = 2,
    NameAsc = 3,
}

public sealed record BankQuery(
    string? SearchText = null,
    string? BoxTag = null,
    int? Generation = null,
    bool ShinyOnly = false,
    BankSortMode SortBy = BankSortMode.AddedDesc);

public sealed record BankEntrySummary(
    long Id,
    ushort Species,
    string SpeciesName,
    byte Form,
    byte Gender,
    byte Level,
    bool IsShiny,
    bool IsEgg,
    int Generation,
    string PkmExtension,
    string Nickname,
    string OtName,
    string? SourceSave,
    string BoxTag,
    string SpritePath,
    DateTimeOffset AddedUtc);

public sealed record BankEntryDetail(
    BankEntrySummary Summary,
    PKM Pokemon)
{
    internal string? DataHash { get; init; }
}

public sealed record BankTagCount(
    string Tag,
    int Count);

public sealed record BankImportResult(
    int AddedCount,
    int SkippedDuplicateCount,
    int FailedCount);

public sealed record BankWithdrawPreview(
    long EntryId,
    PKM? ConvertedPokemon,
    bool WasConverted,
    string? StrippedHeldItemName,
    LegalityStatus LegalityStatus,
    IReadOnlyList<string> LegalityIssues,
    bool CanWithdraw,
    string? ErrorMessage)
{
    internal BankWithdrawOrigin? Origin { get; init; }
}

internal sealed record BankWithdrawOrigin(
    PokeSaveManager.Core.Saves.SaveSession Session, int Revision, string EntryHash, byte[] PreparedPokemon);

public sealed record BankMoveResult(PokeSaveManager.Core.Editing.PokemonSlotRef Destination, bool EntryRemoved);
