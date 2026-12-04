using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Pokedex;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class PokedexListAdapter : RecyclerView.Adapter
{
    private readonly List<PokedexEntrySummary> _items = [];
    private readonly Action<PokedexEntrySummary> _onFocused;
    private readonly Action<PokedexEntrySummary> _onClicked;
    private ushort _selectedSpecies;

    public PokedexListAdapter(
        Action<PokedexEntrySummary> onFocused,
        Action<PokedexEntrySummary> onClicked)
    {
        _onFocused = onFocused;
        _onClicked = onClicked;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<PokedexEntrySummary> items, ushort selectedSpecies)
    {
        _items.Clear();
        _items.AddRange(items);
        _selectedSpecies = selectedSpecies;
        NotifyDataSetChanged();
    }

    public void UpdateSingle(PokedexEntrySummary updated)
    {
        var idx = _items.FindIndex(e => e.Species == updated.Species);
        if (idx >= 0)
        {
            _items[idx] = updated;
            NotifyItemChanged(idx);
        }
    }

    public int IndexOfSpecies(ushort species) => _items.FindIndex(e => e.Species == species);

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_pokedex_entry, parent, false)!;
        return new DexRowViewHolder(
            view,
            pos =>
            {
                if ((uint)pos < (uint)_items.Count)
                {
                    _selectedSpecies = _items[pos].Species;
                    _onFocused(_items[pos]);
                }
            },
            pos =>
            {
                if ((uint)pos < (uint)_items.Count)
                {
                    _selectedSpecies = _items[pos].Species;
                    _onClicked(_items[pos]);
                }
            });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is DexRowViewHolder vh && (uint)position < (uint)_items.Count)
        {
            var entry = _items[position];
            vh.Bind(entry, entry.Species == _selectedSpecies);
        }
    }

    private sealed class DexRowViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvName;
        private readonly TextView _tvForms;
        private readonly TextView _tvSeen;
        private readonly TextView _tvCaught;

        public DexRowViewHolder(View itemView, Action<int> onFocused, Action<int> onClicked)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivDexRowSprite)!;
            _tvName = itemView.FindViewById<TextView>(Resource.Id.tvDexRowName)!;
            _tvForms = itemView.FindViewById<TextView>(Resource.Id.tvDexRowForms)!;
            _tvSeen = itemView.FindViewById<TextView>(Resource.Id.tvDexRowSeen)!;
            _tvCaught = itemView.FindViewById<TextView>(Resource.Id.tvDexRowCaught)!;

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

        public void Bind(PokedexEntrySummary entry, bool isSelected)
        {
            var ctx = ItemView.Context!;
            _ivSprite.SetImageDrawable(SpriteCache.GetPixelArtDrawable(ctx.Assets, ctx.Resources, entry.SpritePath));
            _tvName.Text = $"#{entry.Species:000} {entry.SpeciesName}";
            _tvName.SetTextColor(UiHelpers.GetThemeColor(
                ctx,
                isSelected ? Resource.Color.accent_focus : Resource.Color.text_primary));

            if (entry.HasForms)
            {
                _tvForms.Visibility = ViewStates.Visible;
                _tvForms.Text = $"{entry.SeenFormCount}/{entry.FormCount}";
            }
            else
            {
                _tvForms.Visibility = ViewStates.Gone;
            }

            _tvSeen.SetBackgroundResource(entry.Seen
                ? Resource.Drawable.bg_pill_selected
                : Resource.Drawable.bg_tab_inactive);
            _tvSeen.SetTextColor(UiHelpers.GetThemeColor(
                ctx,
                entry.Seen ? Resource.Color.status_fishy : Resource.Color.text_muted));

            _tvCaught.SetBackgroundResource(entry.Caught
                ? Resource.Drawable.bg_pill_selected
                : Resource.Drawable.bg_tab_inactive);
            _tvCaught.SetTextColor(UiHelpers.GetThemeColor(
                ctx,
                entry.Caught ? Resource.Color.status_legal : Resource.Color.text_muted));
        }
    }
}
