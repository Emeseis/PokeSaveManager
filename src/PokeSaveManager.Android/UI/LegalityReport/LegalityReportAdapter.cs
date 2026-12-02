using Android.Graphics;
using Android.Views;
using Android.Widget;
using AndroidX.Core.Content;
using AndroidX.RecyclerView.Widget;
using PokeSaveManager.Android.Infrastructure;
using PokeSaveManager.Core.Editing;
using PokeSaveManager.Core.Legality;

namespace PokeSaveManager.Android.UI.LegalityReport;

public sealed class LegalityReportAdapter : RecyclerView.Adapter
{
    private readonly List<LegalityReportEntry> _items = [];
    private readonly Dictionary<PokemonSlotRef, LegalizationChanges> _diffsBySlot = [];
    private readonly Action<LegalityReportEntry> _onItemClick;
    private readonly Action<LegalityReportEntry, LegalizationChanges> _onDiffClick;

    public LegalityReportAdapter(
        Action<LegalityReportEntry> onItemClick,
        Action<LegalityReportEntry, LegalizationChanges> onDiffClick)
    {
        _onItemClick = onItemClick;
        _onDiffClick = onDiffClick;
    }

    public override int ItemCount => _items.Count;

    public void SubmitList(
        IReadOnlyList<LegalityReportEntry> items,
        IReadOnlyDictionary<PokemonSlotRef, LegalizationChanges>? diffsBySlot = null)
    {
        _items.Clear();
        _items.AddRange(items);

        _diffsBySlot.Clear();
        if (diffsBySlot is not null)
        {
            foreach (var kv in diffsBySlot)
            {
                _diffsBySlot[kv.Key] = kv.Value;
            }
        }

        NotifyDataSetChanged();
    }

    public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
    {
        var view = LayoutInflater.From(parent.Context)!
            .Inflate(Resource.Layout.item_legality_entry, parent, false)!;
        return new EntryViewHolder(
            view,
            pos =>
            {
                if ((uint)pos < (uint)_items.Count)
                {
                    _onItemClick(_items[pos]);
                }
            },
            pos =>
            {
                if ((uint)pos < (uint)_items.Count)
                {
                    var item = _items[pos];
                    if (_diffsBySlot.TryGetValue(item.Slot, out var diff) && !diff.IsEmpty)
                    {
                        _onDiffClick(item, diff);
                    }
                }
            });
    }

    public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
    {
        if (holder is EntryViewHolder vh && (uint)position < (uint)_items.Count)
        {
            var entry = _items[position];
            _diffsBySlot.TryGetValue(entry.Slot, out var diff);
            vh.Bind(entry, diff);
        }
    }

    private sealed class EntryViewHolder : RecyclerView.ViewHolder
    {
        private readonly ImageView _ivSprite;
        private readonly TextView _tvTitle;
        private readonly TextView _tvLocation;
        private readonly TextView _tvIssue;
        private readonly TextView _btnRowDiff;
        private readonly TextView _tvBadge;

        public EntryViewHolder(View itemView, Action<int> onRowClick, Action<int> onDiffClick)
            : base(itemView)
        {
            _ivSprite = itemView.FindViewById<ImageView>(Resource.Id.ivLegalitySprite)!;
            _tvTitle = itemView.FindViewById<TextView>(Resource.Id.tvLegalityTitle)!;
            _tvLocation = itemView.FindViewById<TextView>(Resource.Id.tvLegalityLocation)!;
            _tvIssue = itemView.FindViewById<TextView>(Resource.Id.tvLegalityIssue)!;
            _btnRowDiff = itemView.FindViewById<TextView>(Resource.Id.btnLegalityRowDiff)!;
            _tvBadge = itemView.FindViewById<TextView>(Resource.Id.tvLegalityBadge)!;

            itemView.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onRowClick(pos);
                }
            };

            _btnRowDiff.Click += (_, _) =>
            {
                var pos = BindingAdapterPosition;
                if (pos != RecyclerView.NoPosition)
                {
                    onDiffClick(pos);
                }
            };
        }

        public void Bind(LegalityReportEntry entry, LegalizationChanges? diff)
        {
            var ctx = ItemView.Context!;
            _ivSprite.SetImageDrawable(SpriteCache.GetPixelArtDrawable(ctx.Assets, ctx.Resources, entry.SpritePath));

            var shinyPrefix = entry.IsShiny ? "★ " : string.Empty;
            var nickSuffix = !string.Equals(entry.Nickname, entry.SpeciesName, StringComparison.OrdinalIgnoreCase)
                ? $" ({entry.Nickname})"
                : string.Empty;
            _tvTitle.Text = $"{shinyPrefix}{entry.SpeciesName}{nickSuffix} • Lv.{entry.Level}";
            _tvLocation.Text = entry.Location;

            if (entry.Status == LegalityStatus.Legal)
            {
                _tvIssue.Text = diff is { IsEmpty: false }
                    ? $"Legalizado ({diff.Count} alteração(ões))"
                    : "Legal — nenhuma pendência.";
                _tvIssue.SetTextColor(new Color(ContextCompat.GetColor(ctx, Resource.Color.text_secondary)));
            }
            else
            {
                _tvIssue.Text = entry.FirstIssue;
                var issueColor = entry.Status == LegalityStatus.Fishy
                    ? Resource.Color.status_fishy
                    : Resource.Color.status_illegal;
                _tvIssue.SetTextColor(new Color(ContextCompat.GetColor(ctx, issueColor)));
            }

            var (badgeText, badgeColorRes) = entry.Status switch
            {
                LegalityStatus.Legal => ("● Legal", Resource.Color.status_legal),
                LegalityStatus.Fishy => ("▲ Fishy", Resource.Color.status_fishy),
                _ => ("✖ Illegal", Resource.Color.status_illegal),
            };
            _tvBadge.Text = badgeText;
            _tvBadge.SetTextColor(new Color(ContextCompat.GetColor(ctx, badgeColorRes)));

            if (diff is { IsEmpty: false })
            {
                _btnRowDiff.Visibility = ViewStates.Visible;
                _btnRowDiff.Text = $"Diff ({diff.Count})";
            }
            else
            {
                _btnRowDiff.Visibility = ViewStates.Gone;
            }
        }
    }
}
