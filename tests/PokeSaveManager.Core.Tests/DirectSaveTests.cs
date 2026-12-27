using PKHeX.Core;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trade;

namespace PokeSaveManager.Core.Tests;

// Only this class's unique directory uses the simulated direct reader. Other tests
// keep normal filesystem semantics even when the runner executes them in parallel.
public sealed class DirectSaveFixture : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("psm-direct-").FullName;
    public string Drastic => Path.Combine(Root, "drastic-nano", "saves");
    public Func<string, byte[]> Read { get; set; } = File.ReadAllBytes;

    public DirectSaveFixture() => SaveSource.ConfigureDirect(Root, path => Read(path));
    public void Dispose() => Directory.Delete(Root, recursive: true);
}

public sealed class DirectSaveTests : IClassFixture<DirectSaveFixture>, IDisposable
{
    private readonly DirectSaveFixture _fixture;
    private readonly string _path;
    private readonly SaveBackupService _backups;
    private readonly byte[] _cached;
    private readonly byte[] _current;

    public DirectSaveTests(DirectSaveFixture fixture)
    {
        _fixture = fixture;
        Directory.CreateDirectory(fixture.Drastic);
        _path = Path.Combine(fixture.Drastic, "Platinum.sav");
        _backups = new SaveBackupService(Path.Combine(fixture.Root, "backups"));
        _cached = File.ReadAllBytes(TestFixtures.GetFixturePath("Pokemon Platinum.sav"));
        File.WriteAllBytes(_path, _cached);
        var save = SaveSession.OpenFromBytes(_cached.ToArray(), "Platinum.sav").SaveFile;
        save.PlayedHours++;
        _current = save.Write().ToArray();
        _fixture.Read = path => path == _path && File.ReadAllBytes(path).AsSpan().SequenceEqual(_cached)
            ? _current.ToArray() : File.ReadAllBytes(path);
    }

    public void Dispose()
    {
        _fixture.Read = File.ReadAllBytes;
        foreach (var file in Directory.GetFiles(_fixture.Root)) File.Delete(file);
        foreach (var dir in Directory.GetDirectories(_fixture.Root)) Directory.Delete(dir, true);
    }

    [Fact]
    public void DiscoveryOpenAndBackupUseFreshBytesEvenWithStaleMetadata()
    {
        var service = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)]);
        var item = Assert.Single(service.Discover());
        var session = SaveSession.OpenFromFile(_path);
        Assert.Equal(SaveSession.OpenFromBytes(_current.ToArray(), item.FileName).SaveFile.PlayTimeString, item.PlayTimeDisplay);
        Assert.Equal(item.PlayTimeDisplay, session.SaveFile.PlayTimeString);
        Assert.Equal(SaveBackupService.HashBytes(_current), session.GetSourceHash());
        Assert.Equal(session.GetSourceHash(), SaveSource.Fingerprint(_path));
        Assert.Equal(_current, File.ReadAllBytes(_backups.CreateBackup(_path).BackupFilePath));

        session.SaveFile.PlayedHours++;
        var result = session.Save(_backups);
        Assert.Equal(_current, File.ReadAllBytes(result.BackupFilePath!));
        Assert.Equal(session.GetSourceHash(), SaveBackupService.HashBytes(File.ReadAllBytes(_path)));
    }

    [Fact]
    public void RestoreBacksUpTheDirectVersion()
    {
        var older = SaveSession.OpenFromBytes(_cached.ToArray(), "Platinum.sav").SaveFile;
        older.PlayedHours += 2;
        var bytes = older.Write().ToArray();
        var backup = _backups.CreateBackupFromBytes("Platinum.sav", bytes, originalPath: _path);
        var result = _backups.RestoreBackup(backup.BackupFilePath, _path);
        Assert.Equal(_current, File.ReadAllBytes(result.BackupFilePath!));
        Assert.Equal(bytes, File.ReadAllBytes(_path));
    }

    [Fact]
    public void DirectFailureOrUnstableReadNeverFallsBackToCache()
    {
        var session = SaveSession.OpenFromFile(_path);
        _fixture.Read = _ => throw new IOException("Direct read unavailable.");
        var failed = false;
        var service = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)]);
        Assert.Empty(service.Discover(directReadFailed: () => failed = true));
        Assert.True(failed);
        Assert.Throws<IOException>(() => SaveSession.OpenFromFile(_path));
        Assert.Throws<IOException>(() => _backups.CreateBackup(_path));
        Assert.Throws<IOException>(() => session.Save(_backups));
        var count = 0;
        _fixture.Read = _ => ++count % 2 == 0 ? _cached : _current;
        Assert.Throws<IOException>(() => session.Save(_backups));
        Assert.Throws<IOException>(() => SaveSource.Fingerprint(_path));
        Assert.Empty(_backups.ListBackups());
        Assert.Equal(_cached, File.ReadAllBytes(_path));
    }

    [Fact]
    public void ChangeAfterBackupStopsReplacement()
    {
        var session = SaveSession.OpenFromFile(_path);
        _fixture.Read = _ => _backups.ListBackups().Count == 0 ? _current.ToArray() : _cached.ToArray();
        Assert.Throws<IOException>(() => session.Save(_backups));
        Assert.Equal(_current, File.ReadAllBytes(Assert.Single(_backups.ListBackups()).BackupFilePath));
        Assert.Equal(_cached, File.ReadAllBytes(_path));
        Assert.Empty(Directory.GetFiles(_fixture.Drastic, "*.tmp"));
    }

    [Fact]
    public void TradeUsesDirectOriginalAndVerifiesItsHash()
    {
        var second = Path.Combine(_fixture.Drastic, "Second.sav");
        File.WriteAllBytes(second, _cached);
        var a = SaveSession.OpenFromFile(_path);
        var b = SaveSession.OpenFromFile(second);
        a.SaveFile.PlayedHours++;
        TradeSaveTransaction.Save(_fixture.Root, a, b, _backups);
        var backup = Assert.Single(_backups.ListBackups(), item => item.OriginalPath == _path);
        Assert.Equal(_current, File.ReadAllBytes(backup.BackupFilePath));
        Assert.Equal(a.GetSourceHash(), SaveSource.Fingerprint(_path));
    }

    [Fact]
    public void OnlyDirectChildrenWithSaveExtensionsUseTheReader()
    {
        Assert.True(SaveSource.UsesDirectRead(_path));
        Assert.True(SaveSource.UsesDirectRead(Path.ChangeExtension(_path, ".DSV")));
        Assert.False(SaveSource.UsesDirectRead(_path + ".tmp"));
        Assert.False(SaveSource.UsesDirectRead(_path + ".bak"));
        Assert.False(SaveSource.UsesDirectRead(Path.ChangeExtension(_path, ".dss")));
        Assert.False(SaveSource.UsesDirectRead(Path.Combine(_fixture.Drastic, "sub", "other.sav")));
        Assert.False(SaveSource.UsesDirectRead(Path.Combine(_fixture.Drastic, "..", "other.sav")));
    }

    [Theory]
    [InlineData("ROMs/gb", "POKEMON BLUE-0.sav", "blue.srm")]
    [InlineData("ROMs/gbc", "PM_CRYSTAL_BXTJ-0.sav", "crystal.srm")]
    [InlineData("ROMs/gba", "POKEMON EMER_BPEE-0.sav", "emerald.sav")]
    [InlineData("RetroArch/saves/gpSP", "POKEMON SAPP_AXPE-0.sav", "sapphire.srm")]
    public void RetroArchReadsCurrentDataAndBacksUpOriginal(string directory, string fixture, string name)
    {
        var folder = Directory.CreateDirectory(Path.Combine(_fixture.Root, directory)).FullName;
        var path = Path.Combine(folder, name);
        var bytes = File.ReadAllBytes(TestFixtures.GetFixturePath(fixture));
        var root = new SaveSearchRoot(folder, SavePlatform.Unknown);
        VerifyDirectRoundTrip(root, path, bytes);
    }

    [Theory]
    [InlineData(GameVersion.X, "azahar-nano", "00055D00")]
    [InlineData(GameVersion.OR, "azahar-nano", "0011C400")]
    [InlineData(GameVersion.MN, "azahar-nano", "00175E00")]
    [InlineData(GameVersion.UM, "relocated", "001B5100")]
    public void AzaharUsesVerifiedTitlePathsAndChecksums(GameVersion version, string folder, string title)
    {
        var dir = Path.Combine(_fixture.Root, folder, "sdmc", "Nintendo 3DS");
        var path = Path.Combine(dir, new string('0', 32), new string('a', 32), "title", "00040000",
            title, "data", "00000001", "main");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        SaveFile save = version switch
        {
            GameVersion.X => new SAV6XY(),
            GameVersion.OR => new SAV6AO(),
            GameVersion.MN => new SAV7SM(),
            _ => new SAV7USUM(),
        };
        save.Version = version;
        save.OT = "TEST";
        var bytes = save.Write().ToArray();
        "FEEB"u8.CopyTo(bytes.AsSpan(bytes.Length - 0x1F0));
        var root = new SaveSearchRoot(dir, SavePlatform.ThreeDs, Recursive: true);
        VerifyDirectRoundTrip(root, path, bytes);

        Assert.False(SaveSource.UsesDirectRead(path + ".bak"));
        Assert.False(SaveSource.UsesDirectRead(path.Replace("00040000", "00040002")));
        Assert.False(SaveSource.UsesDirectRead(Path.Combine(dir, "main")));
        _fixture.Read = _ => _cached.ToArray();
        Assert.Empty(new SaveDiscoveryService([root]).Discover());
        Assert.Throws<InvalidDataException>(() => SaveSession.OpenFromFile(path));
        var corrupt = bytes.ToArray();
        corrupt[0] ^= 1;
        _fixture.Read = _ => corrupt.ToArray();
        Assert.Empty(new SaveDiscoveryService([root]).Discover());
        Assert.Throws<InvalidOperationException>(() => SaveSession.OpenFromFile(path));
    }

    private void VerifyDirectRoundTrip(SaveSearchRoot root, string path, byte[] bytes)
    {
        Assert.True(SaveSource.UsesDirectRead(path));
        // Simulate stale metadata as well as stale bytes. Atomic replacement publishes a new file.
        File.WriteAllBytes(path, [0]);
        _fixture.Read = p => File.ReadAllBytes(p) is [0] ? bytes.ToArray() : File.ReadAllBytes(p);
        var item = Assert.Single(new SaveDiscoveryService([root]).Discover());
        Assert.Equal(bytes.Length, item.FileSizeBytes);
        var session = SaveSession.OpenFromFile(path);
        Assert.Equal(session.SaveFile.Version, item.Version);
        Assert.Equal(SaveBackupService.HashBytes(bytes), session.GetSourceHash());
        session.SaveFile.PlayedHours++;
        var write = session.Save(_backups);
        var edited = File.ReadAllBytes(path);
        Assert.NotEqual(bytes, edited);
        Assert.Equal(bytes, File.ReadAllBytes(write.BackupFilePath!));
        var backup = Assert.Single(_backups.ListBackups());
        Assert.Equal(path, backup.OriginalPath);
        var restored = _backups.RestoreBackup(backup.BackupFilePath, path);
        Assert.Equal(edited, File.ReadAllBytes(restored.BackupFilePath!));
        Assert.Equal(bytes, File.ReadAllBytes(path));
        _fixture.Read = _ => throw new IOException("Direct read failed.");
        Assert.Throws<IOException>(() => SaveSession.OpenFromFile(path));
        Assert.Throws<IOException>(() => _backups.RestoreBackup(backup.BackupFilePath, path));
        Assert.Equal(bytes, File.ReadAllBytes(path));
    }

    [Fact]
    public void SafByteSessionDoesNotReadOrReplaceLocalFiles()
    {
        _fixture.Read = _ => throw new IOException("Unexpected direct access.");
        var bytes = File.ReadAllBytes(TestFixtures.GetFixturePath("x.sav"));
        var session = SaveSession.OpenFromBytes(bytes, "main");
        Assert.False(session.HasDirectFilePath);
        Assert.Throws<InvalidOperationException>(() => session.Save(_backups));
        Assert.True(SaveFileLoader.Load(session.SerializeForExport(), "main").Success);
    }

    [Theory]
    [InlineData("/sdcard/RetroArch/saves/gpSP/game.srm", true)]
    [InlineData("/storage/emulated/0/ROMs/gba/game.SAV", true)]
    [InlineData("/sdcard/drastic-nano/saves/game.sav", true)]
    [InlineData("/sdcard/ROMs/gba/sub/game.srm", false)]
    [InlineData("/sdcard/RetroArch/saves-other/test.srm", false)]
    [InlineData("/sdcard/RetroArch/saves/game.state.auto", false)]
    [InlineData("/sdcard/RetroArch/saves/Drastic/backup/game.sav", false)]
    [InlineData("/sdcard/RetroArch/saves/../test.sav", false)]
    [InlineData("/sdcard/Drastic/saves/game.sav", false)]
    [InlineData("/sdcard/ROMs/nds/game.sav", false)]
    [InlineData("/sdcard/Download/main", false)]
    [InlineData("content://provider/ROMs/gba/game.sav", false)]
    public void DirectReaderScope(string path, bool expected)
    {
        if (OperatingSystem.IsWindows()) return;
        Assert.Equal(expected, SaveSource.IsNanoSave(SaveSource.StorageRoot, path));
    }

    [Fact]
    public void MediaStoreAndDiscoveryShareTheSamePublicPath()
    {
        const string suffix = "/drastic-nano/saves/Platinum.sav";
        var expected = SaveSource.StorageRoot + suffix;
        Assert.Equal(expected, SaveSource.NormalizeStorageAlias("/sdcard" + suffix));
        Assert.Equal(expected, SaveSource.NormalizeStorageAlias(expected));
        Assert.Equal("/sdcard2" + suffix, SaveSource.NormalizeStorageAlias("/sdcard2" + suffix));
    }

    [Fact]
    public void VerifiedTimesOverrideCachedOrderAndUnknownTimesSortLast()
    {
        var second = Path.Combine(_fixture.Drastic, "Other.sav");
        var missing = Path.Combine(_fixture.Drastic, "Missing.sav");
        File.WriteAllBytes(second, _cached);
        File.WriteAllBytes(missing, _cached);
        var time = new DateTimeOffset(2026, 12, 27, 16, 8, 18, TimeSpan.FromHours(-3));
        File.SetLastWriteTimeUtc(_path, time.UtcDateTime.AddDays(-2));
        File.SetLastWriteTimeUtc(second, time.UtcDateTime.AddDays(-1));
        File.SetLastWriteTimeUtc(missing, time.UtcDateTime);
        var service = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)],
            (path, size, _) => path == missing ? null : path == second
                ? new SaveTimestampSample(_cached, time.AddMinutes(-1))
                : new SaveTimestampSample(_current, time));
        var rows = service.Discover();
        Assert.Equal(3, rows.Count);
        Assert.Equal(_path, rows[0].FilePath);
        Assert.Equal(time.ToUniversalTime(), rows[0].LastModifiedUtc);
        Assert.Equal(second, rows[1].FilePath);
        Assert.Equal(time.AddMinutes(-1), rows[1].LastModifiedUtc);
        Assert.Null(rows[2].LastModifiedUtc);
        Assert.Equal(SaveSession.OpenFromFile(_path).SaveFile.PlayTimeString, rows[0].PlayTimeDisplay);
    }

    [Theory]
    [InlineData("stale")]
    [InlineData("short")]
    [InlineData("epoch")]
    [InlineData("unavailable")]
    [InlineData("denied")]
    public void UnverifiedTimeDoesNotHideTheSaveOrUseCachedTime(string failure)
    {
        var service = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)],
            (_, _, _) => failure switch
            {
                "stale" => new SaveTimestampSample(_cached, DateTimeOffset.UtcNow),
                "short" => new SaveTimestampSample(_current[..^1], DateTimeOffset.UtcNow),
                "epoch" => new SaveTimestampSample(_current, DateTimeOffset.UnixEpoch),
                "unavailable" => null,
                _ => throw new UnauthorizedAccessException(),
            });
        var failed = false;
        var row = Assert.Single(service.Discover(directReadFailed: () => failed = true));
        Assert.False(failed);
        Assert.Null(row.LastModifiedUtc);
        Assert.Equal(SaveSession.OpenFromFile(_path).SaveFile.PlayTimeString, row.PlayTimeDisplay);
        Assert.Equal(_cached, File.ReadAllBytes(_path));
    }

    [Fact]
    public void TimestampLookupSkipsUnrecognizedFilesAndHonorsCancellation()
    {
        File.WriteAllBytes(Path.Combine(_fixture.Drastic, "invalid.sav"), [1, 2, 3]);
        var calls = new List<string>();
        using var cancel = new CancellationTokenSource();
        var service = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)],
            (path, _, _) => { calls.Add(path); return null; });
        Assert.Single(service.Discover());
        Assert.Equal(_path, Assert.Single(calls));

        var cancelled = new SaveDiscoveryService([new(_fixture.Drastic, SavePlatform.Nds)],
            (_, _, _) => { cancel.Cancel(); return null; });
        Assert.Throws<OperationCanceledException>(() => cancelled.Discover(cancel.Token));
    }
}
