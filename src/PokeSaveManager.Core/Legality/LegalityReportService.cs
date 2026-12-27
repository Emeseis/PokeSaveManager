using System.Diagnostics;
using PKHeX.Core;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Core.Legality;

public sealed record LegalityReportEntry(
    PokemonSlotRef Slot,
    PKM Pokemon,
    string SpeciesName,
    string Nickname,
    string Location,
    LegalityStatus Status,
    string FirstIssue,
    int Level,
    bool IsShiny,
    string SpritePath);

public sealed record LegalityScanProgress(
    int ScannedCount,
    int CurrentBox,
    int TotalBoxes);

public sealed record LegalityReportSummary(
    IReadOnlyList<LegalityReportEntry> Entries,
    int LegalCount,
    int FishyCount,
    int IllegalCount,
    double ElapsedMs);

/// <summary>Scans Party and Box legality outside the UI thread.</summary>
public sealed class LegalityReportService
{
    public static LegalityAnalysis AnalyzePokemon(PKM pokemon, SaveFile? saveFile = null)
    {
        using var context = new PkhexLegalityContext(saveFile);
        return new LegalityAnalysis(pokemon);
    }

    public static LegalityAnalysis AnalyzeSlot(SaveFile saveFile, PKM pokemon, bool isParty)
    {
        ArgumentNullException.ThrowIfNull(saveFile);
        ArgumentNullException.ThrowIfNull(pokemon);

        using var context = new PkhexLegalityContext(saveFile);
        if (pokemon.GetType() != saveFile.PKMType)
        {
            return new LegalityAnalysis(pokemon);
        }

        var clone = pokemon.Clone();
        saveFile.AdaptToSaveFile(clone, isParty);
        return new LegalityAnalysis(clone);
    }

    public static LegalityReportEntry BuildEntry(SaveSession session, PokemonSlotRef slot, PKM pokemon)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(pokemon);

        var la = AnalyzeSlot(session.SaveFile, pokemon, slot.IsParty);
        var status = LegalityUiHelper.GetStatus(la);
        var speciesNames = GameInfo.Strings.specieslist;
        var speciesName = pokemon.Species < speciesNames.Length && !string.IsNullOrWhiteSpace(speciesNames[pokemon.Species])
            ? speciesNames[pokemon.Species]
            : $"#{pokemon.Species}";

        var nickname = string.IsNullOrWhiteSpace(pokemon.Nickname) ? speciesName : pokemon.Nickname;
        var firstIssue = status == LegalityStatus.Legal
            ? string.Empty
            : LegalityUiHelper.GetFirstIssue(la);

        return new LegalityReportEntry(
            Slot: slot,
            Pokemon: pokemon,
            SpeciesName: speciesName,
            Nickname: nickname,
            Location: slot.DisplayLabel,
            Status: status,
            FirstIssue: firstIssue,
            Level: pokemon.CurrentLevel,
            IsShiny: pokemon.IsShiny,
            SpritePath: SpritePaths.GetPokemonSprite(pokemon));
    }

    public Task<LegalityReportSummary> ScanAsync(
        SaveSession session,
        IProgress<LegalityScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        return Task.Run(() => Scan(session, progress, cancellationToken), cancellationToken);
    }

    public LegalityReportSummary Scan(
        SaveSession session,
        IProgress<LegalityScanProgress>? progress = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(session);
        cancellationToken.ThrowIfCancellationRequested();

        var saveFile = session.SaveFile;
        using var context = new PkhexLegalityContext(saveFile, cancellationToken);
        var sw = Stopwatch.StartNew();

        var entries = new List<LegalityReportEntry>();
        var legal = 0;
        var fishy = 0;
        var illegal = 0;
        var totalBoxes = saveFile.HasBox ? saveFile.BoxCount : 0;

        if (saveFile.HasParty)
        {
            for (var i = 0; i < saveFile.PartyCount; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var pkm = saveFile.GetPartySlotAtIndex(i);
                if (pkm is not { Species: > 0 })
                {
                    continue;
                }

                var entry = BuildEntry(session, PokemonSlotRef.Party(i), pkm);
                entries.Add(entry);
                IncrementCounter(entry.Status, ref legal, ref fishy, ref illegal);
            }
        }

        progress?.Report(new LegalityScanProgress(entries.Count, 0, totalBoxes));

        if (saveFile.HasBox)
        {
            var slotCount = saveFile.BoxSlotCount;
            for (var box = 0; box < saveFile.BoxCount; box++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                for (var slot = 0; slot < slotCount; slot++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var pkm = saveFile.GetBoxSlotAtIndex(box, slot);
                    if (pkm is not { Species: > 0 })
                    {
                        continue;
                    }

                    var entry = BuildEntry(session, PokemonSlotRef.Box(box, slot), pkm);
                    entries.Add(entry);
                    IncrementCounter(entry.Status, ref legal, ref fishy, ref illegal);
                }

                progress?.Report(new LegalityScanProgress(entries.Count, box + 1, totalBoxes));
            }
        }

        sw.Stop();
        return new LegalityReportSummary(entries, legal, fishy, illegal, sw.Elapsed.TotalMilliseconds);
    }

    private static void IncrementCounter(LegalityStatus status, ref int legal, ref int fishy, ref int illegal)
    {
        switch (status)
        {
            case LegalityStatus.Legal:
                legal++;
                break;
            case LegalityStatus.Fishy:
                fishy++;
                break;
            default:
                illegal++;
                break;
        }
    }
}
