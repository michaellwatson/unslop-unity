using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Unslop.UnityBridge.Editor.Api;
using UnityEngine;

namespace Unslop.UnityBridge.Editor.UI
{
    /// <summary>
    /// Lazily fetches catalogue thumbnails with a small concurrency limit, caches downscaled
    /// textures in memory, and surfaces a shared placeholder on missing/failed images.
    /// All UnityWebRequest / Texture2D work stays on the Unity main thread.
    /// </summary>
    public sealed class AssetThumbnailCache : IDisposable
    {
        public const int DisplaySizePixels = 36;
        public const int MaxConcurrentFetches = 4;

        readonly Func<IUnslopApiClient> _apiFactory;
        readonly Action _onUpdated;
        readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        readonly HashSet<string> _failed = new HashSet<string>(StringComparer.Ordinal);
        readonly HashSet<string> _queuedOrInFlight = new HashSet<string>(StringComparer.Ordinal);
        readonly Queue<PendingRequest> _pending = new Queue<PendingRequest>();
        readonly Texture2D _placeholder;

        int _active;
        int _generation;
        bool _disposed;

        struct PendingRequest
        {
            public string AssetId;
            public string ThumbnailUrl;
        }

        public AssetThumbnailCache(Func<IUnslopApiClient> apiFactory, Action onUpdated)
        {
            _apiFactory = apiFactory ?? throw new ArgumentNullException(nameof(apiFactory));
            _onUpdated = onUpdated;
            _placeholder = CreatePlaceholder(DisplaySizePixels);
        }

        public Texture2D Placeholder => _placeholder;

        /// <summary>
        /// Returns a cached texture, enqueues a fetch when appropriate, or the neutral placeholder.
        /// Does not refetch on every call once cached or marked failed.
        /// </summary>
        public Texture2D GetOrRequest(string assetId, string thumbnailUrl)
        {
            if (_disposed || string.IsNullOrWhiteSpace(assetId))
            {
                return _placeholder;
            }

            if (_textures.TryGetValue(assetId, out var cached) && cached != null)
            {
                return cached;
            }

            if (!AssetThumbnailPaths.ShouldRequest(thumbnailUrl) || _failed.Contains(assetId))
            {
                return _placeholder;
            }

            if (_queuedOrInFlight.Add(assetId))
            {
                _pending.Enqueue(new PendingRequest { AssetId = assetId, ThumbnailUrl = thumbnailUrl });
                Pump();
            }

            return _placeholder;
        }

        /// <summary>
        /// Destroys cached textures and cancels the queue. Safe to call on logout, project change, or window close.
        /// Refreshing the asset list may leave the cache in place so images can be reused.
        /// </summary>
        public void Clear()
        {
            // Bump generation so in-flight fetches discard results instead of repopulating after logout/project change.
            _generation++;
            _pending.Clear();
            _queuedOrInFlight.Clear();
            _failed.Clear();
            foreach (var tex in _textures.Values)
            {
                DestroyTexture(tex);
            }

            _textures.Clear();
            _active = 0;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            Clear();
            DestroyTexture(_placeholder);
        }

        void Pump()
        {
            while (!_disposed && _active < MaxConcurrentFetches && _pending.Count > 0)
            {
                var next = _pending.Dequeue();
                if (_textures.ContainsKey(next.AssetId) || _failed.Contains(next.AssetId))
                {
                    _queuedOrInFlight.Remove(next.AssetId);
                    continue;
                }

                if (!AssetThumbnailPaths.ShouldRequest(next.ThumbnailUrl))
                {
                    _queuedOrInFlight.Remove(next.AssetId);
                    _failed.Add(next.AssetId);
                    continue;
                }

                _active++;
                _ = FetchOneAsync(next.AssetId, _generation);
            }
        }

        async Task FetchOneAsync(string assetId, int generation)
        {
            Texture2D decoded = null;
            try
            {
                if (_disposed || generation != _generation)
                {
                    return;
                }

                var api = _apiFactory();
                if (api == null)
                {
                    if (generation == _generation)
                    {
                        _failed.Add(assetId);
                    }

                    return;
                }

                var bytes = await api.TryDownloadAssetThumbnailAsync(assetId);
                if (_disposed || generation != _generation)
                {
                    return;
                }

                if (bytes == null || bytes.Length == 0)
                {
                    _failed.Add(assetId);
                    return;
                }

                decoded = DecodeAndDownscale(bytes, DisplaySizePixels);
                if (decoded == null)
                {
                    if (generation == _generation)
                    {
                        _failed.Add(assetId);
                    }

                    return;
                }

                if (_disposed || generation != _generation)
                {
                    DestroyTexture(decoded);
                    decoded = null;
                    return;
                }

                if (_textures.TryGetValue(assetId, out var existing))
                {
                    DestroyTexture(existing);
                }

                _textures[assetId] = decoded;
                decoded = null;
                _onUpdated?.Invoke();
            }
            catch
            {
                // Network / decode / unexpected: placeholder only, no dialog or console spam, no retry loop.
                if (!_disposed && generation == _generation)
                {
                    _failed.Add(assetId);
                }

                if (decoded != null)
                {
                    DestroyTexture(decoded);
                }
            }
            finally
            {
                if (generation == _generation)
                {
                    _queuedOrInFlight.Remove(assetId);
                    if (_active > 0)
                    {
                        _active--;
                    }

                    if (!_disposed)
                    {
                        Pump();
                    }
                }
            }
        }

        public static Texture2D DecodeAndDownscale(byte[] bytes, int maxSize)
        {
            if (bytes == null || bytes.Length == 0 || maxSize < 1)
            {
                return null;
            }

            var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            try
            {
                if (!full.LoadImage(bytes, markNonReadable: false))
                {
                    DestroyTexture(full);
                    return null;
                }

                var srcW = full.width;
                var srcH = full.height;
                if (srcW < 1 || srcH < 1)
                {
                    DestroyTexture(full);
                    return null;
                }

                var longest = Mathf.Max(srcW, srcH);
                if (longest <= maxSize)
                {
                    full.filterMode = FilterMode.Bilinear;
                    full.wrapMode = TextureWrapMode.Clamp;
                    return full;
                }

                var scale = maxSize / (float)longest;
                var dstW = Mathf.Max(1, Mathf.RoundToInt(srcW * scale));
                var dstH = Mathf.Max(1, Mathf.RoundToInt(srcH * scale));

                var rt = RenderTexture.GetTemporary(dstW, dstH, 0, RenderTextureFormat.ARGB32);
                var previous = RenderTexture.active;
                try
                {
                    Graphics.Blit(full, rt);
                    RenderTexture.active = rt;
                    var small = new Texture2D(dstW, dstH, TextureFormat.RGBA32, false);
                    small.ReadPixels(new Rect(0, 0, dstW, dstH), 0, 0);
                    small.Apply(updateMipmaps: false, makeNoLongerReadable: false);
                    small.filterMode = FilterMode.Bilinear;
                    small.wrapMode = TextureWrapMode.Clamp;
                    DestroyTexture(full);
                    full = null;
                    return small;
                }
                finally
                {
                    RenderTexture.active = previous;
                    RenderTexture.ReleaseTemporary(rt);
                }
            }
            catch
            {
                if (full != null)
                {
                    DestroyTexture(full);
                }

                return null;
            }
        }

        static Texture2D CreatePlaceholder(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            var pixels = new Color32[size * size];
            var fill = new Color32(64, 64, 64, 255);
            for (var i = 0; i < pixels.Length; i++)
            {
                pixels[i] = fill;
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.name = "UnslopThumbnailPlaceholder";
            tex.hideFlags = HideFlags.HideAndDontSave;
            return tex;
        }

        static void DestroyTexture(Texture2D texture)
        {
            if (texture == null)
            {
                return;
            }

            UnityEngine.Object.DestroyImmediate(texture);
        }
    }
}
