using PKHeX.Core;
using PokeSaveManager.Core.Feebas;
using Xunit;

namespace PokeSaveManager.Core.Tests;

public sealed class FeebasServiceTests
{
    private readonly FeebasService _service = new();

    private static SaveFile LoadFixture(string fileName)
    {
        var bytes = TestFixtures.ReadFixtureBytes(fileName);
        return SaveUtil.GetSaveFile(bytes)
            ?? throw new InvalidOperationException($"Could not load fixture '{fileName}'.");
    }

    [Fact]
    public void GetCapabilities_Null_IsUnsupported()
    {
        var caps = _service.GetCapabilities(null);
        Assert.False(caps.IsSupported);
        Assert.False(caps.CanEditSeed);
    }

    [Theory]
    [InlineData("POKEMON RUBY_AXVE-0.sav", FeebasSupportMode.Gen3Rse)]
    [InlineData("POKEMON SAPP_AXPE-0.sav", FeebasSupportMode.Gen3Rse)]
    [InlineData("POKEMON EMER_BPEE-0.sav", FeebasSupportMode.Gen3Rse)]
    [InlineData("Manaphy Pearl.sav", FeebasSupportMode.Gen4DpPt)]
    [InlineData("Pokemon Platinum.sav", FeebasSupportMode.Gen4DpPt)]
    public void GetCapabilities_SupportedSaves_ReturnsExpectedMode(string fileName, FeebasSupportMode expected)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);

        Assert.True(caps.IsSupported);
        Assert.True(caps.CanEditSeed);
        Assert.Equal(expected, caps.Mode);
        Assert.Null(caps.UnavailableReason);
    }

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("POKEMON YELLOW-0.sav")]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    [InlineData("POKEMON FIRE_BPRE-0.sav")]
    [InlineData("POKEMON LEAF_BPGE-0.sav")]
    [InlineData("Pokemon Heart Gold  (JP)old.sav")]
    [InlineData("Black - Full Completion.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void GetCapabilities_UnsupportedSaves_ReturnsUnsupportedWithReason(string fileName)
    {
        var sav = LoadFixture(fileName);
        var caps = _service.GetCapabilities(sav);

        Assert.False(caps.IsSupported);
        Assert.Equal(FeebasSupportMode.Unsupported, caps.Mode);
        Assert.False(string.IsNullOrWhiteSpace(caps.UnavailableReason));
    }

    [Theory]
    [InlineData((ushort)0x0000)]
    [InlineData((ushort)0x7F71)]
    [InlineData((ushort)0x2FE9)]
    [InlineData((ushort)0xFFFF)]
    public void CalculateGen3Tiles_AlwaysProducesSixValidTiles(ushort seed)
    {
        var tiles = FeebasService.CalculateGen3Tiles(seed);

        Assert.Equal(6, tiles.Count);
        foreach (var tile in tiles)
        {
            Assert.InRange(tile.TileIndex, 4, FeebasService.Gen3TotalWaterTiles);
            var expectedReachable = tile.TileIndex is not (132 or 133 or 134);
            Assert.Equal(expectedReachable, tile.IsReachable);
        }
    }

    [Theory]
    [InlineData(0x00000000u)]
    [InlineData(0x80000000u)]
    [InlineData(0xFFFFFFFFu)]
    [InlineData(0x1BA25279u)]
    [InlineData(0x28081DC7u)]
    public void CalculateGen4Tiles_AlwaysProducesFourQuadrantTiles(uint seed)
    {
        var tiles = FeebasService.CalculateGen4Tiles(seed);
        if (seed == uint.MaxValue)
            Assert.Equal(new[] { 124, 256, 388, 520 }, tiles.Select(tile => tile.TileIndex));

        Assert.Equal(4, tiles.Count);
        for (var q = 0; q < 4; q++)
        {
            var min = (q * FeebasService.Gen4QuadrantSize) + 1;
            var max = (q + 1) * FeebasService.Gen4QuadrantSize;
            Assert.InRange(tiles[q].TileIndex, min, max);
            Assert.Equal(q + 1, tiles[q].QuadrantOrSection);
            Assert.True(tiles[q].IsReachable);
        }
    }

    [Theory]
    [InlineData("POKEMON RUBY_AXVE-0.sav")]
    [InlineData("POKEMON SAPP_AXPE-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    public void Gen3_ReadSetSeedAndRoundTrip_PreservesChecksums(string fileName)
    {
        var sav = LoadFixture(fileName);
        var before = _service.Read(sav);
        Assert.Equal(6, before.Tiles.Count);
        Assert.Equal(16, before.SeedBitWidth);

        _service.SetSeed(sav, 0xBEEFu);
        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var after = _service.Read(reloaded);
        Assert.Equal(0xBEEFu, after.Seed);
        Assert.Equal(FeebasService.CalculateGen3Tiles(0xBEEF), after.Tiles);
    }

    [Theory]
    [InlineData("Manaphy Pearl.sav")]
    [InlineData("Pokemon Platinum.sav")]
    public void Gen4_ReadSetSeedRandomizeAndRoundTrip_PreservesChecksums(string fileName)
    {
        var sav = LoadFixture(fileName);
        var before = _service.Read(sav);
        Assert.Equal(4, before.Tiles.Count);
        Assert.Equal(32, before.SeedBitWidth);

        _service.SetSeed(sav, 0x12345678u);
        var written = sav.Write().ToArray();
        var reloaded = SaveUtil.GetSaveFile(written)!;
        Assert.True(reloaded.ChecksumsValid);

        var after = _service.Read(reloaded);
        Assert.Equal(0x12345678u, after.Seed);
        Assert.Equal(FeebasService.CalculateGen4Tiles(0x12345678u), after.Tiles);

        var randomized = _service.RandomizeSeed(reloaded, new Random(42));
        Assert.Equal(4, randomized.Tiles.Count);
    }
}
