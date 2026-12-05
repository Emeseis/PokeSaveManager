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
    DateTimeOffset LastModifiedUtc,
    bool ChecksumsValid);

public sealed class SaveDiscoveryService
{
    private const long MaxSaveSizeBytes = 2 * 1024 * 1024;

    public static readonly IReadOnlyList<SaveSearchRoot> DefaultRgdsSearchRoots =
    [
        new("/storage/emulated/0/ROMs/gba", SavePlatform.Gba),
        new("/storage/emulated/0/Drastic/saves", SavePlatform.Nds),
        new("/storage/emulated/0/ROMs/gb", SavePlatform.Gb),
        new("/storage/emulated/0/ROMs/gbc", SavePlatform.Gbc),
        new("/storage/emulated/0/ROMs/nds", SavePlatform.Nds),
        new("/storage/emulated/0/RetroArch/saves", SavePlatform.Unknown, Recursive: true),
    ];

    private readonly IReadOnlyList<SaveSearchRoot> _searchRoots;

    public SaveDiscoveryService(IReadOnlyList<SaveSearchRoot>? searchRoots = null)
    {
        _searchRoots = searchRoots ?? DefaultRgdsSearchRoots;
    }

    public IReadOnlyList<DiscoveredSave> Discover(CancellationToken cancellationToken = default)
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
                if (!seenPaths.Add(canonicalPath) || IsExcludedPath(canonicalPath, root))
                {
                    continue;
                }

                try
                {
                    var info = new FileInfo(canonicalPath);
                    if (!info.Exists || info.Length <= 0 || info.Length > MaxSaveSizeBytes)
                    {
                        continue;
                    }

                    var loadResult = SaveFileLoader.LoadFromFile(canonicalPath);
                    if (!loadResult.Success || loadResult.SaveFile is not { } saveFile)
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
                        FileSizeBytes: info.Length,
                        LastModifiedUtc: new DateTimeOffset(info.LastWriteTimeUtc, TimeSpan.Zero),
                        ChecksumsValid: saveFile.ChecksumsValid));
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch
                {
                    // Ignore unreadable or transiently locked files during discovery.
                }
            }
        }

        return discovered
            .OrderByDescending(s => s.LastModifiedUtc)
            .ThenBy(s => s.FileName, StringComparer.OrdinalIgnoreCase)
            .ToList();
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
                return !entry.IsDirectory &&
                    SaveFileLoader.SupportedExtensions.Contains(Path.GetExtension(entry.FileName).ToString());
            },
            ShouldRecursePredicate = (ref FileSystemEntry entry) =>
            {
                cancellationToken.ThrowIfCancellationRequested();
                var path = entry.ToFullPath();
                if (IsExcludedPath(path, root))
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
        _ => $"Pokémon (Gen {generation} • {version})",
    };
}
