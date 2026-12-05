using PKHeX.Core;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public sealed class PkhexLegalityContextTests
{
    [Fact]
    public async Task ConcurrentSaveScopes_UseTheirOwnEraRules()
    {
        var red = SaveSession.OpenFromBytes(TestFixtures.ReadFixtureBytes("POKEMON RED-0.sav"), "red.sav");
        var emerald = SaveSession.OpenFromBytes(
            TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav"), "emerald.sav");

        var outcomes = await Task.WhenAll(
            Task.Run(() => ReadRule(red.SaveFile)),
            Task.Run(() => ReadRule(emerald.SaveFile)));

        Assert.All(outcomes[0], value => Assert.True(value));
        Assert.All(outcomes[1], value => Assert.False(value));
    }

    private static bool[] ReadRule(SaveFile save)
    {
        var result = new bool[30];
        for (var i = 0; i < result.Length; i++)
        {
            using var scope = new PkhexLegalityContext(save);
            Thread.Yield();
            result[i] = ParseSettings.AllowGBEraEvents;
        }
        return result;
    }
}
