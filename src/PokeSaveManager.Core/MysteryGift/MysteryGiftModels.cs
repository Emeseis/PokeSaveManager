using PKHeX.Core;

namespace PokeSaveManager.Core.MysteryGifts;

public enum SaveWonderCardMode
{
    Unsupported,
    Gen3MysteryEventOnly,
    Gen3WonderCard,
    Gen4MysteryBlock,
    Gen5MysteryBlock,
    Gen6MysteryBlock,
    Gen7MysteryBlock,
}

public sealed record SaveWonderCardCapabilities(
    SaveWonderCardMode Mode,
    int Generation,
    string Summary,
    int PrimarySlotCount,
    int SecondarySlotCount,
    bool IsMysteryGiftUnlocked,
    bool IsDeliveryManActive,
    bool CanImportPcd,
    bool CanImportPgt,
    bool CanImportPgf,
    bool CanImportWc3,
    bool CanImportWc6 = false,
    bool CanImportWc7 = false);

public enum MysteryEventSourceKind
{
    BuiltInGen1To3Gift,
    BuiltInGen4Pcd,
    BuiltInGen5Pgf,
    BuiltInGen6Wc6,
    BuiltInGen7Wc7,
}

public sealed record MysteryEventEntry(
    string Key,
    MysteryEventSourceKind SourceKind,
    IEncounterable Encounter,
    DataMysteryGift? Card,
    int Generation,
    GameVersion Version,
    string VersionLabel,
    int CardId,
    string Title,
    string Subtitle,
    bool IsEntity,
    bool IsItem,
    ushort Species,
    byte Form,
    byte Level,
    bool IsShiny,
    bool IsEgg,
    int ItemId,
    string SpritePath);

public sealed record MysteryEventQuery(
    string? TextQuery = null,
    int? Generation = null,
    ushort? Species = null,
    bool EntityOnly = false,
    bool? IsShiny = null);

public enum SaveCardSlotKind
{
    Gen4Pcd,
    Gen4Pgt,
    Gen5Pgf,
    Gen6Wc6,
    Gen7Wc7,
    Gen3WonderCard,
    Gen3WonderNews,
    Gen3MysteryEvent,
}

public sealed record SaveCardSlotInfo(
    SaveCardSlotKind Kind,
    int SlotIndex,
    string SlotLabel,
    bool IsEmpty,
    bool IsChecksumValid,
    int CardId,
    string Title,
    string Subtitle,
    string DetailSummary,
    bool IsEntity,
    bool IsItem,
    bool GiftUsed,
    ushort Species,
    byte Level,
    string SpritePath,
    DataMysteryGift? Gift);

public sealed record ImportedGiftFile(
    string FileName,
    string Extension,
    int Generation,
    bool IsSupportedGen1To5,
    DataMysteryGift? Gift,
    WonderCard3? Gen3Card,
    bool IsGen3Japanese,
    string Title,
    string Summary,
    bool IsCompatibleWithOpenSave,
    string? CompatibilityWarning,
    string? ErrorMessage);
