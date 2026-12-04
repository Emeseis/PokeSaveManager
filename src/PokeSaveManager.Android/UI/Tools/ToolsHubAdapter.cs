using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;

namespace PokeSaveManager.Android.UI.Tools;

public enum ToolId
{
    Pokedex = 0,
    AdvancedSearch = 1,
    EncounterDatabase = 2,
    MysteryGift = 3,
    BatchEditor = 4,
    RtcClock = 5,
    FeebasLocator = 6,
    Records = 7,
}

public sealed record ToolHubItem(
    ToolId Id,
    string Title,
    string Description,
    string StatusBadge,
    string MetaLine,
    bool IsAvailable,
    int BadgeColorRes,
    string? UnavailableReason = null);

public sealed class ToolsHubAdapter : RecyclerView.Adapter
{
    private readonly List<ToolHubItem> _items = [];
    private readonly Action<ToolHubItem> _onClick;
    private readonly Action<ToolHubItem> _onFocus;

    public ToolsHubAdapter(Action<ToolHubItem> onClick, Action<ToolHubItem> onFocus)
    {
        _onClick = onClick;
        _onFocus = onFocus;
    }

    public override int ItemCount => _items.Count;

    public int IndexOf(ToolId id) => _items.FindIndex(i => i.Id == id);

    public void SubmitList(IReadOnlyList<ToolHubItem> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_tool_card, parent, false)!;
        return new ToolCardViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        }, pos =>
        {
            if ((uint)pos < (uint)_items.Count) _onFocus(_items[pos]);
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is ToolCardViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class ToolCardViewHolder : RecyclerView.ViewHolder
    {
        private readonly TextView _tvTitle;
        private readonly TextView _tvBadge;
        private readonly TextView _tvDesc;
        private readonly TextView _tvMeta;

        public ToolCardViewHolder(View itemView, Action<int> onClick, Action<int> onFocus)
            : base(itemView)
        {
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvToolTitle)!;
            _tvBadge = itemView.FindViewById<TextView>(Resource.Id.tvToolStatusBadge)!;
            _tvDesc = itemView.FindViewById<TextView>(Resource.Id.tvToolDescription)!;
            _tvMeta = itemView.FindViewById<TextView>(Resource.Id.tvToolMeta)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
            itemView.FocusChange += (_, e) =>
            {
                if (e.HasFocus) onFocus(BindingAdapterPosition);
            };
        }

        public void Bind(ToolHubItem item)
        {
            var ctx = ItemView.Context!;
            _tvTitle.Text = item.Title;
            _tvBadge.Text = item.StatusBadge;
            _tvBadge.SetTextColor(UiHelpers.GetThemeColor(ctx, item.BadgeColorRes));
            _tvDesc.Text = item.Description;
            _tvMeta.Text = item.MetaLine;
            _tvMeta.SetTextColor(UiHelpers.GetThemeColor(
                ctx,
                item.IsAvailable ? Resource.Color.accent_focus : Resource.Color.text_muted));
            ItemView.Alpha = item.IsAvailable ? 1f : 0.6f;
        }
    }
}
