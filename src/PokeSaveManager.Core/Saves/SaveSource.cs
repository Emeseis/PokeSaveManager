namespace PokeSaveManager.Core.Saves;

/// <summary>Shared source for discovery, sessions, safety copies and conflict checks.</summary>
public static class SaveSource
{
    internal const string StorageRoot = "/storage/emulated/0";
    internal const int MaxBytes = 2 * 1024 * 1024;

    private sealed record DirectSource(string Directory, Func<string, byte[]> Read);
    private static DirectSource? _direct;

    public static void ConfigureNanoReader(Func<string, byte[]> read) => ConfigureDirect(StorageRoot, read);

    internal static void ConfigureDirect(string directory, Func<string, byte[]> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        if (Interlocked.CompareExchange(ref _direct, new(directory, read), null) is not null)
            throw new InvalidOperationException("The direct save reader is already configured.");
    }

    internal static bool UsesDirectRead(string path) =>
        _direct is { } direct && IsNanoSave(direct.Directory, path);

    // The MediaStore lookup and the direct reader must agree on the public storage path.
    internal static string NormalizeStorageAlias(string fullPath) =>
        fullPath.StartsWith("/sdcard/", StringComparison.Ordinal)
            ? StorageRoot + fullPath["/sdcard".Length..] : fullPath;

    internal static bool IsNanoSave(string storageRoot, string path)
    {
        if (!Path.IsPathFullyQualified(path)) return false;
        var full = NormalizeStorageAlias(Path.GetFullPath(path));

        var relative = Path.GetRelativePath(storageRoot, full).Replace('\\', '/');
        if (relative.StartsWith("../", StringComparison.Ordinal) || Path.IsPathRooted(relative) ||
            relative.Contains("/Drastic/backup/", StringComparison.OrdinalIgnoreCase))
            return false;

        // Azahar can relocate its data directory. Never identify a save by "main" alone.
        if (Path.GetFileName(full) == "main")
        {
            var marker = Path.DirectorySeparatorChar + Path.Combine("sdmc", "Nintendo 3DS") + Path.DirectorySeparatorChar;
            var index = full.LastIndexOf(marker, StringComparison.OrdinalIgnoreCase);
            return index >= 0 && SaveDiscoveryService.IsAzaharPath(full[..(index + marker.Length)], full, file: true);
        }

        if (!SaveFileLoader.SupportedExtensions.Contains(Path.GetExtension(full))) return false;
        if (relative.StartsWith("RetroArch/saves/", StringComparison.OrdinalIgnoreCase)) return true;

        var directory = Path.GetDirectoryName(relative)?.Replace('\\', '/');
        return directory?.ToLowerInvariant() is "drastic-nano/saves" or "roms/gb" or "roms/gbc" or "roms/gba";
    }

    internal static byte[] ReadAllBytes(string path)
    {
        if (!UsesDirectRead(path)) return File.ReadAllBytes(path);

        // Reopen independently. The emulator can rewrite an existing file without
        // changing its length or the modification time visible through FUSE.
        var read = _direct!.Read;
        var first = read(path);
        if (first.Length is 0 or > MaxBytes || !first.AsSpan().SequenceEqual(read(path)))
            throw new IOException("The save changed during reading. Close the emulator and refresh.");
        if (Path.GetFileName(path) == "main" && !ThreeDsSave.IsCandidateSize(first.Length))
            throw new InvalidDataException("Unexpected 3DS save size.");
        return first;
    }

    public static string Fingerprint(string path)
    {
        if (UsesDirectRead(path)) return SaveBackupService.HashBytes(ReadAllBytes(path));
        using var input = File.OpenRead(path);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(input));
    }
}
