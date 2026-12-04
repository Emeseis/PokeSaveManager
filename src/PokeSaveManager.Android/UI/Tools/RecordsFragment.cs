using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Records;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class RecordsFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnBack;
    private TextView? _btnFilterKey;
    private TextView? _btnFilterNonZero;
    private TextView? _btnFilterAll;
    private TextView? _btnFilter32;
    private TextView? _btnFilter16;
    private TextView? _btnSearch;
    private TextView? _tvSummary;
    private RecyclerView? _rvEntries;
    private TextView? _tvEmpty;

    private RecordListAdapter? _adapter;
    private RecordsCapabilities? _caps;
    private IReadOnlyList<SaveRecordEntry> _allRecords = [];
    private IReadOnlyList<SaveRecordEntry> _filteredRecords = [];
    private RecordFilterMode _filter = RecordFilterMode.KeyOnly;
    private string _searchQuery = string.Empty;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_records, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnRecBack);
        _btnFilterKey = view.FindViewById<TextView>(Resource.Id.btnRecFilterKey);
        _btnFilterNonZero = view.FindViewById<TextView>(Resource.Id.btnRecFilterNonZero);
        _btnFilterAll = view.FindViewById<TextView>(Resource.Id.btnRecFilterAll);
        _btnFilter32 = view.FindViewById<TextView>(Resource.Id.btnRecFilter32);
        _btnFilter16 = view.FindViewById<TextView>(Resource.Id.btnRecFilter16);
        _btnSearch = view.FindViewById<TextView>(Resource.Id.btnRecSearch);
        _tvSummary = view.FindViewById<TextView>(Resource.Id.tvRecSummary);
        _rvEntries = view.FindViewById<RecyclerView>(Resource.Id.rvRecEntries);
        _tvEmpty = view.FindViewById<TextView>(Resource.Id.tvRecEmpty);

        _adapter = new RecordListAdapter(OnRecordClicked);
        if (_rvEntries is not null && Context is not null)
        {
            _rvEntries.SetLayoutManager(new LinearLayoutManager(Context));
            _rvEntries.SetItemAnimator(null);
            _rvEntries.SetAdapter(_adapter);
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnFilterKey is not null) _btnFilterKey.Click += (_, _) => SetFilter(RecordFilterMode.KeyOnly);
        if (_btnFilterNonZero is not null) _btnFilterNonZero.Click += (_, _) => SetFilter(RecordFilterMode.NonZero);
        if (_btnFilterAll is not null) _btnFilterAll.Click += (_, _) => SetFilter(RecordFilterMode.All);
        if (_btnFilter32 is not null) _btnFilter32.Click += (_, _) => SetFilter(RecordFilterMode.Only32Bit);
        if (_btnFilter16 is not null) _btnFilter16.Click += (_, _) => SetFilter(RecordFilterMode.Only16Bit);
        if (_btnSearch is not null) _btnSearch.Click += (_, _) => OpenSearchDialog();

        ReloadAll();
        FocusRow(0);
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            CycleFilter(-1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            CycleFilter(+1);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            OpenSearchDialog();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            _searchQuery = string.Empty;
            SetFilter(RecordFilterMode.KeyOnly);
            return true;
        }

        return false;
    }

    private RecordFilterMode[] GetAvailableFilters() =>
        _caps?.Mode == RecordsSupportMode.Gen3
            ? [RecordFilterMode.KeyOnly, RecordFilterMode.NonZero, RecordFilterMode.All]
            : [RecordFilterMode.KeyOnly, RecordFilterMode.NonZero, RecordFilterMode.All, RecordFilterMode.Only32Bit, RecordFilterMode.Only16Bit];

    private void CycleFilter(int delta)
    {
        var filters = GetAvailableFilters();
        var idx = Array.IndexOf(filters, _filter);
        if (idx < 0) idx = 0;
        var next = (idx + delta + filters.Length) % filters.Length;
        SetFilter(filters[next]);
    }

    private void SetFilter(RecordFilterMode mode)
    {
        _filter = mode;
        ApplyFilterAndBind();
    }

    private void ReloadAll()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;

        _caps = AppSessionHolder.RecordsService.GetCapabilities(session.SaveFile);
        var showSplitPills = _caps.Mode is RecordsSupportMode.Gen4 or RecordsSupportMode.Gen5;
        if (_btnFilter32 is not null) _btnFilter32.Visibility = showSplitPills ? ViewStates.Visible : ViewStates.Gone;
        if (_btnFilter16 is not null) _btnFilter16.Visibility = showSplitPills ? ViewStates.Visible : ViewStates.Gone;

        if (!showSplitPills && _filter is RecordFilterMode.Only32Bit or RecordFilterMode.Only16Bit)
        {
            _filter = RecordFilterMode.KeyOnly;
        }

        _allRecords = AppSessionHolder.RecordsService.GetAllRecords(session.SaveFile);
        ApplyFilterAndBind();
    }

    private void ApplyFilterAndBind()
    {
        UpdateFilterPills();
        _filteredRecords = AppSessionHolder.RecordsService.FilterRecords(_allRecords, _filter, _searchQuery);
        _adapter?.SubmitList(_filteredRecords);

        if (_tvEmpty is not null)
        {
            _tvEmpty.Visibility = _filteredRecords.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }

        if (_tvSummary is not null && _caps is not null)
        {
            var querySuffix = string.IsNullOrWhiteSpace(_searchQuery)
                ? string.Empty
                : $" • Search: \"{_searchQuery}\"";
            _tvSummary.Text = $"{_caps.ShortBadge} • {_caps.Summary} • Showing {_filteredRecords.Count}/{_allRecords.Count}{querySuffix}";
        }
    }

    private void UpdateFilterPills()
    {
        if (Context is null) return;
        StylePill(_btnFilterKey, _filter == RecordFilterMode.KeyOnly);
        StylePill(_btnFilterNonZero, _filter == RecordFilterMode.NonZero);
        StylePill(_btnFilterAll, _filter == RecordFilterMode.All);
        StylePill(_btnFilter32, _filter == RecordFilterMode.Only32Bit);
        StylePill(_btnFilter16, _filter == RecordFilterMode.Only16Bit);
    }

    private void StylePill(TextView? pill, bool selected)
    {
        if (pill is null || Context is null) return;
        pill.SetBackgroundResource(selected
            ? Resource.Drawable.bg_pill_selected
            : Resource.Drawable.bg_button_secondary);
        pill.SetTextColor(UiHelpers.GetThemeColor(
            Context,
            selected ? Resource.Color.accent_focus : Resource.Color.text_secondary));
    }

    private void OnRecordClicked(SaveRecordEntry entry, int adapterPosition)
    {
        var session = AppSessionHolder.CurrentSession;
        if (Context is null || session is null) return;

        var plus1 = entry.Value < entry.MaxValue ? entry.Value + 1u : entry.MaxValue;
        var plus100 = entry.MaxValue - entry.Value >= 100u ? entry.Value + 100u : entry.MaxValue;
        var presets = new List<(string Label, uint Value)>
        {
            ("0", 0u),
            ("+1", plus1),
            ("+100", plus100),
            ("Max", entry.MaxValue),
        };

        GamepadStepperDialog.ShowUInt32(
            Context,
            $"#{entry.Id:D3} {entry.Name}",
            entry.Value,
            0u,
            entry.MaxValue,
            newValue =>
            {
                var written = AppSessionHolder.RecordsService.SetRecordValue(session.SaveFile, entry, newValue);
                session.MarkDirty();
                AppSessionHolder.NotifySessionStateChanged();
                Log.Info(LogTag, $"Updated record #{entry.Id} ({entry.Name}) to {written}.");
                ReloadAll();
                FocusRow(Math.Min(adapterPosition, Math.Max(0, _filteredRecords.Count - 1)));
            },
            presets);
    }

    private void OpenSearchDialog()
    {
        if (Context is null) return;

        var input = new EditText(Context)
        {
            Text = _searchQuery,
            InputType = global::Android.Text.InputTypes.ClassText,
        };
        input.SetTextColor(UiHelpers.GetThemeColor(Context, Resource.Color.text_primary));
        input.SetHintTextColor(UiHelpers.GetThemeColor(Context, Resource.Color.text_muted));
        input.Hint = "Record name or ID...";
        input.SelectAll();

        var container = new FrameLayout(Context);
        var pad = UiHelpers.DpToPx(Context.Resources, 16f);
        container.SetPadding(pad, UiHelpers.DpToPx(Context.Resources, 8f), pad, 0);
        container.AddView(input);

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle("Find Record");
        builder.SetView(container);
        builder.SetPositiveButton("Search", (_, _) =>
        {
            _searchQuery = input.Text?.Trim() ?? string.Empty;
            ApplyFilterAndBind();
            FocusRow(0);
        });
        builder.SetNeutralButton("Clear", (_, _) =>
        {
            _searchQuery = string.Empty;
            ApplyFilterAndBind();
            FocusRow(0);
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        input.RequestFocus();
    }

    private void FocusRow(int position)
    {
        if (_rvEntries is null || _filteredRecords.Count == 0) return;
        _rvEntries.Post(() =>
        {
            var vh = _rvEntries.FindViewHolderForAdapterPosition(position);
            vh?.ItemView?.RequestFocus();
        });
    }
}
