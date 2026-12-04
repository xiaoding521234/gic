using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.Video;

namespace GIC.Battle
{
    public partial class UnitView
    {
        public string UnitId { get; set; } = "test";
        public bool IsFrozen { get; set; }
        public bool IsFogHidden { get; set; }
        public bool IsDimensionHidden { get; set; }
        private static readonly List<UnitView> Units = new List<UnitView>();
        private static int _checks, _cases;
        private Sprite _avatarSprite;
        private float _cylinderDiameter = 0.42f;
        private void SetAvatarSprite(Sprite sprite) => _avatarSprite = sprite;
        private void RefreshTint() { }
        private void ApplyRenderables()
        {
            Check(!_videoVisible || !_spriteVisible, "avatar surfaces overlap");
            Check(!_videoVisible || (_videoMaterial.mainTexture is RenderTexture rt && rt.IsCreated() && rt.HasFrame),
                "exposing an unrendered, lost or released texture");
        }
        private void ApplyVideoOutlineCanvas() { }
        private void FinishFrostTransition() { }
        private static void Check(bool condition, string message)
        {
            ++_checks;
            if (!condition) throw new Exception(message);
        }
        private static VideoClip Clip(string name, double length = 5) => new VideoClip { name = name, length = length };
        private static UnitView NewUnit(VideoClip idle = null, bool start = true)
        {
            var unit = new GameObject("unit").AddComponent<UnitView>();
            unit._videoMaterial = new Material();
            unit._avatarVideoFlip = new Transform();
            unit._avatarVideoFlipBaseScale = new Vector3(1, 1, 1);
            Units.Add(unit);
            unit.InitializeVideoPlayback(new GameObject("primary").AddComponent<VideoPlayer>(), idle ?? Clip("idle"));
            if (start) unit.UpdateVideoPlayback();
            return unit;
        }
        private static void Ready(UnitView unit)
        {
            for (int i = 0; i < 5; ++i)
            {
                var player = unit._activeVideoPlayer;
                if (unit._videoPhase == VideoPhase.Preparing) player.CompletePrepare();
                else if (unit._videoPhase == VideoPhase.Seeking) player.CompleteSeek();
                else if (unit._videoPhase == VideoPhase.WaitingFrame) { player.EmitFrame(); MonoBehaviour.EndFrame(); }
                else break;
            }
            Check(unit._videoPhase == VideoPhase.Playing || unit._videoPhase == VideoPhase.Frozen || unit._videoPhase == VideoPhase.DeathIdle,
                "expected a ready playback, got " + unit._videoPhase);
        }
        private static void Step(float seconds)
        {
            Time.Advance(seconds);
            foreach (var unit in Units.ToArray()) { unit.UpdatePaperdollAction(); unit.UpdateVideoPlayback(); }
            MonoBehaviour.EndFrame();
            Invariants();
        }
        private static VideoPlayer Warm(UnitView unit, VideoClip clip)
        {
            unit.PrewarmActionClips(new List<VideoClip> { clip });
            Step(0.6f);
            Check(unit._residentPlayers.ContainsKey(clip), "expected serial prewarm candidate");
            var player = unit._residentPlayers[clip];
            player.CompletePrepare();
            return player;
        }
        private static void Invariants()
        {
            Check(!Application.isMobilePlatform || ResidentVideoBudget.Count <= Math.Max(0, ResidentVideoBudget.MobileLimit), "decoder budget exceeded");
            Check(VideoPlayer.All.Count(p => p.NativeOpen) <= ResidentVideoBudget.Count, "untracked native decoder");
            Check(VideoPlayer.All.Where(p => p.NativeOpen).Sum(p => ResidentVideoBudget.EstimatePixelsPerSecond(p.clip))
                == ResidentVideoBudget.ReservedPixelsPerSecond, "decoder workload diverged from the reserved total");
            Check(!Application.isMobilePlatform || ResidentVideoBudget.ReservedPixelsPerSecond <= ResidentVideoBudget.MobilePixelsPerSecond
                || ResidentVideoBudget.Count == 1, "pixel budget exceeded without exclusive use");
            Check(!Application.isMobilePlatform || Units.Count(u => u._warmingPlayer != null && !u.IsVideoPlayerInUse(u._warmingPlayer)) <= 1,
                "multiple speculative native prepares ran in parallel");
            foreach (var unit in Units)
            {
                unit.ApplyRenderables();
                if (unit._activeVideoPlayer != null)
                {
                    Check(ResidentVideoBudget.Contains(unit._activeVideoPlayer), "active session was unregistered");
                    Check(unit._activeVideoPlayer.targetTexture == unit._activeVideoRt, "output ownership mismatch");
                }
                if (unit.HoldDeathPose && !unit.VideoDisposed)
                    Check(unit._activeVideoPlayer == null && !unit._surfacePacked && unit._surfaceClip == null,
                        "dead standee cannot show an action surface or retain an active decoder");
                foreach (var player in unit._residentPlayers.Values)
                    Check(player == unit._activeVideoPlayer || (!player.isPlaying && player.targetTexture == null), "inactive resident writes output");
            }
        }
        private static void Reset()
        {
            Graphics.FailBlit = false;
            RenderTexture.FailCreate = RenderTexture.ThrowConstruct = false;
            foreach (var unit in Units) { unit.DisposeVideoPlayback(); unit.Destroyed?.Invoke(unit); }
            Units.Clear();
            ResidentVideoBudget.ClearAll();
            ActionRtPool.ClearAll();
            IdleClipPrewarmPool.Clear();
            MonoBehaviour.EndFrame();
            Check(VideoPlayer.All.All(p => !p.NativeOpen && p.targetTexture == null), "native session leaked after cleanup");
            Check(RenderTexture.All.All(rt => !rt.IsCreated()), "render texture leaked after cleanup");
            VideoPlayer.All.Clear();
            RenderTexture.All.Clear();
            Material.All.Clear();
            Debug.Warnings.Clear();
            Time.unscaledTime = Time.time = Time.deltaTime = 0;
            Time.timeScale = 1;
            Application.isMobilePlatform = false;
            ResidentVideoBudget.MobileLimit = 6;
            ResidentVideoBudget.MobilePixelsPerSecond = 150_000_000;
            ActionRtPool.MobileCacheBytes = 16L * 1024 * 1024;
            ActionRtPool.DesktopCacheBytes = 64L * 1024 * 1024;
            IdleClipPrewarmPool.MaxBytes = 16L * 1024 * 1024;
            IdleClipPrewarmPool.MaxFrames = 8;
            RenderTexture.active = null;
        }
        private static void Case(string name, Action test)
        {
            Reset();
            try { test(); Invariants(); ++_cases; }
            catch (Exception error) { throw new Exception(name + ": " + error.Message, error); }
            finally { Reset(); }
        }

        public static void RunChecks()
        {
            Case("cold start and serial prewarm", () =>
            {
                var unit = NewUnit();
                Check(unit._videoPhase == VideoPhase.Preparing && !unit._videoVisible, "cold start waits for native prepare");
                var move = Clip("move");
                var skill = Clip("skill");
                unit.PrewarmActionClips(new List<VideoClip> { move, skill, move });
                Check(unit._residentPlayers.Count == 0, "prewarm must not compete with initial prepare");
                Ready(unit);
                Check(unit._warmingPlayer != null && unit._residentPlayers.Count == 1, "only one warm prepare at a time");
                var player = unit._warmingPlayer;
                unit.SetMoveVideo(move, 1, 1, Vector2.zero);
                unit.SetMoveAnimation(true);
                Check(unit._activeVideoPlayer == player && player.PrepareCount == 1, "promote in-flight prepare without duplicating it");
                Ready(unit);
                Check(player.targetTexture != null && player.PlayCount == 1, "warm completion cannot pause an action");
                for (int i = 0; i < 20; ++i) unit.SetMoveAnimation(true);
                Check(player.PlayCount == 1, "movement is idempotent");
                unit.SetMoveVideo(move, 2, 1.3f, new Vector2(0.2f, 0.1f));
                Check(player.PlayCount == 1 && player.playbackSpeed == 2 && unit._surfaceScaleComp == 1.3f, "same clip calibration updates without restart");
                unit.SetMoveVideo(null, 1, 1, Vector2.zero);
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "clearing a move clip removes stale registration");
            });

            Case("handoff, snapshot and stale same-player callbacks", () =>
            {
                var unit = NewUnit(); Ready(unit);
                int last = ((RenderTexture)unit._videoMaterial.mainTexture).Content;
                var action = Clip("action");
                unit.PlayActionVideo(action, 1, 1.4f, new Vector2(0.3f, 0.1f), packedAlpha: true);
                Check(unit._showingVideoSnapshot && unit._videoVisible && unit._videoSnapshot.Content == last, "hold last frame while new output prepares");
                Check(unit._surfaceClip == null && unit._videoMaterial.Floats["_PackedAlpha"] == 0, "old frame keeps its old surface and alpha interpretation");
                var old = unit._videoPlayer.CaptureCallbacks();
                unit.PlayActionVideo(action, 1, 1.1f, Vector2.zero);
                old.Prepared?.Invoke(unit._videoPlayer);
                old.Frame?.Invoke(unit._videoPlayer, 100);
                old.End?.Invoke(unit._videoPlayer);
                old.Error?.Invoke(unit._videoPlayer, "late error");
                Check(unit._videoPhase == VideoPhase.Preparing, "request version rejects callbacks even for the same player and same clip");
                Ready(unit);
                unit.SetMoveAnimation(false);
                Check(unit._wantedVideo.Kind == VideoKind.Action, "late stop-move cannot cancel a skill");
                unit._videoPlayer.SetProgress(2);
                unit.PlayActionVideo(action, 1, 1, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.Seeking, "same-clip replay waits for seek completion");
                unit._videoPlayer.CompleteSeek();
                Ready(unit);
                Check(unit._videoPlayer.time == 0, "repeat casts restart at zero");
                unit._videoPlayer.EmitEnd();
                Ready(unit);
                Check(unit._surfaceClip == null && unit._videoMaterial.Floats["_PackedAlpha"] == 0, "idle surface restores after action");
            });

            Case("resident handoff and freeze", () =>
            {
                var unit = NewUnit(); Ready(unit);
                var move = Clip("move"); var skill = Clip("skill");
                var moving = Warm(unit, move);
                unit.SetMoveVideo(move, 1, 1, Vector2.zero);
                unit.SetMoveAnimation(true); Ready(unit);
                var casting = Warm(unit, skill);
                unit.PlayActionVideo(skill, 1, 1, Vector2.zero); Ready(unit);
                Check(!moving.isPlaying && moving.targetTexture == null, "old resident detaches before returning its texture");
                unit.IsFrozen = true; unit.UpdateVideoPlayback();
                Check(unit._videoPhase == VideoPhase.Frozen && !casting.isPlaying, "freeze acts on the real active resident");
                casting.EmitEnd();
                Step(20);
                Check(unit._videoPhase == VideoPhase.Frozen && unit._wantedVideo.Kind == VideoKind.Action, "queued EOF cannot change frozen pose or expire on frozen clock");
                unit.IsFrozen = false; unit.UpdateVideoPlayback();
                Check(unit._wantedVideo.Kind == VideoKind.Moving, "thaw returns to actual locomotion intent");
                Ready(unit);
                Check(unit._activeVideoPlayer == moving && !unit._videoPlayer.isPlaying, "only intended movement resumes");
            });

            Case("movement signals cannot cancel or flash idle during a skill", () =>
            {
                var unit = NewUnit(); Ready(unit);
                var move = Clip("move"); var action = Clip("cast");
                unit.SetMoveAnimation(true);
                unit.SetMoveVideo(move, 1, 1, Vector2.zero); Ready(unit);
                Check(unit._surfaceClip == move, "late registration takes effect even when movement is already requested");
                unit.PlayActionVideo(action, 1, 1, Vector2.zero);
                int version = unit._videoRequestVersion;
                unit.SetMoveAnimation(false); unit.SetMoveAnimation(true);
                var next = Clip("new move"); unit.SetMoveVideo(next, 1, 1, Vector2.zero);
                Check(unit._videoRequestVersion == version && unit._wantedVideo.Clip == action,
                    "movement and skill registration update intent without replacing a pending action");
                Ready(unit);
                unit.SetMoveAnimation(false); unit.SetMoveAnimation(true);
                Check(unit._surfaceClip == action && unit._videoRequestVersion == version, "late movement cannot restart a displayed skill");
                unit._activeVideoPlayer.EmitEnd(); Ready(unit);
                Check(unit._surfaceClip == next, "an ended skill returns to the latest locomotion clip");
            });

            Case("exclusive pooled outputs and bounded caches", () =>
            {
                var a = NewUnit(); var b = NewUnit(); Ready(a); Ready(b);
                var clip = Clip("shared");
                a.PlayActionVideo(clip, 1, 1, Vector2.zero); b.PlayActionVideo(clip, 1, 1, Vector2.zero);
                Check(a._activeVideoRt != b._activeVideoRt, "concurrent same-clip outputs are never shared");
                Ready(a); Ready(b);
                var output = a._activeVideoRt;
                a._activeVideoPlayer.EmitEnd(); Ready(a);
                Check(b._activeVideoRt != output && b._activeVideoPlayer.isPlaying, "one cast cannot disturb another");
                a.PlayActionVideo(clip, 1, 1, Vector2.zero);
                Check(a._activeVideoRt == output, "returned texture is reused by dimensions");
                ActionRtPool.DesktopCacheBytes = 0;
                a.DisposeVideoPlayback(); b.DisposeVideoPlayback();
                Check(ActionRtPool.CachedBytes == 0, "cache limit is enforced when buffers return");
                IdleClipPrewarmPool.MaxBytes = 0;
                Check(IdleClipPrewarmPool.CopySnapshot(a._idleVideoClip) == null && IdleClipPrewarmPool.CachedBytes == 0, "passive cache shrinks on lower memory limit");
            });

            Case("idle cache does not decode", () =>
            {
                var idle = Clip("same-idle"); var first = NewUnit(idle); Ready(first);
                int count = VideoPlayer.All.Count;
                var second = NewUnit(idle);
                Check(VideoPlayer.All.Count == count + 1 && second._showingVideoSnapshot && second._videoVisible,
                    "cache hit provides a private snapshot without a temporary decoder");
                Check(second._videoSnapshot != second._activeVideoRt && second._videoSnapshot != first._activeVideoRt, "cached display is isolated from decoder writes");
                Ready(second);
                Check(IdleClipPrewarmPool.CachedBytes <= IdleClipPrewarmPool.MaxBytes, "idle cache is memory bounded");
            });

            Case("mobile total budget and active priority", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 1;
                var a = NewUnit(); Ready(a);
                var b = NewUnit();
                Check(ResidentVideoBudget.Count == 1 && b._videoPhase == VideoPhase.WaitingBudget, "primary players count against total budget");
                var move = Clip("move"); b.SetMoveVideo(move, 1, 1, Vector2.zero); b.SetMoveAnimation(true);
                Check(a._videoPhase == VideoPhase.WaitingBudget && a._videoVisible, "idle preserves a frame before yielding to foreground movement");
                Ready(b);
                Check(b._videoPhase == VideoPhase.Playing && ResidentVideoBudget.Count == 1, "foreground request gets the freed session");
                a.PrewarmActionClips(new List<VideoClip> { Clip("extra") }); Step(0.6f);
                Check(a._residentPlayers.Count == 0 && b._activeVideoPlayer.NativeOpen, "prewarm cannot evict active movement or exceed mobile limit");
            });

            Case("zero budget recovery and mobile prewarm cap", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 0;
                var unit = NewUnit(); Step(5);
                Check(ResidentVideoBudget.Count == 0 && unit._videoPhase == VideoPhase.WaitingBudget, "zero budget is a bounded wait, not a loop");
                ResidentVideoBudget.MobileLimit = 4; Step(0.6f); Ready(unit);
                unit.PrewarmActionClips(new List<VideoClip> { Clip("one"), Clip("two"), Clip("three") });
                Step(0.6f); unit._warmingPlayer.CompletePrepare(); Step(0.6f);
                Check(unit._residentPlayers.Count == 1 && ResidentVideoBudget.Count == 2, "mobile leaves only one standby per unit and counts both sessions");
            });

            Case("prefer freeing a parked primary over a visible idle", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 4;
                var idle = NewUnit(); Ready(idle);
                var moving = NewUnit(); Ready(moving);
                var move = Clip("move"); Warm(moving, move);
                var extra = NewUnit(); Ready(extra);
                moving.SetMoveVideo(move, 1, 1, Vector2.zero); moving.SetMoveAnimation(true); Ready(moving);
                Check(moving._videoPlayer.NativeOpen, "unused primary can stay prepared until pressure");
                var incoming = NewUnit(start: false);
                incoming.SetMoveVideo(move, 1, 1, Vector2.zero); incoming.SetMoveAnimation(true); Ready(incoming);
                Check(!moving._videoPlayer.NativeOpen && idle._videoPhase == VideoPhase.Playing,
                    "unused decoder is released before the oldest displayed idle would yield");
            });

            Case("a cancelled standby can demand the last budget slot", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 3;
                var a = NewUnit(); Ready(a);
                var move = Clip("move"); var resident = Warm(a, move);
                var b = NewUnit(); Ready(b);
                a.SetMoveVideo(move, 1, 1, Vector2.zero); a.SetMoveAnimation(true);
                a.PlayActionVideo(Clip("cancel-move-prepare"), 1, 1, Vector2.zero); Ready(a);
                a._activeVideoPlayer.EmitEnd();
                Check(a._activeVideoPlayer == resident && a._videoPhase == VideoPhase.Preparing,
                    "promoted foreground standby must not be rejected by the prewarm-only reserve");
                Ready(a);
            });

            Case("weighted admission accounts for reconfigured decoders", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobilePixelsPerSecond = 12_000_000;
                var medium = new VideoClip { name = "medium", width = 640, height = 480 };
                var largeIdle = NewUnit(medium); Ready(largeIdle);
                var caster = NewUnit(); Ready(caster);
                var waitingIdle = NewUnit();
                Check(waitingIdle._videoPhase == VideoPhase.WaitingBudget && ResidentVideoBudget.Count == 2,
                    "pixel budget can block idle independently of session count");
                int primaryCount = caster._videoPlayer.PrepareCount;
                caster.PlayActionVideo(medium, 1, 1, Vector2.zero); Ready(caster);
                long mediumCost = ResidentVideoBudget.EstimatePixelsPerSecond(medium);
                Check(largeIdle._videoPhase == VideoPhase.WaitingBudget && largeIdle._showingVideoSnapshot,
                    "a heavier action replacing an existing decoder can reclaim lower-priority idle");
                Check(caster._videoPlayer.PrepareCount == primaryCount + 1 && ResidentVideoBudget.ReservedPixelsPerSecond == mediumCost,
                    "primary replacement changes the weight without reserving a second session");
                caster._videoPlayer.EmitEnd(); Ready(caster);
                Check(ResidentVideoBudget.ReservedPixelsPerSecond == ResidentVideoBudget.EstimatePixelsPerSecond(caster._idleVideoClip),
                    "return to a smaller clip restores available throughput");
                Check(ResidentVideoBudget.EstimatePixelsPerSecond(new VideoClip { frameRate = double.NaN }) ==
                    ResidentVideoBudget.EstimatePixelsPerSecond(Clip("default-fps")), "missing fps uses a bounded estimate");
            });

            Case("overweight action is exclusive and rejection does not evict", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobilePixelsPerSecond = 15_000_000;
                var idle = NewUnit(); Ready(idle);
                var moving = NewUnit(); Ready(moving);
                moving.SetMoveVideo(Clip("protected move"), 1, 1, Vector2.zero); moving.SetMoveAnimation(true); Ready(moving);
                var heavy = new VideoClip { name = "heavy action", width = 1280, height = 720 };
                var caster = NewUnit(start: false);
                caster.PlayActionVideo(heavy, 1, 1, Vector2.zero);
                Check(caster._videoPhase == VideoPhase.WaitingBudget && idle._videoPhase == VideoPhase.Playing
                    && moving._videoPhase == VideoPhase.Playing, "do not evict idle for a request still blocked by a protected move");
                moving.SetMoveAnimation(false); Ready(moving);
                Step(0.6f); Ready(caster);
                Check(ResidentVideoBudget.Count == 1 && ResidentVideoBudget.ReservedPixelsPerSecond > ResidentVideoBudget.MobilePixelsPerSecond,
                    "oversized playback is admitted only when it can own the budget exclusively");
            });

            Case("queued skill reacts to released budget on the next frame", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 1;
                var first = NewUnit(); Ready(first);
                first.PlayActionVideo(Clip("protected action"), 1, 1, Vector2.zero); Ready(first);
                var waiting = NewUnit(start: false);
                waiting.PlayActionVideo(Clip("queued action"), 1, 1, Vector2.zero);
                Check(waiting._videoPhase == VideoPhase.WaitingBudget && waiting._nextVideoAttempt >= 0.5f,
                    "a protected action is never evicted");
                first.IsFogHidden = true; first.UpdateVideoPlayback(); Step(0.016f);
                Check(waiting._activeVideoPlayer != null && waiting._videoPhase == VideoPhase.Preparing,
                    "release of the session wakes the waiting action without waiting a fixed half second");
                Ready(waiting);
            });

            Case("aiming replaces idle standby without synchronous prepare and promotes in flight", () =>
            {
                Application.isMobilePlatform = true;
                var unit = NewUnit(); Ready(unit);
                var movement = Clip("cached move"); var action = Clip("predicted shot");
                var old = Warm(unit, movement);
                Check(unit.BeginAimedVideoWarmup(action) && unit._warmingPlayer == null && old.NativeOpen,
                    "the UI should store intent without opening or evicting a codec");
                Step(0.03f);
                var predicted = unit._warmingPlayer;
                Check(predicted != null && predicted.clip == action && predicted.targetTexture == null && !old.NativeOpen,
                    "replace only the unit's unused standby, and never give the warm decoder a write target");
                unit.EndAimedVideoWarmup(true);
                Step(0.2f);
                unit.PlayActionVideo(action, 1, 1, Vector2.zero);
                Check(unit._activeVideoPlayer == predicted && predicted.PrepareCount == 1 && unit._aimVideoClip == null,
                    "use the still-preparing prediction even after confirmed aim exits, without duplicate Prepare");
                Ready(unit);
                Check(unit._videoVisible && unit._residentPlayers.Count == 1, "promoted playback retains exclusive output ownership");
            });

            Case("unaffordable aim leaves the existing standby alone", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobilePixelsPerSecond = 12_000_000;
                var unit = NewUnit(); Ready(unit);
                var old = Warm(unit, Clip("useful move"));
                var heavy = new VideoClip { name = "heavy aim", width = 640, height = 480 };
                Check(unit.BeginAimedVideoWarmup(heavy), "the valid aim can be considered for prewarm");
                Step(0.5f);
                Check(unit._aimStandby == null && old.NativeOpen && unit._residentPlayers.Count == 1,
                    "speculation that breaches the reserve must not evict or allocate before admission");
                unit.EndAimedVideoWarmup(false);
                Check(old.NativeOpen, "cancelling an unaffordable prediction does not remove regular prewarm");
            });

            Case("speculative prepare is serialized across units and times out while frozen", () =>
            {
                Application.isMobilePlatform = true;
                var a = NewUnit(); Ready(a); var b = NewUnit(); Ready(b);
                a.PrewarmActionClips(new List<VideoClip> { Clip("hung warmup") });
                b.PrewarmActionClips(new List<VideoClip> { Clip("waiting warmup") });
                Step(0.6f);
                var delayed = a._warmingPlayer;
                Check(delayed != null && b._warmingPlayer == null, "only one speculative Prepare can be pending on mobile");
                a.IsFrozen = true; a.UpdateVideoPlayback();
                Step(8.1f);
                Check(a._warmingPlayer == null && !delayed.NativeOpen && b._warmingPlayer != null,
                    "a stalled speculative open cannot hold the system-wide warmup gate through freeze");
            });

            Case("clear aim can replace another unit's purely speculative prepare", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 4;
                var background = NewUnit(); Ready(background); var caster = NewUnit(); Ready(caster);
                background.PrewarmActionClips(new List<VideoClip> { Clip("generic guess") }); Step(0.6f);
                var pending = background._warmingPlayer;
                var skill = Clip("clear aim"); caster.BeginAimedVideoWarmup(skill);
                Step(0.01f);
                Check(caster._aimStandby == null && pending.NativeOpen, "short pointer activity does not open hardware immediately");
                Step(0.03f);
                Check(caster._aimStandby != null && !pending.NativeOpen && background._videoPhase == VideoPhase.Playing,
                    "reclaim only the lower priority speculative decoder, with the active idle left intact");
                Check(ResidentVideoBudget.Count == 3, "aimed prepare still reserves a foreground slot");
            });

            Case("cancelled, expired and background aim releases speculative hardware", () =>
            {
                Application.isMobilePlatform = true;
                var a = NewUnit(); Ready(a); var b = NewUnit(); Ready(b);
                var shot = Clip("shot");
                a.BeginAimedVideoWarmup(shot); Step(0.03f);
                var first = a._aimStandby;
                first.CompletePrepare();
                b.BeginAimedVideoWarmup(shot); Step(0.03f);
                Check(b._aimStandby == null, "at most one prediction, even after prepare completes");
                a.EndAimedVideoWarmup(false); Step(0.15f);
                Check(!first.NativeOpen && b._aimStandby != null, "aim cancellation frees the guessed hardware for the next user action");
                var second = b._aimStandby;
                b.EndAimedVideoWarmup(true); Step(1.1f);
                Check(!second.NativeOpen && b._aimVideoClip == null, "a confirmed aim not consumed by the view expires after a short grace");
                a.BeginAimedVideoWarmup(shot); Step(0.03f);
                Check(a._aimStandby != null, "a new aim can reuse its budget after expiry");
                a.OnApplicationPause(true); a.OnApplicationPause(false); Ready(a);
                Check(a._aimStandby == null && a._aimVideoClip == null, "backgrounding clears prediction rather than resurrecting it");
            });

            Case("skill startup diagnostics separate control wait, seek, and real frame", () =>
            {
                Application.isMobilePlatform = true;
                var caster = NewUnit(); Ready(caster);
                var metrics = new VideoStartupMetrics(); caster.SetVideoStartupMetrics(metrics);
                var shot = Clip("first shot", 3);
                caster.PlayActionVideo(shot, 1, 1, Vector2.zero);
                Step(0.2f); caster._activeVideoPlayer.CompletePrepare();
                Step(0.12f); caster._activeVideoPlayer.CompleteSeek();
                Step(0.08f); caster._activeVideoPlayer.EmitFrame(); MonoBehaviour.EndFrame();
                Check(metrics.Summary().Contains("Cold: n=1") && metrics.Summary().Contains("=0/200/120/80/0"),
                    "elapsed capture attributes simulated prepare, seek, and frame time without changing the cast clock");
                caster._activeVideoPlayer.EmitEnd(); Ready(caster);
                var aimed = Clip("aimed shot"); caster.BeginAimedVideoWarmup(aimed); Step(0.03f); caster._aimStandby.CompletePrepare();
                caster.PlayActionVideo(aimed, 1, 1, Vector2.zero); Ready(caster);
                Check(metrics.Summary().Contains("AimReady: n=1"), "prewarmed and cold samples are not mixed");
                caster.PlayActionVideo(Clip("missed decode", 0.1), 1, 1, Vector2.zero);
                caster._activeVideoPlayer.CompletePrepare(); Step(0.15f);
                Check(metrics.Summary().Contains("expired=1(admission=0,prepare=0,seek=0,decode=1"), "expired requests cannot bias the success percentiles");
            });

            Case("frozen locomotion changes wait until thaw", () =>
            {
                var unit = NewUnit(); Ready(unit); var move = Clip("move");
                unit.SetMoveVideo(move, 1, 1, Vector2.zero); unit.SetMoveAnimation(true); Ready(unit);
                unit.IsFrozen = true; unit.UpdateVideoPlayback();
                int version = unit._videoRequestVersion;
                unit.SetMoveAnimation(false);
                unit.SetMoveVideo(Clip("replacement"), 2, 1, Vector2.zero);
                unit.PlayActionVideo(Clip("late-frozen-action"), 1, 1, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.Frozen && unit._videoRequestVersion == version,
                    "late locomotion/skill commands cannot replace an already frozen pose");
                unit.IsFrozen = false; unit.UpdateVideoPlayback();
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "thaw resolves the latest stopped movement intent"); Ready(unit);
            });

            Case("prepare, seek and frame deadlines are separate", () =>
            {
                var unit = NewUnit(); Step(8.1f);
                Check(unit._videoPhase == VideoPhase.Recovering, "prepare timeout releases its session"); Step(1.1f); Ready(unit);
                unit.PlayActionVideo(Clip("slow-seek", 30), 1, 1, Vector2.zero); Step(0.2f);
                unit._videoPlayer.CompletePrepare();
                Check(unit._videoPhase == VideoPhase.Seeking, "delayed action seeks to its presentation age");
                var callbacks = unit._videoPlayer.CaptureCallbacks(); callbacks.Frame?.Invoke(unit._videoPlayer, 100);
                Check(unit._videoPhase == VideoPhase.Seeking && unit._showingVideoSnapshot, "frames before seek acknowledgement cannot replace the old surface");
                Step(4.1f);
                Check(unit._videoPhase == VideoPhase.Recovering, "seek timeout is bounded");
                unit.PlayActionVideo(Clip("no-frame", 30), 1, 1, Vector2.zero); unit._videoPlayer.CompletePrepare();
                Step(8.1f);
                Check(unit._videoPhase == VideoPhase.Recovering, "first frame timeout is bounded");
            });

            Case("freeze before publication and cold corpse", () =>
            {
                var unit = NewUnit(); Ready(unit);
                var action = Clip("cast when frozen");
                unit.PlayActionVideo(action, 1, 1, Vector2.zero);
                unit._activeVideoPlayer.CompletePrepare();
                unit._activeVideoPlayer.EmitFrame(); // Frame commit is queued but has not run yet.
                unit.IsFrozen = true; unit.UpdateVideoPlayback();
                Step(12);
                Check(unit._videoPhase == VideoPhase.Frozen && unit._showingVideoSnapshot && unit._surfaceClip == null,
                    "a queued first frame cannot replace the pose after freezing");
                unit.IsFrozen = false; unit.UpdateVideoPlayback(); Ready(unit);
                Check(unit._surfaceClip == action, "a pending frozen action can continue on thaw without aging");
                var corpse = NewUnit(start: false); corpse.SetCorpseVisual(true);
                Check(corpse._videoPhase == VideoPhase.DeathIdle && corpse._spriteVisible && corpse._videoPlayer.PrepareCount == 0,
                    "an already dead view does not start decoding just to obtain a corpse image");
            });

            Case("unseekable replay and EOF before first display", () =>
            {
                var unit = NewUnit(); Ready(unit); var clip = Clip("unseekable");
                unit._videoPlayer.canSetTime = false;
                unit.PlayActionVideo(clip, 1, 1, Vector2.zero); Ready(unit);
                unit._videoPlayer.SetProgress(2);
                unit.PlayActionVideo(clip, 1, 1, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.Preparing, "unseekable repeat resets the native decoder instead of continuing the old tail"); Ready(unit);
                Check(unit._activeVideoPlayer.time == 0, "unseekable replay starts at zero");
                unit.PlayActionVideo(Clip("early-eof"), 1, 1, Vector2.zero); unit._videoPlayer.CompletePrepare();
                unit._videoPlayer.EmitFrame(); unit._videoPlayer.EmitEnd(); MonoBehaviour.EndFrame();
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "EOF arriving before the frame commit cannot leave a stuck action"); Ready(unit);
            });

            Case("native exceptions and graphics allocation pressure", () =>
            {
                RenderTexture.ThrowConstruct = true; var unit = NewUnit();
                Check(unit._videoPhase == VideoPhase.Recovering && ResidentVideoBudget.Count == 0, "texture constructor failure releases the decoder reservation");
                RenderTexture.ThrowConstruct = false; RenderTexture.FailCreate = true; Step(1.1f);
                Check(unit._videoPhase == VideoPhase.Recovering && ResidentVideoBudget.Count == 0, "native allocation failure releases the decoder reservation");
                RenderTexture.FailCreate = false; Step(2.1f); Ready(unit);
                Graphics.FailBlit = true;
                var previous = unit._activeVideoRt;
                RenderTexture.active = previous;
                unit.PlayActionVideo(Clip("copy-failure"), 1, 1, Vector2.zero);
                Check(unit._spriteVisible && !unit._videoVisible, "snapshot copy failure chooses a static fallback rather than exposing bad pixels");
                Check(RenderTexture.active == previous, "a failed blit restores the graphics target");
                Graphics.FailBlit = false; Ready(unit);
                unit._videoPlayer.ThrowPrepare = true;
                unit.PlayActionVideo(Clip("native-prepare-error", 30), 1, 1, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.Recovering, "native prepare exceptions enter the same recoverable error path");
                unit._videoPlayer.ThrowPrepare = false; Step(1.1f);
                unit._videoPlayer.ThrowSeek = true; unit._videoPlayer.CompletePrepare();
                Check(unit._videoPhase == VideoPhase.Recovering, "native seek exceptions cannot escape the state machine");
                unit._videoPlayer.ThrowSeek = false; Step(2.1f); Ready(unit);
            });

            Case("mobile snapshots are scaled and hidden snapshots are freed", () =>
            {
                Application.isMobilePlatform = true;
                var large = new VideoClip { name = "large-idle", width = 2048, height = 1024 };
                var unit = NewUnit(large); Ready(unit);
                unit.PlayActionVideo(Clip("small-action"), 1, 1, Vector2.zero);
                Check(unit._videoSnapshot.width == 512 && unit._videoSnapshot.height == 256,
                    "fallback snapshots do not duplicate a full-resolution mobile frame");
                unit.IsFogHidden = true; unit.UpdateVideoPlayback();
                Check(unit._videoSnapshot == null && ResidentVideoBudget.Count == 0, "hidden actors retain intent, not unused GPU snapshots or decoders");
            });

            Case("retryable decoder errors and expired actions", () =>
            {
                var unit = NewUnit(); unit._videoPlayer.EmitError();
                Check(unit._videoPhase == VideoPhase.Recovering && unit._spriteVisible, "idle failure is recoverable, not permanently disabled");
                int calls = unit._videoPlayer.PrepareCount; Step(0.5f);
                Check(unit._videoPlayer.PrepareCount == calls, "retry is rate limited");
                Step(0.6f); Ready(unit);
                var skill = Clip("skill"); var resident = Warm(unit, skill);
                unit.PlayActionVideo(skill, 1, 1, Vector2.zero); resident.EmitError();
                Check(unit._activeVideoPlayer == unit._videoPlayer && unit._wantedVideo.Clip == skill, "failed standby retries the same action on primary");
                Ready(unit);
                unit._activeVideoPlayer.EmitError();
                Check(unit._videoPhase == VideoPhase.Recovering && unit._videoVisible, "primary error holds a confirmed frame and backs off");
                Step(6);
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "old action cannot restart after its presentation window expired");
                Ready(unit);
                var shortClip = Clip("short", 0.2);
                unit.PlayActionVideo(shortClip, 1, 1, Vector2.zero);
                var stale = unit._videoPlayer.CaptureCallbacks(); Step(0.3f);
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "slow cold prepare cannot resurrect an expired short action");
                stale.Error?.Invoke(unit._videoPlayer, "stale"); Ready(unit);
            });

            Case("lifecycle suspension and clock", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit.PlayActionVideo(Clip("long", 30), 1, 1, Vector2.zero); Ready(unit); Step(1);
                unit._activeVideoPlayer.SetProgress(1);
                unit.OnApplicationPause(true); unit.OnApplicationFocus(false);
                Check(ResidentVideoBudget.Count == 0 && unit._videoPhase == VideoPhase.Suspended, "background releases all native sessions");
                Step(100);
                unit.OnApplicationPause(false);
                Check(ResidentVideoBudget.Count == 0, "pause and focus gates must both clear");
                unit.OnApplicationFocus(true); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Action && unit._activeVideoPlayer.time < 2, "resume preserves playback clock instead of expiring or restarting");
                unit.OnDisable(); Step(50); unit.OnEnable(); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Action, "disable/enable does not consume the action timeline");
            });

            Case("hidden views, output loss, corpse and scene cleanup", () =>
            {
                var unit = NewUnit(); Ready(unit);
                var move = Clip("move"); unit.SetMoveVideo(move, 1, 1, Vector2.zero); unit.SetMoveAnimation(true); Ready(unit);
                unit.IsFogHidden = true; unit.UpdateVideoPlayback();
                Check(ResidentVideoBudget.Count == 0, "invisible view releases hardware sessions");
                unit.IsFogHidden = false; unit.UpdateVideoPlayback(); Ready(unit);
                unit._activeVideoRt.Lose(); unit.UpdateVideoPlayback();
                Check(unit._spriteVisible && unit._videoPhase == VideoPhase.Preparing, "lost output is hidden and re-prepared"); Ready(unit);
                unit.SetCorpseVisual(true);
                Check(unit._videoPhase == VideoPhase.DeathIdle && unit._videoVisible && ResidentVideoBudget.Count == 0,
                    "corpse holds an idle pose without occupying a hardware decoder");
                unit.PlayActionVideo(Clip("late-command"), 1, 1, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.DeathIdle, "late skills cannot revive corpse playback");
                var other = NewUnit(); Ready(other);
                ActionRtPool.ClearAll();
                Check(other.VideoDisposed && ResidentVideoBudget.Count == 0 && ActionRtPool.ActiveLeaseCount == 0,
                    "pool clear synchronously detaches all living borrowers");
            });

            Case("death during a packed skill switches to a confirmed idle frame", () =>
            {
                var unit = NewUnit(); Ready(unit);
                int idleFrame = unit._activeVideoRt.Content;
                unit.SetFacing(true);
                var skill = Clip("packed skill");
                unit.PlayActionVideo(skill, 1, 1.4f, new Vector2(0.1f, 0.2f), packedAlpha: true); Ready(unit);
                var player = unit._activeVideoPlayer;
                var callbacks = player.CaptureCallbacks();
                int skillFrame = unit._activeVideoRt.Content;
                unit.SetCorpseVisual(true);
                Check(skillFrame != idleFrame && unit._showingVideoSnapshot && unit._videoSnapshot.Content == idleFrame,
                    "mid-skill death uses the idle cache instead of preserving the attack pose");
                Check(unit._surfaceScaleComp == 1 && unit._avatarVideoFlip.localScale.x == -1
                    && unit._videoMaterial.Floats["_PackedAlpha"] == 0 && unit._avatarVideoFlip.localPosition.sqrMagnitude == 0,
                    "idle geometry and alpha mode replace skill calibration while preserving facing");
                Check(ResidentVideoBudget.Count == 0 && ActionRtPool.ActiveLeaseCount == 0,
                    "the dead actor immediately releases active and standby playback resources");
                callbacks.End?.Invoke(player);
                callbacks.Frame?.Invoke(player, 1);
                unit.SetMoveAnimation(true); Step(0.1f);
                Check(unit._videoSnapshot.Content == idleFrame && unit._videoPhase == VideoPhase.DeathIdle,
                    "queued skill events and later movement cannot change the dead pose");
                unit._videoSnapshot.Lose(); Step(0.1f);
                Check(unit._spriteVisible && ResidentVideoBudget.Count == 0, "a lost idle snapshot falls back to the standee without a decoder");
                unit.SetCorpseVisual(false); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Idle && unit._surfaceClip == null,
                    "revival resumes idle, never the pre-death skill or a late movement signal");
            });

            Case("death while suspended discards a pending attack and resumes idle after revival", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit.PlayActionVideo(Clip("paused action"), 1, 1, Vector2.zero); Ready(unit);
                unit.OnApplicationPause(true);
                Check(unit._showingVideoSnapshot && unit._surfaceClip != null, "pause had retained the action pose");
                unit.SetCorpseVisual(true);
                Check(unit._videoPhase == VideoPhase.DeathIdle && unit._spriteVisible && unit._videoSnapshot == null,
                    "death drops the suspended attack snapshot immediately without new GPU work in background");
                unit.SetCorpseVisual(false);
                Check(ResidentVideoBudget.Count == 0, "reviving in background does not reopen the decoder");
                unit.OnApplicationPause(false); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Idle && unit._surfaceClip == null, "foreground never replays the pre-death clip");
            });

            Case("death fade without a cached idle frame uses the static pose", () =>
            {
                var unit = NewUnit(); Ready(unit);
                IdleClipPrewarmPool.Clear();
                unit.PlayActionVideo(Clip("fading action"), 1, 1, Vector2.zero); Ready(unit);
                unit.BeginDeathDissolve();
                Check(!unit.IsCorpse && unit._spriteVisible && unit._videoSnapshot == null
                    && unit._videoPhase == VideoPhase.DeathIdle && ResidentVideoBudget.Count == 0,
                    "fade preserves non-corpse semantics while falling back to the idle standee");
                unit.PlayActionVideo(Clip("late skill"), 1, 1, Vector2.zero); Step(0.2f);
                Check(unit._videoPhase == VideoPhase.DeathIdle && unit._spriteVisible, "a fading actor cannot start another clip");
            });

            Case("scene teardown is safe during overlap", () =>
            {
                var previous = NewUnit(); var next = NewUnit(); Ready(previous); Ready(next);
                previous.DisposeVideoPlayback();
                ActionRtPool.ClearAvailable(); IdleClipPrewarmPool.Clear();
                Check(next._videoVisible && next._activeVideoPlayer.NativeOpen && next._activeVideoRt.IsCreated(),
                    "clearing free caches does not dispose the next scene's active lease");
                Check(ActionRtPool.ActiveLeaseCount == 1 && ResidentVideoBudget.Count == 1, "only the new scene holds a decoder or output");
            });

            Case("hiding while already suspended releases fallback", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit.OnApplicationPause(true);
                Check(unit._videoSnapshot != null && unit._showingVideoSnapshot, "pause keeps a fallback pose");
                unit.IsDimensionHidden = true; unit.UpdateVideoPlayback();
                Check(unit._videoSnapshot == null && unit._videoPhase == VideoPhase.Suspended, "hiding also releases a previously suspended fallback");
                unit.OnApplicationPause(false);
                Check(unit._activeVideoPlayer == null, "focus alone cannot resume a hidden view");
                unit.IsDimensionHidden = false; unit.UpdateVideoPlayback(); Ready(unit);
            });

            Case("lost snapshot while the next video is preparing", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit.PlayActionVideo(Clip("new"), 1, 1, Vector2.zero);
                unit._videoSnapshot.Lose(); unit.UpdateVideoPlayback();
                Check(unit._videoPhase == VideoPhase.Preparing && unit._spriteVisible, "a stale snapshot is hidden even before the new player is ready");
                unit._activeVideoRt.Lose(); unit.UpdateVideoPlayback(); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Action, "loss of the pending output preserves the requested clip");
            });

            Case("buffering is not EOF and stalled playback recovers", () =>
            {
                var unit = NewUnit(); Ready(unit);
                var move = Clip("move"); unit.SetMoveVideo(move, 1, 1, Vector2.zero); unit.SetMoveAnimation(true); Ready(unit);
                unit._activeVideoPlayer.Pause(); Step(1.1f);
                Check(unit._videoPhase == VideoPhase.Playing && unit._wantedVideo.Kind == VideoKind.Moving, "temporary isPlaying=false cannot return to idle");
                Step(8.1f);
                Check(unit._videoPhase == VideoPhase.Recovering, "no-frame stall is detected");
                Step(1.1f); Ready(unit);
                Check(unit._wantedVideo.Kind == VideoKind.Moving, "recovery retains the movement intent");
            });

            Case("loop aliasing does not look like a stall", () =>
            {
                var unit = NewUnit(Clip("one second loop", 1)); Ready(unit);
                var player = unit._activeVideoPlayer;
                for (int i = 0; i < 20; ++i)
                {
                    long sameFrame = player.frame;
                    Step(1.1f);
                    Check(unit._videoPhase == VideoPhase.Playing && player.sendFrameReadyEvents, "same sampled index requests a heartbeat without reopening the decoder");
                    player.EmitFrame(sameFrame);
                    Check(!player.sendFrameReadyEvents, "only a single heartbeat is needed");
                }
                Check(player.PrepareCount == 1, "valid loop is never restarted by the watchdog");
                var still = NewUnit(new VideoClip { name = "still loop", frameCount = 1 }); Ready(still);
                Step(1.1f); Step(10f);
                Check(still._videoPhase == VideoPhase.Playing && !still._activeVideoPlayer.sendFrameReadyEvents,
                    "a single frame clip can legitimately keep its first frame without more events");
            });

            Case("native playback speed capability", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit._videoPlayer.canSetPlaybackSpeed = false;
                var move = Clip("move"); unit.SetMoveVideo(move, 2, 1, Vector2.zero); unit.SetMoveAnimation(true); Ready(unit);
                unit.SetMoveVideo(move, 3, 1.2f, Vector2.zero);
                Check(unit._videoPhase == VideoPhase.Playing && unit._activeVideoPlayer.playbackSpeed == 1
                    && unit._surfaceScaleComp == 1.2f, "unsupported speed is not written; geometry can still be updated");
            });

            Case("paperdoll attack and movement pose lifecycle", () =>
            {
                var unit = new GameObject("static unit").AddComponent<UnitView>(); Units.Add(unit);
                var idle = new Sprite(); var attack = new Sprite();
                unit._avatarSprite = idle; unit._avatarRenderer = new Renderer(); unit._avatarSpriteFlip = new Transform();
                unit.EnablePaperdollAction(attack); unit.SetMoveAnimation(true); unit.PlayPaperdollAttack(1);
                Step(0.35f);
                Check(unit._avatarSprite == attack && unit._paperdollLungeX > 0 && unit._paperdollBobPhase > 0, "walking and lunge combine in one pose");
                var pose = unit._avatarSpriteFlip.localPosition;
                unit.IsFrozen = true; unit.SetMoveAnimation(false); Step(2);
                Check((pose - unit._avatarSpriteFlip.localPosition).sqrMagnitude == 0 && unit._paperdollAttackElapsed == 0.35f,
                      "freeze suspends both the lunge and the movement blend");
                unit.IsFrozen = false; Step(1);
                Check(unit._avatarSprite == idle && unit._paperdollLungeX == 0 && unit._paperdollLungeTilt == 0, "attack ends back at its idle pose");
                unit.PlayPaperdollAttack(float.NaN); Step(0.16f);
                Check(unit._avatarSprite == attack && unit._paperdollLungeX != 0, "invalid duration uses the fallback timing");
                unit.OnDisable(); unit.OnEnable();
                Check(unit._avatarSprite == idle && unit._paperdollAttackDuration == 0 && unit._paperdollLungeX == 0,
                      "disable clears pose without replaying a discarded attack");
                unit.SetMoveAnimation(true); unit.PlayPaperdollAttack(1); Step(0.35f);
                unit.SetCorpseVisual(true);
                Check(unit._avatarSprite == idle && unit._paperdollAttackDuration == 0 && unit._paperdollBobWeight == 0
                    && unit._avatarSpriteFlip.localPosition.sqrMagnitude == 0 && unit._paperdollLungeTilt == 0,
                    "dead paperdoll discards the attack sprite, lunge, tilt and the walking bounce");
                unit.SetCorpseVisual(false);
                unit.PlayPaperdollAttack(1); Step(0.35f);
                unit.BeginDeathDissolve(); unit.PlayPaperdollAttack(1); Step(0.35f);
                Check(!unit.IsCorpse && unit._avatarSprite == idle && unit._paperdollAttackDuration == 0
                    && unit._avatarSpriteFlip.localPosition.sqrMagnitude == 0, "a dissolving paperdoll also holds idle and rejects late attacks");
            });

            Case("invalid calibration and isolated warm failure", () =>
            {
                var unit = NewUnit(); Ready(unit);
                unit.PlayActionVideo(new VideoClip { width = 0 }, 1, 1, Vector2.zero);
                Check(unit._wantedVideo.Kind == VideoKind.Idle, "invalid assets do not destroy healthy output");
                var clip = Clip("bad-calibration");
                unit.PlayActionVideo(clip, float.NaN, float.PositiveInfinity, new Vector2(float.NaN, float.NegativeInfinity)); Ready(unit);
                Check(unit._activeVideoPlayer.playbackSpeed == 1 && unit._surfaceScaleComp == 1 && unit._surfaceOffset.x == 0,
                    "invalid calibration never reaches native APIs or transforms");
                unit._activeVideoPlayer.EmitEnd(); Ready(unit);
                var warm = Warm(unit, Clip("warm-error")); warm.EmitError();
                Check(unit._videoPhase == VideoPhase.Playing && unit._videoVisible, "unused warm failure cannot kill a healthy output");
            });

            Case("adversarial mobile switching", () =>
            {
                Application.isMobilePlatform = true; ResidentVideoBudget.MobileLimit = 4;
                var crowd = new[] { NewUnit(), NewUnit(), NewUnit() };
                foreach (var unit in crowd) { Ready(unit); unit.SetMoveVideo(Clip("move"), 1, 1, Vector2.zero); }
                var clips = new[] { Clip("one"), Clip("two"), Clip("three", 2),
                    new VideoClip { name = "oversize", width = 2592, height = 1080, frameRate = 60 } };
                var random = new System.Random(407);
                for (int i = 0; i < 10000; ++i)
                {
                    var unit = crowd[random.Next(crowd.Length)]; var clip = clips[random.Next(clips.Length)];
                    switch (random.Next(18))
                    {
                        case 0: unit.SetMoveAnimation(true); break;
                        case 1: unit.SetMoveAnimation(false); break;
                        case 2: unit.PlayActionVideo(clip, 1, 1.2f, new Vector2(0.1f, 0.2f), packedAlpha: i % 2 == 0); break;
                        case 3: unit._activeVideoPlayer?.CompletePrepare(); break;
                        case 4: unit._activeVideoPlayer?.CompleteSeek(); break;
                        case 5: if (unit._activeVideoPlayer?.isPlaying == true) unit._activeVideoPlayer.EmitFrame(); break;
                        case 6: unit._activeVideoPlayer?.EmitEnd(); break;
                        case 7: unit.IsFrozen = !unit.IsFrozen; break;
                        case 8: unit.OnApplicationPause(!unit._applicationPaused); break;
                        case 9: unit.IsFogHidden = !unit.IsFogHidden; break;
                        case 10: unit.SetFacing(i % 2 == 0); break;
                        case 11: unit._activeVideoPlayer?.EmitError(); break;
                        case 12: unit._warmingPlayer?.CompletePrepare(); break;
                        case 13: unit.PrewarmActionClips(new List<VideoClip> { clip }); break;
                        case 14: unit._activeVideoRt?.Lose(); break;
                        case 15: unit.BeginAimedVideoWarmup(clip); break;
                        case 16: unit.EndAimedVideoWarmup(i % 2 == 0); break;
                        case 17: unit.SetMoveVideo(clip, 1, 1, Vector2.zero); break;
                    }
                    // The render-loss notification is observed before the next frame is rendered.
                    Step(0.005f);
                }
            });
            Console.WriteLine($"PASS: {_cases} scenarios, {_checks} assertions, 10000 adversarial transitions; no leaked sessions or textures");
        }
    }
}
