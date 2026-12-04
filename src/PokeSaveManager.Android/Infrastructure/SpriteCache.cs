using System.Runtime.CompilerServices;
using Android.Content.Res;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Widget;
using PokeSaveManager.Core.Sprites;

namespace PokeSaveManager.Android.Infrastructure;

public static class SpriteCache
{
    private const int MaxEntries = 256;
    private const long MaxBytes = 8 * 1024 * 1024;
    private sealed record CacheEntry(Bitmap? Bitmap, long Bytes, LinkedListNode<string> Node);
    private sealed class Binding { public int Request; }

    private static readonly Lock SyncLock = new();
    private static readonly Dictionary<string, CacheEntry> Cache = new(StringComparer.Ordinal);
    private static readonly LinkedList<string> LruOrder = new();
    private static readonly Dictionary<(string Path, string Fallback), Task<Bitmap?>> Pending = new();
    private static readonly ConditionalWeakTable<ImageView, Binding> Bindings = new();
    private static long _cachedBytes;

    public static void Bind(ImageView? view, string? relativePath, string fallback = SpritePaths.PokemonFallbackFile)
    {
        if (view is null) return;
        var binding = Bindings.GetValue(view, static _ => new Binding());
        var request = ++binding.Request;
        var assets = view.Context?.Assets;
        if (assets is null || relativePath is null)
        {
            view.SetImageDrawable(null);
            return;
        }

        var path = string.IsNullOrWhiteSpace(relativePath) ? fallback : relativePath.TrimStart('/');
        if (TryGet(path, out var bitmap) && (bitmap is not null || TryGet(fallback, out bitmap)))
        {
            SetImage(view, bitmap);
            return;
        }

        view.SetImageDrawable(null);
        _ = LoadForViewAsync(new WeakReference<ImageView>(view), assets, (path, fallback), binding, request);
    }

    private static async Task LoadForViewAsync(WeakReference<ImageView> target, AssetManager assets, (string Path, string Fallback) key, Binding binding, int request)
    {
        Task<Bitmap?> load;
        lock (SyncLock)
        {
            if (!Pending.TryGetValue(key, out load!))
            {
                load = Task.Run(() => GetExact(assets, key.Path) ?? GetExact(assets, key.Fallback));
                Pending.Add(key, load);
            }
        }

        try
        {
            var bitmap = await load.ConfigureAwait(false);
            if (target.TryGetTarget(out var view))
            {
                view.Post(() =>
                {
                    if (binding.Request == request) SetImage(view, bitmap);
                });
            }
        }
        catch (Exception ex)
        {
            Log.Warn("PokeSaveManager", $"Sprite load failed ({ex.GetType().Name}).");
        }
        finally
        {
            lock (SyncLock)
            {
                if (Pending.TryGetValue(key, out var current) && ReferenceEquals(current, load))
                    Pending.Remove(key);
            }
        }
    }

    private static void SetImage(ImageView view, Bitmap? bitmap)
    {
        if (bitmap is null)
        {
            view.SetImageDrawable(null);
            return;
        }

        var resources = view.Resources;
        if (resources is null) return;
        using var drawable = new BitmapDrawable(resources, bitmap);
        drawable.SetFilterBitmap(false);
        drawable.SetAntiAlias(false);
        view.SetImageDrawable(drawable);
    }

    private static bool TryGet(string path, out Bitmap? bitmap)
    {
        lock (SyncLock)
        {
            if (Cache.TryGetValue(path, out var cached))
            {
                Promote(cached.Node);
                bitmap = cached.Bitmap;
                return true;
            }
        }
        bitmap = null;
        return false;
    }

    private static Bitmap? GetExact(AssetManager assets, string path)
    {
        if (TryGet(path, out var cached)) return cached;
        var loaded = TryDecodeAsset(assets, $"sprites/{path}");
        var bytes = loaded?.AllocationByteCount ?? 0;
        lock (SyncLock)
        {
            if (Cache.TryGetValue(path, out var existing))
            {
                loaded?.Dispose();
                Promote(existing.Node);
                return existing.Bitmap;
            }
            if (bytes > MaxBytes) return loaded;

            while ((Cache.Count >= MaxEntries || _cachedBytes + bytes > MaxBytes) && LruOrder.Last is { } oldest)
            {
                _cachedBytes -= Cache[oldest.Value].Bytes;
                Cache.Remove(oldest.Value);
                LruOrder.RemoveLast();
            }
            Cache[path] = new CacheEntry(loaded, bytes, LruOrder.AddFirst(path));
            _cachedBytes += bytes;
        }
        return loaded;
    }

    public static void Clear()
    {
        lock (SyncLock)
        {
            Cache.Clear();
            LruOrder.Clear();
            _cachedBytes = 0;
        }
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
