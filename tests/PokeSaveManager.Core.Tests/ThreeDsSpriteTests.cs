using PKHeX.Core;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Tests;

public sealed class ThreeDsSpriteTests
{
    [Fact]
    public void Every3dsSpeciesAndFormResolvesToBundledArtwork()
    {
        var root = Path.GetFullPath(Path.Combine(TestFixtures.GetTestFilesDirectory(),
            "../../..", "src", "PokeSaveManager.Android", "Assets", "sprites"));
        var bundled = Directory.EnumerateFiles(Path.Combine(root, "a"), "*.png")
            .Select(file => "a/" + Path.GetFileName(file)).ToHashSet(StringComparer.Ordinal);
        SaveFile[] games = [new SAV6XY(), new SAV6AO(), new SAV7SM(), new SAV7USUM()];
        foreach (var game in games)
        {
            for (ushort species = 1; species <= game.MaxSpeciesID; species++)
            {
                var count = Math.Max(1, (int)game.Personal[species].FormCount);
                for (byte form = 0; form < count; form++)
                for (byte gender = 0; gender <= 2; gender++)
                {
                    var path = SpritePaths.GetPokemonSprite(species, game.Context, false, form, gender);
                    Assert.NotEqual(SpritePaths.PokemonFallbackFile, path);
                    Assert.True(bundled.Contains(path), $"Missing {path} for {game.Context}.");
                }
            }
        }
    }

    [Theory]
    [InlineData(6, 1, "6-1")]
    [InlineData(6, 2, "6-2")]
    [InlineData(719, 1, "719-1")]
    [InlineData(26, 1, "26-1")]
    [InlineData(20, 2, "20-1")]
    [InlineData(105, 2, "105-1")]
    [InlineData(658, 2, "658-2")]
    [InlineData(666, 19, "666-19")]
    [InlineData(745, 2, "745-2")]
    [InlineData(778, 3, "778")]
    [InlineData(800, 3, "800-3")]
    public void ResolvesRegionalMegaAndAlternateForms(ushort species, byte form, string expected)
    {
        var pk = new PK7 { Species = species, Form = form };
        Assert.Equal($"a/a_{expected}.png", SpritePaths.GetPokemonSprite(pk));
    }

    [Fact]
    public void ContextAndGenderSelectDistinctSprites()
    {
        Assert.Equal("a/a_25-1c.png", SpritePaths.GetPokemonSprite(new PK6 { Species = 25, Form = 1 }));
        Assert.Equal("a/a_25-1.png", SpritePaths.GetPokemonSprite(new PK7 { Species = 25, Form = 1 }));
        Assert.Equal("a/a_668f.png", SpritePaths.GetPokemonSprite(new PK6 { Species = 668, Gender = 1 }));
        Assert.Equal("a/a_668.png", SpritePaths.GetPokemonSprite(new PK6 { Species = 668, Gender = 0 }));
    }
}
