using System.Globalization;
using System.Text.RegularExpressions;
using PKHeX.Core;

namespace PokeSaveManager.Core.Saves;

public sealed record SaveBackupEntry(
    string BackupFilePath,
    string BackupFileName,
    string OriginalFileName,
    long FileSizeBytes,
    DateTimeOffset CreatedUtc);

public sealed record SaveWriteResult(
    string TargetFilePath,
    string? BackupFilePath,
    int BytesWritten);

public sealed partial class SaveBackupService
{
    public const string DefaultRgdsBackupDirectory = "/storage/emulated/0/PokeSaveManager/backups";

    public string BackupDirectory { get; }

    public SaveBackupService(string? backupDirectory = null)
    {
        BackupDirectory = string.IsNullOrWhiteSpace(backupDirectory)
            ? DefaultRgdsBackupDirectory
            : backupDirectory;
    }

    public SaveBackupEntry CreateBackup(string sourceSavePath, DateTimeOffset? timestampUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourceSavePath);

        var sourceInfo = new FileInfo(sourceSavePath);
        if (!sourceInfo.Exists)
        {
            throw new FileNotFoundException("Save original não encontrado para backup.", sourceSavePath);
        }

        if (sourceInfo.Length <= 0)
        {
            throw new InvalidDataException($"O save '{sourceSavePath}' está vazio e não pode gerar backup.");
        }

        var bytes = File.ReadAllBytes(sourceInfo.FullName);
        return CreateBackupFromBytes(sourceInfo.Name, bytes, timestampUtc);
    }

    public SaveBackupEntry CreateBackupFromBytes(
        string originalFileName,
        byte[] originalBytes,
        DateTimeOffset? timestampUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalFileName);
        ArgumentNullException.ThrowIfNull(originalBytes);
        if (originalBytes.Length == 0)
        {
            throw new InvalidDataException($"O save '{originalFileName}' está vazio e não pode gerar backup.");
        }

        Directory.CreateDirectory(BackupDirectory);

        var createdUtc = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var originalName = Path.GetFileName(originalFileName);
        var backupPath = BuildUniqueBackupPath(originalName, createdUtc);

        WriteBytesAtomically(backupPath, originalBytes);

        var backupInfo = new FileInfo(backupPath);
        if (backupInfo.Length != originalBytes.Length)
        {
            throw new IOException(
                $"Tamanho do backup divergente ({backupInfo.Length} != {originalBytes.Length}) em '{backupPath}'.");
        }

        return new SaveBackupEntry(
            BackupFilePath: backupInfo.FullName,
            BackupFileName: backupInfo.Name,
            OriginalFileName: originalName,
            FileSizeBytes: backupInfo.Length,
            CreatedUtc: createdUtc);
    }

    public SaveWriteResult SaveWithBackup(
        SaveFile saveFile,
        string targetSavePath,
        DateTimeOffset? timestampUtc = null)
    {
        ArgumentNullException.ThrowIfNull(saveFile);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetSavePath);

        var bytes = saveFile.Write().ToArray();
        if (bytes.Length == 0)
        {
            throw new InvalidOperationException("PKHeX.Core gerou 0 bytes ao serializar o save.");
        }

        string? backupPath = null;
        if (File.Exists(targetSavePath) && new FileInfo(targetSavePath).Length > 0)
        {
            backupPath = CreateBackup(targetSavePath, timestampUtc).BackupFilePath;
        }

        WriteBytesAtomically(targetSavePath, bytes);
        return new SaveWriteResult(Path.GetFullPath(targetSavePath), backupPath, bytes.Length);
    }

    public IReadOnlyList<SaveBackupEntry> ListBackups(string? filterOriginalFileName = null)
    {
        if (!Directory.Exists(BackupDirectory))
        {
            return [];
        }

        var entries = new List<SaveBackupEntry>();
        foreach (var filePath in Directory.EnumerateFiles(BackupDirectory, "*.bak", SearchOption.TopDirectoryOnly))
        {
            var info = new FileInfo(filePath);
            if (!info.Exists || info.Length <= 0)
            {
                continue;
            }

            var (originalName, parsedTimestamp) = ParseBackupMetadata(info);
            if (!string.IsNullOrWhiteSpace(filterOriginalFileName) &&
                !string.Equals(originalName, filterOriginalFileName, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            entries.Add(new SaveBackupEntry(
                BackupFilePath: info.FullName,
                BackupFileName: info.Name,
                OriginalFileName: originalName,
                FileSizeBytes: info.Length,
                CreatedUtc: parsedTimestamp));
        }

        return entries
            .OrderByDescending(e => e.CreatedUtc)
            .ThenByDescending(e => e.BackupFileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public SaveWriteResult RestoreBackup(
        string backupFilePath,
        string targetSavePath,
        bool backupCurrentBeforeRestore = true,
        DateTimeOffset? timestampUtc = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetSavePath);

        var backupInfo = new FileInfo(backupFilePath);
        if (!backupInfo.Exists)
        {
            throw new FileNotFoundException("Arquivo de backup não encontrado.", backupFilePath);
        }

        if (backupInfo.Length <= 0)
        {
            throw new InvalidDataException($"Arquivo de backup vazio: '{backupFilePath}'.");
        }

        var backupBytes = File.ReadAllBytes(backupInfo.FullName);

        string? safetyBackupPath = null;
        if (backupCurrentBeforeRestore &&
            File.Exists(targetSavePath) &&
            new FileInfo(targetSavePath).Length > 0)
        {
            safetyBackupPath = CreateBackup(targetSavePath, timestampUtc).BackupFilePath;
        }

        WriteBytesAtomically(targetSavePath, backupBytes);
        return new SaveWriteResult(Path.GetFullPath(targetSavePath), safetyBackupPath, backupBytes.Length);
    }

    private string BuildUniqueBackupPath(string originalFileName, DateTimeOffset createdUtc)
    {
        var stamp = createdUtc.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var candidate = Path.Combine(BackupDirectory, $"{originalFileName}_{stamp}.bak");
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        var milliStamp = createdUtc.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        candidate = Path.Combine(BackupDirectory, $"{originalFileName}_{milliStamp}.bak");
        if (!File.Exists(candidate))
        {
            return candidate;
        }

        var counter = 1;
        while (true)
        {
            var numbered = Path.Combine(BackupDirectory, $"{originalFileName}_{milliStamp}_{counter}.bak");
            if (!File.Exists(numbered))
            {
                return numbered;
            }
            counter++;
        }
    }

    private static void WriteBytesAtomically(string targetPath, byte[] bytes)
    {
        var fullTarget = Path.GetFullPath(targetPath);
        var parentDir = Path.GetDirectoryName(fullTarget);
        if (!string.IsNullOrWhiteSpace(parentDir))
        {
            Directory.CreateDirectory(parentDir);
        }

        var tempPath = $"{fullTarget}.{Guid.NewGuid():N}.tmp";
        try
        {
            using (var stream = new FileStream(
                tempPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None,
                bufferSize: 81920,
                FileOptions.WriteThrough))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(flushToDisk: true);
            }

            var writtenLength = new FileInfo(tempPath).Length;
            if (writtenLength != bytes.Length)
            {
                throw new IOException(
                    $"Falha na escrita atômica: gravados {writtenLength} bytes de {bytes.Length} esperados.");
            }

            File.Move(tempPath, fullTarget, overwrite: true);
        }
        catch
        {
            try
            {
                if (File.Exists(tempPath))
                {
                    File.Delete(tempPath);
                }
            }
            catch
            {
                // Best-effort cleanup of temp file.
            }

            throw;
        }
    }

    private static (string OriginalFileName, DateTimeOffset CreatedUtc) ParseBackupMetadata(FileInfo info)
    {
        var match = BackupNamePattern().Match(info.Name);
        if (match.Success)
        {
            var orig = match.Groups["orig"].Value;
            var tsRaw = match.Groups["ts"].Value;
            var msRaw = match.Groups["ms"].Value;
            var format = string.IsNullOrEmpty(msRaw) ? "yyyyMMdd_HHmmss" : "yyyyMMdd_HHmmss_fff";
            var combined = string.IsNullOrEmpty(msRaw) ? tsRaw : $"{tsRaw}_{msRaw}";
            if (DateTimeOffset.TryParseExact(
                    combined,
                    format,
                    CultureInfo.InvariantCulture,
                    DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                    out var parsed))
            {
                return (orig, parsed);
            }

            return (orig, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));
        }

        return (info.Name, new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero));
    }

    [GeneratedRegex(@"^(?<orig>.+)_(?<ts>\d{8}_\d{6})(?:_(?<ms>\d{3}))?(?:_\d+)?\.bak$", RegexOptions.CultureInvariant)]
    private static partial Regex BackupNamePattern();
}
