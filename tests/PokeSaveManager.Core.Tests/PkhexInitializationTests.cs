using PokeSaveManager.Core.Runtime;

namespace PokeSaveManager.Core.Tests;

public class PkhexInitializationTests
{
    [Fact]
    public void InitializeAndProbe_LoadsPkhexCoreMetadataAndValidatesChecksum()
    {
        var snapshot = PkhexRuntimeInfo.InitializeAndProbe();

        Assert.False(string.IsNullOrWhiteSpace(snapshot.PkhexVersion));
        Assert.StartsWith("26.10.18", snapshot.PkhexVersion, StringComparison.Ordinal);
        Assert.True(snapshot.TotalSpeciesCount >= 1025);
        Assert.Equal(649, snapshot.SupportedGen1To5SpeciesCount);
        Assert.True(snapshot.MoveCount > 500);
        Assert.True(snapshot.ItemCount > 500);
        Assert.True(snapshot.NatureCount >= 25);
        Assert.Contains("Bulbasaur", snapshot.SampleSpeciesSummary, StringComparison.Ordinal);
        Assert.Contains("Rayquaza", snapshot.SampleSpeciesSummary, StringComparison.Ordinal);
        Assert.Contains("Arceus", snapshot.SampleSpeciesSummary, StringComparison.Ordinal);
        Assert.Contains("Genesect", snapshot.SampleSpeciesSummary, StringComparison.Ordinal);
        Assert.True(snapshot.SamplePkmChecksumValid);
    }
}
