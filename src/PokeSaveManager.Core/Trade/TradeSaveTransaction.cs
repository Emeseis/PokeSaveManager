using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Core.Trade;

public static class TradeSaveTransaction
{
    private const int JournalMagic = 0x54534D50;
    private const byte JournalVersion = 1;

    private sealed record Write(string Target, string Backup, string Stage, string Before, string After);

    public static void Save(string privateDirectory, SaveSession a, SaveSession b, SaveBackupService backups) =>
        Save(privateDirectory, a, b, backups, checkpoint: null);

    internal static void Save(
        string privateDirectory, SaveSession a, SaveSession b, SaveBackupService backups,
        Action<TradeSaveCheckpoint>? checkpoint, bool recoverOnFailure = true)
    {
        var first = a.FilePath ?? throw new IOException("Save A must be a local file.");
        var second = b.FilePath ?? throw new IOException("Save B must be a local file.");
        if (SaveBackupService.PathComparer.Equals(first, second))
            throw new IOException("Choose two different local saves.");

        var journal = JournalPath(privateDirectory);
        lock (SaveBackupService.GetDestinationLock(journal))
        {
            RecoverJournal(journal);
            WithLockedSaves(first, second, () =>
            {
                var writes = new List<Write>(2);
                try
                {
                    writes.Add(Prepare(a, first, backups));
                    writes.Add(Prepare(b, second, backups));
                    PublishJournal(journal, writes, committed: false);
                    checkpoint?.Invoke(TradeSaveCheckpoint.Prepared);

                    foreach (var write in writes)
                    {
                        SaveBackupService.CheckHash(SaveBackupService.GetFileHash(write.Stage), write.After);
                        SaveBackupService.CheckHash(SaveBackupService.GetFileHash(write.Target), write.Before);
                        File.Move(write.Stage, write.Target, overwrite: true);
                        checkpoint?.Invoke(write == writes[0] ? TradeSaveCheckpoint.WroteA : TradeSaveCheckpoint.WroteB);
                    }

                    foreach (var write in writes)
                        SaveBackupService.CheckHash(SaveBackupService.GetFileHash(write.Target), write.After);
                    PublishJournal(journal, writes, committed: true);
                    checkpoint?.Invoke(TradeSaveCheckpoint.Committed);

                    a.MarkPersisted(writes[0].After);
                    b.MarkPersisted(writes[1].After);
                    DeleteStage(journal);
                }
                catch
                {
                    if (recoverOnFailure)
                        RecoverJournal(journal);
                    throw;
                }
                finally
                {
                    if (!File.Exists(journal))
                    {
                        foreach (var write in writes)
                            DeleteStage(write.Stage);
                    }
                }
            });
        }
    }

    public static void Recover(string privateDirectory)
    {
        var journal = JournalPath(privateDirectory);
        lock (SaveBackupService.GetDestinationLock(journal))
            RecoverJournal(journal);
    }

    private static void RecoverJournal(string journal)
    {
        if (!File.Exists(journal))
            return;

        var (writes, committed) = ReadJournal(journal);
        if (SaveBackupService.PathComparer.Equals(writes[0].Target, writes[1].Target))
            throw new InvalidDataException("The trade recovery file names the same destination twice.");

        WithLockedSaves(writes[0].Target, writes[1].Target, () =>
        {
            var replacements = new List<(Write Write, byte[] Bytes)>();
            foreach (var write in writes)
            {
                var hash = SaveBackupService.GetFileHash(write.Target);
                if (committed && hash == write.After || !committed && hash == write.Before)
                    continue;
                if (committed || hash != write.After)
                    throw new IOException("Trade recovery stopped because a save changed outside the app.");

                var original = File.ReadAllBytes(write.Backup);
                if (SaveBackupService.HashBytes(original) != write.Before)
                    throw new IOException("Trade recovery needs the original backups. A backup changed.");
                replacements.Add((write, original));
            }

            foreach (var (write, original) in replacements)
            {
                var stage = TemporaryPath(write.Target);
                try
                {
                    SaveBackupService.WriteStage(stage, original);
                    SaveBackupService.CheckHash(SaveBackupService.GetFileHash(write.Target), write.After);
                    File.Move(stage, write.Target, overwrite: true);
                }
                finally { DeleteStage(stage); }
            }

            File.Delete(journal);
            foreach (var write in writes)
                DeleteStage(write.Stage);
        });
    }

    private static Write Prepare(SaveSession session, string target, SaveBackupService backups)
    {
        if (session.IsThreeDs && !ThreeDsSave.Supports(session.SaveFile))
            throw new InvalidDataException("Unsupported 3DS save format.");
        var original = SaveSource.ReadAllBytes(target);
        var before = SaveBackupService.HashBytes(original);
        SaveBackupService.CheckHash(before, session.SourceHash);
        var bytes = session.SerializeForExport();
        var after = SaveBackupService.HashBytes(bytes);
        var stage = TemporaryPath(target);
        try
        {
            SaveBackupService.WriteStage(stage, bytes);
            SaveBackupService.ValidateStage(stage, target, session.SaveFile, after);
            var backup = backups.CreateBackupFromBytes(
                Path.GetFileName(target), original, originalPath: target);
            return new Write(target, backup.BackupFilePath, stage, before, after);
        }
        catch
        {
            DeleteStage(stage);
            throw;
        }
    }

    private static (Write[] Writes, bool Committed) ReadJournal(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        var committed = false;
        if (reader.ReadInt32() == JournalMagic)
        {
            if (reader.ReadByte() != JournalVersion)
                throw new InvalidDataException("Unknown trade journal version.");
            committed = reader.ReadBoolean();
        }
        else
        {
            reader.BaseStream.Position = 0;
        }

        var writes = new Write[2];
        for (var i = 0; i < writes.Length; i++)
            writes[i] = new Write(reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString());
        return (writes, committed);
    }

    private static void PublishJournal(string path, List<Write> writes, bool committed)
    {
        var stage = TemporaryPath(path);
        try
        {
            using var buffer = new MemoryStream();
            using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                writer.Write(JournalMagic);
                writer.Write(JournalVersion);
                writer.Write(committed);
                foreach (var write in writes)
                {
                    writer.Write(write.Target);
                    writer.Write(write.Backup);
                    writer.Write(write.Stage);
                    writer.Write(write.Before);
                    writer.Write(write.After);
                }
            }
            SaveBackupService.WriteStage(stage, buffer.ToArray());
            File.Move(stage, path, overwrite: committed);
        }
        finally { DeleteStage(stage); }
    }

    private static void WithLockedSaves(string first, string second, Action action)
    {
        if (SaveBackupService.PathComparer.Compare(first, second) > 0)
            (first, second) = (second, first);
        lock (SaveBackupService.GetDestinationLock(first))
        lock (SaveBackupService.GetDestinationLock(second))
            action();
    }

    private static string JournalPath(string directory) => Path.Combine(directory, "pending-trade.bin");
    private static string TemporaryPath(string target) => $"{target}.{Guid.NewGuid():N}.tmp";

    private static void DeleteStage(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

internal enum TradeSaveCheckpoint
{
    Prepared,
    WroteA,
    WroteB,
    Committed,
}
