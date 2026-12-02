using PKHeX.Core;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public class SaveFileLoaderTests
{
    [Theory]
    [InlineData("POKEMON RED-0.sav", 1, GameVersion.RD, true)]
    [InlineData("POKEMON BLUE-0.sav", 1, GameVersion.GN, true)]
    [InlineData("POKEMON YELLOW-0.sav", 1, GameVersion.YW, true)]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav", 2, GameVersion.C, true)]
    [InlineData("Pokemon - Silver Version (UE) [C][!].sav", 2, GameVersion.SI, true)]
    [InlineData("POKEMON EMER_BPEE-0.sav", 3, GameVersion.E, false)]
    [InlineData("POKEMON FIRE_BPRE-0.sav", 3, GameVersion.FR, true)]
    [InlineData("POKEMON LEAF_BPGE-0.sav", 3, GameVersion.LG, false)]
    [InlineData("POKEMON RUBY_AXVE-0.sav", 3, GameVersion.R, true)]
    [InlineData("POKEMON SAPP_AXPE-0.sav", 3, GameVersion.S, true)]
    [InlineData("Pokemon Platinum.sav", 4, GameVersion.Pt, true)]
    [InlineData("Pokemon Heart Gold  (JP)old.sav", 4, GameVersion.HG, true)]
    [InlineData("Manaphy Pearl.sav", 4, GameVersion.DP, true)]
    [InlineData("Black - Full Completion.sav", 5, GameVersion.B, true)]
    [InlineData("Test-Save-White-2.sav", 5, GameVersion.W2, true)]
    public void LoadFromFile_RealGen1To5Fixtures_LoadsWithExpectedMetadata(
        string fixtureName,
        byte expectedGeneration,
        GameVersion expectedVersion,
        bool expectedInitialChecksumsValid)
    {
        var path = TestFixtures.GetFixturePath(fixtureName);

        var result = SaveFileLoader.LoadFromFile(path);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.NotNull(result.SaveFile);
        Assert.Equal(expectedGeneration, result.SaveFile!.Generation);
        Assert.Equal(expectedVersion, result.SaveFile.Version);
        Assert.Equal(expectedInitialChecksumsValid, result.SaveFile.ChecksumsValid);
        Assert.True(result.SaveFile.State.Exportable);
    }

    [Theory]
    [InlineData("Pokemon - FireRed Version (USA, Europe) (Rev 1).srm", GameVersion.FR)]
    [InlineData("Pokemon - LeafGreen Version (USA, Europe) (Rev 1).srm", GameVersion.LG)]
    [InlineData("POKEMON FIRE_BPRE-0.sav", GameVersion.FR)]
    [InlineData("POKEMON LEAF_BPGE-0.sav", GameVersion.LG)]
    public void Load_FireRedAndLeafGreenNames_InfersExactVersion(
        string emulatedFileName,
        GameVersion expectedVersion)
    {
        var rawBytes = TestFixtures.ReadFixtureBytes("POKEMON FIRE_BPRE-0.sav");

        var result = SaveFileLoader.Load(rawBytes, emulatedFileName);

        Assert.True(result.Success, result.ErrorMessage);
        Assert.NotNull(result.SaveFile);
        Assert.IsType<SAV3FRLG>(result.SaveFile);
        Assert.Equal(expectedVersion, result.SaveFile!.Version);
    }

    [Theory]
    [InlineData("Pokemon Platinum.sav", 4, GameVersion.Pt)]
    [InlineData("Test-Save-White-2.sav", 5, GameVersion.W2)]
    public void Load_DsvWithDesmumeFooter_LoadsAndPreservesFooterOnWrite(
        string fixtureName,
        byte expectedGeneration,
        GameVersion expectedVersion)
    {
        var rawBytes = TestFixtures.ReadFixtureBytes(fixtureName);
        var dsvBytes = TestFixtures.CreateDesmumeDsvBytes(rawBytes);

        var result = SaveFileLoader.Load(dsvBytes, Path.ChangeExtension(fixtureName, ".dsv"));

        Assert.True(result.Success, result.ErrorMessage);
        Assert.NotNull(result.SaveFile);
        Assert.Equal(expectedGeneration, result.SaveFile!.Generation);
        Assert.Equal(expectedVersion, result.SaveFile.Version);
        Assert.True(result.SaveFile.Metadata.HasFooter);

        var written = result.SaveFile.Write().ToArray();
        Assert.Equal(dsvBytes.Length, written.Length);
        Assert.True(
            dsvBytes.AsSpan(rawBytes.Length).SequenceEqual(written.AsSpan(rawBytes.Length)),
            "O footer .dsv deve ser preservado byte a byte ao chamar SaveFile.Write().");
    }

    [Theory]
    [InlineData("x.sav", 6)]
    [InlineData("moon.sav", 7)]
    [InlineData("Test-Save-Scarlet.sav", 9)]
    public void LoadFromFile_Gen6PlusSaves_ReturnsUnsupportedGeneration(
        string fixtureName,
        byte expectedGeneration)
    {
        var path = TestFixtures.GetFixturePath(fixtureName);

        var result = SaveFileLoader.LoadFromFile(path);

        Assert.False(result.Success);
        Assert.Null(result.SaveFile);
        Assert.Equal(SaveLoadFailureReason.UnsupportedGeneration, result.FailureReason);
        Assert.Equal(expectedGeneration, result.DetectedGeneration);
    }

    [Fact]
    public void Load_EmptyOrGarbageData_FailsCleanly()
    {
        var emptyResult = SaveFileLoader.Load([], "empty.sav");
        Assert.False(emptyResult.Success);
        Assert.Equal(SaveLoadFailureReason.EmptyData, emptyResult.FailureReason);

        var garbage = new byte[131072];
        Random.Shared.NextBytes(garbage);
        var garbageResult = SaveFileLoader.Load(garbage, "Legend of Zelda - Minish Cap.srm");
        Assert.False(garbageResult.Success);
        Assert.Equal(SaveLoadFailureReason.UnrecognizedFormat, garbageResult.FailureReason);
    }
}
