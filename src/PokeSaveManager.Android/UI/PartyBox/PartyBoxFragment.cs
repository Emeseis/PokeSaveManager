using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.PartyBox;

public sealed class PartyBoxFragment : Fragment, IGamepadKeyHandler
{
    private const int PartySize = 6;

    private LinearLayout? _llNoSaveState;
    private LinearLayout? _llPartyBoxContent;
    private TextView? _btnGoToSaves;
    private LinearLayout? _llPartyRow1;
    private LinearLayout? _llPartyRow2;

    private ImageView? _ivSelectedSprite;
    private TextView? _tvSelectedName;
    private TextView? _tvSelectedGender;
    private TextView? _tvSelectedSub;
    private TextView? _tvSelectedAbility;
    private TextView? _tvSelectedItem;
    private TextView? _tvSelectedStatus;
    private TextView? _tvSwapBanner;
    private LinearLayout? _llSelectedStatsTable;
    private TextView? _tvSelectedIvHeader;
    private TextView? _tvSelectedEvHeader;
    private LinearLayout? _llSelectedStatsRows;
    private TextView? _tvSelectedStatTotal;
    private TextView? _tvSelectedIvTotal;
    private TextView? _tvSelectedEvTotal;
    private TextView? _btnActionEdit;
    private TextView? _btnActionPidIv;
    private TextView? _btnActionSwap;
    private TextView? _btnActionMore;

    private TextView? _btnPrevBox;
    private TextView? _btnBoxSelector;
    private TextView? _btnNextBox;
    private RecyclerView? _rvBoxGrid;

    private readonly PartySlotViews[] _partySlotViews = new PartySlotViews[PartySize];
    private readonly OverviewStatRowViews[] _overviewStatRows = new OverviewStatRowViews[6];
    private SlotGridAdapter? _boxAdapter;
    private GridLayoutManager? _gridLayoutManager;
    private PokemonSlotRef? _swapSource;
    private bool _restoreSlotFocusOnReturn = true;

    private SaveSession? _legalityCacheSession;
    private int _legalityCacheRevision = -1;
    private readonly Dictionary<PokemonSlotRef, LegalityStatus> _legalityCache = [];
    private CancellationTokenSource? _partyLegalityCts;
    private CancellationTokenSource? _selectedLegalityCts;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_party_box, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llNoSaveState = view.FindViewById<LinearLayout>(Resource.Id.llNoSaveState);
        _llPartyBoxContent = view.FindViewById<LinearLayout>(Resource.Id.llPartyBoxContent);
        _btnGoToSaves = view.FindViewById<TextView>(Resource.Id.btnGoToSaves);
        _llPartyRow1 = view.FindViewById<LinearLayout>(Resource.Id.llPartyRow1);
        _llPartyRow2 = view.FindViewById<LinearLayout>(Resource.Id.llPartyRow2);

        _ivSelectedSprite = view.FindViewById<ImageView>(Resource.Id.ivSelectedSprite);
        _tvSelectedName = view.FindViewById<TextView>(Resource.Id.tvSelectedName);
        _tvSelectedGender = view.FindViewById<TextView>(Resource.Id.tvSelectedGender);
        _tvSelectedSub = view.FindViewById<TextView>(Resource.Id.tvSelectedSub);
        _tvSelectedAbility = view.FindViewById<TextView>(Resource.Id.tvSelectedAbility);
        _tvSelectedItem = view.FindViewById<TextView>(Resource.Id.tvSelectedItem);
        _tvSelectedStatus = view.FindViewById<TextView>(Resource.Id.tvSelectedStatus);
        _tvSwapBanner = view.FindViewById<TextView>(Resource.Id.tvSwapBanner);
        _llSelectedStatsTable = view.FindViewById<LinearLayout>(Resource.Id.llSelectedStatsTable);
        _tvSelectedIvHeader = view.FindViewById<TextView>(Resource.Id.tvSelectedIvHeader);
        _tvSelectedEvHeader = view.FindViewById<TextView>(Resource.Id.tvSelectedEvHeader);
        _llSelectedStatsRows = view.FindViewById<LinearLayout>(Resource.Id.llSelectedStatsRows);
        _tvSelectedStatTotal = view.FindViewById<TextView>(Resource.Id.tvSelectedStatTotal);
        _tvSelectedIvTotal = view.FindViewById<TextView>(Resource.Id.tvSelectedIvTotal);
        _tvSelectedEvTotal = view.FindViewById<TextView>(Resource.Id.tvSelectedEvTotal);
        _btnActionEdit = view.FindViewById<TextView>(Resource.Id.btnActionEdit);
        _btnActionPidIv = view.FindViewById<TextView>(Resource.Id.btnActionPidIv);
        _btnActionSwap = view.FindViewById<TextView>(Resource.Id.btnActionSwap);
        _btnActionMore = view.FindViewById<TextView>(Resource.Id.btnActionMore);

        _btnPrevBox = view.FindViewById<TextView>(Resource.Id.btnPrevBox);
        _btnBoxSelector = view.FindViewById<TextView>(Resource.Id.btnBoxSelector);
        _btnNextBox = view.FindViewById<TextView>(Resource.Id.btnNextBox);
        _rvBoxGrid = view.FindViewById<RecyclerView>(Resource.Id.rvBoxGrid);

        BuildPartySlotGrid(LayoutInflater.From(view.Context)!);
        BuildSelectedStatsTable();

        _boxAdapter = new SlotGridAdapter(OnBoxSlotFocused, OnSlotActivated);
        if (_rvBoxGrid is not null && Context is not null)
        {
            _gridLayoutManager = new GridLayoutManager(Context, 6);
            _rvBoxGrid.SetLayoutManager(_gridLayoutManager);
            _rvBoxGrid.HasFixedSize = true;
            _rvBoxGrid.SetItemAnimator(null);
            _rvBoxGrid.SetAdapter(_boxAdapter);
        }

        if (_btnGoToSaves is not null)
        {
            _btnGoToSaves.Click += (_, _) => (Activity as MainActivity)?.ShowTab(0);
        }

        if (_btnPrevBox is not null)
        {
            _btnPrevBox.Click += (_, _) => ChangeBox(-1);
        }

        if (_btnNextBox is not null)
        {
            _btnNextBox.Click += (_, _) => ChangeBox(1);
        }

        if (_btnBoxSelector is not null)
        {
            _btnBoxSelector.Click += (_, _) => ShowBoxPickerDialog();
        }

        if (_btnActionEdit is not null)
        {
            _btnActionEdit.Click += (_, _) => OpenSelectedInEditor(0);
        }

        if (_btnActionPidIv is not null)
        {
            _btnActionPidIv.Click += (_, _) => OpenSelectedInEditor(2);
        }

        if (_btnActionSwap is not null)
        {
            _btnActionSwap.Click += (_, _) => HandleSwapButtonClick();
        }

        if (_btnActionMore is not null)
        {
            _btnActionMore.Click += (_, _) => ShowMoreActionsDialog();
        }

        AppSessionHolder.SessionStateChanged += OnSessionStateChanged;
        RefreshAll();
    }

    public override void OnResume()
    {
        base.OnResume();
        if (!IsHidden && _restoreSlotFocusOnReturn && Activity?.HasWindowFocus == true)
        {
            FocusSelectedSlot();
        }
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            _restoreSlotFocusOnReturn = true;
            if (Activity?.HasWindowFocus == true)
            {
                FocusSelectedSlot();
            }
        }
    }

    public void OnHostWindowFocusGained()
    {
        if (_restoreSlotFocusOnReturn && IsAdded && !IsHidden)
        {
            FocusSelectedSlot();
        }
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= OnSessionStateChanged;
        CancelLegalityTasks();
        base.OnDestroyView();
    }

    private void CancelLegalityTasks()
    {
        CancelCts(ref _partyLegalityCts);
        CancelCts(ref _selectedLegalityCts);
    }

    private static void CancelCts(ref CancellationTokenSource? cts)
    {
        try
        {
            cts?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Ignore already-disposed CTS.
        }
        cts = null;
    }

    private void EnsureLegalityCacheValid(SaveSession session)
    {
        if (!ReferenceEquals(_legalityCacheSession, session) || _legalityCacheRevision != session.Revision)
        {
            _legalityCacheSession = session;
            _legalityCacheRevision = session.Revision;
            _legalityCache.Clear();
            CancelLegalityTasks();
        }
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (AppSessionHolder.CurrentSession is null)
        {
            return false;
        }

        if (GamepadInputHelper.IsBoxPrev(keyCode))
        {
            ChangeBox(-1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            ChangeBox(1);
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            HandleSwapButtonClick();
            return true;
        }

        if (GamepadInputHelper.IsCancel(keyCode) && _swapSource is not null)
        {
            CancelSwapMode();
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            OpenSelectedInEditor(2);
            return true;
        }

        if (GamepadInputHelper.IsConfirm(keyCode) && IsSlotView(Activity?.CurrentFocus))
        {
            if (_swapSource is not null && AppSessionHolder.SelectedSlot is { } target)
            {
                if (target == _swapSource.Value)
                {
                    CancelSwapMode();
                }
                else
                {
                    ExecuteSwap(_swapSource.Value, target);
                }
                return true;
            }

            OpenSelectedInEditor(0);
            return true;
        }

        return false;
    }

    private bool IsSlotView(View? view)
    {
        if (view is null)
        {
            return false;
        }

        if (_rvBoxGrid is not null && ReferenceEquals(view.Parent, _rvBoxGrid))
        {
            return true;
        }

        for (var i = 0; i < _partySlotViews.Length; i++)
        {
            if (_partySlotViews[i] is { } slotView && ReferenceEquals(view, slotView.Root))
            {
                return true;
            }
        }

        return false;
    }

    private void OnSessionStateChanged()
    {
        if (!IsAdded)
        {
            return;
        }

        _swapSource = null;
        _restoreSlotFocusOnReturn = true;
        RefreshAll();
        if (!IsHidden && Activity?.HasWindowFocus == true)
        {
            FocusSelectedSlot();
        }
    }

    private void BuildPartySlotGrid(LayoutInflater inflater)
    {
        if (_llPartyRow1 is null || _llPartyRow2 is null)
        {
            return;
        }

        _llPartyRow1.RemoveAllViews();
        _llPartyRow2.RemoveAllViews();

        var marginPx = (int)(2 * (Resources.DisplayMetrics?.Density ?? 1f));
        for (var i = 0; i < PartySize; i++)
        {
            var slotIndex = i;
            var parentRow = i < 3 ? _llPartyRow1 : _llPartyRow2;
            var slotView = inflater.Inflate(Resource.Layout.item_party_slot, parentRow, false)!;

            var lp = new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.MatchParent, 1f);
            lp.SetMargins(marginPx, 0, marginPx, 0);
            slotView.LayoutParameters = lp;

            slotView.FocusChange += (_, args) =>
            {
                if (args.HasFocus)
                {
                    SelectSlot(PokemonSlotRef.Party(slotIndex), updateGridFocusOnly: true);
                }
            };

            slotView.Click += (_, _) => OnSlotActivated(PokemonSlotRef.Party(slotIndex));

            parentRow.AddView(slotView);
            _partySlotViews[i] = new PartySlotViews(slotView);
        }
    }

    private void BuildSelectedStatsTable()
    {
        if (_llSelectedStatsRows is null || Context is null)
        {
            return;
        }

        _llSelectedStatsRows.RemoveAllViews();
        var density = Resources.DisplayMetrics?.Density ?? 1f;
        int Dp(float d) => (int)(d * density);

        for (var i = 0; i < 6; i++)
        {
            var row = new LinearLayout(Context)
            {
                Orientation = Orientation.Horizontal,
                LayoutParameters = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, Dp(15)),
            };
            row.SetGravity(GravityFlags.CenterVertical);

            var tvName = CreateOverviewCell(Dp(38), 0f, GravityFlags.CenterVertical | GravityFlags.Start, 10f, bold: true);
            var tvStat = CreateOverviewCell(0, 1f, GravityFlags.CenterVertical | GravityFlags.End, 10f, bold: true);
            var tvIv = CreateOverviewCell(0, 1f, GravityFlags.CenterVertical | GravityFlags.End, 10f, bold: false);
            var tvEv = CreateOverviewCell(0, 1.2f, GravityFlags.CenterVertical | GravityFlags.End, 10f, bold: false);

            row.AddView(tvName);
            row.AddView(tvStat);
            row.AddView(tvIv);
            row.AddView(tvEv);
            _llSelectedStatsRows.AddView(row);

            _overviewStatRows[i] = new OverviewStatRowViews(tvName, tvStat, tvIv, tvEv);
        }
    }

    private TextView CreateOverviewCell(int widthPx, float weight, GravityFlags gravity, float textSizeSp, bool bold)
    {
        var tv = new TextView(Context!)
        {
            Gravity = gravity,
            TextSize = textSizeSp,
            LayoutParameters = new LinearLayout.LayoutParams(widthPx, ViewGroup.LayoutParams.WrapContent, weight),
        };
        tv.SetTextColor(new Color(ContextCompat.GetColor(Context!, Resource.Color.text_primary)));
        if (bold)
        {
            tv.SetTypeface(null, TypefaceStyle.Bold);
        }

        return tv;
    }

    private void RefreshAll()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            if (_llNoSaveState is not null) _llNoSaveState.Visibility = ViewStates.Visible;
            if (_llPartyBoxContent is not null) _llPartyBoxContent.Visibility = ViewStates.Gone;
            return;
        }

        if (_llNoSaveState is not null) _llNoSaveState.Visibility = ViewStates.Gone;
        if (_llPartyBoxContent is not null) _llPartyBoxContent.Visibility = ViewStates.Visible;

        if (_btnActionPidIv is not null)
            _btnActionPidIv.Text = session.IsThreeDs ? "Stats (X)" : "PID+IV (X)";
        var boxCount = Math.Max(1, session.BoxCount);
        var boxIndex = Math.Clamp(AppSessionHolder.CurrentBoxIndex, 0, boxCount - 1);
        AppSessionHolder.CurrentBoxIndex = boxIndex;

        var spanCount = session.BoxSlotCount == 20 ? 5 : 6;
        if (_gridLayoutManager is not null && _gridLayoutManager.SpanCount != spanCount)
        {
            _gridLayoutManager.SpanCount = spanCount;
        }

        var selected = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        if (selected.IsBox && selected.BoxIndex != boxIndex)
        {
            selected = PokemonSlotRef.Box(boxIndex, Math.Clamp(selected.SlotIndex, 0, session.BoxSlotCount - 1));
        }
        AppSessionHolder.SelectedSlot = selected;

        RefreshPartySlots(session, selected);
        RefreshBoxHeader(session, boxIndex);
        _boxAdapter?.UpdateState(session, boxIndex, selected, _swapSource, Resources.DisplayMetrics);
        RefreshSelectedCard(session, selected);
        RefreshSwapBanner();
    }

    private void FocusSelectedSlot()
    {
        if (!IsAdded || IsHidden || AppSessionHolder.CurrentSession is null)
        {
            return;
        }

        var selected = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        if (selected.IsParty && (uint)selected.SlotIndex < PartySize)
        {
            var slotRoot = _partySlotViews[selected.SlotIndex]?.Root;
            slotRoot?.Post(() =>
            {
                if (!IsAdded || IsHidden || Activity?.HasWindowFocus != true)
                {
                    return;
                }

                _restoreSlotFocusOnReturn = false;
                slotRoot.RequestFocusFromTouch();
            });
            return;
        }

        if (selected.IsBox && _rvBoxGrid is not null)
        {
            var targetPos = selected.SlotIndex;
            _rvBoxGrid.Post(() =>
            {
                if (!IsAdded || IsHidden || Activity?.HasWindowFocus != true)
                {
                    return;
                }

                if (_rvBoxGrid.FindViewHolderForAdapterPosition(targetPos)?.ItemView is { } itemView)
                {
                    _restoreSlotFocusOnReturn = false;
                    itemView.RequestFocusFromTouch();
                    return;
                }

                _rvBoxGrid.ScrollToPosition(targetPos);
                _rvBoxGrid.Post(() =>
                {
                    if (!IsAdded || IsHidden || Activity?.HasWindowFocus != true)
                    {
                        return;
                    }

                    if (_rvBoxGrid.FindViewHolderForAdapterPosition(targetPos)?.ItemView is { } scrolledView)
                    {
                        _restoreSlotFocusOnReturn = false;
                        scrolledView.RequestFocusFromTouch();
                    }
                });
            });
        }
    }

    private void RefreshPartyHighlights(PokemonSlotRef selected)
    {
        for (var i = 0; i < PartySize; i++)
        {
            if (_partySlotViews[i] is not { } views)
            {
                continue;
            }

            var slotRef = PokemonSlotRef.Party(i);
            var bgRes = _swapSource == slotRef
                ? Resource.Drawable.bg_slot_swap_source
                : selected == slotRef
                    ? Resource.Drawable.bg_slot_selected
                    : Resource.Drawable.bg_slot_normal;
            views.Root.SetBackgroundResource(bgRes);
        }
    }

    private void RefreshPartySlots(SaveSession session, PokemonSlotRef selected)
    {
        EnsureLegalityCacheValid(session);
        RefreshPartyHighlights(selected);

        List<(int Index, PKM Clone)>? pendingChecks = null;
        for (var i = 0; i < PartySize; i++)
        {
            var pkm = session.GetPartySlot(i);
            var views = _partySlotViews[i];

            if (pkm.Species > 0)
            {
                SpriteCache.Bind(views.Sprite, SpritePaths.GetPokemonSprite(pkm));
                views.Shiny.Visibility = pkm.IsShiny ? ViewStates.Visible : ViewStates.Gone;
                views.Level.Text = pkm.IsEgg ? "Egg" : $"Lv.{pkm.CurrentLevel}";

                var slotRef = PokemonSlotRef.Party(i);
                if (_legalityCache.TryGetValue(slotRef, out var cachedStatus))
                {
                    ApplyPartyLegalityDot(views.LegalityDot, cachedStatus);
                }
                else
                {
                    views.LegalityDot.Visibility = ViewStates.Gone;
                    pendingChecks ??= new List<(int, PKM)>(PartySize);
                    pendingChecks.Add((i, pkm.Clone()));
                }
            }
            else
            {
                SpriteCache.Bind(views.Sprite, null);
                views.Shiny.Visibility = ViewStates.Gone;
                views.Level.Text = string.Empty;
                views.LegalityDot.Visibility = ViewStates.Gone;
            }
        }

        if (pendingChecks is { Count: > 0 })
        {
            _ = ComputePartyLegalityDotsAsync(session, session.Revision, pendingChecks);
        }
    }

    private static void ApplyPartyLegalityDot(View dotView, LegalityStatus status)
    {
        dotView.Visibility = ViewStates.Visible;
        dotView.SetBackgroundResource(status switch
        {
            LegalityStatus.Legal => Resource.Drawable.dot_legal,
            LegalityStatus.Fishy => Resource.Drawable.dot_fishy,
            _ => Resource.Drawable.dot_illegal,
        });
    }

    private async Task ComputePartyLegalityDotsAsync(
        SaveSession session,
        int expectedRevision,
        List<(int Index, PKM Clone)> items)
    {
        CancelCts(ref _partyLegalityCts);
        var cts = new CancellationTokenSource();
        _partyLegalityCts = cts;
        var token = cts.Token;

        try
        {
            var results = await Task.Run(() =>
            {
                var list = new List<(int Index, LegalityStatus Status)>(items.Count);
                foreach (var (idx, clone) in items)
                {
                    token.ThrowIfCancellationRequested();
                    var la = LegalityReportService.AnalyzeSlot(session.SaveFile, clone, isParty: true);
                    list.Add((idx, LegalityUiHelper.GetStatus(la)));
                }
                return list;
            }, token);

            if (token.IsCancellationRequested ||
                !IsAdded ||
                !ReferenceEquals(AppSessionHolder.CurrentSession, session) ||
                session.Revision != expectedRevision)
            {
                return;
            }

            foreach (var (idx, status) in results)
            {
                var slotRef = PokemonSlotRef.Party(idx);
                _legalityCache[slotRef] = status;
                if ((uint)idx < PartySize && _partySlotViews[idx] is { } views)
                {
                    ApplyPartyLegalityDot(views.LegalityDot, status);
                }
            }
        }
        catch (System.OperationCanceledException)
        {
            // Cancelled due to session change or view destruction.
        }
        finally
        {
            if (ReferenceEquals(_partyLegalityCts, cts))
            {
                _partyLegalityCts = null;
            }
            cts.Dispose();
        }
    }

    private void RefreshBoxHeader(SaveSession session, int boxIndex)
    {
        if (_btnBoxSelector is not null)
        {
            var occupied = session.CountOccupiedInBox(boxIndex);
            _btnBoxSelector.Text = $"{session.GetBoxDisplayName(boxIndex)} ({occupied}/{session.BoxSlotCount})";
        }
    }

    private void RefreshSelectedCard(SaveSession session, PokemonSlotRef slot)
    {
        var pkm = session.GetSlot(slot);
        if (pkm.Species == 0)
        {
            SpriteCache.Bind(_ivSelectedSprite, null);
            if (_tvSelectedName is not null) _tvSelectedName.Text = $"Empty slot ({slot.DisplayLabel})";
            if (_tvSelectedGender is not null)
            {
                _tvSelectedGender.Text = string.Empty;
                _tvSelectedGender.Visibility = ViewStates.Gone;
            }
            if (_tvSelectedSub is not null) _tvSelectedSub.Text = "No Pokémon in this slot";
            if (_tvSelectedAbility is not null) _tvSelectedAbility.Visibility = ViewStates.Gone;
            if (_tvSelectedItem is not null) _tvSelectedItem.Text = "—";
            if (_llSelectedStatsTable is not null) _llSelectedStatsTable.Visibility = ViewStates.Gone;
            if (_tvSelectedStatus is not null && Context is not null)
            {
                _tvSelectedStatus.Text = slot.DisplayLabel;
                _tvSelectedStatus.SetTextColor(new global::Android.Graphics.Color(
                    ContextCompat.GetColor(Context, Resource.Color.text_muted)));
            }
            return;
        }

        SpriteCache.Bind(_ivSelectedSprite, SpritePaths.GetPokemonSprite(pkm));

        var speciesName = pkm.Species < GameInfo.Strings.specieslist.Length
            ? GameInfo.Strings.specieslist[pkm.Species]
            : $"#{pkm.Species}";

        var displayName = !string.IsNullOrWhiteSpace(pkm.Nickname) &&
                          !string.Equals(pkm.Nickname, speciesName, StringComparison.OrdinalIgnoreCase)
            ? $"{pkm.Nickname} ({speciesName})"
            : speciesName;
        if (pkm.IsShiny)
        {
            displayName = $"★ {displayName}";
        }

        if (_tvSelectedName is not null) _tvSelectedName.Text = displayName;

        if (_tvSelectedGender is not null && Context is not null)
        {
            if (pkm.Format >= 2)
            {
                var (genderSymbol, genderColorRes) = pkm.Gender switch
                {
                    0 => ("♂", Resource.Color.gender_male),
                    1 => ("♀", Resource.Color.gender_female),
                    _ => ("—", Resource.Color.text_muted),
                };
                _tvSelectedGender.Text = genderSymbol;
                _tvSelectedGender.SetTextColor(new Color(ContextCompat.GetColor(Context, genderColorRes)));
                _tvSelectedGender.Visibility = ViewStates.Visible;
            }
            else
            {
                _tvSelectedGender.Visibility = ViewStates.Gone;
            }
        }

        if (_tvSelectedSub is not null)
        {
            if (pkm.Format >= 3)
            {
                var natureIdx = (int)pkm.Nature;
                var natureName = (uint)natureIdx < (uint)GameInfo.Strings.natures.Length
                    ? GameInfo.Strings.natures[natureIdx]
                    : pkm.Nature.ToString();
                _tvSelectedSub.Text = pkm.IsEgg
                    ? $"Egg • {natureName}"
                    : $"Lv.{pkm.CurrentLevel} • {natureName}";
            }
            else
            {
                _tvSelectedSub.Text = pkm.IsEgg ? "Egg" : $"Lv.{pkm.CurrentLevel}";
            }
        }

        if (_tvSelectedAbility is not null)
        {
            if (pkm.Format >= 3)
            {
                var abilities = GameInfo.Strings.abilitylist;
                var abilityName = (uint)pkm.Ability < (uint)abilities.Length
                    ? abilities[pkm.Ability]
                    : $"#{pkm.Ability}";
                _tvSelectedAbility.Text = $"Ability: {abilityName}";
                _tvSelectedAbility.Visibility = ViewStates.Visible;
            }
            else
            {
                _tvSelectedAbility.Visibility = ViewStates.Gone;
            }
        }

        var itemName = pkm.HeldItem > 0 && pkm.HeldItem < GameInfo.Strings.itemlist.Length
            ? GameInfo.Strings.itemlist[pkm.HeldItem]
            : "None";
        if (_tvSelectedItem is not null)
        {
            _tvSelectedItem.Text = $"Item: {itemName}";
        }

        if (_tvSelectedStatus is not null && Context is not null)
        {
            EnsureLegalityCacheValid(session);
            if (_legalityCache.TryGetValue(slot, out var cachedStatus))
            {
                CancelCts(ref _selectedLegalityCts);
                ApplySelectedStatusLabel(slot, cachedStatus);
            }
            else
            {
                _tvSelectedStatus.Text = $"… Checking • {slot.DisplayLabel}";
                _tvSelectedStatus.SetTextColor(UiHelpers.GetThemeColor(Context, Resource.Color.text_secondary));
                _ = ComputeSelectedLegalityAsync(session, session.Revision, slot, pkm.Clone());
            }
        }

        RefreshSelectedStatsTable(pkm);
    }

    private void ApplySelectedStatusLabel(PokemonSlotRef slot, LegalityStatus status)
    {
        if (_tvSelectedStatus is null || Context is null)
        {
            return;
        }

        var (prefix, statusColorRes) = UiHelpers.GetLegalityDisplay(status);
        _tvSelectedStatus.Text = $"{prefix} • {slot.DisplayLabel}";
        _tvSelectedStatus.SetTextColor(UiHelpers.GetThemeColor(Context, statusColorRes));
    }

    private async Task ComputeSelectedLegalityAsync(
        SaveSession session,
        int expectedRevision,
        PokemonSlotRef slot,
        PKM clone)
    {
        CancelCts(ref _selectedLegalityCts);
        var cts = new CancellationTokenSource();
        _selectedLegalityCts = cts;
        var token = cts.Token;

        try
        {
            var status = await Task.Run(() =>
            {
                token.ThrowIfCancellationRequested();
                var la = LegalityReportService.AnalyzeSlot(session.SaveFile, clone, slot.IsParty);
                return LegalityUiHelper.GetStatus(la);
            }, token);

            if (token.IsCancellationRequested ||
                !IsAdded ||
                !ReferenceEquals(AppSessionHolder.CurrentSession, session) ||
                session.Revision != expectedRevision)
            {
                return;
            }

            _legalityCache[slot] = status;
            if (AppSessionHolder.SelectedSlot == slot)
            {
                ApplySelectedStatusLabel(slot, status);
            }
        }
        catch (System.OperationCanceledException)
        {
            // Cancelled because user moved to another slot or left the screen.
        }
        finally
        {
            if (ReferenceEquals(_selectedLegalityCts, cts))
            {
                _selectedLegalityCts = null;
            }
            cts.Dispose();
        }
    }

    private void RefreshSelectedStatsTable(PKM pkm)
    {
        if (_llSelectedStatsTable is null || Context is null)
        {
            return;
        }

        var statsPkm = pkm.Clone();
        statsPkm.ResetPartyStats();
        var calcStats = statsPkm.GetStats(statsPkm.PersonalInfo);

        var isGen12 = statsPkm is GBPKM;
        var maxIv = isGen12 ? PokemonEditorModel.MaxDvGen12 : PokemonEditorModel.MaxIvGen3To5;
        if (_tvSelectedIvHeader is not null) _tvSelectedIvHeader.Text = isGen12 ? "DV" : "IV";
        if (_tvSelectedEvHeader is not null) _tvSelectedEvHeader.Text = isGen12 ? "EXP" : "EV";

        var (upRaw, downRaw) = statsPkm.Format >= 3
            ? NatureAmp.GetNatureModification(statsPkm.Nature)
            : (-1, -1);
        var (upStat, downStat) = upRaw != downRaw && upRaw >= 0 && downRaw >= 0
            ? (upRaw + 1, downRaw + 1)
            : (-1, -1);

        int[] ivs = [statsPkm.IV_HP, statsPkm.IV_ATK, statsPkm.IV_DEF, statsPkm.IV_SPA, statsPkm.IV_SPD, statsPkm.IV_SPE];
        int[] evs = [statsPkm.EV_HP, statsPkm.EV_ATK, statsPkm.EV_DEF, statsPkm.EV_SPA, statsPkm.EV_SPD, statsPkm.EV_SPE];

        var statTotal = 0;
        var ivTotal = 0;
        var evTotal = 0;

        for (var i = 0; i < 6; i++)
        {
            var pkhexIdx = PokemonEditorModel.DisplayToPkhexStatIndices[i];
            var statVal = calcStats[pkhexIdx];
            var ivVal = ivs[i];
            var evVal = evs[i];

            statTotal += statVal;
            ivTotal += ivVal;
            evTotal += evVal;

            if (_overviewStatRows[i] is not { } row)
            {
                continue;
            }

            var natMod = pkhexIdx == upStat ? 1 : pkhexIdx == downStat ? -1 : 0;
            var suffix = natMod > 0 ? " +" : natMod < 0 ? " -" : string.Empty;
            row.Name.Text = $"{PokemonEditorModel.StatDisplayNames[i]}{suffix}";
            row.Name.SetTextColor(new Color(ContextCompat.GetColor(Context, natMod switch
            {
                > 0 => Resource.Color.status_legal,
                < 0 => Resource.Color.status_illegal,
                _ => Resource.Color.text_primary,
            })));

            row.Stat.Text = statVal.ToString();

            row.Iv.Text = ivVal.ToString();
            row.Iv.SetTextColor(new Color(ContextCompat.GetColor(
                Context,
                ivVal >= maxIv
                    ? Resource.Color.accent_focus
                    : ivVal == 0
                        ? Resource.Color.text_muted
                        : Resource.Color.text_primary)));

            row.Ev.Text = evVal.ToString();
            row.Ev.SetTextColor(new Color(ContextCompat.GetColor(
                Context,
                evVal > 0 ? Resource.Color.text_primary : Resource.Color.text_muted)));
        }

        if (_tvSelectedStatTotal is not null) _tvSelectedStatTotal.Text = statTotal.ToString();
        if (_tvSelectedIvTotal is not null) _tvSelectedIvTotal.Text = ivTotal.ToString();
        if (_tvSelectedEvTotal is not null) _tvSelectedEvTotal.Text = evTotal.ToString();
        _llSelectedStatsTable.Visibility = ViewStates.Visible;
    }

    private void RefreshSwapBanner()
    {
        if (_tvSwapBanner is not null)
        {
            if (_swapSource is { } src)
            {
                _tvSwapBanner.Text = $"Moving from {src.DisplayLabel}: tap/A on destination (B cancels)";
                _tvSwapBanner.Visibility = ViewStates.Visible;
            }
            else
            {
                _tvSwapBanner.Visibility = ViewStates.Gone;
            }
        }

        if (_btnActionSwap is not null)
        {
            _btnActionSwap.Text = _swapSource is not null ? "Cancel" : "Move (Y)";
        }
    }

    private void OnBoxSlotFocused(PokemonSlotRef slot)
    {
        SelectSlot(slot, updateGridFocusOnly: true);
    }

    private void OnSlotActivated(PokemonSlotRef slot)
    {
        if (_swapSource is { } source)
        {
            if (source == slot)
            {
                CancelSwapMode();
                return;
            }

            ExecuteSwap(source, slot);
            return;
        }

        SelectSlot(slot, updateGridFocusOnly: true);
    }

    private void SelectSlot(PokemonSlotRef slot, bool updateGridFocusOnly)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            return;
        }

        if (updateGridFocusOnly && AppSessionHolder.SelectedSlot == slot)
        {
            return;
        }

        AppSessionHolder.SelectedSlot = slot;
        if (updateGridFocusOnly)
        {
            RefreshPartyHighlights(slot);
            _boxAdapter?.UpdateHighlightOnly(slot, _swapSource);
        }
        else
        {
            RefreshPartySlots(session, slot);
            _boxAdapter?.UpdateState(session, AppSessionHolder.CurrentBoxIndex, slot, _swapSource, Resources.DisplayMetrics);
        }

        RefreshSelectedCard(session, slot);
    }

    private void HandleSwapButtonClick()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            return;
        }

        if (_swapSource is { } src)
        {
            if (AppSessionHolder.SelectedSlot is { } selected && selected != src)
            {
                ExecuteSwap(src, selected);
            }
            else
            {
                CancelSwapMode();
            }
            return;
        }

        var current = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        if (session.GetSlot(current).Species == 0)
        {
            Toast.MakeText(Context, "Select a non-empty Pokémon slot to move.", ToastLength.Short)?.Show();
            return;
        }

        _swapSource = current;
        RefreshPartyHighlights(current);
        _boxAdapter?.UpdateHighlightOnly(current, _swapSource);
        RefreshSwapBanner();
    }

    private void CancelSwapMode()
    {
        _swapSource = null;
        if (AppSessionHolder.CurrentSession is not null)
        {
            var selected = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
            RefreshPartyHighlights(selected);
            _boxAdapter?.UpdateHighlightOnly(selected, null);
        }
        RefreshSwapBanner();
    }

    private void ExecuteSwap(PokemonSlotRef source, PokemonSlotRef target)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            return;
        }

        if (!session.TrySwapSlots(source, target, out var error))
        {
            Toast.MakeText(Context, error, ToastLength.Short)?.Show();
            return;
        }

        _swapSource = null;
        AppSessionHolder.SelectedSlot = target;
        AppSessionHolder.NotifySessionStateChanged();
        global::Android.Util.Log.Info("PokeSaveManager", $"Swap OK: {source.DisplayLabel} <-> {target.DisplayLabel}");
        Toast.MakeText(Context, $"Moved/swapped: {source.DisplayLabel} ↔ {target.DisplayLabel}", ToastLength.Short)?.Show();
    }

    private void RefreshBoxOnly(SaveSession session, int boxIndex)
    {
        var selected = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        RefreshPartyHighlights(selected);
        RefreshBoxHeader(session, boxIndex);
        _boxAdapter?.UpdateState(session, boxIndex, selected, _swapSource, Resources.DisplayMetrics);
        RefreshSelectedCard(session, selected);
    }

    private void ChangeBox(int delta)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || session.BoxCount <= 0)
        {
            return;
        }

        var nextBox = (AppSessionHolder.CurrentBoxIndex + delta + session.BoxCount) % session.BoxCount;
        AppSessionHolder.CurrentBoxIndex = nextBox;
        global::Android.Util.Log.Info("PokeSaveManager", $"Box changed: {session.GetBoxDisplayName(nextBox)}");

        if (AppSessionHolder.SelectedSlot is { IsBox: true } sel)
        {
            AppSessionHolder.SelectedSlot = PokemonSlotRef.Box(
                nextBox,
                Math.Clamp(sel.SlotIndex, 0, session.BoxSlotCount - 1));
        }

        RefreshBoxOnly(session, nextBox);
    }

    private void ShowBoxPickerDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null)
        {
            return;
        }

        var boxOptions = new List<PickerOption>(session.BoxCount);
        for (var i = 0; i < session.BoxCount; i++)
        {
            var count = session.CountOccupiedInBox(i);
            boxOptions.Add(new PickerOption(i, $"{session.GetBoxDisplayName(i)} ({count}/{session.BoxSlotCount})"));
        }

        SearchablePickerDialog.ShowSimpleList(
            Context,
            "Select Box",
            boxOptions,
            AppSessionHolder.CurrentBoxIndex,
            opt =>
            {
                AppSessionHolder.CurrentBoxIndex = opt.Id;
                if (AppSessionHolder.SelectedSlot is { IsBox: true } sel)
                {
                    AppSessionHolder.SelectedSlot = PokemonSlotRef.Box(
                        opt.Id,
                        Math.Clamp(sel.SlotIndex, 0, session.BoxSlotCount - 1));
                }

                RefreshBoxOnly(session, opt.Id);
            });
    }

    private void ShowMoreActionsDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null)
        {
            return;
        }

        var slot = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        if (session.GetSlot(slot).Species == 0)
        {
            Toast.MakeText(Context, "Select a slot with a Pokémon first.", ToastLength.Short)?.Show();
            return;
        }

        string[] options = session.IsThreeDs ? ["Clone to empty slot", "Delete Pokémon"] :
        [
            "Clone to empty slot",
            "Deposit to Bank (Copy)",
            "Move to Bank",
            "Delete Pokémon",
            "View Legality",
        ];

        var moreDlg = new AlertDialog.Builder(Context);
        moreDlg.SetTitle($"Actions — {slot.DisplayLabel}");
        moreDlg.SetItems(options, (_, args) =>
        {
            var action = session.IsThreeDs && args.Which == 1 ? 3 : args.Which;
            switch (action)
            {
                case 0:
                    if (session.TryCloneToEmptyBoxSlot(slot, AppSessionHolder.CurrentBoxIndex, out var dest, out var cloneErr))
                    {
                        AppSessionHolder.CurrentBoxIndex = dest.BoxIndex;
                        AppSessionHolder.SelectedSlot = dest;
                        AppSessionHolder.NotifySessionStateChanged();
                        Toast.MakeText(Context, $"Cloned to {dest.DisplayLabel}", ToastLength.Short)?.Show();
                    }
                    else
                    {
                        Toast.MakeText(Context, cloneErr, ToastLength.Short)?.Show();
                    }
                    break;

                case 1:
                case 2:
                    DepositSlotToBank(session, slot, removeFromSave: args.Which == 2);
                    break;

                case 3:
                    ConfirmDeleteSlot(slot);
                    break;

                case 4:
                    OpenSelectedInEditor(5);
                    break;
            }
        });
        moreDlg.SetNegativeButton("Cancel", (_, _) => { });
        if (moreDlg.Show() is { } shownMoreDlg)
        {
            UiHelpers.AttachGamepadDialogHandlers(shownMoreDlg);
        }
    }

    private void DepositSlotToBank(SaveSession session, PokemonSlotRef slot, bool removeFromSave)
    {
        if (Context is null) return;
        var pkm = session.GetSlot(slot);
        if (pkm.Species == 0) return;

        if (removeFromSave && slot.IsParty && session.PartyCount <= 1)
        {
            Toast.MakeText(Context, "Party cannot be empty.", ToastLength.Short)?.Show();
            return;
        }

        try
        {
            var sourceLabel = $"{session.SaveFile.OT} ({session.GetShortSaveBadge()})";
            if (!AppSessionHolder.BankService.TryAddPokemon(
                pkm,
                PokeSaveManager.Core.Bank.PokemonBankService.DefaultTag,
                sourceLabel,
                skipIfDuplicate: false,
                out _))
            {
                Toast.MakeText(Context, "Could not deposit this Pokémon. The original slot was kept.", ToastLength.Long)?.Show();
                return;
            }

            if (removeFromSave && session.TryDeleteSlot(slot, out var delErr))
            {
                _swapSource = null;
                AppSessionHolder.NotifySessionStateChanged();
                Toast.MakeText(Context, "Moved to Pokémon Bank.", ToastLength.Short)?.Show();
            }
            else if (removeFromSave)
            {
                Toast.MakeText(Context, "Copied to Bank (could not clear slot).", ToastLength.Short)?.Show();
            }
            else
            {
                Toast.MakeText(Context, "Copied to Pokémon Bank.", ToastLength.Short)?.Show();
            }
        }
        catch (Exception ex)
        {
            global::Android.Util.Log.Error("PokeSaveManager", $"Bank deposit failed ({ex.GetType().Name}).");
            Toast.MakeText(Context, "Could not finish the deposit.", ToastLength.Long)?.Show();
        }
    }

    private void OpenSelectedInEditor(int initialTab)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null)
        {
            return;
        }

        var slot = AppSessionHolder.SelectedSlot ?? PokemonSlotRef.Party(0);
        if (session.GetSlot(slot).Species == 0)
        {
            Toast.MakeText(Context, "Select a slot with a Pokémon to edit.", ToastLength.Short)?.Show();
            return;
        }

        if (session.IsProtected(slot))
        {
            Toast.MakeText(Context, "This Box slot is protected.", ToastLength.Short)?.Show();
            return;
        }
        if (session.IsThreeDs && initialTab == 2) initialTab = 1;
        _restoreSlotFocusOnReturn = true;
        AppSessionHolder.BeginEdit(session, slot);
        var intent = new Intent(Context, typeof(PokemonEditorActivity));
        intent.PutExtra(PokemonEditorActivity.ExtraInitialTab, initialTab);
        StartActivity(intent);
    }

    private void ConfirmDeleteSlot(PokemonSlotRef slot)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null)
        {
            return;
        }

        var pkm = session.GetSlot(slot);
        var speciesName = pkm.Species < GameInfo.Strings.specieslist.Length
            ? GameInfo.Strings.specieslist[pkm.Species]
            : $"#{pkm.Species}";

        UiHelpers.ShowConfirmationDialog(
            Context,
            "Delete Pokémon?",
            $"Remove {speciesName} (Lv.{pkm.CurrentLevel}) from {slot.DisplayLabel}?",
            "Delete",
            "Cancel",
            () =>
            {
                if (session.TryDeleteSlot(slot, out var error))
                {
                    _swapSource = null;
                    AppSessionHolder.NotifySessionStateChanged();
                    Toast.MakeText(Context, $"{speciesName} deleted.", ToastLength.Short)?.Show();
                }
                else
                {
                    Toast.MakeText(Context, error, ToastLength.Short)?.Show();
                }
            });
    }

    private sealed record OverviewStatRowViews(
        TextView Name,
        TextView Stat,
        TextView Iv,
        TextView Ev);

    private sealed class PartySlotViews
    {
        public View Root { get; }
        public ImageView Sprite { get; }
        public View LegalityDot { get; }
        public TextView Shiny { get; }
        public TextView Level { get; }

        public PartySlotViews(View root)
        {
            Root = root;
            Sprite = root.FindViewById<ImageView>(Resource.Id.ivSlotSprite)!;
            LegalityDot = root.FindViewById<View>(Resource.Id.vLegalityDot)!;
            Shiny = root.FindViewById<TextView>(Resource.Id.tvSlotShiny)!;
            Level = root.FindViewById<TextView>(Resource.Id.tvSlotLevel)!;
        }
    }
}
