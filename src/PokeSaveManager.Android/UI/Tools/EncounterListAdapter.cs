using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using PKHeX.Core;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Encounters;

namespace PokeSaveManager.Android.UI.Tools;

public sealed class EncounterListAdapter : RecyclerView.Adapter
{
    private readonly List<EncounterEntry> _items = [];
    private readonly Action<EncounterEntry> _onClick;

    public EncounterListAdapter(Action<EncounterEntry> onClick)
    {
        _onClick = onClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(IReadOnlyList<EncounterEntry> items)
    {
        _items.Clear();
        _items.AddRange(items);
        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_encounter_row, parent, false)!;
        return new EncounterRowViewHolder(view, pos =>
        {
            if ((uint)pos < (uint)_items.Count)
            {
                _onClick(_items[pos]);
            }
        });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is EncounterRowViewHolder vh && (uint)position < (uint)_items.Count)
        {
            vh.Bind(_items[position]);
        }
    }

    private sealed class EncounterRowViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvVersion;
        private readonly TextView _tvMeta;
        private readonly TextView _tvType;

        public EncounterRowViewHolder(View itemView, Action<int> onClick)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivEncRowSprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvEncRowTitle)!;
            _tvVersion = itemView.FindViewById<TextView>(Resource.Id.tvEncRowVersion)!;
            _tvMeta = itemView.FindViewById<TextView>(Resource.Id.tvEncRowMeta)!;
            _tvType = itemView.FindViewById<TextView>(Resource.Id.tvEncRowType)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onClick(pos);
                }
            };
        }

        public void Bind(EncounterEntry item)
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

            var lv = item.LevelMin == item.LevelMax
                ? $"Lv.{item.LevelMin}"
                : $"Lv.{item.LevelMin}–{item.LevelMax}";
            var shinyTag = item.ShinyRule == Shiny.Always ? " ★" : string.Empty;
            _tvTitle.Text = $"{item.SpeciesName}{shinyTag} • {lv}";
            _tvVersion.Text = $"[G{item.Generation} {item.VersionLabel}]";
            _tvMeta.Text = $"{item.LocationName} • {item.EncounterName}";
            _tvType.Text = item.TypeBadge;

            var colorRes = item.Group switch
            {
                EncounterTypeGroup.Slot => Resource.Color.status_legal,
                EncounterTypeGroup.Static => Resource.Color.accent_focus,
                EncounterTypeGroup.Mystery => Resource.Color.status_fishy,
                EncounterTypeGroup.Trade => Resource.Color.gender_female,
                _ => Resource.Color.text_primary,
            };
            _tvType.SetTextColor(UiHelpers.GetThemeColor(ctx, colorRes));
        }
    }
}
