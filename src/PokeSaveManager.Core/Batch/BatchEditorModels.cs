using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Core.Batch;

public enum BatchEditScope
{
    Party = 0,
    CurrentBox = 1,
    AllBoxes = 2,
    PartyAndCurrentBox = 3,
    AllSave = 4,
}

public sealed record BatchTargetSelection(
    BatchEditScope Scope = BatchEditScope.AllSave,
    int CurrentBoxIndex = 0,
    bool IncludeEggs = false);

public enum BatchRuleCategory
{
    TrainerOt = 0,
    Level = 1,
    MetBall = 2,
    FriendshipCosmetic = 3,
    Ivs = 4,
    Evs = 5,
    ItemMoves = 6,
    Legality = 7,
}

public enum BatchPokerusMode
{
    Clear = 0,
    Infected = 1,
    Cured = 2,
}

public enum BatchEvSpreadPreset
{
    PhysicalSweeper = 0,
    SpecialSweeper = 1,
    PhysicalTank = 2,
    SpecialTank = 3,
    MaxStatExpGen12 = 4,
}

public enum BatchOperationKind
{
    SyncOtToSave,
    SetOtName,
    SetTid,
    SetSid,
    SetOtGender,
    SetLanguage,
    ResetNickname,

    SetLevel,
    AddLevels,

    SetBall,
    SetMetLevel,
    SetMetLocation,
    SetMetDate,
    SuggestLegalMetLocation,

    SetFriendship,
    SetPokerus,
    SetShiny,

    MaximizeIvs,
    SetStatIv,

    ClearEvs,
    SetStatEv,
    ApplyEvPreset,

    ClearHeldItem,
    SetHeldItem,
    HealPp,
    MaxPpUps,

    ReLegalize,
    RemoveInvalidRibbons,
}

public enum BatchPresetId
{
    SyncOtToSave,
    MaxFriendship,
    ClearHeldItems,
    HealPp,
    MaxPpUpsAndHeal,
    ClearEvs,
    MaximizeIvs,
    MakeShiny,
    CurePokerus,
    ReLegalizeMatches,
}

public sealed record BatchRule(
    BatchOperationKind Kind,
    int IntValue = 0,
    int StatIndex = 0,
    bool BoolValue = false,
    string? StringValue = null,
    DateOnly? DateValue = null,
    string? ValueDisplayLabel = null);

public sealed record BatchPresetDefinition(
    BatchPresetId Id,
    string Name,
    string ShortDescription,
    bool IsFeatured,
    IReadOnlyList<BatchRule> Rules);

public sealed record BatchOperationDescriptor(
    BatchOperationKind Kind,
    BatchRuleCategory Category,
    string Name,
    string Description,
    int MinGeneration,
    int MaxGeneration,
    bool IsSupportedForSave,
    string? UnsupportedReason);

public sealed record BatchEditRequest(
    BatchTargetSelection Target,
    PokemonSearchCriteria Filter,
    IReadOnlyList<BatchRule> Rules,
    string? AdvancedScript = null,
    int ReLegalizePerPokemonTimeoutSeconds = LegalizationService.DefaultBatchPerPokemonTimeoutSeconds);

public sealed record BatchExecutionProgress(
    int Processed,
    int Total,
    string CurrentLabel);

public enum BatchSlotOutcome
{
    Modified = 0,
    Unchanged = 1,
    Skipped = 2,
    Failed = 3,
}

public sealed record BatchSlotPreview(
    PokemonSlotRef Slot,
    string LocationLabel,
    ushort Species,
    string SpeciesName,
    string Nickname,
    int Level,
    string SpritePath,
    BatchSlotOutcome Outcome,
    PKM BeforePokemon,
    PKM AfterPokemon,
    LegalizationChanges Changes,
    IReadOnlyList<string> Notes,
    string? ErrorMessage = null);

public sealed record BatchDryRunResult(
    Guid DryRunId,
    int SourceSessionRevision,
    BatchEditRequest Request,
    int TotalScanned,
    int MatchedCount,
    int ModifiedCount,
    int UnchangedCount,
    int SkippedCount,
    int FailedCount,
    int TotalFieldChanges,
    bool WasCancelled,
    double ElapsedMs,
    IReadOnlyList<BatchSlotPreview> Previews,
    IReadOnlyList<string> ValidationErrors)
{
    internal BatchDryRunOrigin? Origin { get; init; }
}

internal sealed record BatchDryRunOrigin(
    SaveSession Session, IReadOnlyDictionary<PokemonSlotRef, BatchSlotBytes> ModifiedSlots);

internal sealed record BatchSlotBytes(byte[] Before, byte[] After);

public sealed record BatchApplyOptions(
    SaveBackupService BackupService,
    DateTimeOffset? BackupTimestampUtc = null);

public sealed record BatchApplyResult(
    bool Succeeded,
    bool RolledBack,
    int AppliedCount,
    int TotalFieldChanges,
    string? BackupFilePath,
    PokemonSlotRef? FailedAtSlot,
    string? ErrorMessage);

public sealed record BatchReflectionSelfTestResult(
    bool Passed,
    int TestedFormats,
    string Summary);
