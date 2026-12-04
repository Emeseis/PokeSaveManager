using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.MysteryGifts;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class SaveCardSlotAdapter : RecyclerView.Adapter
{
    private readonly List<SaveCardSlotInfo> _items = [];
    private readonly Action<SaveCardSlotInfo> _onClick;

    public SaveCardSlotAdapter(Action<SaveCardSlotInfo> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<SaveCardSlotInfo> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_wonder_card_slot, parent, false)!;
        return new SlotViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is SlotViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class SlotViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvTag;
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvSubtitle;
        private readonly TextView _tvBadge;

        public SlotViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _tvTag = itemView.FindViewById<TextView>(Resource.Id.tvWcSlotTag)!;
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivWcSlotSprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvWcSlotTitle)!;
            _tvSubtitle = itemView.FindViewById<TextView>(Resource.Id.tvWcSlotSubtitle)!;
            _tvBadge = itemView.FindViewById<TextView>(Resource.Id.tvWcSlotBadge)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(SaveCardSlotInfo item)
        {
            var ctx = ItemView.Context!;
            _tvTag.Text = item.SlotLabel;
            _tvTitle.Text = item.Title;
            _tvSubtitle.Text = item.Subtitle;

            if (item.IsEmpty)
            {
                _ivSprite.SetImageDrawable(null);
                _tvBadge.Text = "Empty";
                _tvBadge.SetTextColor(UiHelpers.GetThemeColor(ctx, Resource.Color.text_muted));
                ItemView.Alpha = 0.72f;
            }
            else
            {
                var bmp = SpriteCache.GetBitmap(ctx.Assets, item.SpritePath);
                if (bmp is not null)
                {
                    _ivSprite.SetImageBitmap(bmp);
                }
                else
                {
                    _ivSprite.SetImageDrawable(null);
                }

                _tvBadge.Text = item.GiftUsed ? "Used" : "Active";
                _tvBadge.SetTextColor(UiHelpers.GetThemeColor(
                    ctx,
                    item.GiftUsed ? Resource.Color.status_fishy : Resource.Color.status_legal));
                ItemView.Alpha = 1f;
            }
        }
    }
}
