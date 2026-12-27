using PKHeX.Core;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public class SaveDiscoveryServiceTests : IDisposable
{
    private readonly string _tempRoot;

    public SaveDiscoveryServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PokeSaveManager_DiscoveryTests_{Guid.NewGuid():N}");
        Directory.CreateDirectory(_tempRoot);
    }

    [Theory]
    [InlineData("drastic-nano")]
    [InlineData("Drastic")]
    public void Discover_DefaultNdsRootsFindPlatinum(string emulator)
    {
        var path = $"/storage/emulated/0/{emulator}/saves";
        var root = Assert.Single(SaveDiscoveryService.DefaultRgdsSearchRoots, r => r.DirectoryPath == path);
        Assert.Equal(SavePlatform.Nds, root.DefaultPlatform);
        Assert.False(root.Recursive);
        var directory = Directory.CreateDirectory(Path.Combine(_tempRoot, emulator, "saves")).FullName;
        File.Copy(TestFixtures.GetFixturePath("Pokemon Platinum.sav"), Path.Combine(directory, "Pokemon Platinum.sav"));
        var service = new SaveDiscoveryService([root with { DirectoryPath = directory }]);
        Assert.Single(service.Discover());
    }

    [Fact]
    public void Discover_PlatinumRewrittenAtSamePath_RefreshesTimeAndReopensCurrentParty()
    {
        var directory = Directory.CreateDirectory(Path.Combine(_tempRoot, "drastic-nano", "saves")).FullName;
        var path = Path.Combine(directory, "Platinum.sav");
        File.Copy(TestFixtures.GetFixturePath("Pokemon Platinum.sav"), path);
        var service = new SaveDiscoveryService([new(directory, SavePlatform.Nds)]);
        var first = Assert.Single(service.Discover());
        var original = SaveSession.OpenFromFile(first.FilePath);

        var updated = SaveSession.OpenFromFile(path).SaveFile;
        var lead = updated.GetPartySlotAtIndex(0);
        Assert.NotEqual(0, lead.Species);
        lead.Nickname = "Refresh";
        lead.IsNicknamed = true;
        updated.SetPartySlotAtIndex(lead, 0);
        updated.PlayedHours++;
        var bytes = updated.Write().ToArray();
        Assert.Equal(first.FileSizeBytes, bytes.Length);
        File.WriteAllBytes(path, bytes);
        File.SetLastWriteTimeUtc(path, first.LastModifiedUtc!.Value.UtcDateTime.AddMinutes(5));

        var refreshed = Assert.Single(service.Discover());
        Assert.True(refreshed.LastModifiedUtc > first.LastModifiedUtc);
        Assert.NotEqual(first.PlayTimeDisplay, refreshed.PlayTimeDisplay);
        var reopened = SaveSession.OpenFromFile(first.FilePath);
        Assert.NotEqual(original.GetSourceHash(), reopened.GetSourceHash());
        Assert.Equal("Refresh", reopened.SaveFile.GetPartySlotAtIndex(0).Nickname);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempRoot))
            {
                Directory.Delete(_tempRoot, recursive: true);
            }
        }
        catch
        {
            // Ignore temp cleanup errors on Windows.
        }
    }

    [Fact]
    public void Discover_RecursiveTraversalNeverEntersDrasticBackup()
    {
        var saves = Directory.CreateDirectory(Path.Combine(_tempRoot, "DrAsTiC", "saves")).FullName;
        var backup = Directory.CreateDirectory(Path.Combine(_tempRoot, "DrAsTiC", "BaCkUp")).FullName;
        var nested = Directory.CreateDirectory(Path.Combine(backup, "nested")).FullName;
        File.WriteAllBytes(Path.Combine(saves, "active.sav"), [1]);
        File.WriteAllBytes(Path.Combine(nested, "snapshot.sav"), [2]);

        var visited = new List<string>();
        var root = new SaveSearchRoot(_tempRoot, SavePlatform.Unknown, Recursive: true);
        var expected = Path.Combine(saves, "active.sav");
        Assert.Equal(expected, Assert.Single(SaveDiscoveryService.EnumerateCandidateFiles(root, default, visited.Add)));
        Assert.Contains(saves, visited);
        Assert.DoesNotContain(backup, visited);
        Assert.DoesNotContain(nested, visited);
    }

    [Fact]
    public void Discover_RgdsLikeDirectoryLayout_FiltersInvalidSavesExcludesDrasticBackupAndSortsNewestFirst()
    {
        var gbaDir = Directory.CreateDirectory(Path.Combine(_tempRoot, "ROMs", "gba")).FullName;
        var drasticSavesDir = Directory.CreateDirectory(Path.Combine(_tempRoot, "Drastic", "saves")).FullName;
        var drasticBackupDir = Directory.CreateDirectory(Path.Combine(_tempRoot, "Drastic", "backup")).FullName;
        var retroArchGpspDir = Directory.CreateDirectory(Path.Combine(_tempRoot, "RetroArch", "saves", "gpSP")).FullName;

        // Valid GBA saves (.srm)
        var emeraldPath = Path.Combine(gbaDir, "Pokemon - Emerald Version (USA, Europe).srm");
        File.Copy(TestFixtures.GetFixturePath("POKEMON EMER_BPEE-0.sav"), emeraldPath);
        File.SetLastWriteTimeUtc(emeraldPath, new DateTime(2026, 11, 28, 21, 7, 0, DateTimeKind.Utc));

        var leafGreenPath = Path.Combine(gbaDir, "Pokemon - LeafGreen Version (USA, Europe) (Rev 1).srm");
        File.Copy(TestFixtures.GetFixturePath("POKEMON LEAF_BPGE-0.sav"), leafGreenPath);
        File.SetLastWriteTimeUtc(leafGreenPath, new DateTime(2026, 11, 28, 20, 26, 0, DateTimeKind.Utc));

        // Non-Pokemon save & save state in ROMs/gba (must be filtered out)
        var zeldaBytes = new byte[131072];
        Random.Shared.NextBytes(zeldaBytes);
        File.WriteAllBytes(Path.Combine(gbaDir, "Legend of Zelda, The - The Minish Cap (USA).srm"), zeldaBytes);
        File.WriteAllBytes(Path.Combine(gbaDir, "Pokemon - Emerald Version (USA, Europe).state.auto"), [1, 2, 3, 4]);

        // Valid NDS save in Drastic/saves
        var platinumPath = Path.Combine(drasticSavesDir, "Pokemon - Platinum Version (USA) (Rev 1).sav");
        File.Copy(TestFixtures.GetFixturePath("Pokemon Platinum.sav"), platinumPath);
        File.SetLastWriteTimeUtc(platinumPath, new DateTime(2026, 11, 28, 22, 4, 0, DateTimeKind.Utc));

        // Zero-byte and non-Pokemon files in Drastic/saves (must be filtered out)
        File.WriteAllBytes(Path.Combine(drasticSavesDir, "Pokemon - HeartGold Version (USA).sav"), []);
        File.WriteAllBytes(Path.Combine(drasticSavesDir, "Puzzle Quest - Challenge of the Warlords (USA).sav"), new byte[512]);

        // Valid save inside Drastic/backup (must NEVER be returned even if passed as a root)
        File.Copy(
            TestFixtures.GetFixturePath("Pokemon Platinum.sav"),
            Path.Combine(drasticBackupDir, "Pokemon - Platinum Version (USA) (Rev 1).sav"));

        // Gen 6 save in RetroArch/saves/gpSP (must be filtered out as out-of-scope)
        File.Copy(TestFixtures.GetFixturePath("x.sav"), Path.Combine(retroArchGpspDir, "x.sav"));

        var service = new SaveDiscoveryService([
            new SaveSearchRoot(gbaDir, SavePlatform.Gba),
            new SaveSearchRoot(drasticSavesDir, SavePlatform.Nds),
            new SaveSearchRoot(drasticBackupDir, SavePlatform.Nds),
            new SaveSearchRoot(Path.Combine(_tempRoot, "RetroArch", "saves"), SavePlatform.Unknown, Recursive: true),
        ]);

        var results = service.Discover();

        Assert.Equal(3, results.Count);

        // Sorted newest first: Platinum (22:04) -> Emerald (21:07) -> LeafGreen (20:26)
        Assert.Equal("Pokemon - Platinum Version (USA) (Rev 1).sav", results[0].FileName);
        Assert.Equal(SavePlatform.Nds, results[0].Platform);
        Assert.Equal((byte)4, results[0].Generation);
        Assert.Equal(GameVersion.Pt, results[0].Version);
        Assert.Equal("Pokémon Platinum", results[0].GameDisplayName);

        Assert.Equal("Pokemon - Emerald Version (USA, Europe).srm", results[1].FileName);
        Assert.Equal(SavePlatform.Gba, results[1].Platform);
        Assert.Equal((byte)3, results[1].Generation);
        Assert.Equal(GameVersion.E, results[1].Version);

        Assert.Equal("Pokemon - LeafGreen Version (USA, Europe) (Rev 1).srm", results[2].FileName);
        Assert.Equal(SavePlatform.Gba, results[2].Platform);
        Assert.Equal((byte)3, results[2].Generation);
        Assert.Equal(GameVersion.LG, results[2].Version);
    }
}
