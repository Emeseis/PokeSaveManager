using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Saves;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Android.UI.PartyBox;

public sealed class SlotGridAdapter : RecyclerView.Adapter
{
    private static readonly Java.Lang.Object HighlightPayload = new Java.Lang.String("highlight");

    private readonly Action<PokemonSlotRef> _onSlotFocused;
    private readonly Action<PokemonSlotRef> _onSlotClicked;

    private SaveSession? _session;
    private int _boxIndex;
    private PokemonSlotRef? _selectedSlot;
    private PokemonSlotRef? _swapSource;
    private int _cellHeightPx;

    private PKM[] _cachedSlots = [];
    private SaveSession? _cachedSession;
    private int _cachedBoxIndex = -1;
    private int _cachedRevision = -1;

    public SlotGridAdapter(
        Action<PokemonSlotRef> onSlotFocused,
        Action<PokemonSlotRef> onSlotClicked)
    {
        _onSlotFocused = onSlotFocused;
        _onSlotClicked = onSlotClicked;
        HasStableIds = true;
    }

    public override int ItemCount => _session?.BoxSlotCount ?? 0;

    public override long GetItemId(int position) => position;

    public void UpdateState(
        SaveSession? session,
        int boxIndex,
        PokemonSlotRef? selectedSlot,
        PokemonSlotRef? swapSource,
        DisplayMetrics? metrics)
    {
        _session = session;
        _boxIndex = boxIndex;
        _selectedSlot = selectedSlot;
        _swapSource = swapSource;

        if (session is null)
        {
            _cachedSlots = [];
            _cachedSession = null;
            _cachedBoxIndex = -1;
            _cachedRevision = -1;
        }
        else if (!ReferenceEquals(_cachedSession, session) ||
                 _cachedBoxIndex != boxIndex ||
                 _cachedRevision != session.Revision ||
                 _cachedSlots.Length != session.BoxSlotCount)
        {
            var slotCount = session.BoxSlotCount;
            if (_cachedSlots.Length != slotCount)
            {
                _cachedSlots = new PKM[slotCount];
            }

            for (var i = 0; i < slotCount; i++)
            {
                _cachedSlots[i] = session.GetBoxSlot(boxIndex, i);
            }

            _cachedSession = session;
            _cachedBoxIndex = boxIndex;
            _cachedRevision = session.Revision;
        }

        var rows = session?.BoxSlotCount == 20 ? 4 : 5;
        var heightDp = rows == 4 ? 90f : 72f;
        _cellHeightPx = metrics is not null
            ? (int)TypedValue.ApplyDimension(ComplexUnitType.Dip, heightDp, metrics)
            : (int)heightDp;

        NotifyDataSetChanged();
    }

    public void UpdateHighlightOnly(PokemonSlotRef? selectedSlot, PokemonSlotRef? swapSource)
    {
        var previousSelected = _selectedSlot;
        var previousSwap = _swapSource;
        if (previousSelected == selectedSlot && previousSwap == swapSource)
        {
            return;
        }

        _selectedSlot = selectedSlot;
        _swapSource = swapSource;

        if (previousSelected is { IsBox: true } pSel && pSel.BoxIndex == _boxIndex)
        {
            NotifyItemChanged(pSel.SlotIndex, HighlightPayload);
        }

        if (selectedSlot is { IsBox: true } nSel && nSel.BoxIndex == _boxIndex)
        {
            NotifyItemChanged(nSel.SlotIndex, HighlightPayload);
        }

        if (previousSwap is { IsBox: true } pSwap && pSwap.BoxIndex == _boxIndex)
        {
            NotifyItemChanged(pSwap.SlotIndex, HighlightPayload);
        }

        if (swapSource is { IsBox: true } nSwap && nSwap.BoxIndex == _boxIndex)
        {
            NotifyItemChanged(nSwap.SlotIndex, HighlightPayload);
        }
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_box_slot, parent, false)!;

        return new BoxSlotViewHolder(
            view,
            pos =>
            {
                if (_session is not null && (uint)pos < (uint)_session.BoxSlotCount)
                {
                    _onSlotFocused(PokemonSlotRef.Box(_boxIndex, pos));
                }
            },
            pos =>
            {
                if (_session is not null && (uint)pos < (uint)_session.BoxSlotCount)
                {
                    _onSlotClicked(PokemonSlotRef.Box(_boxIndex, pos));
                }
            });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position, IList<Java.Lang.Object> payloads)
    {
        if (payloads.Count > 0 && holder is BoxSlotViewHolder vh && _session is not null && (uint)position < (uint)_session.BoxSlotCount)
        {
            var slotRef = PokemonSlotRef.Box(_boxIndex, position);
            vh.UpdateBackgroundOnly(_selectedSlot == slotRef, _swapSource == slotRef);
            return;
        }

        OnBindViewHolder(holder, position);
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is not BoxSlotViewHolder vh || _session is null || (uint)position >= (uint)_cachedSlots.Length)
        {
            return;
        }

        if (_cellHeightPx > 0 && vh.ItemView.LayoutParameters is { } lp && lp.Height != _cellHeightPx)
        {
            lp.Height = _cellHeightPx;
            vh.ItemView.LayoutParameters = lp;
        }

        var slotRef = PokemonSlotRef.Box(_boxIndex, position);
        var pkm = _cachedSlots[position];
        var isSelected = _selectedSlot == slotRef;
        var isSwapSource = _swapSource == slotRef;

        vh.Bind(pkm, isSelected, isSwapSource);
    }

    private sealed class BoxSlotViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvShiny;
        private readonly TextView _tvLevel;

        public BoxSlotViewHolder(
            View itemView,
            Action<int> onFocused,
            Action<int> onClicked) : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivSlotSprite)!;
            _tvShiny = itemView.FindViewById<TextView>(Resource.Id.tvSlotShiny)!;
            _tvLevel = itemView.FindViewById<TextView>(Resource.Id.tvSlotLevel)!;

            itemView.FocusChange += (_, args) =>
            {
                if (args.HasFocus)
                {
                    var pos = BindingAdapterPosition;
                    if (pos != RecyclerView.NoPosition)
                    {
                        onFocused(pos);
                    }
                }
            };

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClicked(pos);
                }
            };
        }

        public void UpdateBackgroundOnly(bool isSelected, bool isSwapSource)
        {
            var bgRes = isSwapSource
                ? Resource.Drawable.bg_slot_swap_source
                : isSelected
                    ? Resource.Drawable.bg_slot_selected
                    : Resource.Drawable.bg_slot_normal;
            ItemView.SetBackgroundResource(bgRes);
        }

        public void Bind(PKM pkm, bool isSelected, bool isSwapSource)
        {
            UpdateBackgroundOnly(isSelected, isSwapSource);

            if (pkm.Species > 0)
            {
                var relPath = SpritePaths.GetPokemonSprite(pkm);
                var drawable = SpriteCache.GetPixelArtDrawable(
                    ItemView.Context?.Assets,
                    ItemView.Resources,
                    relPath);
                _ivSprite.SetImageDrawable(drawable);
                _tvShiny.Visibility = pkm.IsShiny ? ViewStates.Visible : ViewStates.Gone;
                _tvLevel.Text = pkm.IsEgg ? "Ovo" : $"Lv.{pkm.CurrentLevel}";
            }
            else
            {
                _ivSprite.SetImageDrawable(null);
                _tvShiny.Visibility = ViewStates.Gone;
                _tvLevel.Text = string.Empty;
            }
        }
    }
}
