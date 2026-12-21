using System.Text;
using UnityEditor;
using UnityEngine;
using GIC.Battle;

namespace GIC.Editor
{
    /// <summary>战斗视频启动策略的纯逻辑边界自检，不启动解码器或进入 Play Mode。</summary>
    public static class BattleVideoPolicySelfTest
    {
        [MenuItem("Tools/TG/战斗视频策略自检")]
        public static void MenuRun()
        {
            var summary = Run();
            Debug.Log(summary);
            EditorUtility.DisplayDialog("战斗视频策略自检", summary, "确定");
        }

        public static string Run()
        {
            var result = new StringBuilder();
            int failed = 0;
            void Check(string name, bool ok)
            {
                result.Append('\n').Append(ok ? "  ✓ " : "  ✗ ").Append(name);
                if (!ok) failed++;
            }

            Check("80ms 偏差按 25fps 属于直接播放范围",
                !VideoStartupPolicy.ShouldSeek(0.08d, 25d, 1d, true, false));
            Check("单帧内小偏差不 Seek",
                !VideoStartupPolicy.ShouldSeek(1d / 60d, 60d, 1d, true, false));
            Check("200ms 偏差走一次 Seek",
                VideoStartupPolicy.ShouldSeek(0.2d, 30d, 1d, true, false));
            Check("不支持 Seek 的播放器不进入 Seek 阶段",
                !VideoStartupPolicy.ShouldSeek(0.2d, 30d, 1d, false, false));
            Check("冻结恢复的非零进度保留 Seek",
                VideoStartupPolicy.ShouldSeek(0.2d, 30d, 1d, true, true));
            Check("超短动作采用一帧阈值并避免重复 Seek",
                VideoStartupPolicy.ShouldSeek(0.2d, 30d, 0.03d, true, false));
            Check("等待注册前预算已释放时立即重试",
                VideoStartupPolicy.ShouldRetryAfterRelease(41L, 42L));
            Check("预算版本未变化时仍等待释放事件",
                !VideoStartupPolicy.ShouldRetryAfterRelease(42L, 42L));
            Check("没有版本事件时低频超时兜底会重试",
                VideoStartupPolicy.ShouldRetryAfterTimeout(1.0d, 1.0d));
            Check("低频超时未到时不提前轮询重试",
                !VideoStartupPolicy.ShouldRetryAfterTimeout(0.99d, 1.0d));

            result.Insert(0, failed == 0 ? "[战斗视频策略自检] PASS" : $"[战斗视频策略自检] FAIL {failed} 项");
            return result.ToString();
        }
    }
}
