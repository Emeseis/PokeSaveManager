namespace PokeSaveManager.Core.Feebas;

public enum FeebasSupportMode
{
    Unsupported = 0,
    Gen3Rse = 1,
    Gen4DpPt = 2,
}

public sealed record FeebasCapabilities(
    FeebasSupportMode Mode,
    bool IsSupported,
    bool CanEditSeed,
    string ShortBadge,
    string Summary,
    string? UnavailableReason = null);

public sealed record FeebasTileInfo(
    int SpotNumber,
    int TileIndex,
    int QuadrantOrSection,
    int IndexInSection,
    string LocationLabel,
    bool IsReachable,
    bool IsDuplicate,
    string? Note = null);

public sealed record FeebasLocatorResult(
    FeebasCapabilities Capabilities,
    string AreaName,
    int TotalWaterTiles,
    int ActiveSpotCount,
    uint Seed,
    int SeedBitWidth,
    IReadOnlyList<FeebasTileInfo> Tiles,
    string? ExtraMetaLine = null)
{
    public int UniqueTileCount => Tiles.Count(tile => !tile.IsDuplicate);
    public int FishableTileCount => Tiles.Count(tile => tile.IsReachable && !tile.IsDuplicate);

    public string FormattedSeedHex => SeedBitWidth == 16
        ? $"0x{Seed:X4}"
        : $"0x{Seed:X8}";
}
