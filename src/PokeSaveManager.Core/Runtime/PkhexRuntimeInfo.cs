using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using PKHeX.Core;

namespace PokeSaveManager.Core.Runtime;

public sealed record PkhexRuntimeSnapshot(
    string PkhexVersion,
    string ProcessArchitecture,
    string FrameworkDescription,
    int TotalSpeciesCount,
    int SupportedGen1To5SpeciesCount,
    int MoveCount,
    int ItemCount,
    int NatureCount,
    string SampleSpeciesSummary,
    bool SamplePkmChecksumValid,
    long ElapsedMilliseconds);

public static class PkhexRuntimeInfo
{
    public const int MaxGen1To5SpeciesId = 649;
    public const int MaxSupportedSpeciesId = 807;

    private static PkhexRuntimeSnapshot? _cachedSnapshot;

    public static PkhexRuntimeSnapshot EnsureInitialized() =>
        _cachedSnapshot ??= InitializeAndProbe();

    public static PkhexRuntimeSnapshot InitializeAndProbe()
    {
        var sw = Stopwatch.StartNew();

        var strings = GameInfo.GetStrings("en");
        GameInfo.Strings = strings;

        var pkhexAsm = typeof(PKM).Assembly;
        var infoVersion = pkhexAsm
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
            .InformationalVersion;
        var pkhexVersion = !string.IsNullOrWhiteSpace(infoVersion)
            ? infoVersion.Split('+')[0]
            : pkhexAsm.GetName().Version?.ToString() ?? "unknown";

        var speciesList = strings.specieslist;
        var sampleSummary =
            $"#001 {GetSpeciesName(speciesList, (ushort)Species.Bulbasaur)} • " +
            $"#384 {GetSpeciesName(speciesList, (ushort)Species.Rayquaza)} • " +
            $"#493 {GetSpeciesName(speciesList, (ushort)Species.Arceus)} • " +
            $"#649 {GetSpeciesName(speciesList, (ushort)Species.Genesect)}";

        var samplePkm = new PK3
        {
            Species = (ushort)Species.Pikachu,
            CurrentLevel = 50,
            TID16 = 12345,
            OriginalTrainerName = "RGDS",
        };
        samplePkm.RefreshChecksum();

        sw.Stop();

        return new PkhexRuntimeSnapshot(
            PkhexVersion: pkhexVersion,
            ProcessArchitecture: RuntimeInformation.ProcessArchitecture.ToString(),
            FrameworkDescription: RuntimeInformation.FrameworkDescription,
            TotalSpeciesCount: (int)Species.MAX_COUNT - 1,
            SupportedGen1To5SpeciesCount: MaxGen1To5SpeciesId,
            MoveCount: Math.Max(0, strings.movelist.Length - 1),
            ItemCount: Math.Max(0, strings.itemlist.Length - 1),
            NatureCount: strings.natures.Length,
            SampleSpeciesSummary: sampleSummary,
            SamplePkmChecksumValid: samplePkm.ChecksumValid,
            ElapsedMilliseconds: sw.ElapsedMilliseconds);
    }

    private static string GetSpeciesName(IReadOnlyList<string> speciesList, ushort speciesId) =>
        speciesId < speciesList.Count ? speciesList[speciesId] : $"#{speciesId}";
}
