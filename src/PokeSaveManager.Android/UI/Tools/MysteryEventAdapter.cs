using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.MysteryGifts;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class MysteryEventAdapter : RecyclerView.Adapter
{
    private readonly List<MysteryEventEntry> _items = [];
    private readonly Action<MysteryEventEntry> _onClick;

    public MysteryEventAdapter(Action<MysteryEventEntry> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<MysteryEventEntry> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_mystery_event_row, parent, false)!;
        return new EventViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is EventViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class EventViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvGen;
        private readonly TextView _tvSubtitle;
        private readonly TextView _tvAction;

        public EventViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivMgEventSprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvMgEventTitle)!;
            _tvGen = itemView.FindViewById<TextView>(Resource.Id.tvMgEventGen)!;
            _tvSubtitle = itemView.FindViewById<TextView>(Resource.Id.tvMgEventSubtitle)!;
            _tvAction = itemView.FindViewById<TextView>(Resource.Id.tvMgEventAction)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(MysteryEventEntry item)
        {
            var ctx = ItemView.Context!;
            var bmp = SpriteCache.GetBitmap(ctx.Assets, item.SpritePath);
            if (bmp is not null)
            {
                _ivSprite.SetImageBitmap(bmp);
            }
            else
            {
                _ivSprite.SetImageDrawable(null);
            }

            _tvTitle.Text = item.Title;
            _tvGen.Text = $"[G{item.Generation} {item.VersionLabel}]";
            _tvSubtitle.Text = item.Subtitle;
            _tvAction.Text = item.IsEntity ? "Gen" : "Card";
            _tvAction.SetTextColor(UiHelpers.GetThemeColor(
                ctx,
                item.IsEntity ? Resource.Color.status_legal : Resource.Color.status_fishy));
        }
    }
}
