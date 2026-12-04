using System.Buffers.Binary;
using PKHeX.Core;

namespace PokeSaveManager.Core.Feebas;

public sealed class FeebasService
{
    public const int Gen3RsDewfordTrendOffset = 0x2DD4;
    public const int Gen3EmeraldDewfordTrendOffset = 0x2E68;
    public const int Gen3TotalWaterTiles = 447;
    public const int Gen4TotalWaterTiles = 528;
    public const int Gen4QuadrantSize = 132;

    public FeebasCapabilities GetCapabilities(SaveFile? save) => save switch
    {
        null => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "Needs Save",
            Summary: "Open a save in Saves tab first",
            UnavailableReason: "Open a save in the Saves tab to locate Feebas tiles."),

        SAV3RS or SAV3E => new FeebasCapabilities(
            FeebasSupportMode.Gen3Rse,
            IsSupported: true,
            CanEditSeed: true,
            ShortBadge: "Gen 3 RSE",
            Summary: "Route 119 • 6 tiles (Dewford Trend seed)"),

        SAV4Sinnoh => new FeebasCapabilities(
            FeebasSupportMode.Gen4DpPt,
            IsSupported: true,
            CanEditSeed: true,
            ShortBadge: "Gen 4 DPPt",
            Summary: "Mt. Coronet B1F • 4 tiles (Group Seed)"),

        SAV1 => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not available in Gen 1",
            UnavailableReason: "Feebas does not exist in Generation 1."),

        SAV2 => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not available in Gen 2",
            UnavailableReason: "Feebas does not exist in Generation 2."),

        SAV3FRLG => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not available in FRLG",
            UnavailableReason: "Feebas fishing tiles only exist in Ruby, Sapphire, and Emerald (Route 119)."),

        SAV4HGSS => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not available in HGSS",
            UnavailableReason: "HeartGold and SoulSilver do not use random Feebas fishing tiles."),

        SAV5 => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not available in Gen 5",
            UnavailableReason: "Generation 5 does not use random Feebas fishing tiles."),

        _ => new FeebasCapabilities(
            FeebasSupportMode.Unsupported,
            IsSupported: false,
            CanEditSeed: false,
            ShortBadge: "RSE/DPPt",
            Summary: "Not supported for this save",
            UnavailableReason: "This save file does not have a supported Feebas tile seed."),
    };

    public FeebasLocatorResult Read(SaveFile save)
    {
        ArgumentNullException.ThrowIfNull(save);
        var caps = GetCapabilities(save);

        if (TryGetGen3TrendOffset(save, out var sav3, out var trendOffset))
        {
            var span = sav3.LargeBlock.Data.Slice(trendOffset, 8);
            var flags = BinaryPrimitives.ReadUInt16LittleEndian(span[..2]);
            var trendiness = flags & 0x7F;
            var maxTrend = (flags >> 7) & 0x7F;
            var seed16 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(2, 2));
            var word1 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(4, 2));
            var word2 = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(6, 2));

            var tiles = CalculateGen3Tiles(seed16);
            var meta = $"Dewford Trend #1 • Trendiness {trendiness}/{maxTrend} • Words 0x{word1:X4}/0x{word2:X4}";

            return new FeebasLocatorResult(
                Capabilities: caps,
                AreaName: "Route 119",
                TotalWaterTiles: Gen3TotalWaterTiles,
                ActiveSpotCount: tiles.Count,
                Seed: seed16,
                SeedBitWidth: 16,
                Tiles: tiles,
                ExtraMetaLine: meta);
        }

        if (save is SAV4Sinnoh sav4)
        {
            var seed = sav4.GroupActive.Seed;
            var tiles = CalculateGen4Tiles(seed);
            var lotto = CalculateGen4LotteryNumber(seed);
            var groupName = sav4.GroupActive.GroupName?.Trim();
            var leaderName = sav4.GroupActive.LeaderName?.Trim();

            var meta = !string.IsNullOrWhiteSpace(groupName)
                ? $"Group \"{groupName}\" ({leaderName}) • Est. Jubilife Lotto: {lotto:D5}"
                : $"Active Group Seed • Est. Jubilife Lotto: {lotto:D5}";

            return new FeebasLocatorResult(
                Capabilities: caps,
                AreaName: "Mt. Coronet B1F",
                TotalWaterTiles: Gen4TotalWaterTiles,
                ActiveSpotCount: tiles.Count,
                Seed: seed,
                SeedBitWidth: 32,
                Tiles: tiles,
                ExtraMetaLine: meta);
        }

        return new FeebasLocatorResult(
            Capabilities: caps,
            AreaName: string.Empty,
            TotalWaterTiles: 0,
            ActiveSpotCount: 0,
            Seed: 0,
            SeedBitWidth: 0,
            Tiles: []);
    }

    public void SetSeed(SaveFile save, uint seed)
    {
        ArgumentNullException.ThrowIfNull(save);

        if (TryGetGen3TrendOffset(save, out var sav3, out var trendOffset))
        {
            var seed16 = (ushort)(seed & 0xFFFF);
            BinaryPrimitives.WriteUInt16LittleEndian(sav3.LargeBlock.Data.Slice(trendOffset + 2, 2), seed16);
            return;
        }

        if (save is SAV4Sinnoh sav4)
        {
            sav4.GroupActive.Seed = seed;
            return;
        }

        throw new InvalidOperationException("Feebas seed editing is only supported on Ruby, Sapphire, Emerald, Diamond, Pearl, and Platinum saves.");
    }

    public FeebasLocatorResult RandomizeSeed(SaveFile save, Random? rng = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        rng ??= Random.Shared;

        if (save is SAV3RS or SAV3E)
        {
            SetSeed(save, (uint)rng.Next(0, ushort.MaxValue + 1));
            return Read(save);
        }

        if (save is SAV4Sinnoh)
        {
            var bytes = new byte[4];
            rng.NextBytes(bytes);
            var nextSeed = BinaryPrimitives.ReadUInt32LittleEndian(bytes);
            SetSeed(save, nextSeed);
            return Read(save);
        }

        throw new InvalidOperationException("Feebas seed randomization is only supported on RSE and DPPt saves.");
    }

    public static IReadOnlyList<FeebasTileInfo> CalculateGen3Tiles(ushort seed)
    {
        uint rng = seed;
        var seen = new HashSet<int>();
        var tiles = new List<FeebasTileInfo>(6);

        while (tiles.Count < 6)
        {
            rng = unchecked(rng * 0x41C64E6Du + 0x3039u);
            var tile = (int)((rng >> 16) % (uint)Gen3TotalWaterTiles);
            if (tile == 0)
            {
                tile = Gen3TotalWaterTiles;
            }

            if (tile < 4)
            {
                continue;
            }

            var reachable = tile is not (132 or 133 or 134);
            var duplicate = !seen.Add(tile);
            var (sectionIdx, sectionStart, sectionName) = GetGen3Section(tile);
            var note = !reachable
                ? "Unreachable (under bridge)"
                : duplicate
                    ? "Duplicate roll"
                    : null;

            tiles.Add(new FeebasTileInfo(
                SpotNumber: tiles.Count + 1,
                TileIndex: tile,
                QuadrantOrSection: sectionIdx,
                IndexInSection: tile - sectionStart + 1,
                LocationLabel: sectionName,
                IsReachable: reachable,
                IsDuplicate: duplicate,
                Note: note));
        }

        return tiles;
    }

    public static IReadOnlyList<FeebasTileInfo> CalculateGen4Tiles(uint groupSeed)
    {
        var signed = unchecked((int)groupSeed);
        var absSeed = signed == int.MinValue
            ? 0x80000000u
            : (uint)(signed < 0 ? -signed : signed);

        ReadOnlySpan<byte> bytes =
        [
            (byte)((absSeed >> 24) & 0xFF),
            (byte)((absSeed >> 16) & 0xFF),
            (byte)((absSeed >> 8) & 0xFF),
            (byte)(absSeed & 0xFF),
        ];

        var tiles = new List<FeebasTileInfo>(4);
        for (var q = 0; q < 4; q++)
        {
            var localOffset = bytes[q] % Gen4QuadrantSize;
            var tileOneBased = (q * Gen4QuadrantSize) + localOffset + 1;
            var qStart = (q * Gen4QuadrantSize) + 1;
            var qEnd = (q + 1) * Gen4QuadrantSize;

            tiles.Add(new FeebasTileInfo(
                SpotNumber: q + 1,
                TileIndex: tileOneBased,
                QuadrantOrSection: q + 1,
                IndexInSection: localOffset + 1,
                LocationLabel: $"Quadrant {q + 1} (Tiles {qStart}–{qEnd})",
                IsReachable: true,
                IsDuplicate: false));
        }

        return tiles;
    }

    public static ushort CalculateGen4LotteryNumber(uint groupSeed) =>
        (ushort)(unchecked(groupSeed * 0x41C64E6Du + 0x3039u) & 0xFFFF);

    private static bool TryGetGen3TrendOffset(SaveFile save, out SAV3 sav3, out int offset)
    {
        if (save is SAV3RS rs)
        {
            sav3 = rs;
            offset = Gen3RsDewfordTrendOffset;
            return true;
        }

        if (save is SAV3E em)
        {
            sav3 = em;
            offset = Gen3EmeraldDewfordTrendOffset;
            return true;
        }

        sav3 = null!;
        offset = 0;
        return false;
    }

    private static (int Index, int Start, string Name) GetGen3Section(int tile) => tile switch
    {
        <= 131 => (1, 4, "North River (Upper)"),
        <= 134 => (2, 132, "Under Wooden Bridge"),
        <= 299 => (3, 135, "Mid River (Weather Inst.)"),
        _ => (4, 300, "South River (Lower)"),
    };
}
