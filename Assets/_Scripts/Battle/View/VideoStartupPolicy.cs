using System;

namespace GIC.Battle
{
    /// <summary>视频追帧边界策略。只决定表现播放器是否 Seek，不参与战斗逻辑时钟。</summary>
    internal static class VideoStartupPolicy
    {
        internal static bool ShouldSeek(double offsetSeconds, double frameRate, double clipLength,
            bool canSeek, bool resumeFromNonZero)
        {
            if (!canSeek || !(offsetSeconds > 0d) || double.IsNaN(offsetSeconds)
                || double.IsInfinity(offsetSeconds)) return false;
            if (resumeFromNonZero) return true;
            double fps = frameRate > 0d && !double.IsNaN(frameRate) && !double.IsInfinity(frameRate)
                ? Math.Min(240d, Math.Max(1d, frameRate)) : 30d;
            double frameDuration = 1d / fps;
            double threshold = Math.Max(0.08d, Math.Min(0.12d, frameDuration * 2.5d));
            if (clipLength > 0f) threshold = Math.Min(threshold, Math.Max(frameDuration, clipLength * 0.25d));
            return offsetSeconds > threshold;
        }

        internal static bool ShouldRetryAfterRelease(long versionWhenDenied, long currentVersion)
            => currentVersion != versionWhenDenied;

        internal static bool ShouldRetryAfterTimeout(double now, double nextAttempt)
            => now >= nextAttempt;
    }
}
