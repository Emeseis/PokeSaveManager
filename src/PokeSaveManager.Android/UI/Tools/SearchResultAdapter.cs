using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Search;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class SearchResultAdapter : RecyclerView.Adapter
{
    private readonly List<PokemonSearchResult> _items = [];
    private readonly Action<PokemonSearchResult> _onClick;

    public SearchResultAdapter(Action<PokemonSearchResult> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<PokemonSearchResult> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_search_result, parent, false)!;
        return new ResultViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is ResultViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class ResultViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvLocation;
        private readonly TextView _tvMeta;
        private readonly TextView _tvAction;

        public ResultViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivSearchRowSprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvSearchRowTitle)!;
            _tvLocation = itemView.FindViewById<TextView>(Resource.Id.tvSearchRowLocation)!;
            _tvMeta = itemView.FindViewById<TextView>(Resource.Id.tvSearchRowMeta)!;
            _tvAction = itemView.FindViewById<TextView>(Resource.Id.tvSearchRowAction)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(PokemonSearchResult item)
        {
            var ctx = ItemView.Context!;
            _ivSprite.SetImageDrawable(SpriteCache.GetPixelArtDrawable(ctx.Assets, ctx.Resources, item.SpritePath));

            var shiny = item.IsShiny ? "★ " : string.Empty;
            var nick = !string.Equals(item.Nickname, item.SpeciesName, StringComparison.OrdinalIgnoreCase)
                ? $" ({item.Nickname})"
                : string.Empty;
            var lv = item.IsEgg ? "Egg" : $"Lv.{item.Level}";
            _tvTitle.Text = $"{shiny}{item.SpeciesName}{nick} • {lv} • [G{item.Generation}]";

            _tvLocation.Text = item.LocationLabel;

            var ivUnit = item.MaxIvPerStat == 15 ? "DVs" : "IVs";
            var perfSuffix = item.PerfectIvCount > 0 ? $" ({item.PerfectIvCount}×{item.MaxIvPerStat})" : string.Empty;
            var legSuffix = item.Legality is { } leg ? $" • {UiHelpers.GetLegalityDisplay(leg).Label}" : string.Empty;

            if (item.Generation >= 3)
            {
                _tvMeta.Text = $"{item.NatureName} • {item.AbilityName} • {item.HeldItemName} • {ivUnit} {item.IvTotal}{perfSuffix}{legSuffix}";
            }
            else
            {
                _tvMeta.Text = $"{item.HeldItemName} • {ivUnit} {item.IvTotal}{perfSuffix}{legSuffix}";
            }

            if (item.Source == SearchResultSource.Bank)
            {
                _tvAction.Text = "Bank";
                _tvAction.SetTextColor(UiHelpers.GetThemeColor(ctx, Resource.Color.status_fishy));
            }
            else
            {
                _tvAction.Text = "Edit";
                _tvAction.SetTextColor(UiHelpers.GetThemeColor(ctx, Resource.Color.accent_focus));
            }
        }
    }
}
