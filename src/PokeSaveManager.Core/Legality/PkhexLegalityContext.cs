using PKHeX.Core;

namespace PokeSaveManager.Core.Legality;

// PKHeX stores its trainer and encounter-era settings globally. Enter and dispose on the same thread.
internal sealed class PkhexLegalityContext : IDisposable
{
    internal static readonly object Gate = new();
    private static SaveFile? _activeSave;
    private static SaveFile? _preferredSave;
    private readonly SaveFile? _previousSave;

    internal PkhexLegalityContext(SaveFile? save, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        while (!Monitor.TryEnter(Gate, 25))
            cancellationToken.ThrowIfCancellationRequested();

        _previousSave = _activeSave;
        try
        {
            Set(save);
        }
        catch
        {
            Monitor.Exit(Gate);
            throw;
        }
    }

    internal static void SetActiveSave(SaveFile save) => Volatile.Write(ref _preferredSave, save);

    internal static LegalityAnalysis AnalyzeActive(PKM pokemon)
    {
        if (Monitor.IsEntered(Gate))
            return new LegalityAnalysis(pokemon);

        using var context = new PkhexLegalityContext(Volatile.Read(ref _preferredSave));
        return new LegalityAnalysis(pokemon);
    }

    public void Dispose()
    {
        try
        {
            Set(_previousSave);
        }
        finally
        {
            Monitor.Exit(Gate);
        }
    }

    private static void Set(SaveFile? save)
    {
        if (save is not null)
            ParseSettings.InitFromSaveFileData(save);
        else
        {
            // Standalone PKM files in the app default to cartridge rules.
            ParseSettings.ClearActiveTrainer();
            ParseSettings.AllowEraCartGB = true;
            ParseSettings.AllowEraCartGBA = true;
            ParseSettings.AllowEraSwitchGBA = false;
        }

        _activeSave = save;
    }
}
