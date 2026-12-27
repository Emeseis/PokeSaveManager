using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.MysteryGifts;
using PokeSaveManager.Core.Runtime;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;
using OperationCanceledException = System.OperationCanceledException;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class MysteryGiftFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnBack;
    private TextView? _btnTabEvents;
    private TextView? _btnTabSaveCards;
    private TextView? _btnImportSaf;
    private TextView? _btnQuickFilter;

    private LinearLayout? _llEventFilters;
    private TextView? _btnFilterGen;
    private TextView? _btnFilterSpecies;
    private TextView? _btnFilterKind;
    private TextView? _btnFilterText;

    private TextView? _tvStatus;
    private ProgressBar? _pbProgress;
    private RecyclerView? _rvEvents;
    private RecyclerView? _rvSaveCards;
    private TextView? _tvEmpty;

    private MysteryEventAdapter? _eventsAdapter;
    private SaveCardSlotAdapter? _saveCardsAdapter;

    private bool _showingSaveCards;
    private int? _genFilter;
    private ushort? _speciesFilter;
    private string? _speciesLabel;
    private bool _entityOnly = true;
    private string _textFilter = string.Empty;
    private CancellationTokenSource? _eventQuery;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_mystery_gift, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnMgBack);
        _btnTabEvents = view.FindViewById<TextView>(Resource.Id.btnMgTabEvents);
        _btnTabSaveCards = view.FindViewById<TextView>(Resource.Id.btnMgTabSaveCards);
        _btnImportSaf = view.FindViewById<TextView>(Resource.Id.btnMgImportSaf);
        _btnQuickFilter = view.FindViewById<TextView>(Resource.Id.btnMgQuickFilter);

        _llEventFilters = view.FindViewById<LinearLayout>(Resource.Id.llMgEventFilters);
        _btnFilterGen = view.FindViewById<TextView>(Resource.Id.btnMgFilterGen);
        _btnFilterSpecies = view.FindViewById<TextView>(Resource.Id.btnMgFilterSpecies);
        _btnFilterKind = view.FindViewById<TextView>(Resource.Id.btnMgFilterKind);
        _btnFilterText = view.FindViewById<TextView>(Resource.Id.btnMgFilterText);

        _tvStatus = view.FindViewById<TextView>(Resource.Id.tvMgStatus);
        _pbProgress = view.FindViewById<ProgressBar>(Resource.Id.pbMgProgress);
        _rvEvents = view.FindViewById<RecyclerView>(Resource.Id.rvMgEvents);
        _rvSaveCards = view.FindViewById<RecyclerView>(Resource.Id.rvMgSaveCards);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvMgEmpty);

        var openSave = AppSessionHolder.CurrentSession?.SaveFile;
        if (openSave is not null)
        {
            _genFilter = openSave.Generation;
        }

        _eventsAdapter = new MysteryEventAdapter(OnEventRowClicked);
        _saveCardsAdapter = new SaveCardSlotAdapter(OnSaveCardSlotClicked);

        if (_rvEvents is not null && Context is not null)
        {
            _rvEvents.SetLayoutManager(new LinearLayoutManager(Context));
            _rvEvents.SetItemAnimator(null);
            _rvEvents.SetAdapter(_eventsAdapter);
        }

        if (_rvSaveCards is not null && Context is not null)
        {
            _rvSaveCards.SetLayoutManager(new LinearLayoutManager(Context));
            _rvSaveCards.SetItemAnimator(null);
            _rvSaveCards.SetAdapter(_saveCardsAdapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnTabEvents is not null) _btnTabEvents.Click += (_, _) => SwitchMode(showSaveCards: false);
        if (_btnTabSaveCards is not null) _btnTabSaveCards.Click += (_, _) => SwitchMode(showSaveCards: true);
        if (_btnImportSaf is not null) _btnImportSaf.Click += (_, _) => LaunchSafImport();
        if (_btnQuickFilter is not null) _btnQuickFilter.Click += (_, _) =>
        {
            if (_showingSaveCards)
            {
                RefreshSaveCards();
            }
            else
            {
                OpenTextFilterDialog();
            }
        };

        if (_btnFilterGen is not null) _btnFilterGen.Click += (_, _) => CycleGenFilter();
        if (_btnFilterSpecies is not null) _btnFilterSpecies.Click += (_, _) => OpenSpeciesPicker();
        if (_btnFilterKind is not null) _btnFilterKind.Click += (_, _) =>
        {
            _entityOnly = !_entityOnly;
            UpdateFilterLabels();
            _ = RefreshEventDbAsync();
        };
        if (_btnFilterText is not null) _btnFilterText.Click += (_, _) => OpenTextFilterDialog();

        UpdateModeUi();
        UpdateFilterLabels();
        _ = RefreshEventDbAsync();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsCancel(keyCode) && _eventQuery is { IsCancellationRequested: false } query)
        {
            query.Cancel();
            return true;
        }
        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            SwitchMode(showSaveCards: false);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            SwitchMode(showSaveCards: true);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            LaunchSafImport();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            if (_showingSaveCards)
            {
                RefreshSaveCards();
            }
            else
            {
                OpenTextFilterDialog();
            }
            return true;
        }

        return false;
    }

    private void SwitchMode(bool showSaveCards)
    {
        _eventQuery?.Cancel();
        _showingSaveCards = showSaveCards;
        UpdateModeUi();
        if (_showingSaveCards)
        {
            RefreshSaveCards();
        }
        else
        {
            _ = RefreshEventDbAsync();
        }
    }

    private void UpdateModeUi()
    {
        if (Context is null)
        {
            return;
        }

        SetPill(_btnTabEvents, !_showingSaveCards);
        SetPill(_btnTabSaveCards, _showingSaveCards);

        if (_llEventFilters is not null)
        {
            _llEventFilters.Visibility = _showingSaveCards ? ViewStates.Gone : ViewStates.Visible;
        }
        if (_rvEvents is not null)
        {
            _rvEvents.Visibility = _showingSaveCards ? ViewStates.Gone : ViewStates.Visible;
        }
        if (_rvSaveCards is not null)
        {
            _rvSaveCards.Visibility = _showingSaveCards ? ViewStates.Visible : ViewStates.Gone;
        }
        if (_btnQuickFilter is not null)
        {
            _btnQuickFilter.Text = _showingSaveCards ? "Refresh (Y)" : "Filter (Y)";
        }
    }

    private void UpdateFilterLabels()
    {
        if (_btnFilterGen is not null)
        {
            _btnFilterGen.Text = _genFilter.HasValue ? $"Gen: G{_genFilter.Value}" : "Gen: All";
        }
        if (_btnFilterSpecies is not null)
        {
            _btnFilterSpecies.Text = _speciesLabel is null ? "Species: Any" : $"Sp: {_speciesLabel}";
        }
        if (_btnFilterKind is not null)
        {
            _btnFilterKind.Text = _entityOnly ? "Kind: Pokémon" : "Kind: All Cards";
        }
        if (_btnFilterText is not null)
        {
            _btnFilterText.Text = string.IsNullOrWhiteSpace(_textFilter) ? "Text: Any" : $"\"{_textFilter}\"";
        }
    }

    private void CycleGenFilter()
    {
        _genFilter = _genFilter switch
        {
            null => 1,
            >= 1 and < 7 => _genFilter + 1,
            _ => null,
        };
        UpdateFilterLabels();
        _ = RefreshEventDbAsync();
    }

    private void OpenSpeciesPicker()
    {
        if (Context is null)
        {
            return;
        }

        PkhexRuntimeInfo.EnsureInitialized();
        var names = GameInfo.Strings.specieslist;
        var options = new List<PickerOption>(PkhexRuntimeInfo.MaxSupportedSpeciesId + 1)
        {
            new(0, "Any Species"),
        };
        for (var i = 1; i <= PkhexRuntimeInfo.MaxSupportedSpeciesId && i < names.Length; i++)
        {
            if (!string.IsNullOrWhiteSpace(names[i]))
            {
                options.Add(new PickerOption(i, names[i]));
            }
        }

        SearchablePickerDialog.Show(Context, "Filter Event Species", options, _speciesFilter ?? 0, chosen =>
        {
            if (chosen.Id == 0)
            {
                _speciesFilter = null;
                _speciesLabel = null;
            }
            else
            {
                _speciesFilter = (ushort)chosen.Id;
                _speciesLabel = chosen.Name;
            }
            UpdateFilterLabels();
            _ = RefreshEventDbAsync();
        });
    }

    private void OpenTextFilterDialog()
    {
        if (Context is not { } context)
        {
            return;
        }

        var input = new EditText(context)
        {
            Text = _textFilter,
            Hint = "Title, species, card ID...",
        };
        input.SetSingleLine(true);

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle("Filter Events");
        builder.SetView(input);
        builder.SetPositiveButton("Apply", (_, _) =>
        {
            _textFilter = input.Text?.Trim() ?? string.Empty;
            UpdateFilterLabels();
            _ = RefreshEventDbAsync();
        });
        builder.SetNeutralButton("Clear", (_, _) =>
        {
            _textFilter = string.Empty;
            UpdateFilterLabels();
            _ = RefreshEventDbAsync();
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private async Task RefreshEventDbAsync()
    {
        if (View is not { } view) return;
        _eventQuery?.Cancel();
        using var operation = new CancellationTokenSource();
        _eventQuery = operation;
        if (_pbProgress is not null) _pbProgress.Visibility = ViewStates.Visible;
        if (_tvStatus is not null) _tvStatus.Text = "Querying built-in Mystery Gift database...";

        var query = new MysteryEventQuery(
            TextQuery: string.IsNullOrWhiteSpace(_textFilter) ? null : _textFilter,
            Generation: _genFilter,
            Species: _speciesFilter,
            EntityOnly: _entityOnly);

        try
        {
            var items = await Task.Run(() => AppSessionHolder.MysteryGiftService.QueryBuiltInEvents(query), operation.Token);
            if (!ReferenceEquals(View, view) || !ReferenceEquals(_eventQuery, operation) ||
                operation.IsCancellationRequested || _showingSaveCards)
            {
                return;
            }

            _eventsAdapter?.SubmitList(items);
            if (_tvStatus is not null)
            {
                _tvStatus.Text = $"Showing {items.Count} built-in event(s)";
            }

            if (_tvEmpty is not null)
            {
                _tvEmpty.Visibility = items.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
                if (items.Count == 0)
                {
                    _tvEmpty.Text = "No built-in events match the current filters.";
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Mystery Gift query failed ({ex.GetType().Name}).");
            if (ReferenceEquals(View, view) && ReferenceEquals(_eventQuery, operation) && _tvStatus is not null)
                _tvStatus.Text = "Could not load built-in events.";
        }
        finally
        {
            if (ReferenceEquals(_eventQuery, operation))
            {
                _eventQuery = null;
                if (ReferenceEquals(View, view) && _pbProgress is not null) _pbProgress.Visibility = ViewStates.Gone;
                if (operation.IsCancellationRequested && !_showingSaveCards && ReferenceEquals(View, view) && _tvStatus is not null)
                    _tvStatus.Text = "Event search cancelled.";
            }
        }
    }

    public override void OnDestroyView()
    {
        _eventQuery?.Cancel();
        _eventQuery = null;
        _rvEvents?.SetAdapter(null);
        _rvSaveCards?.SetAdapter(null);
        _eventsAdapter = null;
        _saveCardsAdapter = null;
        base.OnDestroyView();
    }

    private void RefreshSaveCards()
    {
        var session = AppSessionHolder.CurrentSession;
        var caps = AppSessionHolder.MysteryGiftService.GetCapabilities(session?.SaveFile);
        if (_tvStatus is not null)
        {
            var extra = caps.Mode == SaveWonderCardMode.Gen4MysteryBlock
                ? $" • Deliveryman: {(caps.IsDeliveryManActive ? "Active" : "Idle")}"
                : string.Empty;
            _tvStatus.Text = caps.Summary + extra;
        }

        if (session is null || caps.Mode == SaveWonderCardMode.Unsupported)
        {
            _saveCardsAdapter?.SubmitList([]);
            if (_tvEmpty is not null)
            {
                _tvEmpty.Text = caps.Summary;
                _tvEmpty.Visibility = ViewStates.Visible;
            }
            return;
        }

        var slots = AppSessionHolder.MysteryGiftService.GetSaveCardSlots(session.SaveFile);
        _saveCardsAdapter?.SubmitList(slots);
        if (_tvEmpty is not null)
        {
            _tvEmpty.Visibility = slots.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    private void OnEventRowClicked(MysteryEventEntry entry)
    {
        if (Context is not { } context)
        {
            return;
        }

        var actions = new List<string>();
        var handlers = new List<Action>();

        if (entry.IsEntity)
        {
            actions.Add("Generate Legal Pokémon");
            handlers.Add(() => OpenGeneratedPreviewForEvent(entry));
        }

        var session = AppSessionHolder.CurrentSession;
        if (entry.Card is not null && session is not null &&
            MysteryUtil.IsCardCompatible(entry.Card, session.SaveFile, out _))
        {
            actions.Add("Inject Wonder Card into Save");
            handlers.Add(() => PromptInjectCardSlot(entry.Card));
        }

        if (entry.Card is not null)
        {
            actions.Add("View Card Details");
            handlers.Add(() => ShowTextDialog(entry.Title, MysteryGiftService.GetCardDetailText(entry.Card)));
        }

        if (actions.Count == 1 && entry.IsEntity)
        {
            handlers[0]();
            return;
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(entry.Title);
        builder.SetItems(actions.ToArray(), (_, args) =>
        {
            if ((uint)args.Which < (uint)handlers.Count)
            {
                handlers[args.Which]();
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void OnSaveCardSlotClicked(SaveCardSlotInfo slot)
    {
        if (Context is not { } context)
        {
            return;
        }

        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            return;
        }

        if (slot.IsEmpty)
        {
            if (slot.Kind is SaveCardSlotKind.Gen4Pcd
                or SaveCardSlotKind.Gen4Pgt
                or SaveCardSlotKind.Gen5Pgf
                or SaveCardSlotKind.Gen6Wc6
                or SaveCardSlotKind.Gen7Wc7
                or SaveCardSlotKind.Gen3WonderCard)
            {
                LaunchSafImport();
            }
            else
            {
                ShowTextDialog(slot.SlotLabel, slot.DetailSummary);
            }
            return;
        }

        var actions = new List<string>();
        var handlers = new List<Action>();

        if (slot.Gift is not null && slot.IsEntity)
        {
            actions.Add("Generate Legal Pokémon");
            handlers.Add(() => OpenGeneratedPreviewForGift(slot.Gift));
        }

        actions.Add("View Details");
        handlers.Add(() => ShowTextDialog($"{slot.SlotLabel} — {slot.Title}", slot.DetailSummary));

        if (slot.Kind is SaveCardSlotKind.Gen5Pgf or SaveCardSlotKind.Gen6Wc6 or SaveCardSlotKind.Gen7Wc7)
        {
            actions.Add(slot.GiftUsed ? "Mark as Unused" : "Mark as Used");
            handlers.Add(() =>
            {
                if (AppSessionHolder.MysteryGiftService.ToggleGiftUsed(session, slot.Kind, slot.SlotIndex, out var msg))
                {
                    AppSessionHolder.NotifySessionStateChanged();
                    RefreshSaveCards();
                }
                Toast.MakeText(Context, msg, ToastLength.Short)?.Show();
            });
        }

        if (slot.Kind is SaveCardSlotKind.Gen4Pcd
            or SaveCardSlotKind.Gen4Pgt
            or SaveCardSlotKind.Gen5Pgf
            or SaveCardSlotKind.Gen6Wc6
            or SaveCardSlotKind.Gen7Wc7
            or SaveCardSlotKind.Gen3WonderCard)
        {
            actions.Add("Clear Slot");
            handlers.Add(() =>
            {
                UiHelpers.ShowConfirmationDialog(
                    Context,
                    $"Clear {slot.SlotLabel}?",
                    $"Remove '{slot.Title}' from {slot.SlotLabel}?",
                    "Clear",
                    "Cancel",
                    () =>
                    {
                        if (AppSessionHolder.MysteryGiftService.ClearSaveCardSlot(session, slot.Kind, slot.SlotIndex, out var msg))
                        {
                            AppSessionHolder.NotifySessionStateChanged();
                            RefreshSaveCards();
                        }
                        Toast.MakeText(Context, msg, ToastLength.Short)?.Show();
                    });
            });
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle($"{slot.SlotLabel} — {slot.Title}");
        builder.SetItems(actions.ToArray(), (_, args) =>
        {
            if ((uint)args.Which < (uint)handlers.Count)
            {
                handlers[args.Which]();
            }
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void LaunchSafImport()
    {
        (Activity as MainActivity)?.OpenMysteryGiftFilePicker();
    }

    internal void OnExternalFileImported(byte[] bytes, string fileName)
    {
        if (!IsAdded || Context is not { } context)
        {
            return;
        }

        var session = AppSessionHolder.CurrentSession;
        var parsed = AppSessionHolder.MysteryGiftService.ParseExternalFile(bytes, fileName, session?.SaveFile);
        if (!string.IsNullOrWhiteSpace(parsed.ErrorMessage))
        {
            ShowTextDialog("Import Failed", parsed.ErrorMessage);
            return;
        }

        var details = parsed.Summary;
        if (!string.IsNullOrWhiteSpace(parsed.CompatibilityWarning))
        {
            details += $"\n\n{parsed.CompatibilityWarning}";
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle($"Import: {parsed.Title}");
        builder.SetMessage(details);
        builder.SetNegativeButton("Close", (_, _) => { });

        if (parsed.IsCompatibleWithOpenSave && session is not null)
        {
            builder.SetPositiveButton("Inject into Save", (_, _) =>
            {
                if (parsed.Gen3Card is not null)
                {
                    var occupied = AppSessionHolder.MysteryGiftService.GetSaveCardSlots(session.SaveFile)
                        .Any(static slot => slot.Kind == SaveCardSlotKind.Gen3WonderCard && !slot.IsEmpty);
                    ConfirmCardInjection(session, occupied, allowReplace =>
                    {
                        var ok = AppSessionHolder.MysteryGiftService.InjectGen3WonderCard(
                            session, parsed.Gen3Card, parsed.IsGen3Japanese, out var message, allowReplace);
                        ShowInjectionResult(ok, message);
                    });
                }
                else if (parsed.Gift is not null)
                {
                    PromptInjectCardSlot(parsed.Gift);
                }
            });
        }

        if (parsed.Gift is { IsEntity: true } entityGift)
        {
            builder.SetNeutralButton("Generate Pokémon", (_, _) => OpenGeneratedPreviewForGift(entityGift));
        }

        var dialog = builder.Show();
        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void PromptInjectCardSlot(DataMysteryGift card)
    {
        if (Context is not { } context || AppSessionHolder.CurrentSession is not { } session)
        {
            return;
        }

        var slots = AppSessionHolder.MysteryGiftService.GetSaveCardSlots(session.SaveFile);
        var targetKind = card switch
        {
            PCD => SaveCardSlotKind.Gen4Pcd,
            PGT => SaveCardSlotKind.Gen4Pgt,
            WC6 => SaveCardSlotKind.Gen6Wc6,
            WC7 => SaveCardSlotKind.Gen7Wc7,
            _ => SaveCardSlotKind.Gen5Pgf,
        };

        var matchingSlots = slots.Where(s => s.Kind == targetKind).ToList();
        if (matchingSlots.Count == 0)
        {
            Toast.MakeText(context, "No compatible Wonder Card slots on the open save.", ToastLength.Short)?.Show();
            return;
        }

        var labels = matchingSlots
            .Select(s => s.IsEmpty ? $"{s.SlotLabel} — (Empty)" : $"{s.SlotLabel} — {s.Title}")
            .ToArray();

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle($"Select Target Slot ({card.Type})");
        builder.SetItems(labels, (_, args) =>
        {
            if ((uint)args.Which >= (uint)matchingSlots.Count)
            {
                return;
            }

            var chosen = matchingSlots[args.Which];
            ConfirmCardInjection(session, !chosen.IsEmpty, allowReplace =>
            {
                var ok = AppSessionHolder.MysteryGiftService.InjectCard(
                    session, card, chosen.SlotIndex, alsoInjectGen4Pgt: card is PCD,
                    markReceivedFlag: true, out var message, allowReplace);
                ShowInjectionResult(ok, message);
            });
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void ConfirmCardInjection(SaveSession session, bool occupied, Action<bool> inject)
    {
        if (Context is not { } context)
            return;
        var revision = session.Revision;
        void Apply()
        {
            if (!ReferenceEquals(AppSessionHolder.CurrentSession, session) || session.Revision != revision ||
                AppSessionHolder.IsBusyMutatingSession || AppSessionHolder.HasPendingTrade)
            {
                Toast.MakeText(context, "The save changed. Choose the card slot again.", ToastLength.Short)?.Show();
                return;
            }
            inject(occupied);
        }

        if (occupied)
            UiHelpers.ShowConfirmationDialog(context, "Replace Wonder Card?",
                "This slot already contains a Wonder Card.", "Replace", "Cancel", Apply);
        else
            Apply();
    }

    private void ShowInjectionResult(bool applied, string message)
    {
        if (Context is { } context)
            Toast.MakeText(context, message, ToastLength.Short)?.Show();
        if (!applied)
            return;
        AppSessionHolder.NotifySessionStateChanged();
        (Activity as MainActivity)?.CheckpointDraft();
        if (_showingSaveCards)
            RefreshSaveCards();
    }

    private void OpenGeneratedPreviewForEvent(MysteryEventEntry entry)
    {
        if (Context is null)
        {
            return;
        }

        try
        {
            GeneratedPokemonPreviewDialog.Show(
                Context,
                (session, box) => AppSessionHolder.MysteryGiftService.GeneratePreviewFromEvent(
                    entry,
                    session,
                    preferredBox: box),
                bankTag: "Events");
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Failed to generate event Pokémon ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            Toast.MakeText(Context, "Generation failed.", ToastLength.Long)?.Show();
        }
    }

    private void OpenGeneratedPreviewForGift(DataMysteryGift gift)
    {
        if (Context is null)
        {
            return;
        }

        try
        {
            GeneratedPokemonPreviewDialog.Show(
                Context,
                (session, box) => AppSessionHolder.MysteryGiftService.GeneratePreviewFromGift(
                    gift,
                    session,
                    preferredBox: box),
                bankTag: "Events");
        }
        catch (Exception ex)
        {
            Log.Error(LogTag, $"Failed to generate gift Pokémon ({ex.GetType().Name}, 0x{ex.HResult:X8}).");
            Toast.MakeText(Context, "Generation failed.", ToastLength.Long)?.Show();
        }
    }

    private void ShowTextDialog(string title, string message)
    {
        if (Context is not { } context)
        {
            return;
        }

        var builder = new AlertDialog.Builder(context);
        builder.SetTitle(title);
        builder.SetMessage(message);
        builder.SetPositiveButton("OK", (_, _) => { });
        var dialog = builder.Show();

        if (dialog is not null)
        {
            UiHelpers.AttachGamepadDialogHandlers(dialog);
        }
    }

    private void SetPill(TextView? pill, bool selected)
    {
        if (pill is null || Context is null)
        {
            return;
        }

        pill.SetBackgroundResource(selected ? Resource.Drawable.bg_pill_selected : Resource.Drawable.bg_button_secondary);
        pill.SetTextColor(UiHelpers.GetThemeColor(
            Context,
            selected ? Resource.Color.accent_focus : Resource.Color.text_secondary));
    }
}
