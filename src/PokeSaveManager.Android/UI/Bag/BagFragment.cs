using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Android.UI.Editor;
using PokeSaveManager.Core.Bag;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Bag;

public sealed class BagFragment : Fragment, IGamepadKeyHandler
{
    private LinearLayout? _llNoSave;
    private LinearLayout? _llContent;
    private TextView? _btnGoToSaves;
    private TextView? _btnPrevPouch;
    private TextView? _btnNextPouch;
    private LinearLayout? _llPouchStrip;
    private TextView? _tvSlotSummary;
    private TextView? _btnSearch;
    private TextView? _btnAddItem;
    private TextView? _btnSort;
    private TextView? _btnMaxAll;
    private RecyclerView? _rvItems;
    private TextView? _tvEmptyPouch;

    private BagItemAdapter? _adapter;
    private int _selectedPouchIndex;
    private string _searchQuery = string.Empty;
    private BagSortMode _sortMode = BagSortMode.Name;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_bag, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _llNoSave = view.FindViewById<LinearLayout>(Resource.Id.llBagNoSave);
        _llContent = view.FindViewById<LinearLayout>(Resource.Id.llBagContent);
        _btnGoToSaves = view.FindViewById<TextView>(Resource.Id.btnBagGoToSaves);
        _btnPrevPouch = view.FindViewById<TextView>(Resource.Id.btnBagPrevPouch);
        _btnNextPouch = view.FindViewById<TextView>(Resource.Id.btnBagNextPouch);
        _llPouchStrip = view.FindViewById<LinearLayout>(Resource.Id.llBagPouchStrip);
        _tvSlotSummary = view.FindViewById<TextView>(Resource.Id.tvBagSlotSummary);
        _btnSearch = view.FindViewById<TextView>(Resource.Id.btnBagSearch);
        _btnAddItem = view.FindViewById<TextView>(Resource.Id.btnBagAddItem);
        _btnSort = view.FindViewById<TextView>(Resource.Id.btnBagSort);
        _btnMaxAll = view.FindViewById<TextView>(Resource.Id.btnBagMaxAll);
        _rvItems = view.FindViewById<RecyclerView>(Resource.Id.rvBagItems);
        _tvEmptyPouch = view.FindViewById<TextView>(Resource.Id.tvBagEmptyPouch);

        _adapter = new BagItemAdapter(OnAdjustDelta, OnEditQty, OnRemoveItem);
        if (_rvItems is not null && Context is not null)
        {
            _rvItems.SetLayoutManager(new LinearLayoutManager(Context));
            _rvItems.SetItemAnimator(null);
            _rvItems.SetAdapter(_adapter);
        }

        if (_btnGoToSaves is not null) _btnGoToSaves.Click += (_, _) => (Activity as MainActivity)?.ShowTab(0);
        if (_btnPrevPouch is not null) _btnPrevPouch.Click += (_, _) => SwitchPouch(-1);
        if (_btnNextPouch is not null) _btnNextPouch.Click += (_, _) => SwitchPouch(1);
        if (_btnSearch is not null) _btnSearch.Click += (_, _) => OpenSearchDialog();
        if (_btnAddItem is not null) _btnAddItem.Click += (_, _) => OpenAddItemDialog();
        if (_btnSort is not null) _btnSort.Click += (_, _) => CycleSort();
        if (_btnMaxAll is not null) _btnMaxAll.Click += (_, _) => ConfirmMaxAll();

        AppSessionHolder.SessionStateChanged += RefreshAll;
        RefreshAll();
    }

    public override void OnDestroyView()
    {
        AppSessionHolder.SessionStateChanged -= RefreshAll;
        base.OnDestroyView();
    }

    public override void OnHiddenChanged(bool hidden)
    {
        base.OnHiddenChanged(hidden);
        if (!hidden)
        {
            RefreshAll();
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
            SwitchPouch(-1);
            return true;
        }

        if (GamepadInputHelper.IsBoxNext(keyCode))
        {
            SwitchPouch(1);
            return true;
        }

        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            OpenAddItemDialog();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            CycleSort();
            return true;
        }

        return false;
    }

    private void SwitchPouch(int delta)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        var pouches = BagService.GetPouches(session.SaveFile);
        if (pouches.Count == 0) return;

        _selectedPouchIndex = (_selectedPouchIndex + delta + pouches.Count) % pouches.Count;
        RefreshAll();
    }

    private void RefreshAll()
    {
        if (AppSessionHolder.CurrentSession?.IsThreeDs == true) return;
        var session = AppSessionHolder.CurrentSession;
        if (session is null)
        {
            if (_llNoSave is not null) _llNoSave.Visibility = ViewStates.Visible;
            if (_llContent is not null) _llContent.Visibility = ViewStates.Gone;
            return;
        }

        if (_llNoSave is not null) _llNoSave.Visibility = ViewStates.Gone;
        if (_llContent is not null) _llContent.Visibility = ViewStates.Visible;

        var pouches = BagService.GetPouches(session.SaveFile);
        if (pouches.Count == 0)
        {
            _adapter?.Update([], false);
            return;
        }

        if (_selectedPouchIndex >= pouches.Count)
        {
            _selectedPouchIndex = 0;
        }

        BuildPouchStrip(pouches);

        var currentPouch = pouches[_selectedPouchIndex];
        var items = BagService.GetItems(session.SaveFile, _selectedPouchIndex, _searchQuery);
        _adapter?.Update(items, currentPouch.IsKeyItems);

        if (_tvSlotSummary is not null)
        {
            var filterSuffix = string.IsNullOrEmpty(_searchQuery) ? string.Empty : $" • Filter: \"{_searchQuery}\"";
            _tvSlotSummary.Text = $"{currentPouch.DisplayName}: {currentPouch.OccupiedCount}/{currentPouch.Capacity}{filterSuffix}";
        }

        if (_btnSearch is not null)
        {
            _btnSearch.Text = string.IsNullOrEmpty(_searchQuery) ? "Filter" : "Filter*";
        }

        if (_btnSort is not null)
        {
            _btnSort.Text = $"Sort: {_sortMode} (Y)";
        }

        if (_btnMaxAll is not null)
        {
            _btnMaxAll.Visibility = currentPouch.IsKeyItems ? ViewStates.Gone : ViewStates.Visible;
        }

        if (_tvEmptyPouch is not null)
        {
            _tvEmptyPouch.Visibility = items.Count == 0 ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    private void BuildPouchStrip(IReadOnlyList<BagPouchSummary> pouches)
    {
        if (_llPouchStrip is null || Context is null) return;
        _llPouchStrip.RemoveAllViews();

        var padH = UiHelpers.DpToPx(Resources, 8f);
        var height = UiHelpers.DpToPx(Resources, 26f);
        var gap = UiHelpers.DpToPx(Resources, 4f);

        foreach (var pouch in pouches)
        {
            var isSelected = pouch.PouchIndex == _selectedPouchIndex;
            var btn = new TextView(Context)
            {
                Text = $"{pouch.DisplayName} ({pouch.OccupiedCount})",
                TextSize = 10f,
                Gravity = GravityFlags.Center,
                Clickable = true,
                Focusable = true,
            };
            btn.SetPadding(padH, 0, padH, 0);
            btn.SetBackgroundResource(isSelected ? Resource.Drawable.bg_tab_active : Resource.Drawable.bg_tab_inactive);
            btn.SetTextColor(UiHelpers.GetThemeColor(
                Context,
                isSelected ? Resource.Color.accent_focus : Resource.Color.text_secondary));

            var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, height);
            lp.RightMargin = gap;
            btn.LayoutParameters = lp;

            var idx = pouch.PouchIndex;
            btn.Click += (_, _) =>
            {
                _selectedPouchIndex = idx;
                RefreshAll();
            };

            _llPouchStrip.AddView(btn);
        }
    }

    private void OpenSearchDialog()
    {
        if (Context is null) return;
        SearchablePickerDialog.ShowTextInput(
            Context,
            "Filter Items (empty to clear)",
            _searchQuery,
            query =>
            {
                _searchQuery = query.Trim();
                RefreshAll();
            },
            hint: "Item name...");
    }

    private void OpenAddItemDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var pouches = BagService.GetPouches(session.SaveFile);
        if ((uint)_selectedPouchIndex >= (uint)pouches.Count) return;

        var pouch = pouches[_selectedPouchIndex];
        var options = BagService.GetValidItemOptions(session.SaveFile, _selectedPouchIndex);
        if (options.Count == 0)
        {
            Toast.MakeText(Context, "No valid items available for this pouch.", ToastLength.Short)?.Show();
            return;
        }

        SearchablePickerDialog.Show(
            Context,
            $"Add to {pouch.DisplayName}",
            options,
            -1,
            chosen =>
            {
                if (pouch.IsKeyItems)
                {
                    if (BagService.TryAddItem(session, _selectedPouchIndex, chosen.Id, 1, out var err))
                    {
                        AppSessionHolder.NotifySessionStateChanged();
                        Toast.MakeText(Context, $"Added {chosen.Name}.", ToastLength.Short)?.Show();
                    }
                    else
                    {
                        Toast.MakeText(Context, err, ToastLength.Short)?.Show();
                    }
                }
                else
                {
                    SearchablePickerDialog.ShowNumericInput(
                        Context,
                        $"Quantity for {chosen.Name}",
                        1,
                        1,
                        Math.Max(1, pouch.MaxCount),
                        qty =>
                        {
                            if (BagService.TryAddItem(session, _selectedPouchIndex, chosen.Id, qty, out var err))
                            {
                                AppSessionHolder.NotifySessionStateChanged();
                                Toast.MakeText(Context, $"Added {chosen.Name} x{qty}.", ToastLength.Short)?.Show();
                            }
                            else
                            {
                                Toast.MakeText(Context, err, ToastLength.Short)?.Show();
                            }
                        });
                }
            });
    }

    private void CycleSort()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        _sortMode = (BagSortMode)(((int)_sortMode + 1) % 3);
        BagService.SortPouch(session, _selectedPouchIndex, _sortMode, descending: _sortMode == BagSortMode.Count);
        AppSessionHolder.NotifySessionStateChanged();
        Toast.MakeText(Context, $"Sorted pouch by {_sortMode}.", ToastLength.Short)?.Show();
    }

    private void ConfirmMaxAll()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var pouches = BagService.GetPouches(session.SaveFile);
        if ((uint)_selectedPouchIndex >= (uint)pouches.Count) return;

        var pouch = pouches[_selectedPouchIndex];
        var target = Math.Min(99, Math.Max(1, pouch.MaxCount));
        UiHelpers.ShowConfirmationDialog(
            Context,
            $"Set All to x{target}?",
            $"Set quantity of every existing item in {pouch.DisplayName} to {target}?",
            "Apply",
            "Cancel",
            () =>
            {
                if (BagService.TrySetAllExistingCounts(session, _selectedPouchIndex, target, out var err))
                {
                    AppSessionHolder.NotifySessionStateChanged();
                    Toast.MakeText(Context, $"Updated all items in {pouch.DisplayName}.", ToastLength.Short)?.Show();
                }
                else
                {
                    Toast.MakeText(Context, err, ToastLength.Short)?.Show();
                }
            });
    }

    private void OnAdjustDelta(BagItemEntry item, int delta)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;
        BagService.AdjustItemCount(session, _selectedPouchIndex, item.SlotIndex, delta);
        AppSessionHolder.NotifySessionStateChanged();
    }

    private void OnEditQty(BagItemEntry item)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        var pouches = BagService.GetPouches(session.SaveFile);
        if ((uint)_selectedPouchIndex >= (uint)pouches.Count || pouches[_selectedPouchIndex].IsKeyItems)
        {
            return;
        }

        SearchablePickerDialog.ShowNumericInput(
            Context,
            item.Name,
            item.Count,
            0,
            item.MaxCount,
            qty =>
            {
                BagService.SetItemCount(session, _selectedPouchIndex, item.SlotIndex, qty);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }

    private void OnRemoveItem(BagItemEntry item)
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || Context is null) return;
        UiHelpers.ShowConfirmationDialog(
            Context,
            "Remove Item?",
            $"Remove {item.Name} (x{item.Count}) from bag?",
            "Remove",
            "Cancel",
            () =>
            {
                BagService.RemoveSlot(session, _selectedPouchIndex, item.SlotIndex);
                AppSessionHolder.NotifySessionStateChanged();
            });
    }
}
