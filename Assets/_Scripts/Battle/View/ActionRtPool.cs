using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    /// <summary>视频输出纹理池：播放期独占，归还后按尺寸复用；缓存有界，不共享正在写入的画面。</summary>
    public static class ActionRtPool
    {
        public static long MobileCacheBytes = 16L * 1024 * 1024;
        public static long DesktopCacheBytes = 64L * 1024 * 1024;
        private static readonly Dictionary<(VideoClip clip, UnitView owner), RenderTexture> Leases =
            new Dictionary<(VideoClip, UnitView), RenderTexture>();
        private static readonly List<RenderTexture> Available = new List<RenderTexture>();
        public static int ActiveLeaseCount => Leases.Count;
        public static long CachedBytes { get; private set; }
        private static long CacheLimit => System.Math.Max(0, Application.isMobilePlatform ? MobileCacheBytes : DesktopCacheBytes);

        public static RenderTexture Acquire(VideoClip clip, UnitView requester)
        {
            if (!ValidClip(clip) || requester == null) return null;
            var key = (clip, requester);
            if (Leases.TryGetValue(key, out var leased)) return leased;
            Trim();
            for (int i = Available.Count - 1; i >= 0; --i)
            {
                var candidate = Available[i];
                if (candidate == null) { Available.RemoveAt(i); Recount(); continue; }
                if (candidate.width != (int)clip.width || candidate.height != (int)clip.height) continue;
                Available.RemoveAt(i);
                CachedBytes -= Bytes(candidate);
                if (!EnsureCreated(candidate)) { DestroyTexture(candidate); continue; }
                Leases.Add(key, candidate);
                return candidate;
            }
            var created = CreateTexture((int)clip.width, (int)clip.height);
            if (created != null) Leases.Add(key, created);
            return created;
        }

        public static void Release(VideoClip clip, UnitView requester)
        {
            if (clip == null || !Leases.TryGetValue((clip, requester), out var texture)) return;
            Leases.Remove((clip, requester));
            if (texture == null) return;
            if (!texture.IsCreated() || Bytes(texture) > CacheLimit) { DestroyTexture(texture); return; }
            Available.Add(texture);
            CachedBytes += Bytes(texture);
            Trim();
        }

        internal static bool ValidClip(VideoClip clip)
            => clip != null && clip.width > 0 && clip.height > 0
               && clip.width <= SystemInfo.maxTextureSize && clip.height <= SystemInfo.maxTextureSize;

        internal static RenderTexture CreateTexture(int width, int height)
        {
            if (width <= 0 || height <= 0 || width > SystemInfo.maxTextureSize || height > SystemInfo.maxTextureSize) return null;
            RenderTexture texture = null;
            try
            {
                texture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
                texture.name = "UnitVideoFrame";
                texture.useMipMap = texture.autoGenerateMips = false;
                texture.filterMode = FilterMode.Bilinear;
                texture.wrapMode = TextureWrapMode.Clamp;
                if (texture.Create()) return texture;
            }
            catch (UnityException) { }
            DestroyTexture(texture);
            return null;
        }

        internal static bool CopyFrame(RenderTexture source, RenderTexture target)
        {
            if (source == null || target == null || !source.IsCreated()) return false;
            if (!EnsureCreated(target)) return false;
            var previous = RenderTexture.active;
            try { Graphics.Blit(source, target); }
            catch (UnityException) { return false; }
            finally { RenderTexture.active = previous; }
            return true;
        }

        private static bool EnsureCreated(RenderTexture texture)
        {
            try { return texture.IsCreated() || texture.Create(); }
            catch (UnityException) { return false; }
        }

        internal static void SnapshotSize(RenderTexture source, out int width, out int height)
        {
            int maximum = Application.isMobilePlatform ? 512 : 2048;
            double scale = System.Math.Min(1d, maximum / (double)System.Math.Max(source.width, source.height));
            width = System.Math.Max(1, (int)System.Math.Round(source.width * scale));
            height = System.Math.Max(1, (int)System.Math.Round(source.height * scale));
        }

        internal static long Bytes(RenderTexture texture) => texture == null ? 0 : (long)texture.width * texture.height * 4;
        internal static void DestroyTexture(RenderTexture texture)
        {
            if (texture == null) return;
            texture.Release();
            Object.Destroy(texture);
        }

        private static void Trim()
        {
            while (CachedBytes > CacheLimit && Available.Count > 0)
            {
                var oldest = Available[0];
                Available.RemoveAt(0);
                CachedBytes -= Bytes(oldest);
                DestroyTexture(oldest);
            }
        }

        private static void Recount()
        {
            CachedBytes = 0;
            foreach (var texture in Available) CachedBytes += Bytes(texture);
        }

        /// <summary>对局清场：先同步停掉租用方，再释放纹理，不能等待延迟 Destroy 的回调。</summary>
        public static void ClearAll()
        {
            var owners = new HashSet<UnitView>();
            foreach (var pair in Leases)
                if (pair.Key.owner != null) owners.Add(pair.Key.owner);
            foreach (var owner in owners) owner.DisposeVideoPlayback();
            foreach (var texture in Leases.Values) DestroyTexture(texture);
            Leases.Clear();
            ClearAvailable();
        }

        internal static void ClearAvailable()
        {
            foreach (var texture in Available) DestroyTexture(texture);
            Available.Clear();
            CachedBytes = 0;
        }
    }
}
