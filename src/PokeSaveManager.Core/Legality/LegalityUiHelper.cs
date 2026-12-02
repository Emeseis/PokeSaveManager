using PKHeX.Core;

namespace PokeSaveManager.Core.Legality;

public sealed record LegalityCheckLine(
    Severity Severity,
    string Category,
    string Message);

public static class LegalityUiHelper
{
    public static LegalityStatus GetStatus(LegalityAnalysis la)
    {
        ArgumentNullException.ThrowIfNull(la);

        var hasInvalid = la.Results.Any(r => r.Judgement == Severity.Invalid)
                         || !MoveResult.AllValid(la.Info.Moves)
                         || !MoveResult.AllValid(la.Info.Relearn);

        if (hasInvalid)
        {
            return LegalityStatus.Illegal;
        }

        return la.Results.Any(r => r.Judgement == Severity.Fishy)
            ? LegalityStatus.Fishy
            : LegalityStatus.Legal;
    }

    public static string GetFirstIssue(LegalityAnalysis la)
    {
        ArgumentNullException.ThrowIfNull(la);

        foreach (var result in la.Results)
        {
            if (result.Judgement == Severity.Invalid)
            {
                return GetDisplayMessage(la, in result);
            }
        }

        if (!MoveResult.AllValid(la.Info.Moves))
        {
            return "Golpe inválido detectado.";
        }

        if (!MoveResult.AllValid(la.Info.Relearn))
        {
            return "Relearn move inválido detectado.";
        }

        foreach (var result in la.Results)
        {
            if (result.Judgement == Severity.Fishy)
            {
                return GetDisplayMessage(la, in result);
            }
        }

        return string.Empty;
    }

    public static string GetDisplayMessage(LegalityAnalysis la, in CheckResult result, bool verbose = false)
    {
        var ctx = LegalityLocalizationContext.Create(la);
        return GetDisplayMessage(ctx, in result, verbose);
    }

    public static string GetDisplayMessage(LegalityLocalizationContext ctx, in CheckResult result, bool verbose = false)
    {
        var message = ctx.Humanize(in result, verbose);
        if (result.Judgement != Severity.Fishy)
        {
            return message;
        }

        var technicalLabel = ctx.Settings.Description(Severity.Fishy);
        return message.StartsWith(technicalLabel, StringComparison.Ordinal)
            ? $"Warning{message[technicalLabel.Length..]}"
            : message;
    }

    public static string GetStatusLabel(LegalityStatus status) => status switch
    {
        LegalityStatus.Legal => "Legal",
        LegalityStatus.Fishy => "Fishy",
        LegalityStatus.Illegal => "Illegal",
        _ => "Unknown",
    };

    public static string GetEncounterSummary(LegalityAnalysis la)
    {
        ArgumentNullException.ThrowIfNull(la);
        var enc = la.EncounterMatch;
        if (enc is null)
        {
            return "Encontro: Não identificado";
        }

        return $"Encontro: {enc.LongName} ({enc.Version}, Lv.{enc.LevelMin}–{enc.LevelMax})";
    }

    public static IReadOnlyList<LegalityCheckLine> GetAllCheckLines(
        LegalityAnalysis la,
        PKM pokemon,
        bool verbose = true)
    {
        ArgumentNullException.ThrowIfNull(la);
        ArgumentNullException.ThrowIfNull(pokemon);

        var ctx = LegalityLocalizationContext.Create(la);
        var lines = new List<LegalityCheckLine>(la.Results.Count + 4);

        var moveNames = GameInfo.Strings.movelist;
        for (var i = 0; i < la.Info.Moves.Length; i++)
        {
            var moveId = pokemon.GetMove(i);
            if (moveId == 0)
            {
                continue;
            }

            var moveRes = la.Info.Moves[i];
            var moveName = moveId < moveNames.Length ? moveNames[moveId] : $"#{moveId}";
            var severity = moveRes.Valid ? Severity.Valid : Severity.Invalid;
            var msg = moveRes.Valid
                ? $"Move {i + 1} ({moveName}): Válido"
                : $"Move {i + 1} ({moveName}): Inválido ({moveRes.Info.Method})";
            lines.Add(new LegalityCheckLine(severity, "Moves", msg));
        }

        foreach (var result in la.Results)
        {
            lines.Add(new LegalityCheckLine(
                result.Judgement,
                result.Identifier.ToString(),
                GetDisplayMessage(ctx, in result, verbose)));
        }

        return lines
            .OrderByDescending(l => l.Severity == Severity.Invalid)
            .ThenByDescending(l => l.Severity == Severity.Fishy)
            .ToList();
    }
}
