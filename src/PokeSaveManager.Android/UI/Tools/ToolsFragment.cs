using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.MysteryGifts;
using PokeSaveManager.Core.Pokedex;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public interface IToolSubScreenHost
{
    void ReturnToHub();
}

public sealed class ToolsFragment : Fragment, IGamepadKeyHandler, IToolSubScreenHost
{
    private const string LogTag = "PokeSaveManager";
    private const string ChildFragmentTag = "active_tool_child";

    private LinearLayout? _llHubContainer;
    private TextView? _tvContextBadge;
    private RecyclerView? _rvGrid;
    private FrameLayout? _flChildContainer;

    private ToolsHubAdapter? _adapter;
    private ToolId? _activeTool;
    private ToolId _lastOpenedTool = ToolId.Pokedex;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tools_hub, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llHubContainer = view.FindViewById<LinearLayout>(Resource.Id.llToolsHubContainer);
        _tvContextBadge = view.FindViewById<TextView>(Resource.Id.tvToolsContextBadge);
        _rvGrid = view.FindViewById<RecyclerView>(Resource.Id.rvToolsGrid);
        _flChildContainer = view.FindViewById<FrameLayout>(Resource.Id.flToolsChildContainer);

        _adapter = new ToolsHubAdapter(OnToolCardClicked);
        if (_rvGrid is not null && Context is not null)
        {
            _rvGrid.SetLayoutManager(new GridLayoutManager(Context, 2));
            _rvGrid.SetItemAnimator(null);
            _rvGrid.SetAdapter(_adapter);
        }

        AppSessionHolder.SessionStateChanged += OnSessionStateChanged;
        RefreshHub();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden && _activeTool is null)
        {
            RefreshHub();
            FocusHubCard(_lastOpenedTool);
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= OnSessionStateChanged;
        base.OnDestroyView();
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (_activeTool is null)
        {
            return false;
        }

        var child = ChildFragmentManager.FindFragmentByTag(ChildFragmentTag);
        if (child is IGamepadKeyHandler childHandler && childHandler.HandleGamepadKey(keyCode))
        {
            return true;
        }

        if (GamepadInputHelper.IsCancel(keyCode))
        {
            ReturnToHub();
            return true;
        }

        return false;
    }

    public void ReturnToHub()
    {
        if (!IsAdded)
        {
            return;
        }

        var child = ChildFragmentManager.FindFragmentByTag(ChildFragmentTag);
        if (child is not null)
        {
            ChildFragmentManager.BeginTransaction()
                .Remove(child)
                .CommitNowAllowingStateLoss();
        }

        _activeTool = null;
        if (_flChildContainer is not null) _flChildContainer.Visibility = ViewStates.Gone;
        if (_llHubContainer is not null) _llHubContainer.Visibility = ViewStates.Visible;

        RefreshHub();
        FocusHubCard(_lastOpenedTool);
    }

    private void OnSessionStateChanged()
    {
        if (!IsAdded)
        {
            return;
        }

        if (AppSessionHolder.CurrentSession is null)
        {
            if (_activeTool is ToolId.Pokedex or ToolId.BatchEditor or ToolId.RtcClock or ToolId.FeebasLocator or ToolId.Records)
            {
                ReturnToHub();
                return;
            }
        }
        else if ((_activeTool == ToolId.RtcClock && !AppSessionHolder.RtcService.GetCapabilities(AppSessionHolder.CurrentSession.SaveFile).IsSupported) ||
                 (_activeTool == ToolId.FeebasLocator && !AppSessionHolder.FeebasService.GetCapabilities(AppSessionHolder.CurrentSession.SaveFile).IsSupported) ||
                 (_activeTool == ToolId.Records && !AppSessionHolder.RecordsService.GetCapabilities(AppSessionHolder.CurrentSession.SaveFile).IsSupported))
        {
            ReturnToHub();
            return;
        }

        RefreshHub();
    }

    private void OnToolCardClicked(ToolHubItem item)
    {
        if (!item.IsAvailable)
        {
            if (Context is not null)
            {
                Toast.MakeText(
                    Context,
                    item.UnavailableReason ?? "This tool is not available for the current save.",
                    ToastLength.Short)?.Show();
            }
            return;
        }

        OpenTool(item.Id);
    }

    private void OpenTool(ToolId toolId)
    {
        if (!IsAdded)
        {
            return;
        }

        _lastOpenedTool = toolId;
        _activeTool = toolId;

        Fragment target = toolId switch
        {
            ToolId.Pokedex => new PokedexFragment(),
            ToolId.AdvancedSearch => new AdvancedSearchFragment(),
            ToolId.EncounterDatabase => new EncounterDatabaseFragment(),
            ToolId.BatchEditor => new BatchEditorFragment(),
            ToolId.RtcClock => new RtcFragment(),
            ToolId.FeebasLocator => new FeebasFragment(),
            ToolId.Records => new RecordsFragment(),
            _ => new MysteryGiftFragment(),
        };

        if (_llHubContainer is not null) _llHubContainer.Visibility = ViewStates.Gone;
        if (_flChildContainer is not null) _flChildContainer.Visibility = ViewStates.Visible;

        ChildFragmentManager.BeginTransaction()
            .Replace(Resource.Id.flToolsChildContainer, target, ChildFragmentTag)
            .CommitNowAllowingStateLoss();

        Log.Info(LogTag, $"Opened tool: {toolId}");
    }

    private void RefreshHub()
    {
        if (!IsAdded)
        {
            return;
        }

        var session = AppSessionHolder.CurrentSession;
        var bankCount = 0;
        try
        {
            bankCount = AppSessionHolder.BankService.GetTotalCount();
        }
        catch (Exception ex)
        {
            Log.Warn(LogTag, $"Could not read Bank count for Tools Hub: {ex.Message}");
        }

        if (_tvContextBadge is not null)
        {
            _tvContextBadge.Text = session is not null
                ? $"{session.GetShortSaveBadge()} • Bank: {bankCount}"
                : $"No save open • Bank: {bankCount} (save tools disabled)";
        }

        var items = new List<ToolHubItem>(8);

        // 1. Pokédex Editor
        if (session is null)
        {
            items.Add(new ToolHubItem(
                Id: ToolId.Pokedex,
                Title: GetString(Resource.String.tool_pokedex_title),
                Description: "Edit Seen/Caught flags, Unown/Spinda PIDs, forms, gender, shiny, languages, and batch actions.",
                StatusBadge: "Needs Save",
                MetaLine: "Open a save in Saves tab first",
                IsAvailable: false,
                BadgeColorRes: Resource.Color.text_muted,
                UnavailableReason: "Open a save in the Saves tab to edit the Pokédex."));
        }
        else
        {
            var caps = AppSessionHolder.PokedexService.GetCapabilities(session.SaveFile);
            var supported = caps.Mode != PokedexGenerationMode.Unsupported;
            items.Add(new ToolHubItem(
                Id: ToolId.Pokedex,
                Title: GetString(Resource.String.tool_pokedex_title),
                Description: "Edit Seen/Caught flags, Unown/Spinda PIDs, forms, gender, shiny, languages, and batch actions.",
                StatusBadge: supported ? $"Gen {session.SaveFile.Generation}" : "Unsupported",
                MetaLine: supported
                    ? $"Seen {session.SaveFile.SeenCount}/{caps.MaxSpecies} • Caught {session.SaveFile.CaughtCount}/{caps.MaxSpecies}"
                    : caps.ModeSummary,
                IsAvailable: supported,
                BadgeColorRes: supported ? Resource.Color.status_legal : Resource.Color.status_illegal,
                UnavailableReason: supported ? null : "This save file does not expose a supported Pokédex."));
        }

        // 2. Advanced Search
        items.Add(new ToolHubItem(
            Id: ToolId.AdvancedSearch,
            Title: GetString(Resource.String.tool_search_title),
            Description: "Filter by species, IVs/DVs, shiny, moves, ability, nature, held item, generation, and legality.",
            StatusBadge: session is not null ? "All Scopes" : "Bank Only",
            MetaLine: session is not null
                ? $"Party • Boxes • Bank ({bankCount})"
                : $"Bank ({bankCount} stored) • Open save for Party/Boxes",
            IsAvailable: true,
            BadgeColorRes: session is not null ? Resource.Color.status_legal : Resource.Color.status_fishy));

        // 3. Encounter Database
        items.Add(new ToolHubItem(
            Id: ToolId.EncounterDatabase,
            Title: GetString(Resource.String.tool_encounters_title),
            Description: "Browse Gen 1–5 Wild, Static, Gift, Trade, and Egg encounters and generate legal Pokémon.",
            StatusBadge: session is not null ? $"Gen {session.SaveFile.Generation}" : "Bank Only",
            MetaLine: session is not null
                ? "Insert to Box • Party • Bank"
                : "Gen 1–5 catalog • Insert to Bank",
            IsAvailable: true,
            BadgeColorRes: session is not null ? Resource.Color.status_legal : Resource.Color.status_fishy));

        // 4. Mystery Gift / Wonder Cards
        var mgCaps = AppSessionHolder.MysteryGiftService.GetCapabilities(session?.SaveFile);
        var mgBadge = mgCaps.Mode switch
        {
            SaveWonderCardMode.Gen4MysteryBlock => "Gen 4 WC",
            SaveWonderCardMode.Gen5MysteryBlock => "Gen 5 WC",
            SaveWonderCardMode.Gen3WonderCard => "Gen 3 WC",
            SaveWonderCardMode.Gen3MysteryEventOnly => "Gen 3 Info",
            _ => "Events DB",
        };
        items.Add(new ToolHubItem(
            Id: ToolId.MysteryGift,
            Title: GetString(Resource.String.tool_mystery_gift_title),
            Description: "Generate Gen 1–5 event Pokémon, manage Gen 3–5 Wonder Cards, and import .pcd/.pgt/.pgf/.wc3.",
            StatusBadge: mgBadge,
            MetaLine: mgCaps.Summary,
            IsAvailable: true,
            BadgeColorRes: mgCaps.Mode is SaveWonderCardMode.Gen4MysteryBlock
                or SaveWonderCardMode.Gen5MysteryBlock
                or SaveWonderCardMode.Gen3WonderCard
                ? Resource.Color.status_legal
                : Resource.Color.status_fishy));

        // 5. Batch Editor
        if (session is null)
        {
            items.Add(new ToolHubItem(
                Id: ToolId.BatchEditor,
                Title: GetString(Resource.String.tool_batch_editor_title),
                Description: "Safe mass editing with presets, typed rules, filters, dry-run diff preview, and auto-backup.",
                StatusBadge: "Needs Save",
                MetaLine: "Open a save in Saves tab first",
                IsAvailable: false,
                BadgeColorRes: Resource.Color.text_muted,
                UnavailableReason: "Open a save in the Saves tab to use the Batch Editor."));
        }
        else
        {
            items.Add(new ToolHubItem(
                Id: ToolId.BatchEditor,
                Title: GetString(Resource.String.tool_batch_editor_title),
                Description: "Safe mass editing with presets, typed rules, filters, dry-run diff preview, and auto-backup.",
                StatusBadge: $"Gen {session.SaveFile.Generation}",
                MetaLine: "Party • Boxes • Dry-run preview & auto-backup",
                IsAvailable: true,
                BadgeColorRes: Resource.Color.status_legal));
        }

        // 6. RTC — Real Time Clock
        var rtcCaps = AppSessionHolder.RtcService.GetCapabilities(session?.SaveFile);
        var rtcMeta = rtcCaps.Summary;
        if (rtcCaps.IsSupported && session is not null)
        {
            var snap = AppSessionHolder.RtcService.Read(session.SaveFile);
            if (snap.Gen2 is not null)
            {
                rtcMeta = $"Start {snap.Gen2.FormattedStartTime} • Key {snap.Gen2.FormattedResetPassword}";
            }
            else if (snap.Gen3 is not null)
            {
                rtcMeta = $"Init {snap.Gen3.Initial.FormatDayTime()} • Elap {snap.Gen3.Elapsed.FormatDayTime()}";
            }
        }

        items.Add(new ToolHubItem(
            Id: ToolId.RtcClock,
            Title: GetString(Resource.String.tool_rtc_title),
            Description: "Read, adjust, and reset the internal Real-Time Clock for Gen 2 (GSC) and Gen 3 (RSE).",
            StatusBadge: rtcCaps.ShortBadge,
            MetaLine: rtcMeta,
            IsAvailable: rtcCaps.IsSupported,
            BadgeColorRes: rtcCaps.IsSupported ? Resource.Color.status_legal : Resource.Color.text_muted,
            UnavailableReason: rtcCaps.UnavailableReason));

        // 7. Feebas Locator
        var feebasCaps = AppSessionHolder.FeebasService.GetCapabilities(session?.SaveFile);
        var feebasMeta = feebasCaps.Summary;
        if (feebasCaps.IsSupported && session is not null)
        {
            var res = AppSessionHolder.FeebasService.Read(session.SaveFile);
            feebasMeta = $"{res.AreaName} • Seed {res.FormattedSeedHex} ({res.ActiveSpotCount} tiles)";
        }

        items.Add(new ToolHubItem(
            Id: ToolId.FeebasLocator,
            Title: GetString(Resource.String.tool_feebas_title),
            Description: "Locate active Feebas fishing tiles and edit the seed for Gen 3 (RSE) and Gen 4 (DPPt).",
            StatusBadge: feebasCaps.ShortBadge,
            MetaLine: feebasMeta,
            IsAvailable: feebasCaps.IsSupported,
            BadgeColorRes: feebasCaps.IsSupported ? Resource.Color.status_legal : Resource.Color.text_muted,
            UnavailableReason: feebasCaps.UnavailableReason));

        // 8. Save Records
        var recCaps = AppSessionHolder.RecordsService.GetCapabilities(session?.SaveFile);
        items.Add(new ToolHubItem(
            Id: ToolId.Records,
            Title: GetString(Resource.String.tool_records_title),
            Description: "Inspect and edit save statistics and records for Gen 3 (Record3), Gen 4 (Record4), and Gen 5 (Record5).",
            StatusBadge: recCaps.ShortBadge,
            MetaLine: recCaps.Summary,
            IsAvailable: recCaps.IsSupported,
            BadgeColorRes: recCaps.IsSupported ? Resource.Color.status_legal : Resource.Color.text_muted,
            UnavailableReason: recCaps.UnavailableReason));

        _adapter?.SubmitList(items);
    }

    private void FocusHubCard(ToolId toolId)
    {
        if (_rvGrid is null || _adapter is null)
        {
            return;
        }

        var idx = Math.Max(0, _adapter.IndexOf(toolId));
        _rvGrid.Post(() =>
        {
            var vh = _rvGrid.FindViewHolderForAdapterPosition(idx);
            vh?.ItemView?.RequestFocus();
        });
    }
}
