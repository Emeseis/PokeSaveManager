using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Trade;

namespace PokeSaveManager.Core.Tests;

public sealed class TradeSaveTransactionTests : IDisposable
{
    private readonly string _folder =
        Directory.CreateTempSubdirectory("PokeSaveManager_Trade_").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Recover_AfterInterruption_PreservesAnEntireSavePair(int checkpoint, bool committed)
    {
        var (a, b, backups) = MakeTradeSaves();
        var beforeA = File.ReadAllBytes(a.FilePath!);
        var beforeB = File.ReadAllBytes(b.FilePath!);
        var afterA = a.SerializeForExport();
        var afterB = b.SerializeForExport();

        Assert.Throws<IOException>(() => TradeSaveTransaction.Save(_folder, a, b, backups, reached =>
        {
            if ((int)reached == checkpoint)
                throw new IOException("Simulated process interruption.");
        }, recoverOnFailure: false));

        Assert.True(File.Exists(Path.Combine(_folder, "pending-trade.bin")));
        Assert.True(a.IsDirty);
        Assert.True(b.IsDirty);
        TradeSaveTransaction.Recover(_folder);
        TradeSaveTransaction.Recover(_folder);
        Assert.Equal(committed ? afterA : beforeA, File.ReadAllBytes(a.FilePath!));
        Assert.Equal(committed ? afterB : beforeB, File.ReadAllBytes(b.FilePath!));
        Assert.False(File.Exists(Path.Combine(_folder, "pending-trade.bin")));
        Assert.Empty(Directory.GetFiles(_folder, "*.tmp"));
        Assert.Equal(2, backups.ListBackups().Count);
    }

    [Fact]
    public void Recovery_WhenEitherOriginalChanges_KeepsBothFilesAndJournal()
    {
        var (a, b, backups) = MakeTradeSaves();
        var afterA = a.SerializeForExport();
        var externallyChangedB = b.SerializeForExport();
        externallyChangedB[^1] ^= 1;

        Assert.Throws<IOException>(() => TradeSaveTransaction.Save(_folder, a, b, backups, reached =>
        {
            if (reached == TradeSaveCheckpoint.WroteA)
                File.WriteAllBytes(b.FilePath!, externallyChangedB);
        }));

        Assert.True(File.Exists(Path.Combine(_folder, "pending-trade.bin")));
        Assert.Equal(afterA, File.ReadAllBytes(a.FilePath!));
        Assert.Equal(externallyChangedB, File.ReadAllBytes(b.FilePath!));
    }

    [Fact]
    public void Save_BothSessionsCanSaveAgainAfterTheirBaselinesAdvance()
    {
        var (a, b, backups) = MakeTradeSaves();
        TradeSaveTransaction.Save(_folder, a, b, backups);
        Assert.False(a.IsDirty);
        Assert.False(b.IsDirty);
        a.Save(backups);
        b.Save(backups);
        Assert.Equal(4, backups.ListBackups().Count);
    }

    [Fact]
    public void Recover_LegacyJournal_IsTreatedAsInterrupted()
    {
        var (a, b, backups) = MakeTradeSaves();
        var beforeA = File.ReadAllBytes(a.FilePath!);
        var beforeB = File.ReadAllBytes(b.FilePath!);
        using (var journal = new BinaryWriter(File.Create(Path.Combine(_folder, "pending-trade.bin"))))
        {
            foreach (var session in new[] { a, b })
            {
                var path = session.FilePath!;
                var oldBytes = File.ReadAllBytes(path);
                var stage = path + ".tmp";
                var backup = backups.CreateBackup(path);
                var after = session.SerializeForExport();
                journal.Write(path);
                journal.Write(backup.BackupFilePath);
                journal.Write(stage);
                journal.Write(SaveBackupService.HashBytes(oldBytes));
                journal.Write(SaveBackupService.HashBytes(after));
                File.WriteAllBytes(stage, after);
            }
        }
        File.Move(a.FilePath! + ".tmp", a.FilePath!, overwrite: true);

        TradeSaveTransaction.Recover(_folder);
        Assert.Equal(beforeA, File.ReadAllBytes(a.FilePath!));
        Assert.Equal(beforeB, File.ReadAllBytes(b.FilePath!));
    }

    private (SaveSession A, SaveSession B, SaveBackupService Backups) MakeTradeSaves()
    {
        var pathA = Path.Combine(_folder, "emerald.sav");
        var pathB = Path.Combine(_folder, "platinum.sav");
        File.Copy(TestFixtures.GetFixturePath("POKEMON EMER_BPEE-0.sav"), pathA);
        File.Copy(TestFixtures.GetFixturePath("Pokemon Platinum.sav"), pathB);
        var a = SaveSession.OpenFromFile(pathA);
        var b = SaveSession.OpenFromFile(pathB);
        foreach (var save in new[] { a, b })
        {
            var pokemon = save.GetPartySlot(0);
            pokemon.CurrentLevel = pokemon.CurrentLevel == 24 ? (byte)25 : (byte)24;
            save.SetPartySlot(0, pokemon);
        }
        return (a, b, new SaveBackupService(Path.Combine(_folder, "backups")));
    }
}
