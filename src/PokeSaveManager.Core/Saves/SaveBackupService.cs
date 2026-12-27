using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using PKHeX.Core;

namespace PokeSaveManager.Core.Saves;

public sealed record SaveBackupEntry(
    string BackupFilePath,
    string BackupFileName,
    string OriginalFileName,
    long FileSizeBytes,
    DateTimeOffset CreatedUtc,
    string? OriginalPath = null)
{
    public string? Game { get; init; }
}

public sealed record SaveWriteResult(
    string TargetFilePath,
    string? BackupFilePath,
    int BytesWritten)
{
    internal string? ContentHash { get; init; }
}

public sealed partial class SaveBackupService
{
    public const string DefaultRgdsBackupDirectory = "/storage/emulated/0/PokeSaveManager/backups";

    internal static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;
    private static readonly ConcurrentDictionary<string, object> DestinationLocks = new(PathComparer);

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
        var direct = SaveSource.UsesDirectRead(sourceInfo.FullName);
        if (!direct && !sourceInfo.Exists)
        {
            throw new FileNotFoundException("Original save not found for backup.", sourceSavePath);
        }

        if (!direct && sourceInfo.Length <= 0)
        {
            throw new InvalidDataException($"Save '{sourceSavePath}' is empty and cannot be backed up.");
        }

        var bytes = SaveSource.ReadAllBytes(sourceInfo.FullName);
        return CreateBackupFromBytes(sourceInfo.Name, bytes, timestampUtc, sourceInfo.FullName);
    }

    public SaveBackupEntry CreateBackupFromBytes(
        string originalFileName,
        byte[] originalBytes,
        DateTimeOffset? timestampUtc = null,
        string? originalPath = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(originalFileName);
        ArgumentNullException.ThrowIfNull(originalBytes);
        if (originalBytes.Length == 0)
        {
            throw new InvalidDataException($"Save '{originalFileName}' is empty and cannot be backed up.");
        }

        Directory.CreateDirectory(BackupDirectory);

        var createdUtc = (timestampUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();
        var originalName = Path.GetFileName(originalFileName);
        var hash = HashBytes(originalBytes);
        string backupPath;
        // Keep name selection and publication together across service instances.
        // Concurrent no-overwrite moves alone can race on Unix filesystems.
        lock (GetDestinationLock(BackupDirectory))
        {
            while (true)
            {
                backupPath = BuildUniqueBackupPath(originalName, createdUtc);
                try
                {
                    WriteBytesAtomically(backupPath, originalBytes, overwrite: false);
                    break;
                }
                catch (IOException ex) when (IsNameCollision(ex) && File.Exists(backupPath))
                {
                    // Another caller published that name first.
                }
            }
        }

        originalPath = string.IsNullOrWhiteSpace(originalPath) ? null : Path.GetFullPath(originalPath);
        var file = SaveFileLoader.Load((byte[])originalBytes.Clone(), originalName).SaveFile;
        using var metadata = new MemoryStream();
        using (var writer = new BinaryWriter(metadata, System.Text.Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(1);
            writer.Write(originalPath ?? string.Empty);
            writer.Write(hash);
            writer.Write(file?.GetType().Name ?? string.Empty);
            writer.Write((int)(file?.Version ?? GameVersion.Invalid));
        }
        WriteBytesAtomically(backupPath + ".meta", metadata.ToArray(), overwrite: false);

        var direct = originalPath is not null && SaveSource.UsesDirectRead(originalPath);
        if ((direct || file is { Generation: >= 6 }) &&
            (file is null || GetFileHash(backupPath) != hash || ReadOriginMetadata(backupPath) is not { } saved ||
             saved.Hash != hash || saved.Path != (originalPath ?? "") || saved.Version != file.Version ||
             saved.Format != file.GetType().Name))
            throw new IOException("Could not verify the backup and its origin.");

        var backupInfo = new FileInfo(backupPath);

        return new SaveBackupEntry(
            BackupFilePath: backupInfo.FullName,
            BackupFileName: backupInfo.Name,
            OriginalFileName: originalName,
            FileSizeBytes: backupInfo.Length,
            CreatedUtc: createdUtc,
            OriginalPath: originalPath)
        { Game = file is { Generation: >= 6 } ? SaveDiscoveryService.GetGameDisplayName(file.Version, file.Generation) : null };
    }

    public SaveWriteResult SaveWithBackup(
        SaveFile saveFile,
        string targetSavePath,
        DateTimeOffset? timestampUtc = null)
    {
        return SaveWithBackup(saveFile, targetSavePath, GetFileHash(targetSavePath), timestampUtc);
    }

    internal SaveWriteResult SaveWithBackup(
        SaveFile saveFile, string targetSavePath, string? expectedHash, DateTimeOffset? timestampUtc)
    {
        ArgumentNullException.ThrowIfNull(saveFile);
        var target = Path.GetFullPath(targetSavePath);
        lock (GetDestinationLock(target))
        {
            var direct = SaveSource.UsesDirectRead(target);
            if (direct && expectedHash is null)
                throw new IOException("Reopen the Nano save before replacing it.");
            var original = ReadExisting(target);
            CheckHash(original is null ? null : HashBytes(original), expectedHash);
            if (saveFile.Generation >= 6 && (original is not { Length: > 0 } || !ThreeDsSave.Supports(saveFile)))
                throw new InvalidDataException("A verified original 3DS save is required.");
            if (original is { Length: > 0 })
                RequireCompatible(ReadSave((byte[])original.Clone(), target, requireChecksums: false), saveFile);
            var bytes = saveFile.Write().ToArray();
            var hash = HashBytes(bytes);
            string? backupPath = null;
            if (original is { Length: > 0 })
            {
                backupPath = CreateBackupFromBytes(
                    Path.GetFileName(target), original, timestampUtc, target).BackupFilePath;
            }

            WriteBytesAtomically(target, bytes, overwrite: expectedHash is not null, stage =>
            {
                ValidateStage(stage, target, saveFile, hash);
                CheckHash(GetFileHash(target), expectedHash);
            });
            if (direct)
                CheckHash(GetFileHash(target), hash);
            return new SaveWriteResult(target, backupPath, bytes.Length) { ContentHash = hash };
        }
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

            var origin = TryReadOrigin(info.FullName);
            entries.Add(new SaveBackupEntry(
                BackupFilePath: info.FullName,
                BackupFileName: info.Name,
                OriginalFileName: originalName,
                FileSizeBytes: info.Length,
                CreatedUtc: parsedTimestamp,
                OriginalPath: origin.Path) { Game = origin.Game });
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
        DateTimeOffset? timestampUtc = null,
        bool confirmUnknownOrigin = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(backupFilePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetSavePath);

        var backupInfo = new FileInfo(backupFilePath);
        var target = Path.GetFullPath(targetSavePath);
        var backupBytes = File.ReadAllBytes(backupInfo.FullName);
        var hash = HashBytes(backupBytes);
        var originalName = ParseBackupMetadata(backupInfo).OriginalFileName;
        var metadata = ReadOriginMetadata(backupInfo.FullName);
        var requireChecksums = metadata?.Path is null or "";
        if (metadata is { } recorded && recorded.Hash != hash)
            throw new InvalidDataException("The backup does not match its recorded checksum.");

        // A verified backup preserves the source byte-for-byte, including a stale redundant block.
        var backupSave = ReadSave((byte[])backupBytes.Clone(), originalName, requireChecksums);
        if ((backupSave.Generation >= 6 || originalName.Equals("main", StringComparison.OrdinalIgnoreCase)) &&
            string.IsNullOrWhiteSpace(metadata?.Path))
            throw new InvalidDataException("A 3DS backup requires its original path metadata.");
        if (metadata is { } origin &&
            (origin.Format != backupSave.GetType().Name || origin.Version != backupSave.Version))
        {
            throw new InvalidDataException("The backup does not match its recorded format.");
        }
        if (metadata?.Path is { Length: > 0 } originPath)
        {
            if (!PathComparer.Equals(originPath, target))
                throw new InvalidOperationException("The selected destination is not the original backup path.");
        }
        else if (!confirmUnknownOrigin ||
                 !string.Equals(originalName, Path.GetFileName(target), StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Confirm the original save path before restoring this backup.");
        }

        lock (GetDestinationLock(target))
        {
            var direct = SaveSource.UsesDirectRead(target);
            var original = ReadExisting(target);
            var expectedHash = original is null ? null : HashBytes(original);
            var targetSave = original is null ? null : SaveFileLoader.Load((byte[])original.Clone(), target).SaveFile;
            if (direct && targetSave is null)
                throw new InvalidDataException("The existing Nano save could not be verified.");
            if (backupSave.Generation >= 6 && original is not null && targetSave is null)
                throw new InvalidDataException("The existing 3DS destination could not be verified.");
            if (targetSave is not null)
                RequireCompatible(backupSave, targetSave);
            else if (metadata?.Path is not { Length: > 0 })
                throw new InvalidDataException("The destination format cannot be verified for this backup.");

            string? safetyBackupPath = null;
            if ((backupCurrentBeforeRestore || direct) && original is { Length: > 0 })
            {
                safetyBackupPath = CreateBackupFromBytes(
                    Path.GetFileName(target), original, timestampUtc, target).BackupFilePath;
            }

            WriteBytesAtomically(target, backupBytes, overwrite: expectedHash is not null, stage =>
            {
                ValidateStage(stage, target, backupSave, hash, requireChecksums);
                CheckHash(GetFileHash(target), expectedHash);
            });
            if (direct)
                CheckHash(GetFileHash(target), hash);
            return new SaveWriteResult(target, safetyBackupPath, backupBytes.Length) { ContentHash = hash };
        }
    }

    private static bool BackupNameAvailable(string path) =>
        !File.Exists(path) && !File.Exists(path + ".meta");

    private string BuildUniqueBackupPath(string originalFileName, DateTimeOffset createdUtc)
    {
        var stamp = createdUtc.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var candidate = Path.Combine(BackupDirectory, $"{originalFileName}_{stamp}.bak");
        if (BackupNameAvailable(candidate))
        {
            return candidate;
        }

        var milliStamp = createdUtc.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        candidate = Path.Combine(BackupDirectory, $"{originalFileName}_{milliStamp}.bak");
        if (BackupNameAvailable(candidate))
        {
            return candidate;
        }

        var counter = 1;
        while (true)
        {
            var numbered = Path.Combine(BackupDirectory, $"{originalFileName}_{milliStamp}_{counter}.bak");
            if (BackupNameAvailable(numbered))
            {
                return numbered;
            }
            counter++;
        }
    }

    internal static object GetDestinationLock(string path) =>
        DestinationLocks.GetOrAdd(Path.GetFullPath(path), static _ => new object());

    internal static string HashBytes(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    internal static string? GetFileHash(string path)
    {
        try
        {
            return SaveSource.Fingerprint(path);
        }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    private static byte[]? ReadExisting(string path)
    {
        try { return SaveSource.ReadAllBytes(path); }
        catch (FileNotFoundException) { return null; }
        catch (DirectoryNotFoundException) { return null; }
    }

    internal static void CheckHash(string? actual, string? expected)
    {
        if (actual != expected)
            throw new IOException("The save file changed on disk. Reopen the original before saving again.");
    }

    internal static void ValidateStage(
        string stage, string target, SaveFile expected, string hash, bool requireChecksums = true)
    {
        var bytes = File.ReadAllBytes(stage);
        if (HashBytes(bytes) != hash)
            throw new IOException("The staged save does not match the prepared data.");
        RequireCompatible(ReadSave(bytes, target, requireChecksums), expected);
    }

    private static SaveFile ReadSave(byte[] bytes, string name, bool requireChecksums)
    {
        var save = SaveFileLoader.Load(bytes, name).SaveFile;
        if (save is null || (requireChecksums && !save.ChecksumsValid))
            throw new InvalidDataException("The save could not be reopened with the required format and checksums.");
        return save;
    }

    private static void RequireCompatible(SaveFile candidate, SaveFile expected)
    {
        if (candidate.GetType() != expected.GetType() || candidate.Version != expected.Version ||
            candidate.Metadata.HasHeader != expected.Metadata.HasHeader ||
            candidate.Metadata.HasFooter != expected.Metadata.HasFooter)
        {
            throw new InvalidDataException("The save format or emulator container does not match the destination.");
        }
    }

    private static bool IsNameCollision(IOException ex) =>
        (ex.HResult & 0xFFFF) is 17 or 80 or 183;

    private static (string Path, string Hash, string Format, GameVersion Version)? ReadOriginMetadata(string path)
    {
        FileStream stream;
        try { stream = File.OpenRead(path + ".meta"); }
        catch (FileNotFoundException) { return null; }
        using var reader = new BinaryReader(stream);
        if (reader.ReadInt32() != 1)
            throw new InvalidDataException("Unknown backup metadata version.");
        return (reader.ReadString(), reader.ReadString(), reader.ReadString(), (GameVersion)reader.ReadInt32());
    }

    private static (string? Path, string? Game) TryReadOrigin(string path)
    {
        try
        {
            if (ReadOriginMetadata(path) is not { } origin) return default;
            var game = origin.Version switch
            {
                GameVersion.X or GameVersion.Y or GameVersion.AS or GameVersion.OR =>
                    SaveDiscoveryService.GetGameDisplayName(origin.Version, 6),
                GameVersion.SN or GameVersion.MN or GameVersion.US or GameVersion.UM =>
                    SaveDiscoveryService.GetGameDisplayName(origin.Version, 7),
                _ => null,
            };
            return (string.IsNullOrWhiteSpace(origin.Path) ? null : origin.Path, game);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return default;
        }
    }

    private static void WriteBytesAtomically(
        string targetPath, byte[] bytes, bool overwrite, Action<string>? validateStage = null)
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
            WriteStage(tempPath, bytes);

            validateStage?.Invoke(tempPath);
            File.Move(tempPath, fullTarget, overwrite);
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

    internal static void WriteStage(string path, byte[] bytes)
    {
        using var stream = new FileStream(
            path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.WriteThrough);
        stream.Write(bytes);
        stream.Flush(flushToDisk: true);
        if (stream.Length != bytes.Length)
            throw new IOException("The staged file has an unexpected size.");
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
