using System.IO.Enumeration;
using PKHeX.Core;

namespace PokeSaveManager.Core.Saves;

public enum SavePlatform
{
    Unknown = 0,
    Gb = 1,
    Gbc = 2,
    Gba = 3,
    Nds = 4,
    ThreeDs = 5,
}

public sealed record SaveSearchRoot(
    string DirectoryPath,
    SavePlatform DefaultPlatform,
    bool Recursive = false,
    IReadOnlyList<string>? ExcludedSubdirectories = null);

public sealed record DiscoveredSave(
    string FilePath,
    string FileName,
    SavePlatform Platform,
    byte Generation,
    GameVersion Version,
    string GameDisplayName,
    string TrainerName,
    string PlayTimeDisplay,
    long FileSizeBytes,
    DateTimeOffset? LastModifiedUtc,
    bool ChecksumsValid)
{
    public bool IsThreeDs => Platform == SavePlatform.ThreeDs;
}

/// <summary>File content and modification time obtained from the same read-only descriptor.</summary>
public sealed record SaveTimestampSample(byte[] Content, DateTimeOffset ModifiedUtc);

public sealed class SaveDiscoveryService
{
    private const long MaxSaveSizeBytes = SaveSource.MaxBytes;

    public static readonly IReadOnlyList<SaveSearchRoot> DefaultRgdsSearchRoots =
    [
        new("/storage/emulated/0/azahar-nano/sdmc/Nintendo 3DS", SavePlatform.ThreeDs, Recursive: true),
        new("/storage/emulated/0/drastic-nano/saves", SavePlatform.Nds),
        new("/storage/emulated/0/Drastic/saves", SavePlatform.Nds),
        new("/storage/emulated/0/ROMs/gb", SavePlatform.Gb),
        new("/storage/emulated/0/ROMs/gba", SavePlatform.Gba),
        new("/storage/emulated/0/ROMs/gbc", SavePlatform.Gbc),
        new("/storage/emulated/0/ROMs/nds", SavePlatform.Nds),
        new("/storage/emulated/0/RetroArch/saves", SavePlatform.Unknown, Recursive: true),
    ];

    private readonly IReadOnlyList<SaveSearchRoot> _searchRoots;

    private readonly Func<string, int, CancellationToken, SaveTimestampSample?>? _readTimestamp;

    public SaveDiscoveryService(IReadOnlyList<SaveSearchRoot>? searchRoots = null,
        Func<string, int, CancellationToken, SaveTimestampSample?>? readTimestamp = null)
    {
        _readTimestamp = readTimestamp;
        _searchRoots = searchRoots ?? DefaultRgdsSearchRoots;
    }

    public IReadOnlyList<DiscoveredSave> Discover(
        CancellationToken cancellationToken = default, Action? directReadFailed = null)
    {
        var pathComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal;

        var seenPaths = new HashSet<string>(pathComparer);
        var discovered = new List<DiscoveredSave>();

        foreach (var root in _searchRoots)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(root.DirectoryPath) || !Directory.Exists(root.DirectoryPath))
            {
                continue;
            }

            foreach (var filePath in EnumerateCandidateFiles(root, cancellationToken))
            {
                cancellationToken.ThrowIfCancellationRequested();

                var canonicalPath = Path.GetFullPath(filePath);
                var key = SaveSource.NormalizeStorageAlias(canonicalPath);
                if (IsExcludedPath(canonicalPath, root) || !seenPaths.Add(key))
                {
                    continue;
                }

                try
                {
                    var info = new FileInfo(canonicalPath);
                    var direct = SaveSource.UsesDirectRead(canonicalPath);
                    if (!direct && (!info.Exists || info.Length <= 0 || info.Length > MaxSaveSizeBytes))
                    {
                        continue;
                    }

                    if (!direct && root.DefaultPlatform == SavePlatform.ThreeDs && !ThreeDsSave.IsCandidateSize(info.Length))
                        continue;

                    var snapshot = direct ? SaveSource.ReadAllBytes(canonicalPath) : null;
                    // PKHeX may mutate its input. Capture the original identity before parsing.
                    var sourceHash = snapshot is not null && _readTimestamp is not null
                        ? SaveBackupService.HashBytes(snapshot) : null;
                    var saveFile = snapshot is not null
                        ? SaveFileLoader.Load(snapshot, canonicalPath).SaveFile
                        : root.DefaultPlatform == SavePlatform.ThreeDs
                            ? ThreeDsSave.ReadFile(canonicalPath)
                            : SaveFileLoader.LoadFromFile(canonicalPath).SaveFile;
                    if (saveFile is null || (saveFile.Generation >= 6 && root.DefaultPlatform != SavePlatform.ThreeDs))
                    {
                        continue;
                    }

                    var platform = ResolvePlatform(saveFile.Generation, root.DefaultPlatform);
                    discovered.Add(new DiscoveredSave(
                        FilePath: canonicalPath,
                        FileName: info.Name,
                        Platform: platform,
                        Generation: saveFile.Generation,
                        Version: saveFile.Version,
                        GameDisplayName: GetGameDisplayName(saveFile.Version, saveFile.Generation),
                        TrainerName: string.IsNullOrWhiteSpace(saveFile.OT) ? "—" : saveFile.OT,
                        PlayTimeDisplay: saveFile.PlayTimeString,
                        FileSizeBytes: snapshot?.LongLength ?? info.Length,
                        LastModifiedUtc: snapshot is null
                            ? new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero)
                            : GetVerifiedTime(key, snapshot.Length, sourceHash, cancellationToken),
                        ChecksumsValid: saveFile.ChecksumsValid));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (InvalidDataException)
                {
                    // Other games can also have a file named main.
                }
                catch
                {
                    // Keep scanning other games, but never substitute cached data.
                    if (SaveSource.UsesDirectRead(canonicalPath))
                        directReadFailed?.Invoke();
                }
            }
        }

        return discovered
            .OrderByDescending(s => s.LastModifiedUtc)
            .ThenBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private DateTimeOffset? GetVerifiedTime(string path, int size, string? sourceHash, CancellationToken token)
    {
        if (_readTimestamp is null || sourceHash is null) return null;
        try
        {
            token.ThrowIfCancellationRequested();
            var sample = _readTimestamp(path, size, token);
            token.ThrowIfCancellationRequested();
            if (sample is null || sample.Content.Length != size || sample.ModifiedUtc <= DateTimeOffset.UnixEpoch ||
                SaveBackupService.HashBytes(sample.Content) != sourceHash)
                return null;
            return sample.ModifiedUtc.ToUniversalTime();
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // A metadata provider failure must not hide an otherwise readable save.
            return null;
        }
    }

    internal static IEnumerable<string> EnumerateCandidateFiles(
        SaveSearchRoot root, CancellationToken cancellationToken, Action<string>? visitingDirectory = null)
    {
        var directory = Path.GetFullPath(root.DirectoryPath);
        if (IsExcludedPath(directory, root))
            yield break;

        var options = new EnumerationOptions
        {
            RecurseSubdirectories = root.Recursive,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
        };
        visitingDirectory?.Invoke(directory);
        var files = new FileSystemEnumerable<string>(
            directory, (ref FileSystemEntry entry) => entry.ToFullPath(), options)
        {
            ShouldIncludePredicate = (ref FileSystemEntry entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (root.DefaultPlatform == SavePlatform.ThreeDs)
                    return !entry.IsDirectory && entry.FileName.SequenceEqual("main") &&
                        IsAzaharPath(directory, entry.ToFullPath(), file: true);
                return !entry.IsDirectory &&
                    SaveFileLoader.SupportedExtensions.Contains(Path.GetExtension(entry.FileName).ToString());
            },
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = entry.ToFullPath();
                if (IsExcludedPath(path, root) || (root.DefaultPlatform == SavePlatform.ThreeDs &&
                    !IsAzaharPath(directory, path, file: false)))
                    return false;
                visitingDirectory?.Invoke(path);
                return true;
            },
        };

        using var enumerator = files.GetEnumerator();
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path;
            try
            {
                if (!enumerator.MoveNext())
                    yield break;
                path = enumerator.Current;
            }
            catch (IOException) { yield break; }
            catch (UnauthorizedAccessException) { yield break; }
            yield return path;
        }
    }

    // Only descend into ID0/ID1/title/00040000/<title>/data/00000001.
    internal static bool IsAzaharPath(string root, string path, bool file)
    {
        var parts = Path.GetRelativePath(root, path).Split(Path.DirectorySeparatorChar);
        if (file ? parts.Length != 8 : parts.Length > 7) return false;
        for (var i = 0; i < parts.Length; i++)
        {
            var part = parts[i];
            var valid = i switch
            {
                0 or 1 => part.Length == 32 && part.All(char.IsAsciiHexDigit),
                2 => part == "title",
                3 => part == "00040000",
                4 => part.Length == 8 && part.All(char.IsAsciiHexDigit),
                5 => part == "data",
                6 => part == "00000001",
                _ => part == "main",
            };
            if (!valid) return false;
        }
        return true;
    }

    private static bool IsExcludedPath(string fullPath, SaveSearchRoot root)
    {
        var normalized = fullPath.Replace('\\', '/');

        // Never scan DraStic backup snapshots.
        if (normalized.Contains("/Drastic/backup/", StringComparison.OrdinalIgnoreCase) ||
            normalized.EndsWith("/Drastic/backup", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (root.ExcludedSubdirectories is not { Count: > 0 })
        {
            return false;
        }

        foreach (var excluded in root.ExcludedSubdirectories)
        {
            if (string.IsNullOrWhiteSpace(excluded))
            {
                continue;
            }

            var normExcluded = excluded.Replace('\\', '/').TrimEnd('/');
            if (normalized.StartsWith(normExcluded + "/", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(normalized, normExcluded, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static SavePlatform ResolvePlatform(byte generation, SavePlatform fallback) => generation switch
    {
        1 => SavePlatform.Gb,
        2 => SavePlatform.Gbc,
        3 => SavePlatform.Gba,
        4 or 5 => SavePlatform.Nds,
        _ => fallback,
    };

    public static string GetGameDisplayName(GameVersion version, byte generation) => version switch
    {
        GameVersion.RD => "Pokémon Red",
        GameVersion.BU => "Pokémon Blue",
        GameVersion.GN => "Pokémon Green",
        GameVersion.YW => "Pokémon Yellow",
        GameVersion.RB => "Pokémon Red / Blue",
        GameVersion.RBY => "Pokémon Red / Blue / Yellow",
        GameVersion.GD => "Pokémon Gold",
        GameVersion.SI => "Pokémon Silver",
        GameVersion.C => "Pokémon Crystal",
        GameVersion.GS => "Pokémon Gold / Silver",
        GameVersion.GSC => "Pokémon Gold / Silver / Crystal",
        GameVersion.R => "Pokémon Ruby",
        GameVersion.S => "Pokémon Sapphire",
        GameVersion.E => "Pokémon Emerald",
        GameVersion.FR => "Pokémon FireRed",
        GameVersion.LG => "Pokémon LeafGreen",
        GameVersion.CXD => "Pokémon Colosseum / XD",
        GameVersion.FRLG => "Pokémon FireRed / LeafGreen",
        GameVersion.RS => "Pokémon Ruby / Sapphire",
        GameVersion.RSE => "Pokémon Ruby / Sapphire / Emerald",
        GameVersion.D => "Pokémon Diamond",
        GameVersion.P => "Pokémon Pearl",
        GameVersion.Pt => "Pokémon Platinum",
        GameVersion.HG => "Pokémon HeartGold",
        GameVersion.SS => "Pokémon SoulSilver",
        GameVersion.DP => "Pokémon Diamond / Pearl",
        GameVersion.DPPt => "Pokémon D/P/Pt",
        GameVersion.HGSS => "Pokémon HG/SS",
        GameVersion.B => "Pokémon Black",
        GameVersion.W => "Pokémon White",
        GameVersion.B2 => "Pokémon Black 2",
        GameVersion.W2 => "Pokémon White 2",
        GameVersion.BW => "Pokémon Black / White",
        GameVersion.B2W2 => "Pokémon Black 2 / White 2",
        GameVersion.X => "Pokémon X",
        GameVersion.Y => "Pokémon Y",
        GameVersion.OR => "Pokémon Omega Ruby",
        GameVersion.AS => "Pokémon Alpha Sapphire",
        GameVersion.SN => "Pokémon Sun",
        GameVersion.MN => "Pokémon Moon",
        GameVersion.US => "Pokémon Ultra Sun",
        GameVersion.UM => "Pokémon Ultra Moon",
        _ => $"Pokémon (Gen {generation} • {version})",
    };
}
