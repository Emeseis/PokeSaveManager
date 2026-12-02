using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Android.Infrastructure;

public static class SpriteCache
{
    private const int MaxEntries = 256;

    private readonly record struct CacheEntry(Bitmap Bitmap, LinkedListNode<string> Node);

    private static readonly Lock SyncLock = new();
    private static readonly Dictionary<string, CacheEntry> Cache = new(StringComparer.Ordinal);
    private static readonly LinkedList<string> LruOrder = new();

    public static Bitmap? GetBitmap(AssetManager? assets, string relativePath)
    {
        if (assets is null)
        {
            return null;
        }

        var normalized = string.IsNullOrWhiteSpace(relativePath)
            ? SpritePaths.PokemonFallbackFile
            : relativePath.TrimStart('/');

        lock (SyncLock)
        {
            if (Cache.TryGetValue(normalized, out var cached))
            {
                Promote(cached.Node);
                return cached.Bitmap;
            }
        }

        var loaded = TryDecodeAsset(assets, $"sprites/{normalized}")
            ?? (!string.Equals(normalized, SpritePaths.PokemonFallbackFile, StringComparison.Ordinal)
                ? TryDecodeAsset(assets, $"sprites/{SpritePaths.PokemonFallbackFile}")
                : null);

        if (loaded is null)
        {
            return null;
        }

        lock (SyncLock)
        {
            if (Cache.TryGetValue(normalized, out var existing))
            {
                loaded.Recycle();
                loaded.Dispose();
                Promote(existing.Node);
                return existing.Bitmap;
            }

            if (Cache.Count >= MaxEntries && LruOrder.Last is { } oldest)
            {
                LruOrder.RemoveLast();
                Cache.Remove(oldest.Value);
            }

            var node = LruOrder.AddFirst(normalized);
            Cache[normalized] = new CacheEntry(loaded, node);
        }

        return loaded;
    }

    public static void Clear()
    {
        lock (SyncLock)
        {
            Cache.Clear();
            LruOrder.Clear();
        }
    }

    public static Drawable? GetPixelArtDrawable(
        AssetManager? assets,
        Resources? resources,
        string relativePath)
    {
        var bitmap = GetBitmap(assets, relativePath);
        if (bitmap is null || resources is null)
        {
            return null;
        }

        var drawable = new BitmapDrawable(resources, bitmap);
        drawable.SetFilterBitmap(false);
        drawable.SetAntiAlias(false);
        return drawable;
    }

    private static Bitmap? TryDecodeAsset(AssetManager assets, string fullAssetPath)
    {
        try
        {
            using var stream = assets.Open(fullAssetPath);
            return BitmapFactory.DecodeStream(stream);
        }
        catch
        {
            return null;
        }
    }

    private static void Promote(LinkedListNode<string> node)
    {
        if (node.List == LruOrder && node != LruOrder.First)
        {
            LruOrder.Remove(node);
            LruOrder.AddFirst(node);
        }
    }
}
