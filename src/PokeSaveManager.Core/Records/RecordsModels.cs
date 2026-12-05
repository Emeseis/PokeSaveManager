using PKHeX.Core;

namespace PokeSaveManager.Core.Records;

public enum RecordsSupportMode
{
    Unsupported = 0,
    Gen3 = 1,
    Gen4 = 2,
    Gen5 = 3,
}

public enum RecordStorageKind
{
    Gen3UInt32 = 0,
    Record32 = 1,
    Record16 = 2,
}

public enum RecordFilterMode
{
    KeyOnly = 0,
    NonZero = 1,
    All = 2,
    Only32Bit = 3,
    Only16Bit = 4,
}

public sealed record RecordsCapabilities(
    RecordsSupportMode Mode,
    bool IsSupported,
    int TotalCount,
    int Record32Count,
    int Record16Count,
    string ShortBadge,
    string Summary,
    string? UnavailableReason = null);

public sealed record SaveRecordEntry(
    int Id,
    int RawIndex,
    RecordStorageKind Kind,
    string Name,
    uint Value,
    uint MaxValue,
    bool IsKeyRecord,
    string Category)
{
    internal SaveFile? Origin { get; init; }
}
