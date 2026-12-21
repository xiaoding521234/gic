using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    public partial class UnitView
    {
        private sealed class VideoFailure
        {
            internal int Attempts;
            internal float RetryAfter;
        }

        private readonly Dictionary<VideoClip, VideoPlayer> _residentPlayers = new Dictionary<VideoClip, VideoPlayer>();
        private readonly List<VideoClip> _prewarmClips = new List<VideoClip>();
        private readonly Dictionary<VideoClip, VideoFailure> _videoFailures = new Dictionary<VideoClip, VideoFailure>();
        private readonly Dictionary<VideoClip, float> _warmRetryAfter = new Dictionary<VideoClip, float>();
        private VideoPlayer _warmingPlayer;
        private float _warmDeadline, _nextWarmAttempt;
        private const float AimWarmLifetime = 6f, AimWarmConfirmGrace = 1f;
        private VideoClip _aimVideoClip;
        private VideoPlayer _aimStandby;
        private float _aimWarmUntil, _nextAimWarmAttempt;

        /// <summary>登记预热候选；正式画面稳定后逐个 Prepare，移动端每单位最多留一个备用解码器。</summary>
        public void PrewarmActionClips(List<VideoClip> clips)
        {
            if (_videoPlayer == null || VideoDisposed || clips == null) return;
            foreach (var clip in clips)
                if (ActionRtPool.ValidClip(clip) && clip != _idleVideoClip && !_prewarmClips.Contains(clip)) _prewarmClips.Add(clip);
        }

        internal bool BeginAimedVideoWarmup(VideoClip clip)
        {
            if (!Application.isMobilePlatform || _videoPlayer == null || VideoDisposed || VideoSuspended || VideoClockPaused
                || !ActionRtPool.ValidClip(clip) || clip == _idleVideoClip) return false;
            if (_aimVideoClip != clip)
            {
                EndAimedVideoWarmup(false);
                _aimVideoClip = clip;
                _nextAimWarmAttempt = System.Math.Max(_nextAimWarmAttempt, Time.unscaledTime + 0.025f);
            }
            _aimWarmUntil = Time.unscaledTime + AimWarmLifetime;
            return true; // 只记录提示；原生 Prepare 在表现层 Update 里执行，不阻塞输入事件。
        }

        internal void EndAimedVideoWarmup(bool submitted)
        {
            if (_aimVideoClip == null) return;
            if (submitted) { _aimWarmUntil = Time.unscaledTime + AimWarmConfirmGrace; return; }
            var standby = _aimStandby;
            _aimVideoClip = null;
            _aimStandby = null;
            if (standby != null && !IsVideoPlayerInUse(standby))
            {
                EvictResidentPlayer(standby.clip);
                _nextWarmAttempt = System.Math.Max(_nextWarmAttempt, Time.unscaledTime + 0.5f);
            }
        }

        private void TickVideoWarmup()
        {
            if (_aimVideoClip != null && (Time.unscaledTime >= _aimWarmUntil || VideoClockPaused)) EndAimedVideoWarmup(false);
            if (_warmingPlayer == null || IsVideoPlayerInUse(_warmingPlayer) || Time.unscaledTime < _warmDeadline) return;
            var clip = _warmingPlayer.clip;
            if (clip != null) _warmRetryAfter[clip] = Time.unscaledTime + 15f;
            EvictResidentPlayer(clip);
        }

        private void UpdateVideoPrewarm()
        {
            if (_videoPhase != VideoPhase.Playing || VideoSuspended || VideoClockPaused) return;
            if (_aimVideoClip != null)
            {
                if (Time.unscaledTime < _nextAimWarmAttempt) return;
                _nextAimWarmAttempt = Time.unscaledTime + 0.125f;
                if (!CanPrewarmClip(_aimVideoClip)) return;
                VideoPlayer replacement = null;
                if (_residentPlayers.Count > 0)
                {
                    foreach (var standby in _residentPlayers.Values)
                        if (!IsVideoPlayerInUse(standby)) { replacement = standby; break; }
                    if (replacement == null) return;
                }
                TryPrewarmVideo(_aimVideoClip, ResidentVideoBudget.Use.AimedWarmup, replacement);
                return;
            }
            int maximum = Application.isMobilePlatform ? 1 : 3;
            if (_warmingPlayer != null || _wantedVideo.Kind == VideoKind.Action || _residentPlayers.Count >= maximum
                || Time.unscaledTime < _nextWarmAttempt) return;
            _nextWarmAttempt = Time.unscaledTime + 0.5f;
            if (_prewarmClips.Contains(_moveVideo.Clip) && CanPrewarmClip(_moveVideo.Clip)
                && TryPrewarmVideo(_moveVideo.Clip, ResidentVideoBudget.Use.Warmup)) return;
            foreach (var clip in _prewarmClips)
                if (clip != _moveVideo.Clip && CanPrewarmClip(clip) && TryPrewarmVideo(clip, ResidentVideoBudget.Use.Warmup)) return;
        }

        private bool TryPrewarmVideo(VideoClip clip, ResidentVideoBudget.Use mode, VideoPlayer replacement = null)
        {
            if (!ResidentVideoBudget.CanPrewarm(this, clip, mode, replacement)) return false;
            var go = new GameObject("VideoResident_" + clip.name);
            go.transform.SetParent(transform, false);
            var player = go.AddComponent<VideoPlayer>();
            ConfigureVideoPlayer(player);
            if (!ResidentVideoBudget.TryAcquire(this, player, clip, mode, replacement)) { Destroy(go); return false; }
            player.clip = clip;
            player.prepareCompleted += OnResidentPrepared;
            player.errorReceived += OnResidentError;
            _residentPlayers.Add(clip, player);
            if (mode == ResidentVideoBudget.Use.AimedWarmup) _aimStandby = player;
            _warmingPlayer = player;
            _warmDeadline = Time.unscaledTime + 8f;
            try { player.Prepare(); }
            catch (UnityException error) { OnResidentError(player, error.Message); }
            return true;
        }

        private bool CanPrewarmClip(VideoClip clip)
            => ActionRtPool.ValidClip(clip) && clip != _wantedVideo.Clip && !_residentPlayers.ContainsKey(clip)
                && VideoRetryAfter(clip) <= Time.unscaledTime && (!_warmRetryAfter.TryGetValue(clip, out float after) || Time.unscaledTime >= after);

        private void OnResidentPrepared(VideoPlayer source)
        {
            if (_warmingPlayer == source) _warmingPlayer = null;
            ResidentVideoBudget.MarkWarmupReady(source);
        }

        private void OnResidentError(VideoPlayer source, string message)
        {
            if (VideoDisposed || IsVideoPlayerInUse(source) || source == null || source.clip == null) return;
            _warmRetryAfter[source.clip] = Time.unscaledTime + 15f;
            Debug.LogWarning($"[UnitView.Video] prewarm failed: unit={UnitId}, clip={source.clip.name}: {message}");
            EvictResidentPlayer(source.clip);
        }

        public void EvictResidentPlayer(VideoClip clip)
        {
            if (clip == null || !_residentPlayers.TryGetValue(clip, out var player) || IsVideoPlayerInUse(player)) return;
            _residentPlayers.Remove(clip);
            if (_warmingPlayer == player) _warmingPlayer = null;
            if (_aimStandby == player) _aimStandby = null;
            if (player == null) { ResidentVideoBudget.UnregisterPlayer(player); return; }
            player.prepareCompleted -= OnResidentPrepared;
            player.errorReceived -= OnResidentError;
            player.sendFrameReadyEvents = false;
            player.Stop();
            player.targetTexture = null;
            player.clip = null;
            ResidentVideoBudget.UnregisterPlayer(player);
            Destroy(player.gameObject);
        }

        /// <summary>预算回收入口：正式动作不抢占；低优先级待机可保留快照后让出解码器。</summary>
        internal void ReleaseDecoder(VideoPlayer player)
        {
            if (player == null) return;
            bool active = IsVideoPlayerInUse(player);
            if (active)
            {
                // 先登记版本基线再释放，避免释放本身递增版本后被等待方当作旧事件吞掉。
                _budgetVersionWhenDenied = ResidentVideoBudget.AvailabilityVersion;
                _nextVideoAttempt = Time.unscaledTime + 0.5f;
                _videoPhase = VideoPhase.WaitingBudget;
                ReleaseActiveVideo(true);
            }
            if (player != _videoPlayer) EvictResidentPlayer(player.clip);
            else
            {
                player.Stop();
                player.targetTexture = null;
                ResidentVideoBudget.UnregisterPlayer(player);
            }
        }

        private void ReleasePreparedVideos()
        {
            _aimVideoClip = null;
            _aimStandby = null;
            var clips = new List<VideoClip>(_residentPlayers.Keys);
            foreach (var clip in clips) EvictResidentPlayer(clip);
            if (_videoPlayer != null)
            {
                _videoPlayer.Stop();
                _videoPlayer.targetTexture = null;
                ResidentVideoBudget.UnregisterPlayer(_videoPlayer);
            }
            _warmingPlayer = null;
        }

        private float VideoRetryAfter(VideoClip clip)
            => clip != null && _videoFailures.TryGetValue(clip, out var failure) ? failure.RetryAfter : 0f;
        private void ClearVideoFailure(VideoClip clip)
        {
            if (clip != null) _videoFailures.Remove(clip);
        }

        private void OnVideoFailure(VideoPlayer source, string message, int version)
        {
            if (!CurrentVideo(source, version)) return;
            bool resident = source != _videoPlayer;
            var failedClip = _wantedVideo.Clip;
            var phase = _videoPhase;
            ReleaseActiveVideo(true);
            ReleaseDecoder(source);
            if (resident)
            {
                Debug.LogWarning($"[UnitView.Video] resident fallback: unit={UnitId}, clip={failedClip.name}, phase={phase}: {message}");
                _warmRetryAfter[failedClip] = Time.unscaledTime + 15f;
                _forcePrimary = true;
                _videoPhase = VideoPhase.WaitingBudget;
                _nextVideoAttempt = Time.unscaledTime;
                UpdateVideoPlayback();
            }
            else ScheduleVideoRetry(phase + ": " + message);
        }

        private void ScheduleVideoRetry(string message)
        {
            if (_wantedVideo.Clip == null || VideoDisposed) return;
            _startup.Enter(VideoStartupMetrics.Stage.Retry);
            if (!_videoFailures.TryGetValue(_wantedVideo.Clip, out var failure))
                _videoFailures.Add(_wantedVideo.Clip, failure = new VideoFailure());
            failure.Attempts = System.Math.Min(6, failure.Attempts + 1);
            failure.RetryAfter = Time.unscaledTime + System.Math.Min(30f, 0.5f * (1 << failure.Attempts));
            _videoPhase = VideoPhase.Recovering;
            _nextVideoAttempt = failure.RetryAfter;
            Debug.LogWarning($"[UnitView.Video] unit={UnitId}, clip={_wantedVideo.Clip.name}, intent={_wantedVideo.Kind}, " +
                $"request={_videoRequestVersion}, decoders={ResidentVideoBudget.Count}, retry={failure.Attempts}: {message}");
        }
    }
}
