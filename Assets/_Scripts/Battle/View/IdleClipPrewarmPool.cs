using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    /// <summary>被动待机帧缓存：只复制已落地的画面，不再创建临时解码器或启动预热协程。</summary>
    public static class IdleClipPrewarmPool
    {
        public static long MaxBytes = 16L * 1024 * 1024;
        public static int MaxFrames = 8;
        private sealed class Entry
        {
            internal VideoClip Clip;
            internal RenderTexture Texture;
            internal long Bytes;
        }
        private static readonly List<Entry> Frames = new List<Entry>();
        public static long CachedBytes { get; private set; }

        internal static void Capture(VideoClip clip, RenderTexture source)
        {
            if (clip == null || source == null || !source.IsCreated()) return;
            RemoveLostFrames();
            ActionRtPool.SnapshotSize(source, out int width, out int height);
            if (Frames.Exists(e => e.Clip == clip) || MaxFrames <= 0 || (long)width * height * 4 > MaxBytes) return;
            var copy = ActionRtPool.CreateTexture(width, height);
            if (copy == null) return;
            if (!ActionRtPool.CopyFrame(source, copy)) { ActionRtPool.DestroyTexture(copy); return; }
            long bytes = ActionRtPool.Bytes(copy);
            Frames.Add(new Entry { Clip = clip, Texture = copy, Bytes = bytes });
            CachedBytes += bytes;
            Trim();
        }

        internal static RenderTexture CopySnapshot(VideoClip clip)
        {
            RemoveLostFrames();
            int index = Frames.FindIndex(e => e.Clip == clip);
            if (index < 0) return null;
            var entry = Frames[index];
            Frames.RemoveAt(index);
            Frames.Add(entry);
            var copy = ActionRtPool.CreateTexture(entry.Texture.width, entry.Texture.height);
            if (copy != null && ActionRtPool.CopyFrame(entry.Texture, copy)) return copy;
            ActionRtPool.DestroyTexture(copy);
            return null;
        }

        private static void RemoveLostFrames()
        {
            for (int i = Frames.Count - 1; i >= 0; --i)
                if (Frames[i].Texture == null || !Frames[i].Texture.IsCreated()) RemoveAt(i);
            Trim();
        }
        private static void Trim()
        {
            while (Frames.Count > 0 && (Frames.Count > System.Math.Max(0, MaxFrames) || CachedBytes > System.Math.Max(0, MaxBytes)))
                RemoveAt(0);
        }
        private static void RemoveAt(int index)
        {
            var entry = Frames[index];
            CachedBytes -= entry.Bytes;
            Frames.RemoveAt(index);
            ActionRtPool.DestroyTexture(entry.Texture);
        }
        public static void Clear()
        {
            foreach (var entry in Frames) ActionRtPool.DestroyTexture(entry.Texture);
            Frames.Clear();
            CachedBytes = 0;
        }
    }
}
