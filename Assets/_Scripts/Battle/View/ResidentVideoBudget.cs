using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    /// <summary>移动端同时限制原生解码器数量与估算解码负载；准入先算清整笔预算，再回收会话。</summary>
    public static class ResidentVideoBudget
    {
        public static int MobileLimit = 6; // 主播与备用合计；按安卓真机结果调整，不等同于硬件保证。
        public static long MobilePixelsPerSecond = 150_000_000; // 源片宽×高×帧率的保守估算，不是硬件吞吐实测。
        private const long MaxWarmReserve = 18_000_000;
        internal enum Use { Playback, Warmup, AimedWarmup }

        private sealed class Entry
        {
            internal UnitView Owner;
            internal VideoPlayer Player;
            internal long Pixels, LastUse;
            internal Use Mode;
            internal bool PendingWarmup;
        }
        private static readonly List<Entry> Entries = new List<Entry>();
        private static long _sequence;
        public static int Count => Entries.Count;
        internal static long ReservedPixelsPerSecond { get; private set; }
        internal static long AvailabilityVersion { get; private set; }

        internal static long EstimatePixelsPerSecond(VideoClip clip)
        {
            if (!ActionRtPool.ValidClip(clip)) return 0;
            double fps = clip.frameRate;
            if (!(fps > 0d) || double.IsInfinity(fps)) fps = 30;
            // 低帧率也需要完整解码表面；不因很低的元数据帧率把大画布当免费。
            return (long)Math.Ceiling((double)clip.width * clip.height * Math.Min(240d, Math.Max(24d, fps)));
        }

        private static Entry Find(VideoPlayer player)
        {
            if (player != null)
                foreach (var entry in Entries)
                    if (entry.Player == player) return entry;
            return null;
        }

        internal static bool CanPrewarm(UnitView owner, VideoClip clip, Use mode, VideoPlayer replacement)
        {
            long pixels = EstimatePixelsPerSecond(clip);
            if (owner == null || pixels == 0) return false;
            Prune();
            return PlanWarmup(pixels, mode, FindReplacement(owner, replacement), out _);
        }

        private static Entry FindReplacement(UnitView owner, VideoPlayer player)
        {
            var entry = Find(player);
            return entry != null && entry.Owner == owner && !owner.IsVideoPlayerInUse(player) ? entry : null;
        }

        private static bool FitsWarmup(long pixels, Use mode, Entry replacement)
        {
            if (!Application.isMobilePlatform) return true;
            long cap = Math.Max(0, MobilePixelsPerSecond);
            // 预热为正式播放留出一个会话及一部分吞吐，并且移动端只并行一次推测性 Prepare。
            if (Entries.Count - (replacement != null ? 1 : 0) >= Math.Max(1, MobileLimit) - 1
                || ReservedPixelsPerSecond - (replacement?.Pixels ?? 0) + pixels > cap - Math.Min(MaxWarmReserve, cap / 4)) return false;
            foreach (var entry in Entries)
                if (entry != replacement && (entry.PendingWarmup || (mode == Use.AimedWarmup && entry.Mode == Use.AimedWarmup)))
                    return false;
            return true;
        }

        private static bool PlanWarmup(long pixels, Use mode, Entry replacement, out Entry outgoing)
        {
            outgoing = replacement;
            if (FitsWarmup(pixels, mode, replacement)) return true;
            if (mode != Use.AimedWarmup || replacement != null) return false;
            // 明确瞄准可替换一个纯推测备用；不能借正在播放或已有正式用途的会话。
            foreach (var entry in Entries)
                if (entry.Mode == Use.Warmup && !entry.Owner.IsVideoPlayerInUse(entry.Player)
                    && (outgoing == null || entry.LastUse < outgoing.LastUse) && FitsWarmup(pixels, mode, entry)) outgoing = entry;
            return outgoing != null;
        }

        internal static bool TryAcquire(UnitView owner, VideoPlayer player, VideoClip clip, Use mode, VideoPlayer replacement = null)
        {
            if (owner == null || player == null) return false;
            long pixels = EstimatePixelsPerSecond(clip);
            if (pixels == 0) return false;
            Prune();
            var existing = Find(player);
            if (existing != null && existing.Owner != owner) return false;
            if (mode != Use.Playback)
            {
                if (existing != null) return false;
                if (!PlanWarmup(pixels, mode, FindReplacement(owner, replacement), out var outgoing)) return false;
                if (outgoing != null) Reclaim(outgoing);
            }
            else if (Application.isMobilePlatform && !MakeRoomForPlayback(owner, existing, pixels)) return false;

            if (existing == null)
            {
                existing = new Entry { Owner = owner, Player = player };
                Entries.Add(existing);
                owner.Destroyed -= UnregisterOwner;
                owner.Destroyed += UnregisterOwner;
            }
            ReservedPixelsPerSecond += pixels - existing.Pixels;
            if (pixels < existing.Pixels) NotifyAvailable();
            existing.Pixels = pixels;
            existing.LastUse = ++_sequence;
            existing.Mode = mode;
            existing.PendingWarmup = mode != Use.Playback;
            return true;
        }

        private static bool MakeRoomForPlayback(UnitView requester, Entry existing, long requestedPixels)
        {
            int slots = Math.Max(0, MobileLimit);
            long budget = Math.Max(0, MobilePixelsPerSecond);
            if (slots == 0 || budget == 0) return false;
            // 超重的原片不被永久封杀；只允许独占，且不能挤走在播动作。
            long cap = Math.Max(budget, requestedPixels);
            int count = Entries.Count + (existing == null ? 1 : 0);
            long pixels = ReservedPixelsPerSecond - (existing?.Pixels ?? 0) + requestedPixels;
            if (count <= slots && pixels <= cap) return true;

            int priority = requester.VideoRequestPriority;
            int removableCount = 0;
            long removablePixels = 0;
            foreach (var entry in Entries)
            {
                if (entry == existing || EvictionRank(entry, priority) < 0) continue;
                ++removableCount;
                removablePixels += entry.Pixels;
            }
            // 若正式动作仍会被保护会话挡住，不能先拆掉无辜的待机或预热。
            if (count - removableCount > slots || pixels - removablePixels > cap) return false;
            while (count > slots || pixels > cap)
            {
                Entry victim = null;
                int bestRank = int.MaxValue;
                foreach (var entry in Entries)
                {
                    if (entry == existing) continue;
                    int rank = EvictionRank(entry, priority);
                    if (rank < 0 || rank > bestRank) continue;
                    if (rank == bestRank && victim != null)
                    {
                        if (pixels > cap && entry.Pixels != victim.Pixels)
                        {
                            if (entry.Pixels < victim.Pixels) continue;
                        }
                        else if (entry.LastUse > victim.LastUse) continue;
                    }
                    victim = entry;
                    bestRank = rank;
                }
                if (victim == null) return false;
                pixels -= victim.Pixels;
                --count;
                Reclaim(victim);
            }
            return true;
        }

        private static int EvictionRank(Entry entry, int priority)
        {
            if (!entry.Owner.IsVideoPlayerInUse(entry.Player)) return entry.Mode == Use.AimedWarmup ? 1 : 0;
            return entry.Owner.CanYieldIdleDecoder(entry.Player, priority) ? 2 : -1;
        }

        private static void Reclaim(Entry entry)
        {
            entry.Owner.ReleaseDecoder(entry.Player);
            int remaining = Entries.IndexOf(entry);
            if (remaining >= 0) RemoveAt(remaining);
        }

        internal static bool Contains(VideoPlayer player) => Find(player) != null;
        internal static void NotifyAvailable() => ++AvailabilityVersion;
        internal static void MarkWarmupReady(VideoPlayer player)
        {
            var entry = Find(player);
            if (entry != null) entry.PendingWarmup = false;
        }

        internal static void UnregisterPlayer(VideoPlayer player)
        {
            for (int i = Entries.Count - 1; i >= 0; --i)
                if (Entries[i].Player == player) RemoveAt(i);
        }
        private static void RemoveAt(int index)
        {
            var removed = Entries[index];
            Entries.RemoveAt(index);
            ReservedPixelsPerSecond -= removed.Pixels;
            NotifyAvailable();
            var owner = removed.Owner;
            if (owner == null) return;
            foreach (var entry in Entries)
                if (entry.Owner == owner) return;
            owner.Destroyed -= UnregisterOwner;
        }
        private static void Prune()
        {
            for (int i = Entries.Count - 1; i >= 0; --i)
                if (Entries[i].Owner == null || Entries[i].Player == null) RemoveAt(i);
        }
        private static void UnregisterOwner(UnitView owner)
        {
            for (int i = Entries.Count - 1; i >= 0; --i)
                if (Entries[i].Owner == owner) RemoveAt(i);
        }
        public static void ClearAll()
        {
            var owners = new HashSet<UnitView>();
            foreach (var entry in Entries)
                if (entry.Owner != null) owners.Add(entry.Owner);
            foreach (var owner in owners) owner.DisposeVideoPlayback();
            while (Entries.Count > 0) RemoveAt(Entries.Count - 1);
            _sequence = 0;
        }
    }
}
