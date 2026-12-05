using System.Globalization;
using Android.OS;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Feebas;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Fragment = AndroidX.Fragment.App.Fragment;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class FeebasFragment : Fragment, IGamepadKeyHandler
{
    private const string LogTag = "PokeSaveManager";

    private TextView? _btnBack;
    private TextView? _tvTitle;
    private TextView? _btnEditSeed;
    private TextView? _btnRandomize;
    private FeebasMapView? _mapView;
    private TextView? _tvSeedValue;
    private TextView? _tvSeedMeta;
    private RecyclerView? _rvTiles;

    private FeebasTileAdapter? _adapter;
    private FeebasLocatorResult? _result;
    private int _selectedSpotIndex;

    public override View? OnCreateView(
        LayoutInflater inflater,
        ViewGroup? container,
        Bundle? savedInstanceState) =>
        inflater.Inflate(Resource.Layout.fragment_tool_feebas, container, false);

    public override void OnViewCreated(View view, Bundle? savedInstanceState)
    {
        base.OnViewCreated(view, savedInstanceState);

        _btnBack = view.FindViewById<TextView>(Resource.Id.btnFeebasBack);
        _tvTitle = view.FindViewById<TextView>(Resource.Id.tvFeebasTitle);
        _btnEditSeed = view.FindViewById<TextView>(Resource.Id.btnFeebasEditSeed);
        _btnRandomize = view.FindViewById<TextView>(Resource.Id.btnFeebasRandomize);
        _mapView = view.FindViewById<FeebasMapView>(Resource.Id.feebasMapView);
        _tvSeedValue = view.FindViewById<TextView>(Resource.Id.tvFeebasSeedValue);
        _tvSeedMeta = view.FindViewById<TextView>(Resource.Id.tvFeebasSeedMeta);
        _rvTiles = view.FindViewById<RecyclerView>(Resource.Id.rvFeebasTiles);

        _adapter = new FeebasTileAdapter(OnTileSelected);
        if (_rvTiles is not null && Context is not null)
        {
            _rvTiles.SetLayoutManager(new LinearLayoutManager(Context));
            _rvTiles.SetItemAnimator(null);
            _rvTiles.SetAdapter(_adapter);
        }

        if (_mapView is not null)
        {
            _mapView.SpotTapped += idx =>
            {
                OnTileSelected(idx);
                _rvTiles?.ScrollToPosition(idx);
            };
        }

        if (_btnBack is not null) _btnBack.Click += (_, _) => (ParentFragment as IToolSubScreenHost)?.ReturnToHub();
        if (_btnEditSeed is not null) _btnEditSeed.Click += (_, _) => ShowEditSeedDialog();
        if (_btnRandomize is not null) _btnRandomize.Click += (_, _) => RandomizeSeed();

        RefreshUi();
        _rvTiles?.Post(() =>
        {
            var vh = _rvTiles.FindViewHolderForAdapterPosition(0);
            vh?.ItemView?.RequestFocus();
        });
    }

    public bool HandleGamepadKey(Keycode keyCode)
    {
        if (GamepadInputHelper.IsSecondaryAction(keyCode))
        {
            ShowEditSeedDialog();
            return true;
        }

        if (GamepadInputHelper.IsSwapAction(keyCode))
        {
            RandomizeSeed();
            return true;
        }

        return false;
    }

    private void OnTileSelected(int index)
    {
        _selectedSpotIndex = index;
        _mapView?.SetSelectedSpotIndex(index);
    }

    private void RefreshUi()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null) return;

        _result = AppSessionHolder.FeebasService.Read(session.SaveFile);
        if (!_result.Capabilities.IsSupported) return;

        if (_tvTitle is not null)
        {
            _tvTitle.Text = $"Feebas Locator — {_result.AreaName} ({_result.TotalWaterTiles} tiles)";
        }

        if (_tvSeedValue is not null)
        {
            _tvSeedValue.Text = $"Seed: {_result.FormattedSeedHex} ({_result.Seed})";
        }

        if (_tvSeedMeta is not null)
        {
            var details = _result.Capabilities.Mode == FeebasSupportMode.Gen3Rse
                ? $"{_result.Tiles.Count} rolls, {_result.UniqueTileCount} unique, {_result.FishableTileCount} fishable"
                : "Changing the group seed also affects the lottery, swarms and Great Marsh.";
            _tvSeedMeta.Text = $"{details}\n{_result.ExtraMetaLine}";
        }

        _selectedSpotIndex = Math.Clamp(_selectedSpotIndex, 0, Math.Max(0, _result.Tiles.Count - 1));
        _adapter?.SubmitList(_result.Tiles);
        _mapView?.SetData(_result, _selectedSpotIndex);
    }

    private void ShowEditSeedDialog()
    {
        var session = AppSessionHolder.CurrentSession;
        if (Context is null || session is null || _result is null || !_result.Capabilities.CanEditSeed) return;

        var is16Bit = _result.SeedBitWidth == 16;
        var input = new EditText(Context)
        {
            Text = _result.FormattedSeedHex,
            InputType = global::Android.Text.InputTypes.ClassText | global::Android.Text.InputTypes.TextFlagNoSuggestions,
        };
        input.SetTextColor(UiHelpers.GetThemeColor(Context, Resource.Color.text_primary));
        input.SetHintTextColor(UiHelpers.GetThemeColor(Context, Resource.Color.text_muted));
        input.Hint = is16Bit ? "Hex (0x0000–0xFFFF) or decimal" : "Hex (0x00000000–0xFFFFFFFF) or decimal";
        input.SelectAll();

        var container = new FrameLayout(Context);
        var pad = UiHelpers.DpToPx(Context.Resources, 16f);
        container.SetPadding(pad, UiHelpers.DpToPx(Context.Resources, 8f), pad, 0);
        container.AddView(input);

        var builder = new AlertDialog.Builder(Context);
        builder.SetTitle(is16Bit ? "Edit Feebas Seed (16-bit)" : "Edit Group Seed (32-bit)");
        if (!is16Bit)
            builder.SetMessage("Changing the group seed also affects the lottery, swarms and Great Marsh.");
        builder.SetView(container);
        builder.SetPositiveButton("Apply", (_, _) =>
        {
            var raw = input.Text?.Trim() ?? string.Empty;
            if (!TryParseSeed(raw, is16Bit, out var parsed))
            {
                Toast.MakeText(
                    Context,
                    is16Bit
                        ? "Enter a valid 16-bit hex (0x0000–0xFFFF) or decimal (0–65535)."
                        : "Enter a valid 32-bit hex (0x00000000–0xFFFFFFFF) or decimal.",
                    ToastLength.Short)?.Show();
                return;
            }

            AppSessionHolder.FeebasService.SetSeed(session.SaveFile, parsed);
            session.MarkDirty();
            AppSessionHolder.NotifySessionStateChanged();
            Log.Info(LogTag, $"Updated Feebas seed to 0x{parsed:X}.");
            RefreshUi();
        });
        builder.SetNegativeButton("Cancel", (_, _) => { });

        var dialog = builder.Create()!;
        UiHelpers.AttachGamepadDialogHandlers(dialog);
        dialog.Show();
        input.RequestFocus();
    }

    private void RandomizeSeed()
    {
        var session = AppSessionHolder.CurrentSession;
        if (session is null || _result is null || !_result.Capabilities.CanEditSeed) return;

        var updated = AppSessionHolder.FeebasService.RandomizeSeed(session.SaveFile);
        session.MarkDirty();
        AppSessionHolder.NotifySessionStateChanged();
        Log.Info(LogTag, $"Randomized Feebas seed to {updated.FormattedSeedHex}.");
        RefreshUi();
    }

    private static bool TryParseSeed(string raw, bool is16Bit, out uint seed)
    {
        seed = 0;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        bool parsedOk;
        uint value;
        if (raw.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            parsedOk = uint.TryParse(raw[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
        else if (raw.Any(c => (c >= 'A' && c <= 'F') || (c >= 'a' && c <= 'f')))
        {
            parsedOk = uint.TryParse(raw, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value);
        }
        else
        {
            parsedOk = uint.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
        }

        if (!parsedOk) return false;
        if (is16Bit && value > ushort.MaxValue) return false;

        seed = value;
        return true;
    }
}
