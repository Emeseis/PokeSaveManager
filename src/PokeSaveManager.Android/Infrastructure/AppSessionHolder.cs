using PKHeX.Core;
using Android.Util;
using PokeSaveManager.Core.Bank;
using PokeSaveManager.Core.Batch;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Encounters;
using PokeSaveManager.Core.Feebas;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.MysteryGifts;
using PokeSaveManager.Core.Pokedex;
using PokeSaveManager.Core.Records;
using PokeSaveManager.Core.Rtc;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Android.Infrastructure;

public static class AppSessionHolder
{
    public static SaveDiscoveryService DiscoveryService { get; } = new(readTimestamp: MediaStoreSaveTime.Read);
    public static SaveBackupService BackupService { get; } = new();
    public static PokemonBankService BankService { get; } = new();
    public static PokedexService PokedexService { get; } = new();
    public static SearchService SearchService { get; } = new();
    public static EncounterService EncounterService { get; } = new();
    public static MysteryGiftService MysteryGiftService { get; } = new();
    public static BatchEditorService BatchEditorService { get; } = new();
    public static RtcService RtcService { get; } = new();
    public static FeebasService FeebasService { get; } = new();
    public static RecordsService RecordsService { get; } = new();

    public static SaveSession? CurrentSession { get; private set; }
    public static global::Android.Net.Uri? CurrentSafUri { get; private set; }
    public static int CurrentBoxIndex { get; set; }
    public static PokemonSlotRef? SelectedSlot { get; set; }
    public static IReadOnlyList<DiscoveredSave> LastDiscoveredSaves { get; set; } = [];
    public static long? PendingBankFocusEntryId { get; set; }

    public static SaveSession? SecondarySession { get; private set; }
    public static global::Android.Net.Uri? SecondarySafUri { get; private set; }
    public static int SecondaryBoxIndex { get; set; }
    public static PokemonSlotRef? SecondarySelectedSlot { get; set; }

    public static PokemonEditorModel? ActiveEditor { get; private set; }
    public static PokemonSlotRef? ActiveEditorSlot { get; private set; }
    public static bool IsBusyMutatingSession { get; set; }
    public static bool HasPendingTrade { get; private set; }

    public static event Action? SessionStateChanged;
    public static event Action? SecondarySessionStateChanged;
    public static event Action? EditorPokemonChanged;
    public static event Action? EditorLegalityChanged;
    private static LegalityAnalysis? _editorLegality;
    private static bool _requestedEditorLegality;
    private static int _editorRevision;

    public static LegalityAnalysis? GetEditorLegality()
    {
        if (!_requestedEditorLegality && ActiveEditor is { } editor)
        {
            _requestedEditorLegality = true;
            _ = AnalyzeEditorAsync(editor, _editorRevision);
        }
        return _editorLegality;
    }

    private static async Task AnalyzeEditorAsync(PokemonEditorModel editor, int revision)
    {
        try
        {
            var pokemon = editor.Pokemon.Clone();
            var save = CurrentSession?.SaveFile;
            var analysis = await Task.Run(() => LegalityReportService.AnalyzePokemon(pokemon, save));
            if (ReferenceEquals(ActiveEditor, editor) && revision == _editorRevision)
            {
                _editorLegality = analysis;
                EditorLegalityChanged?.Invoke();
            }
        }
        catch (Exception ex)
        {
            Log.Warn("PokeSaveManager", $"Editor legality check failed. {ex}");
        }
    }

    private static void InvalidateEditorLegality()
    {
        _editorRevision++;
        _editorLegality = null;
        _requestedEditorLegality = false;
    }

    public static void SetSession(SaveSession session, global::Android.Net.Uri? safUri = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        session.ApplyParseSettings();
        CurrentSession = session;
        CurrentSafUri = safUri;
        CurrentBoxIndex = 0;
        SelectedSlot = session.PartyCount > 0
            ? PokemonSlotRef.Party(0)
            : PokemonSlotRef.Box(0, 0);

        NotifySessionStateChanged();
    }

    public static void SetSecondarySession(SaveSession session, global::Android.Net.Uri? safUri = null)
    {
        ArgumentNullException.ThrowIfNull(session);

        SecondarySession = session;
        SecondarySafUri = safUri;
        SecondaryBoxIndex = 0;
        SecondarySelectedSlot = session.PartyCount > 0
            ? PokemonSlotRef.Party(0)
            : PokemonSlotRef.Box(0, 0);

        NotifySecondarySessionStateChanged();
    }

    public static void ClearSecondarySession()
    {
        SecondarySession = null;
        SecondarySafUri = null;
        SecondaryBoxIndex = 0;
        SecondarySelectedSlot = null;
        NotifySecondarySessionStateChanged();
    }

    public static void PublishTrade(SaveSession a, SaveSession b)
    {
        CurrentSession = a;
        SecondarySession = b;
        HasPendingTrade = true;
        NotifySessionStateChanged();
        NotifySecondarySessionStateChanged();
    }

    public static void PublishEditedSession(SaveSession session)
    {
        CurrentSession = session;
        NotifySessionStateChanged();
    }

    internal static void RestoreDraft(
        SaveSession? primary, global::Android.Net.Uri? primaryUri,
        SaveSession? secondary, global::Android.Net.Uri? secondaryUri,
        bool pendingTrade, PokemonEditorModel? editor, PokemonSlotRef? slot)
    {
        HasPendingTrade = pendingTrade;
        if (primary is not null) SetSession(primary, primaryUri);
        if (secondary is not null) SetSecondarySession(secondary, secondaryUri);
        InvalidateEditorLegality();
        ActiveEditor = editor;
        ActiveEditorSlot = slot;
    }

    internal static void DiscardOpenSessions()
    {
        HasPendingTrade = false;
        CurrentSession = null;
        CurrentSafUri = null;
        EndEdit();
        ClearSecondarySession();
    }

    public static void CompleteTradeSave()
    {
        HasPendingTrade = false;
        NotifySessionStateChanged();
        NotifySecondarySessionStateChanged();
    }

    public static void BeginEdit(SaveSession session, PokemonSlotRef slot)
    {
        ArgumentNullException.ThrowIfNull(session);
        InvalidateEditorLegality();
        ActiveEditor = new PokemonEditorModel(session.SaveFile, session.GetSlot(slot));
        ActiveEditorSlot = slot;
    }

    public static void EndEdit()
    {
        InvalidateEditorLegality();
        ActiveEditor = null;
        ActiveEditorSlot = null;
    }

    public static void NotifySessionStateChanged() => SessionStateChanged?.Invoke();

    public static void NotifySecondarySessionStateChanged() => SecondarySessionStateChanged?.Invoke();

    public static void NotifyEditorPokemonChanged()
    {
        InvalidateEditorLegality();
        EditorPokemonChanged?.Invoke();
    }
}
