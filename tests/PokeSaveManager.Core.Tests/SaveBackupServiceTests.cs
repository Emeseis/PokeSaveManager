using PKHeX.Core;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Tests;

public class SaveBackupServiceTests : IDisposable
{
    private readonly string _tempRoot;
    private readonly string _savesDir;
    private readonly string _backupsDir;
    private readonly SaveBackupService _backupService;

    public SaveBackupServiceTests()
    {
        _tempRoot = Path.Combine(Path.GetTempPath(), $"PokeSaveManager_BackupTests_{Guid.NewGuid():N}");
        _savesDir = Path.Combine(_tempRoot, "saves");
        _backupsDir = Path.Combine(_tempRoot, "backups");
        Directory.CreateDirectory(_savesDir);
        _backupService = new SaveBackupService(_backupsDir);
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

    [Theory]
    [InlineData("POKEMON RED-0.sav")]
    [InlineData("PM_CRYSTAL_BXTJ-0.sav")]
    [InlineData("POKEMON EMER_BPEE-0.sav")]
    [InlineData("POKEMON FIRE_BPRE-0.sav")]
    [InlineData("Pokemon Platinum.sav")]
    [InlineData("Test-Save-White-2.sav")]
    public void SaveSession_RoundTripEditAndSaveWithBackup_PreservesChecksumsAndCreatesOriginalBackup(
        string fixtureName)
    {
        var sourcePath = TestFixtures.GetFixturePath(fixtureName);
        var workingPath = Path.Combine(_savesDir, fixtureName);
        File.Copy(sourcePath, workingPath);
        var originalBytes = File.ReadAllBytes(workingPath);

        var session = SaveSession.OpenFromFile(workingPath);
        Assert.False(session.IsDirty);

        var (isParty, box, slot, targetPkm) = FindFirstOccupiedSlot(session);
        var originalLevel = targetPkm.CurrentLevel;
        var newLevel = (byte)(originalLevel >= 100 ? 99 : originalLevel + 1);
        targetPkm.CurrentLevel = newLevel;

        if (isParty)
        {
            session.SetPartySlot(slot, targetPkm);
        }
        else
        {
            session.SetBoxSlot(box, slot, targetPkm);
        }

        Assert.True(session.IsDirty);

        var timestamp = new DateTimeOffset(2026, 11, 28, 22, 45, 00, TimeSpan.Zero);
        var writeResult = session.Save(_backupService, timestamp);

        Assert.False(session.IsDirty);
        Assert.NotNull(writeResult.BackupFilePath);
        Assert.True(File.Exists(writeResult.BackupFilePath));
        Assert.Equal(originalBytes, File.ReadAllBytes(writeResult.BackupFilePath!));
        Assert.Empty(Directory.GetFiles(_savesDir, "*.tmp"));

        var reloaded = SaveFileLoader.LoadFromFile(workingPath);
        Assert.True(reloaded.Success, reloaded.ErrorMessage);
        Assert.NotNull(reloaded.SaveFile);
        Assert.True(reloaded.SaveFile!.ChecksumsValid);

        var reloadedPkm = isParty
            ? reloaded.SaveFile.GetPartySlotAtIndex(slot)
            : reloaded.SaveFile.GetBoxSlotAtIndex(box, slot);

        Assert.Equal(targetPkm.Species, reloadedPkm.Species);
        Assert.Equal(newLevel, reloadedPkm.CurrentLevel);
        Assert.True(reloadedPkm.ChecksumValid);
    }

    [Fact]
    public void SaveWithBackup_DsvFile_PreservesDesmumeFooterOnDisk()
    {
        var rawBytes = TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav");
        var dsvBytes = TestFixtures.CreateDesmumeDsvBytes(rawBytes);
        var dsvPath = Path.Combine(_savesDir, "Pokemon - Platinum.dsv");
        File.WriteAllBytes(dsvPath, dsvBytes);

        var session = SaveSession.OpenFromFile(dsvPath);
        var (isParty, box, slot, pkm) = FindFirstOccupiedSlot(session);
        pkm.CurrentLevel = (byte)(pkm.CurrentLevel >= 100 ? 99 : pkm.CurrentLevel + 1);
        if (isParty)
        {
            session.SetPartySlot(slot, pkm);
        }
        else
        {
            session.SetBoxSlot(box, slot, pkm);
        }

        var result = session.Save(_backupService);
        var savedBytes = File.ReadAllBytes(dsvPath);

        Assert.Equal(dsvBytes.Length, result.BytesWritten);
        Assert.Equal(dsvBytes.Length, savedBytes.Length);
        Assert.True(dsvBytes.AsSpan(rawBytes.Length).SequenceEqual(savedBytes.AsSpan(rawBytes.Length)));
    }

    [Fact]
    public void ListBackupsAndRestoreBackup_RevertsSaveAndCreatesSafetyBackup()
    {
        var workingPath = Path.Combine(_savesDir, "Pokemon - Emerald.srm");
        var emeraldBytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        File.WriteAllBytes(workingPath, emeraldBytes);

        var session = SaveSession.OpenFromFile(workingPath);
        var (isParty, box, slot, pkm) = FindFirstOccupiedSlot(session);
        var originalSpecies = pkm.Species;
        var originalFriendship = pkm.CurrentFriendship;
        pkm.CurrentFriendship = (byte)(originalFriendship == 77 ? 88 : 77);
        if (isParty)
        {
            session.SetPartySlot(slot, pkm);
        }
        else
        {
            session.SetBoxSlot(box, slot, pkm);
        }

        var t1 = new DateTimeOffset(2026, 11, 28, 22, 00, 00, TimeSpan.Zero);
        var firstSave = session.Save(_backupService, t1);

        var backups = _backupService.ListBackups("Pokemon - Emerald.srm");
        Assert.Single(backups);
        Assert.Equal(firstSave.BackupFilePath, backups[0].BackupFilePath);
        Assert.Equal("Pokemon - Emerald.srm", backups[0].OriginalFileName);

        var t2 = t1.AddMinutes(5);
        _backupService.RestoreBackup(backups[0].BackupFilePath, workingPath, backupCurrentBeforeRestore: true, timestampUtc: t2);

        var allBackups = _backupService.ListBackups("Pokemon - Emerald.srm");
        Assert.Equal(2, allBackups.Count);
        Assert.True(allBackups[0].CreatedUtc >= allBackups[1].CreatedUtc);

        var restored = SaveFileLoader.LoadFromFile(workingPath);
        Assert.True(restored.Success);
        var restoredPkm = isParty
            ? restored.SaveFile!.GetPartySlotAtIndex(slot)
            : restored.SaveFile!.GetBoxSlotAtIndex(box, slot);

        Assert.Equal(originalSpecies, restoredPkm.Species);
        Assert.Equal(originalFriendship, restoredPkm.CurrentFriendship);
    }

    [Fact]
    public void CreateBackupFromBytes_WritesAtomicallyAndAppearsInListBackups()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var ts = new DateTimeOffset(2026, 11, 29, 12, 30, 00, TimeSpan.Zero);

        var entry = _backupService.CreateBackupFromBytes("Emerald_SAF.srm", bytes, ts);

        Assert.True(File.Exists(entry.BackupFilePath));
        Assert.Equal("Emerald_SAF.srm", entry.OriginalFileName);
        Assert.Equal(bytes.Length, entry.FileSizeBytes);
        Assert.Equal(bytes, File.ReadAllBytes(entry.BackupFilePath));

        var listed = _backupService.ListBackups("Emerald_SAF.srm");
        var listedEntry = Assert.Single(listed);
        Assert.Equal(entry.BackupFilePath, listedEntry.BackupFilePath);
    }

    [Fact]
    public void Save_RejectsExternalChangeEvenFromAWorkingCopyAndKeepsTheSessionDirty()
    {
        var path = Path.Combine(_savesDir, "emerald.sav");
        File.Copy(TestFixtures.GetFixturePath("POKEMON EMER_BPEE-0.sav"), path);
        var session = SaveSession.OpenFromFile(path).CreateWorkingCopy();
        session.MarkDirty();
        var changed = File.ReadAllBytes(path);
        changed[^1] ^= 1;
        File.WriteAllBytes(path, changed);

        Assert.Throws<IOException>(() => session.Save(_backupService));
        Assert.Equal(changed, File.ReadAllBytes(path));
        Assert.True(session.IsDirty);
        Assert.Empty(_backupService.ListBackups());
    }

    [Fact]
    public async Task CreateBackup_ConcurrentNames_DoNotOverwriteEitherBackup()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var time = DateTimeOffset.UtcNow;
        var copies = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ =>
            Task.Run(() => new SaveBackupService(_backupsDir).CreateBackupFromBytes("emerald.sav", bytes, time))));

        Assert.Equal(copies.Length, copies.Select(x => x.BackupFilePath).Distinct().Count());
        Assert.Equal(copies.Length, _backupService.ListBackups().Count);
        Assert.All(copies, entry => Assert.Equal(bytes, File.ReadAllBytes(entry.BackupFilePath)));
    }

    [Fact]
    public void CreateBackup_SkipsNameReservedByOrphanedMetadata()
    {
        var bytes = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var time = DateTimeOffset.UtcNow;
        var first = _backupService.CreateBackupFromBytes("emerald.sav", bytes, time);
        File.Delete(first.BackupFilePath);
        var second = _backupService.CreateBackupFromBytes("emerald.sav", bytes, time);
        Assert.NotEqual(first.BackupFilePath, second.BackupFilePath);
        Assert.True(File.Exists(first.BackupFilePath + ".meta"));
        Assert.True(File.Exists(second.BackupFilePath + ".meta"));
    }

    [Fact]
    public void Restore_RejectsUnconfirmedLegacyWrongFormatAndTamperedBackups()
    {
        var path = Path.Combine(_savesDir, "emerald.sav");
        var original = TestFixtures.ReadFixtureBytes("POKEMON EMER_BPEE-0.sav");
        var wrong = TestFixtures.ReadFixtureBytes("Pokemon Platinum.sav");
        File.WriteAllBytes(path, original);
        var legacyBytes = SaveSession.OpenFromBytes((byte[])original.Clone(), "emerald.sav").SerializeForExport();
        var legacy = _backupService.CreateBackupFromBytes("emerald.sav", legacyBytes);
        File.Delete(legacy.BackupFilePath + ".meta");
        Assert.Throws<InvalidOperationException>(() => _backupService.RestoreBackup(legacy.BackupFilePath, path));

        var incompatible = _backupService.CreateBackupFromBytes("emerald.sav", wrong);
        Assert.Throws<InvalidDataException>(() => _backupService.RestoreBackup(
            incompatible.BackupFilePath, path, confirmUnknownOrigin: true));

        var tampered = _backupService.CreateBackup(path);
        File.WriteAllBytes(tampered.BackupFilePath, wrong);
        Assert.Throws<InvalidDataException>(() => _backupService.RestoreBackup(tampered.BackupFilePath, path));
        Assert.Equal(original, File.ReadAllBytes(path));

        _backupService.RestoreBackup(legacy.BackupFilePath, path, confirmUnknownOrigin: true);
        Assert.Equal(legacyBytes, File.ReadAllBytes(path));
    }

    private static (bool IsParty, int Box, int Slot, PKM Pkm) FindFirstOccupiedSlot(SaveSession session)
    {
        for (var i = 0; i < session.PartyCount; i++)
        {
            var pkm = session.GetPartySlot(i);
            if (pkm.Species > 0)
            {
                return (true, -1, i, pkm);
            }
        }

        for (var b = 0; b < session.BoxCount; b++)
        {
            for (var s = 0; s < session.BoxSlotCount; s++)
            {
                var pkm = session.GetBoxSlot(b, s);
                if (pkm.Species > 0)
                {
                    return (false, b, s, pkm);
                }
            }
        }

        throw new InvalidOperationException("O save de teste não possui nenhum Pokémon ocupado.");
    }
}
