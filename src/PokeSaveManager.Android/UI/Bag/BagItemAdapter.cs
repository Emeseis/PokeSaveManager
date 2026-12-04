using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Bag;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Android.UI.Bag;

public sealed class BagItemAdapter(
    Action<BagItemEntry, int> onAdjustDelta,
    Action<BagItemEntry> onEditQty,
    Action<BagItemEntry> onRemove) : RecyclerView.Adapter
{
    private IReadOnlyList<BagItemEntry> _items = [];
    private bool _isKeyItems;

    public override int ItemCount => _items.Count;

    public void Update(IReadOnlyList<BagItemEntry> items, bool isKeyItems)
    {
        _items = items;
        _isKeyItems = isKeyItems;
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_bag_row, parent, false)!;
        return new BagViewHolder(view, onAdjustDelta, onEditQty, onRemove);
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is BagViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position], _isKeyItems);
        }
    }

    private sealed class BagViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvName;
        private readonly TextView _btnDec10;
        private readonly TextView _btnDec1;
        private readonly TextView _btnQty;
        private readonly TextView _btnInc1;
        private readonly TextView _btnInc10;
        private readonly TextView _btnRemove;
        private BagItemEntry? _current;

        public BagViewHolder(
            View itemView,
            Action<BagItemEntry, int> onAdjustDelta,
            Action<BagItemEntry> onEditQty,
            Action<BagItemEntry> onRemove) : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivBagItemSprite)!;
            _tvName = itemView.FindViewById<TextView>(Resource.Id.tvBagItemName)!;
            _btnDec10 = itemView.FindViewById<TextView>(Resource.Id.btnBagDec10)!;
            _btnDec1 = itemView.FindViewById<TextView>(Resource.Id.btnBagDec1)!;
            _btnQty = itemView.FindViewById<TextView>(Resource.Id.btnBagQty)!;
            _btnInc1 = itemView.FindViewById<TextView>(Resource.Id.btnBagInc1)!;
            _btnInc10 = itemView.FindViewById<TextView>(Resource.Id.btnBagInc10)!;
            _btnRemove = itemView.FindViewById<TextView>(Resource.Id.btnBagRemove)!;

            itemView.Click += (_, _) => { if (_current is not null) onEditQty(_current); };
            _btnDec10.Click += (_, _) => { if (_current is not null) onAdjustDelta(_current, -10); };
            _btnDec1.Click += (_, _) => { if (_current is not null) onAdjustDelta(_current, -1); };
            _btnQty.Click += (_, _) => { if (_current is not null) onEditQty(_current); };
            _btnInc1.Click += (_, _) => { if (_current is not null) onAdjustDelta(_current, 1); };
            _btnInc10.Click += (_, _) => { if (_current is not null) onAdjustDelta(_current, 10); };
            _btnRemove.Click += (_, _) => { if (_current is not null) onRemove(_current); };
        }

        public void Bind(BagItemEntry item, bool isKeyItems)
        {
            _current = item;
            var ctx = ItemView.Context!;
            var bmp = SpriteCache.GetBitmap(ctx.Assets, item.SpritePath)
                ?? SpriteCache.GetBitmap(ctx.Assets, SpritePaths.ItemFallbackFile);
            _ivSprite.SetImageBitmap(bmp);
            _tvName.Text = item.Name;
            _btnQty.Text = $"x{item.Count}";

            var qtyVis = isKeyItems ? ViewStates.Gone : ViewStates.Visible;
            _btnDec10.Visibility = qtyVis;
            _btnDec1.Visibility = qtyVis;
            _btnInc1.Visibility = qtyVis;
            _btnInc10.Visibility = qtyVis;
            _btnQty.Enabled = !isKeyItems;
        }
    }
}
