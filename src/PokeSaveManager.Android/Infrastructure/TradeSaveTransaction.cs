using System.Security.Cryptography;
using PokeSaveManager.Core.Saves;

namespace PokeSaveManager.Android.Infrastructure;

internal static class TradeSaveTransaction
{
    private sealed record Write(string Target, string Backup, string Stage, string Before, string After);

    internal static void Save(string privateDirectory, SaveSession a, SaveSession b, SaveBackupService backups, Action<int>? beforeReplace = null)
    {
        var first = a.FilePath ?? throw new IOException("Save A must be a local file.");
        var second = b.FilePath ?? throw new IOException("Save B must be a local file.");
        if (string.Equals(first, second, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose two different local saves.");

        var journal = Journal(privateDirectory);
        Recover(privateDirectory);
        var writes = new List<Write>(2);
        try
        {
            writes.Add(Prepare(first, a.SerializeForExport(), backups, a.GetSourceHash()));
            writes.Add(Prepare(second, b.SerializeForExport(), backups, b.GetSourceHash()));
            PublishJournal(journal, writes);
            for (var index = 0; index < writes.Count; index++)
            {
                var write = writes[index];
                beforeReplace?.Invoke(index);
                if (HashFile(write.Target) != write.Before || HashFile(write.Stage) != write.After)
                    throw new IOException("A save changed while the trade was being prepared.");
                File.Move(write.Stage, write.Target, overwrite: true);
            }

            File.Delete(journal);
            a.MarkPersisted(writes[0].After);
            b.MarkPersisted(writes[1].After);
        }
        catch
        {
            Recover(privateDirectory);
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
    }

    internal static void Recover(string privateDirectory)
    {
        var journal = Journal(privateDirectory);
        if (!File.Exists(journal))
            return;

        var writes = new List<Write>(2);
        using (var reader = new BinaryReader(File.OpenRead(journal)))
        {
            for (var i = 0; i < 2; i++)
                writes.Add(new Write(reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString(), reader.ReadString()));
        }

        var replacements = new List<Write>(2);
        foreach (var write in writes)
        {
            var hash = HashFile(write.Target);
            if (hash == write.Before)
                continue;
            if (hash != write.After || HashFile(write.Backup) != write.Before)
                throw new IOException("Trade recovery needs the original backups. A save or backup changed.");
            replacements.Add(write);
        }

        foreach (var write in replacements)
        {
            var recoveryPath = write.Stage + ".rollback";
            DeleteStage(recoveryPath);
            WriteStage(recoveryPath, File.ReadAllBytes(write.Backup));
            File.Move(recoveryPath, write.Target, overwrite: true);
        }

        File.Delete(journal);
        foreach (var write in writes)
            DeleteStage(write.Stage);
    }

    private static Write Prepare(string target, byte[] bytes, SaveBackupService backups, string? expectedHash)
    {
        var original = File.ReadAllBytes(target);
        var before = Hash(original);
        if (before != expectedHash)
            throw new IOException("The save file changed on disk. Reopen the original before saving again.");
        var backup = backups.CreateBackupFromBytes(
            Path.GetFileName(target), original, originalPath: target).BackupFilePath;
        var stage = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            WriteStage(stage, bytes);
            return new Write(target, backup, stage, before, Hash(bytes));
        }
        catch
        {
            DeleteStage(stage);
            throw;
        }
    }

    private static void PublishJournal(string path, List<Write> writes)
    {
        var stage = path + ".tmp";
        DeleteStage(stage);
        using var buffer = new MemoryStream();
        using (var writer = new BinaryWriter(buffer, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            foreach (var write in writes)
            {
                writer.Write(write.Target);
                writer.Write(write.Backup);
                writer.Write(write.Stage);
                writer.Write(write.Before);
                writer.Write(write.After);
            }
        }
        WriteStage(stage, buffer.ToArray());
        File.Move(stage, path);
    }

    private static void WriteStage(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
        if (stream.Length != bytes.Length)
            throw new IOException("The staged file has an unexpected size.");
    }

    private static string Journal(string directory) => Path.Combine(directory, "pending-trade.bin");
    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static string HashFile(string path)
    {
        using var stream = File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream));
    }

    private static void DeleteStage(string path)
    {
        try { File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
