using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    public partial class UnitView
    {
        internal enum VideoPhase { None, WaitingBudget, Preparing, Seeking, WaitingFrame, Playing, Frozen, Suspended, Recovering, DeathIdle, Disposed }
        private enum VideoKind { Idle, Moving, Action }
        private struct VideoSpec
        {
            internal VideoClip Clip;
            internal VideoKind Kind;
            internal float Speed, Scale;
            internal Vector2 Offset;
            internal bool Packed;
            internal bool Loop => Kind != VideoKind.Action;
        }

        private VideoPlayer _videoPlayer;
        private Material _videoMaterial;
        private VideoClip _idleVideoClip;
        private VideoSpec _wantedVideo, _moveVideo;
        private VideoPlayer _activeVideoPlayer;
        private RenderTexture _activeVideoRt, _videoSnapshot;
        private VideoClip _leasedClip;
        private VideoPhase _videoPhase;
        private int _videoRequestVersion;
        private bool _movementRequested, _showingVideoSnapshot, _videoEndPending, _forcePrimary;
        private bool _applicationPaused, _applicationUnfocused, _videoDisabled;
        private float _requestClock, _pausedClock = -1f, _resumeVideoTime;
        private float _phaseDeadline, _nextVideoAttempt, _nextVideoHealthCheck, _lastVideoProgress;
        private long _lastVideoFrame = -1;
        private long _budgetVersionWhenDenied;
        private bool _stallResumeAttempted;
        private Coroutine _videoFrameCo;
        private VideoPlayer.EventHandler _preparedHandler, _seekHandler, _finishedHandler;
        private VideoPlayer.FrameReadyEventHandler _frameHandler;
        private VideoPlayer.ErrorEventHandler _errorHandler;
        private VideoStartupMetrics _startupMetrics;
        private VideoStartupMetrics.Request _startup;

        internal int VideoRequestPriority => IsFogHidden || IsDimensionHidden ? 0 : (int)_wantedVideo.Kind + 1;
        private bool VideoDisposed => _videoPhase == VideoPhase.Disposed;
        private bool VideoSuspended => _applicationPaused || _applicationUnfocused || _videoDisabled || IsFogHidden || IsDimensionHidden;
        private bool VideoClockPaused => IsFrozen || HoldDeathPose || Time.timeScale <= 0f || _applicationPaused || _applicationUnfocused || _videoDisabled;
        private float VideoClock => _pausedClock >= 0f ? _pausedClock : Time.time;
        private bool ActionExpired => _wantedVideo.Kind == VideoKind.Action && _wantedVideo.Clip != null
            && _wantedVideo.Clip.length > 0d && (VideoClock - _requestClock) * _wantedVideo.Speed >= _wantedVideo.Clip.length;

        internal void SetVideoStartupMetrics(VideoStartupMetrics metrics) => _startupMetrics = metrics;

        private static float ValidPositive(float value, float fallback = 1f)
            => float.IsNaN(value) || float.IsInfinity(value) || value <= 0f ? fallback : value;
        private static float ValidOffset(float value) => float.IsNaN(value) || float.IsInfinity(value) ? 0f : value;
        private static VideoSpec MakeVideoSpec(VideoClip clip, VideoKind kind, float speed = 1f,
            float scale = 1f, Vector2 offset = default, bool packed = false)
            => new VideoSpec { Clip = clip, Kind = kind, Speed = Mathf.Clamp(ValidPositive(speed), 0.1f, 10f),
                Scale = ValidPositive(scale), Offset = new Vector2(ValidOffset(offset.x), ValidOffset(offset.y)), Packed = packed };

        private void InitializeVideoPlayback(VideoPlayer player, VideoClip idle)
        {
            _videoPlayer = player;
            _idleVideoClip = idle;
            _videoDisabled = !isActiveAndEnabled;
            ConfigureVideoPlayer(player);
            _videoSnapshot = IdleClipPrewarmPool.CopySnapshot(idle);
            _showingVideoSnapshot = _videoSnapshot != null;
            ShowVideoFallback();
            _wantedVideo = MakeVideoSpec(idle, VideoKind.Idle);
            _videoPhase = VideoPhase.WaitingBudget; // 由首个 Update 起播，让建场先写入尸体、冻结和显隐状态。
        }

        private static void ConfigureVideoPlayer(VideoPlayer player)
        {
            player.playOnAwake = false;
            player.renderMode = VideoRenderMode.RenderTexture;
            player.audioOutputMode = VideoAudioOutputMode.None;
            player.waitForFirstFrame = true;
            player.sendFrameReadyEvents = false;
        }

        /// <summary>移动参数更换即时生效，同片校准更新不重播；空片会清除旧的移动登记。</summary>
        public void SetMoveVideo(VideoClip clip, float playbackSpeed, float scaleCompensation, Vector2 offset, bool packedAlpha = false)
        {
            _moveVideo = MakeVideoSpec(clip, VideoKind.Moving, playbackSpeed, scaleCompensation, offset, packedAlpha);
            if (_movementRequested && _wantedVideo.Kind != VideoKind.Action
                && _videoPlayer != null && !VideoDisposed && !VideoClockPaused) ReturnToLocomotion();
        }

        /// <summary>逐帧接收移动意图，不抢占已经开始的一次性动作。</summary>
        public void SetMoveAnimation(bool moving)
        {
            _paperdollMoving = moving && !HoldDeathPose;
            if (_movementRequested == _paperdollMoving) return;
            _movementRequested = _paperdollMoving;
            if (_videoPlayer == null || VideoDisposed || VideoClockPaused || _wantedVideo.Kind == VideoKind.Action) return;
            ReturnToLocomotion();
        }

        /// <summary>动作从头播放，循环片作为移动意图；显示、冻结与恢复都由同一播放请求驱动。</summary>
        public void PlayActionVideo(VideoClip clip, float playbackSpeed, float scaleCompensation, Vector2 offset,
            bool loop = false, bool packedAlpha = false)
        {
            if (_videoPlayer == null || VideoDisposed || HoldDeathPose || IsFrozen || !ActionRtPool.ValidClip(clip)) return;
            var spec = MakeVideoSpec(clip, loop ? VideoKind.Moving : VideoKind.Action,
                playbackSpeed, scaleCompensation, offset, packedAlpha);
            if (loop)
            {
                _moveVideo = spec;
                SetMoveAnimation(true);
                if (_wantedVideo.Kind != VideoKind.Action && !VideoClockPaused) ReturnToLocomotion();
                return;
            }
            RequestVideo(spec, true);
        }

        private void RequestVideo(VideoSpec spec, bool restart)
        {
            if (VideoDisposed || !ActionRtPool.ValidClip(spec.Clip)) return;
            RefreshVideoClock();
            if (!restart && _wantedVideo.Clip == spec.Clip && _wantedVideo.Kind == spec.Kind)
            {
                bool speedChanged = _wantedVideo.Speed != spec.Speed;
                bool surfaceChanged = _wantedVideo.Scale != spec.Scale || _wantedVideo.Offset != spec.Offset || _wantedVideo.Packed != spec.Packed;
                _wantedVideo = spec;
                var player = _activeVideoPlayer;
                if (speedChanged && player != null && player.isPrepared && player.canSetPlaybackSpeed)
                    RunVideoCall(player, _videoRequestVersion, () => player.playbackSpeed = spec.Speed);
                if (surfaceChanged && !_showingVideoSnapshot && _videoVisible) ApplyVideoSurface(spec);
                return;
            }
            _startup.Begin(spec.Kind == VideoKind.Action && !VideoSuspended && !VideoClockPaused ? _startupMetrics : null);
            ReleaseActiveVideo(true);
            _wantedVideo = spec;
            _requestClock = VideoClock;
            _resumeVideoTime = 0f;
            _forcePrimary = false;
            _videoEndPending = false;
            _nextVideoAttempt = Time.unscaledTime;
            if (_videoPhase != VideoPhase.Suspended) _videoPhase = VideoPhase.WaitingBudget;
            UpdateVideoPlayback();
        }

        private void ReturnToLocomotion(bool restart = false)
        {
            var spec = _movementRequested && ActionRtPool.ValidClip(_moveVideo.Clip)
                ? _moveVideo : MakeVideoSpec(_idleVideoClip, VideoKind.Idle);
            RequestVideo(spec, restart);
        }

        private void RefreshVideoClock()
        {
            if (VideoClockPaused && _pausedClock < 0f) _pausedClock = Time.time;
            else if (!VideoClockPaused && _pausedClock >= 0f)
            {
                _requestClock += Time.time - _pausedClock;
                _pausedClock = -1f;
            }
        }

        private void TryStartVideo()
        {
            if (_videoPlayer == null || VideoDisposed || !ActionRtPool.ValidClip(_wantedVideo.Clip)) return;
            if (VideoRetryAfter(_wantedVideo.Clip) > Time.unscaledTime)
            {
                _videoPhase = VideoPhase.Recovering;
                _nextVideoAttempt = VideoRetryAfter(_wantedVideo.Clip);
                return;
            }
            var player = !_forcePrimary && _residentPlayers.TryGetValue(_wantedVideo.Clip, out var resident)
                && resident != null ? resident : _videoPlayer;
            // 正式请求即使使用备用播放器，也有资格使用最后一个名额；只有纯预热需要预留。
            if (!ResidentVideoBudget.TryAcquire(this, player, _wantedVideo.Clip, ResidentVideoBudget.Use.Playback))
            {
                _startup.Enter(VideoStartupMetrics.Stage.Admission);
                _budgetVersionWhenDenied = ResidentVideoBudget.AvailabilityVersion;
                _videoPhase = VideoPhase.WaitingBudget;
                _budgetVersionWhenDenied = ResidentVideoBudget.AvailabilityVersion;
                _nextVideoAttempt = Time.unscaledTime + 1f; // 事件为主；低频兜底处理丢失租约/异常释放路径。
                return;
            }
            if (_startupMetrics != null && _wantedVideo.Kind == VideoKind.Action)
            {
                bool ready = player.clip == _wantedVideo.Clip && player.isPrepared;
                _startup.Admitted(player == _aimStandby
                    ? (ready ? VideoStartupMetrics.Path.AimReady : VideoStartupMetrics.Path.AimPending)
                    : ready ? VideoStartupMetrics.Path.WarmReady : player == _warmingPlayer
                        ? VideoStartupMetrics.Path.WarmPending : VideoStartupMetrics.Path.Cold);
            }
            var texture = ActionRtPool.Acquire(_wantedVideo.Clip, this);
            if (texture == null)
            {
                ReleaseDecoder(player);
                ScheduleVideoRetry("Unable to allocate a video output texture");
                return;
            }
            _activeVideoPlayer = player;
            _activeVideoRt = texture;
            _leasedClip = _wantedVideo.Clip;
            if (_wantedVideo.Kind == VideoKind.Action && _wantedVideo.Clip == _aimVideoClip) EndAimedVideoWarmup(false);
            int version = ++_videoRequestVersion;
            _preparedHandler = source => OnVideoPrepared(source, version);
            _seekHandler = source => OnVideoSeekCompleted(source, version);
            _finishedHandler = source => OnVideoFinished(source, version);
            _frameHandler = (source, frame) => OnVideoFrameReady(source, frame, version);
            _errorHandler = (source, message) => OnVideoFailure(source, message, version);
            player.prepareCompleted += _preparedHandler;
            player.seekCompleted += _seekHandler;
            player.loopPointReached += _finishedHandler;
            player.frameReady += _frameHandler;
            player.errorReceived += _errorHandler;
            if (player.clip != _wantedVideo.Clip) player.clip = _wantedVideo.Clip;
            player.targetTexture = texture;
            player.isLooping = _wantedVideo.Loop;
            _videoPhase = VideoPhase.Preparing;
            _phaseDeadline = Time.unscaledTime + 8f;
            if (player.isPrepared) OnVideoPrepared(player, version);
            else if (_warmingPlayer != player) RunVideoCall(player, version, player.Prepare);
        }

        private bool CurrentVideo(VideoPlayer source, int version)
            => !VideoDisposed && version == _videoRequestVersion && source != null && source == _activeVideoPlayer
                && source.clip == _wantedVideo.Clip && source.targetTexture == _activeVideoRt;

        private void OnVideoPrepared(VideoPlayer source, int version)
        {
            if (!CurrentVideo(source, version) || _videoPhase != VideoPhase.Preparing || !source.isPrepared) return;
            if (DropExpiredAction()) return;
            double at = _wantedVideo.Kind == VideoKind.Action
                ? Math.Max(0d, (VideoClock - _requestClock) * _wantedVideo.Speed) : _resumeVideoTime;
            if (_wantedVideo.Clip.length > 0d) at = Math.Min(at, Math.Max(0d, _wantedVideo.Clip.length - 0.001d));
            if (!source.canSetTime && source.time > 0.02d)
            {
                // 不支持 seek 的播放器重播只能重新准备；沿用原超时窗口，异常平台不能反复延长期限。
                RunVideoCall(source, version, () => { source.Stop(); source.Prepare(); });
                return;
            }
            bool resumeFromNonZero = _resumeVideoTime > 0.02f;
            if (VideoStartupPolicy.ShouldSeek(at, _wantedVideo.Clip.frameRate, _wantedVideo.Clip.length,
                source.canSetTime, resumeFromNonZero))
            {
                _startup.Enter(VideoStartupMetrics.Stage.Seek);
                _videoPhase = VideoPhase.Seeking;
                _phaseDeadline = Time.unscaledTime + 4f;
                RunVideoCall(source, version, () => source.time = at);
                return;
            }
            StartVideoFrames(source);
        }

        private void OnVideoSeekCompleted(VideoPlayer source, int version)
        {
            if (CurrentVideo(source, version) && _videoPhase == VideoPhase.Seeking && !DropExpiredAction()) StartVideoFrames(source);
        }

        private void StartVideoFrames(VideoPlayer source)
        {
            _startup.Enter(VideoStartupMetrics.Stage.Decode);
            _videoPhase = VideoPhase.WaitingFrame;
            _phaseDeadline = Time.unscaledTime + 8f;
            source.sendFrameReadyEvents = true;
            RunVideoCall(source, _videoRequestVersion, () =>
            {
                if (source.canSetPlaybackSpeed) source.playbackSpeed = _wantedVideo.Speed;
                source.Play();
            });
        }

        private void RunVideoCall(VideoPlayer source, int version, Action operation)
        {
            try { operation(); }
            catch (UnityException error) { OnVideoFailure(source, error.Message, version); }
        }

        private void OnVideoFrameReady(VideoPlayer source, long frame, int version)
        {
            if (!CurrentVideo(source, version) || frame < 0) return;
            if (_activeVideoRt == null || !_activeVideoRt.IsCreated()) return;
            if (_videoPhase == VideoPhase.Playing)
            {
                _lastVideoFrame = frame;
                _lastVideoProgress = Time.unscaledTime;
                _stallResumeAttempted = false;
                source.sendFrameReadyEvents = false;
                return;
            }
            if (_videoPhase != VideoPhase.WaitingFrame || _videoFrameCo != null) return;
            _videoFrameCo = StartCoroutine(CommitVideoFrame(source, version));
        }

        private IEnumerator CommitVideoFrame(VideoPlayer source, int version)
        {
            yield return new WaitForEndOfFrame();
            if (!CurrentVideo(source, version) || _videoPhase != VideoPhase.WaitingFrame) yield break;
            _videoFrameCo = null;
            if (DropExpiredAction()) yield break;
            if (_activeVideoRt == null || !_activeVideoRt.IsCreated())
            {
                OnVideoFailure(source, "Decoded output texture was lost", version);
                yield break;
            }
            source.sendFrameReadyEvents = false;
            _showingVideoSnapshot = false;
            _videoMaterial.mainTexture = _activeVideoRt;
            ApplyVideoSurface(_wantedVideo);
            _videoVisible = true;
            _spriteVisible = false;
            _videoPhase = VideoPhase.Playing;
            _lastVideoFrame = source.frame;
            _lastVideoProgress = Time.unscaledTime;
            _nextVideoHealthCheck = Time.unscaledTime + 1f;
            _stallResumeAttempted = false;
            ClearVideoFailure(_wantedVideo.Clip);
            ApplyRenderables();
            _startup.FirstFrame();
            if (_wantedVideo.Kind == VideoKind.Idle)
            {
                ResidentVideoBudget.NotifyAvailable(); // 待机首帧之后才能让位，保留正常可见的兜底。
                IdleClipPrewarmPool.Capture(_wantedVideo.Clip, _activeVideoRt);
            }
            UpdateVideoPlayback();
        }

        private void OnVideoFinished(VideoPlayer source, int version)
        {
            if (!CurrentVideo(source, version) || _wantedVideo.Loop
                || (_videoPhase != VideoPhase.Playing && _videoPhase != VideoPhase.Frozen && _videoPhase != VideoPhase.WaitingFrame)) return;
            _videoEndPending = true;
            if (_videoPhase == VideoPhase.Playing && !VideoClockPaused) ReturnToLocomotion();
        }

        private void ApplyVideoSurface(VideoSpec spec)
        {
            _surfaceClip = spec.Kind == VideoKind.Idle ? null : spec.Clip;
            _surfaceScaleComp = spec.Scale;
            _surfaceOffset = spec.Offset;
            _surfacePacked = spec.Packed;
            if (_videoMaterial.HasProperty("_PackedAlpha")) _videoMaterial.SetFloat("_PackedAlpha", spec.Packed ? 1f : 0f);
            ApplyVideoQuadSurface();
        }

        private void PreserveVideoFrame()
        {
            if (!_videoVisible || _showingVideoSnapshot || _activeVideoRt == null || !_activeVideoRt.IsCreated()) return;
            ActionRtPool.SnapshotSize(_activeVideoRt, out int width, out int height);
            if (_videoSnapshot == null || _videoSnapshot.width != width || _videoSnapshot.height != height)
            {
                ActionRtPool.DestroyTexture(_videoSnapshot);
                _videoSnapshot = ActionRtPool.CreateTexture(width, height);
            }
            _showingVideoSnapshot = ActionRtPool.CopyFrame(_activeVideoRt, _videoSnapshot);
        }

        private void ShowVideoFallback()
        {
            bool valid = _showingVideoSnapshot && _videoSnapshot != null && _videoSnapshot.IsCreated();
            _showingVideoSnapshot = valid;
            _videoVisible = valid;
            _spriteVisible = !valid;
            if (_videoMaterial != null) _videoMaterial.mainTexture = valid ? _videoSnapshot : null;
            ApplyRenderables();
        }

        private void ReleaseActiveVideo(bool preserveFrame)
        {
            if (preserveFrame) PreserveVideoFrame();
            else _showingVideoSnapshot = false;
            ++_videoRequestVersion;
            if (_videoFrameCo != null) { StopCoroutine(_videoFrameCo); _videoFrameCo = null; }
            var player = _activeVideoPlayer;
            if (player != null)
            {
                player.prepareCompleted -= _preparedHandler;
                player.seekCompleted -= _seekHandler;
                player.loopPointReached -= _finishedHandler;
                player.frameReady -= _frameHandler;
                player.errorReceived -= _errorHandler;
                player.sendFrameReadyEvents = false;
                _resumeVideoTime = Math.Max(0f, ValidOffset((float)player.time));
                if (player.isPrepared && (_videoPhase == VideoPhase.Playing || _videoPhase == VideoPhase.Frozen)) player.Pause();
                else
                {
                    player.Stop();
                    ResidentVideoBudget.UnregisterPlayer(player);
                    if (_warmingPlayer == player) _warmingPlayer = null;
                }
                player.targetTexture = null;
            }
            _activeVideoPlayer = null;
            _activeVideoRt = null;
            _videoEndPending = false;
            ShowVideoFallback();
            if (_leasedClip != null) { ActionRtPool.Release(_leasedClip, this); _leasedClip = null; }
        }

        private void EnterDeathIdle(bool hidden)
        {
            _startup.Cancel();
            // 只保留已经确认的待机画面，绝不截取正在播放的施法或移动帧。
            ReleaseActiveVideo(!hidden && _videoVisible && _surfaceClip == null);
            ReleasePreparedVideos();
            _wantedVideo = MakeVideoSpec(_idleVideoClip, VideoKind.Idle);
            _resumeVideoTime = 0f;
            _forcePrimary = false;
            _videoPhase = VideoPhase.DeathIdle;

            if (!_showingVideoSnapshot)
            {
                ActionRtPool.DestroyTexture(_videoSnapshot); // ReleaseActiveVideo 已解绑旧画面。
                _videoSnapshot = VideoSuspended ? null : IdleClipPrewarmPool.CopySnapshot(_idleVideoClip);
                _showingVideoSnapshot = _videoSnapshot != null;
            }
            ApplyVideoSurface(_wantedVideo);
            ShowVideoFallback();
        }

        private void DropHiddenVideoSnapshot(bool hidden)
        {
            if (!hidden || _videoSnapshot == null) return;
            _showingVideoSnapshot = false;
            ShowVideoFallback();
            ActionRtPool.DestroyTexture(_videoSnapshot);
            _videoSnapshot = null;
        }

        private void UpdateVideoPlayback()
        {
            if (_videoPlayer == null || VideoDisposed) return;
            RefreshVideoClock();
            if (_showingVideoSnapshot && (_videoSnapshot == null || !_videoSnapshot.IsCreated())) ShowVideoFallback();
            bool hidden = IsFogHidden || IsDimensionHidden;
            if (HoldDeathPose)
            {
                if (_videoPhase != VideoPhase.DeathIdle) EnterDeathIdle(hidden);
                DropHiddenVideoSnapshot(hidden);
                return;
            }
            if (VideoSuspended)
            {
                if (_videoPhase != VideoPhase.Suspended)
                {
                    _startup.Cancel();
                    ReleaseActiveVideo(!hidden);
                    ReleasePreparedVideos();
                    _videoPhase = VideoPhase.Suspended;
                }
                DropHiddenVideoSnapshot(hidden);
                return;
            }
            TickVideoWarmup();
            if (_videoPhase == VideoPhase.DeathIdle)
            {
                ReturnToLocomotion(true);
                return;
            }
            if (_activeVideoRt != null && !_activeVideoRt.IsCreated())
            {
                var lost = _activeVideoPlayer;
                _videoPhase = VideoPhase.WaitingBudget;
                _budgetVersionWhenDenied = ResidentVideoBudget.AvailabilityVersion;
                _nextVideoAttempt = Time.unscaledTime + 0.5f;
                ReleaseActiveVideo(true);
                ReleaseDecoder(lost);
            }
            if (VideoClockPaused)
            {
                _startup.Cancel();
                if (_videoPhase == VideoPhase.Playing)
                {
                    _videoPhase = VideoPhase.Frozen;
                    _activeVideoPlayer.sendFrameReadyEvents = false;
                    _activeVideoPlayer.Pause();
                }
                else if (_videoPhase != VideoPhase.Frozen)
                {
                    // 首帧尚未出现时冻住已有画面，不让迟到的解码结果在冻结中换姿势。
                    if (_activeVideoPlayer != null) ReleaseActiveVideo(true);
                    _videoPhase = VideoPhase.Frozen;
                }
                return;
            }
            if (_videoEndPending && _videoPhase != VideoPhase.WaitingFrame) { ReturnToLocomotion(); return; }
            if (DropExpiredAction()) return;
            if (_videoPhase == VideoPhase.Frozen || _videoPhase == VideoPhase.Suspended)
            {
                if (_wantedVideo.Kind != VideoKind.Action)
                {
                    int version = _videoRequestVersion;
                    ReturnToLocomotion();
                    if (version != _videoRequestVersion) return;
                }
                if (_activeVideoPlayer == null)
                {
                    _videoPhase = VideoPhase.WaitingBudget;
                    _nextVideoAttempt = Time.unscaledTime;
                }
                else
                {
                    _videoPhase = VideoPhase.Playing;
                    _nextVideoHealthCheck = Time.unscaledTime + 1f;
                    var active = _activeVideoPlayer;
                    RunVideoCall(active, _videoRequestVersion, active.Play);
                }
            }
            if (_videoPhase == VideoPhase.WaitingBudget || _videoPhase == VideoPhase.Recovering)
            {
                bool budgetFreed = _videoPhase == VideoPhase.WaitingBudget
                    && VideoStartupPolicy.ShouldRetryAfterRelease(_budgetVersionWhenDenied,
                        ResidentVideoBudget.AvailabilityVersion);
                if (budgetFreed || VideoStartupPolicy.ShouldRetryAfterTimeout(Time.unscaledTime, _nextVideoAttempt)) TryStartVideo();
                return;
            }
            if (_videoPhase == VideoPhase.Preparing || _videoPhase == VideoPhase.Seeking || _videoPhase == VideoPhase.WaitingFrame)
            {
                if (Time.unscaledTime >= _phaseDeadline) OnVideoFailure(_activeVideoPlayer, "Video phase timed out: " + _videoPhase, _videoRequestVersion);
                return;
            }
            CheckVideoProgress();
            UpdateVideoPrewarm();
        }

        private bool DropExpiredAction()
        {
            if (!ActionExpired) return false;
            _startup.Expire();
            if (Debug.isDebugBuild && (_videoPhase == VideoPhase.WaitingBudget || _videoPhase == VideoPhase.Preparing
                || _videoPhase == VideoPhase.Seeking || _videoPhase == VideoPhase.WaitingFrame || _videoPhase == VideoPhase.Recovering))
                Debug.LogWarning($"[UnitView.Video] action window elapsed: unit={UnitId}, clip={_wantedVideo.Clip.name}, " +
                    $"phase={_videoPhase}, request={_videoRequestVersion}, decoders={ResidentVideoBudget.Count}");
            ReturnToLocomotion();
            return true;
        }

        private void CheckVideoProgress()
        {
            if (_videoPhase != VideoPhase.Playing || Time.unscaledTime < _nextVideoHealthCheck) return;
            _nextVideoHealthCheck = Time.unscaledTime + 1f;
            if (_wantedVideo.Loop && _wantedVideo.Clip.frameCount == 1) return; // 单帧循环允许平台只上传一次。
            if (_activeVideoPlayer.frame != _lastVideoFrame)
            {
                _lastVideoFrame = _activeVideoPlayer.frame;
                _lastVideoProgress = Time.unscaledTime;
                _stallResumeAttempted = false;
                _activeVideoPlayer.sendFrameReadyEvents = false;
            }
            else
            {
                // 短循环/单帧片可能每秒采到相同帧号；临时等一次真实解码事件，不能仅按帧号判卡死。
                if (!_activeVideoPlayer.sendFrameReadyEvents)
                {
                    _activeVideoPlayer.sendFrameReadyEvents = true;
                    _lastVideoProgress = Time.unscaledTime;
                }
                else if (Time.unscaledTime - _lastVideoProgress >= 8f)
                {
                    OnVideoFailure(_activeVideoPlayer, "Video stopped producing frames", _videoRequestVersion);
                    return;
                }
                if (!_activeVideoPlayer.isPlaying && !_stallResumeAttempted)
                {
                    _stallResumeAttempted = true;
                    RunVideoCall(_activeVideoPlayer, _videoRequestVersion, _activeVideoPlayer.Play);
                }
            }
        }

        private void OnApplicationPause(bool paused) { _applicationPaused = paused; UpdateVideoPlayback(); }
        private void OnApplicationFocus(bool focused) { _applicationUnfocused = !focused; UpdateVideoPlayback(); }
        private void OnDisable()
        {
            _videoDisabled = true;
            CancelPaperdollAttack();
            FinishFrostTransition();
            UpdateVideoPlayback();
        }
        private void OnEnable() { _videoDisabled = false; UpdateVideoPlayback(); }

        internal bool IsVideoPlayerInUse(VideoPlayer player) => player != null && player == _activeVideoPlayer;
        internal bool CanYieldIdleDecoder(VideoPlayer player, int incomingPriority)
            => player == _activeVideoPlayer && _wantedVideo.Kind == VideoKind.Idle && !VideoClockPaused
                && _videoPhase == VideoPhase.Playing && incomingPriority > VideoRequestPriority;

        internal void DisposeVideoPlayback()
        {
            if (VideoDisposed) return;
            _startup.Cancel();
            _startupMetrics = null;
            if (_videoPlayer == null) { _videoPhase = VideoPhase.Disposed; return; }
            ReleaseActiveVideo(false);
            _videoPhase = VideoPhase.Disposed;
            ReleasePreparedVideos();
            _prewarmClips.Clear();
            ActionRtPool.DestroyTexture(_videoSnapshot);
            _videoSnapshot = null;
            _videoVisible = false;
            _spriteVisible = true;
            ApplyRenderables();
        }
    }
}
