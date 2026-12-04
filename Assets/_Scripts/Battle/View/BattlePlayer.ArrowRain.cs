using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        [Header("Arrow Rain (Tick VFX)")]
        [SerializeField, Range(1f, 4f)] private float _rainArrowsPerCell = ArrowRainVfxPlan.DefaultDensity;
        [SerializeField, Min(0.05f)] private float _rainLeadSeconds = ArrowRainVfxPlan.DefaultLeadSeconds;
        [SerializeField, Range(0f, 0.08f)] private float _rainTailSeconds = ArrowRainVfxPlan.DefaultTailSeconds;

        private const int MaxRainVisuals = 256;
        private const float RainSurfaceLift = 0.018f;

        private sealed class RainCast
        {
            internal readonly BattleCommand Warning;
            internal readonly ArrowRainVfxPlan.Cadence Cadence;
            internal readonly RainWave[] Waves;
            internal int NextFlight, NextImpact;

            internal RainCast(BattleCommand warning, ArrowRainVfxPlan.Cadence cadence)
            {
                Warning = warning;
                Cadence = cadence;
                Waves = new RainWave[cadence.ImpactTicks.Length];
            }
        }

        private sealed class RainWave
        {
            internal int WarningId, ImpactTick;
            internal bool Confirmed;
            internal TeamType Team;
            internal string Actor;
            internal Color Tint;
            internal RainArrow[] Arrows;
        }

        private struct RainArrow
        {
            internal ArrowRainVfxPlan.Sample Sample;
            internal Vector3 Land, Travel;
            internal float LaunchTick, TailTicks, HitTick, Life;
            internal bool Landed, Wet, Ice, Done;
            internal SpriteRenderer Sprite;
            internal Color Color;
        }

        private readonly List<RainWave> _rainWaves = new List<RainWave>();
        private ArrowRainAccentBatch _rainAccents;
        private float _rainFallbackTick;
        private int _rainVisualCount;

        private void RegisterRainCues(BattleCommand cast, int tick,
            ref Dictionary<string, Queue<ArrowRainVfxPlan.Cadence>> cues)
        {
            if (cast.tickJudgment == 0 || string.IsNullOrEmpty(cast.actorUnitId)) return;
            var skill = LoadSkillData(cast.value);
            if (skill?.timeline == null) return;
            int count = skill.GetInt(SkillParamKey.DamageCount, 1);
            if (count <= 0) return;
            var judgments = SkillTimelineQuery.JudgmentClips(skill.timeline, SkillJudgmentKind.LineBurst);
            if (judgments.Count == 0) return;

            var clips = skill.timeline.clips;
            bool hasRain = clips.Exists(c => c.trackType == SkillTrackType.Vfx && c.cueName == ArrowRainVfxPlan.Cue);
            var release = clips.Find(c => c.trackType == SkillTrackType.Sfx && c.cueName == ArrowRainVfxPlan.ReleaseCue);
            cues ??= new Dictionary<string, Queue<ArrowRainVfxPlan.Cadence>>();
            if (!cues.TryGetValue(cast.actorUnitId, out var queue))
                cues.Add(cast.actorUnitId, queue = new Queue<ArrowRainVfxPlan.Cadence>());
            // 预警按施放、判定 clip 的顺序追加；非箭雨的整线技能也要保留占位。
            foreach (var judgment in judgments)
                queue.Enqueue(hasRain ? new ArrowRainVfxPlan.Cadence(judgment, count, tick, cast.castRate,
                    release?.startTime ?? 0f, _rainLeadSeconds, _rainTailSeconds) : null);
        }

        private static ArrowRainVfxPlan.Cadence TakeRainCue(BattleCommand warning,
            Dictionary<string, Queue<ArrowRainVfxPlan.Cadence>> cues)
            => cues != null && !string.IsNullOrEmpty(warning.actorUnitId)
                && cues.TryGetValue(warning.actorUnitId, out var queue) && queue.Count > 0 ? queue.Dequeue() : null;

        private RainWave PrepareRainWave(RainCast rain, int index)
        {
            var warning = rain.Warning;
            var cadence = rain.Cadence;
            var origin = new Vector2Int(warning.originX * 10, warning.originZ * 10);
            var end = new Vector2Int(warning.hitX, warning.hitY);
            var samples = ArrowRainVfxPlan.Scatter(_board.Map, origin, end, warning.value, warning.tickEffectId,
                index, _rainArrowsPerCell);
            var axis = new Vector3(end.x - origin.x, 0f, end.y - origin.y).normalized;
            var side = new Vector3(-axis.z, 0f, axis.x);
            var camera = ViewCamera;
            var wave = new RainWave { WarningId = warning.tickEffectId, ImpactTick = cadence.ImpactTicks[index],
                Actor = warning.actorUnitId, Team = (TeamType)warning.visibilityScope, Tint = ResolveArrowTint(warning.reactionKind),
                Arrows = new RainArrow[samples.Count] };
            float lead = cadence.LeadOf(index), tail = cadence.TailOf(index);
            for (int i = 0; i < samples.Count; i++)
            {
                var sample = samples[i];
                float height = 箭雨起始高度 * sample.Height;
                float angle = Mathf.Clamp(箭雨落下倾斜角 + sample.Lean, -65f, 65f);
                var run = axis * (height * Mathf.Tan(angle * Mathf.Deg2Rad)) + side * sample.Sway;
                if (camera != null)
                {
                    // 射向沿镜头纵深时，仍保持明显的屏幕下落分量。
                    var up = camera.transform.up;
                    float lift = Vector3.Dot(up, run), limit = up.y * height * 0.42f;
                    if (limit > 0f && lift > limit) run *= limit / lift;
                }
                wave.Arrows[i] = new RainArrow { Sample = sample,
                    Land = _board.ContinuousCellToWorld(sample.Position.x, sample.Position.y),
                    Travel = new Vector3(run.x, height, run.z), LaunchTick = wave.ImpactTick - lead * sample.Lead,
                    TailTicks = tail * sample.Tail };
            }
            _rainWaves.Add(wave);
            return rain.Waves[index] = wave;
        }

        private bool ConfirmRainImpact(RainCast rain, int tick)
        {
            if (rain == null || rain.NextImpact >= rain.Waves.Length) return true;
            int index = rain.NextImpact++;
            var wave = rain.Waves[index] ?? PrepareRainWave(rain, index);
            wave.ImpactTick = tick;
            wave.Confirmed = true;
            _rainFallbackTick = Mathf.Max(_rainFallbackTick, tick);
            return rain.NextImpact == rain.Waves.Length;
        }

        private void UpdateArrowRain()
        {
            if (_board?.Map == null || _viewRoot == null || (_rainWaves.Count == 0 && _lineWarnings.Count == 0)) return;
            // 预报只给空中轨迹；只有确认为真时，动画才能跨过地表。
            float tick = _tickSkillFlow != null ? _tickSkillFlow.PresentationTick + 1f : _rainFallbackTick;
            UpdateLineWarnings(tick);
            _rainFallbackTick += Time.deltaTime * _playbackSpeed / BattleMetrics.TickSeconds;
            var camera = ViewCamera;
            foreach (var warning in _lineWarnings.Values)
            {
                var rain = warning.Rain;
                if (rain == null) continue;
                while (rain.NextFlight < rain.Waves.Length)
                {
                    int wave = rain.NextFlight;
                    if (rain.Waves[wave] == null)
                    {
                        if (tick < rain.Cadence.ImpactTicks[wave] - rain.Cadence.LeadOf(wave)) break;
                        PrepareRainWave(rain, wave);
                    }
                    rain.NextFlight++;
                }
            }

            _rainAccents?.Begin();
            for (int w = _rainWaves.Count - 1; w >= 0; w--)
            {
                var wave = _rainWaves[w];
                bool allied = IsAlliedTickEffect(wave.Team);
                bool playing = false;
                for (int i = 0; i < wave.Arrows.Length; i++)
                    playing |= AnimateRainArrow(wave, ref wave.Arrows[i], tick, allied, camera);
                if (!playing) _rainWaves.RemoveAt(w);
            }
            _rainAccents?.Flush();
        }

        private bool AnimateRainArrow(RainWave wave, ref RainArrow arrow, float tick, bool allied, Camera camera)
        {
            if (arrow.Done) return false;
            float contactTick = wave.ImpactTick + arrow.TailTicks;
            int x = Mathf.FloorToInt(arrow.Sample.Position.x * CellMetrics.ChunkSizeCm);
            int z = Mathf.FloorToInt(arrow.Sample.Position.y * CellMetrics.ChunkSizeCm);
            float surface = _board.GetVisualSurfaceHeightAtCm(x, z) + RainSurfaceLift;
            if (!arrow.Landed && wave.Confirmed && tick >= contactTick)
            {
                var tile = _board.Map.GetTerrainAtCm(x, z);
                if (tile == TileType.None)
                {
                    ReleaseRainArrow(ref arrow);
                    arrow.Done = true;
                    return false;
                }
                arrow.Wet = tile == TileType.Water || tile == TileType.Swamp;
                arrow.Ice = tile == TileType.ThinIce || tile == TileType.Ice;
                arrow.Landed = true;
                arrow.HitTick = tick;
                arrow.Land.y = surface;
                arrow.Life = arrow.Wet ? 箭落沉水时长 : arrow.Sample.Linger
                    ? 箭雨入土时长 + 箭落摇晃时长 + 箭雨落地滞留 + 箭雨落地淡出
                    : Mathf.Lerp(0.46f, 0.82f, arrow.Sample.Phase);
            }

            if (!arrow.Landed && tick < arrow.LaunchTick) return true;
            bool visible = ShowTickEffectInCell(arrow.Sample.Cell, allied);
            if (arrow.Landed)
            {
                float age = (tick - arrow.HitTick) * BattleMetrics.TickSeconds;
                if (age >= Mathf.Max(0.05f, arrow.Life))
                {
                    ReleaseRainArrow(ref arrow);
                    arrow.Done = true;
                    return false;
                }
                UpdateRainContact(wave, ref arrow, age, camera, visible);
                return true;
            }

            float progress = ArrowRainVfxPlan.AirProgress(tick, arrow.LaunchTick, contactTick);
            var travel = arrow.Travel;
            var tip = new Vector3(arrow.Land.x - travel.x * (1f - progress),
                surface + travel.y * (1f - ArrowRainVfxPlan.FallAt(progress)),
                arrow.Land.z - travel.z * (1f - progress));
            visible &= CanSeeRainAt(tip, allied);
            if (!SetRainVisibility(wave, ref arrow, visible)) return true;

            var direction = new Vector3(travel.x, -travel.y * ArrowRainVfxPlan.FallSpeedAt(progress), travel.z);
            var transform = PoseRainArrow(arrow.Sprite, tip, direction, camera);
            float entrance = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress * 9f));
            arrow.Sprite.color = new Color(arrow.Color.r, arrow.Color.g, arrow.Color.b, arrow.Color.a * entrance);
            float streak = Mathf.Lerp(0.16f, 0.38f, progress) * arrow.Sample.Size;
            var axis = transform.right;
            var tail = transform.TransformPoint(Vector3.right * arrow.Sprite.sprite.bounds.min.x);
            if (CanSeeRainAt(tail - axis * streak, allied))
                GetRainAccents()?.Add(tail - axis * (streak * 0.44f), axis * (streak * 0.56f),
                    transform.up * (0.03f * arrow.Sample.Size), RainColor(Color.Lerp(wave.Tint, Color.white, 0.36f), 0.48f * entrance));
            return true;
        }

        private void UpdateRainContact(RainWave wave, ref RainArrow arrow, float age, Camera camera, bool visible)
        {
            if (!SetRainVisibility(wave, ref arrow, visible)) return;
            float fadeTime = arrow.Sample.Linger ? 箭雨落地淡出 : 0.32f;
            float alpha = arrow.Wet ? 1f - Mathf.Clamp01(age / Mathf.Max(0.05f, arrow.Life))
                : fadeTime > 0f ? Mathf.Clamp01((arrow.Life - age) / fadeTime) : 1f;
            arrow.Sprite.color = new Color(arrow.Color.r, arrow.Color.g, arrow.Color.b, arrow.Color.a * alpha);
            var travel = arrow.Travel;
            var direction = new Vector3(travel.x, -travel.y * ArrowRainVfxPlan.FallSpeedAt(1f), travel.z);
            var tip = arrow.Land;
            float roll = 0f;
            if (arrow.Wet)
                tip.y -= 箭落沉水深度 * (1f - alpha);
            else
            {
                float seat = 箭雨入土时长 > 0f ? Mathf.Clamp01(age / 箭雨入土时长) : 1f;
                tip.y -= Mathf.Min(箭雨入土深度, 箭矢长度 * arrow.Sample.Size * 0.25f) * (1f - (1f - seat) * (1f - seat));
                float shake = 箭落摇晃时长 > 0f ? Mathf.Clamp01(age / 箭落摇晃时长) : 1f;
                roll = Mathf.Sin(shake * Mathf.PI * 8f) * (1f - shake) * (1f - shake) * 箭落摇晃幅度;
            }
            PoseRainArrow(arrow.Sprite, tip, direction, camera, roll);
            DrawRainContact(wave, in arrow, age, camera);
        }

        private void DrawRainContact(RainWave wave, in RainArrow arrow, float age, Camera camera)
        {
            if (age >= 0.32f) return;
            var batch = GetRainAccents();
            if (batch == null) return;
            float t = age / 0.32f, fade = 1f - t;
            float size = arrow.Sample.Size;
            float phase = arrow.Sample.Phase * 2f * Mathf.PI;
            var tint = arrow.Wet ? new Color(0.60f, 0.85f, 1f) : arrow.Ice
                ? new Color(0.72f, 0.91f, 1f) : Color.Lerp(wave.Tint, new Color(1f, 0.81f, 0.53f), 0.72f);
            float r = size * (arrow.Wet ? Mathf.Lerp(0.035f, 0.26f, t) : Mathf.Lerp(0.025f, 0.125f, t));
            var contact = arrow.Land + Vector3.up * 0.015f;
            // Keep the ring on its own surface: across a bank it otherwise floats over land or falls through it.
            float dx = arrow.Sample.Position.x - arrow.Sample.Cell.x;
            float dz = arrow.Sample.Position.y - arrow.Sample.Cell.y;
            r = Mathf.Min(r, Mathf.Min(Mathf.Min(dx, 1f - dx), Mathf.Min(dz, 1f - dz)));
            if (r > 0.018f)
                batch.Add(contact, Vector3.right * r, Vector3.forward * r, RainColor(tint, 0.72f * fade * fade), arrow.Wet);
            if (arrow.Sample.Linger || arrow.Wet)
            {
                // 只有部分箭弹出火星，避免高密度齐射变成满屏闪烁。
                var right = camera != null ? camera.transform.right : Vector3.right;
                var up = camera != null ? camera.transform.up : Vector3.up;
                for (int i = 0; i < 3; i++)
                {
                    float a = phase + i * 2.40f;
                    var scatter = new Vector3(Mathf.Cos(a) * t * 0.17f, t * fade * (0.39f + 0.11f * i), Mathf.Sin(a) * t * 0.17f);
                    batch.Add(contact + scatter * size, right * (size * 0.025f), up * (size * 0.045f),
                        RainColor(tint, fade * fade * 0.63f));
                }
            }
        }

        private bool CanSeeRainAt(Vector3 position, bool allied)
        {
            if (allied || _fog == null || !_fog.Active) return true;
            var cell = _board.WorldToCell(position);
            return _board.Map.HasTile(cell.x, cell.y) && _fog.IsExplored(cell);
        }

        private bool SetRainVisibility(RainWave wave, ref RainArrow arrow, bool visible)
        {
            if (visible && arrow.Sprite == null && _rainVisualCount < MaxRainVisuals)
            {
                var visual = CreateProjectileVisual(arrow.Land, arrow.Land, wave.Tint, wave.Actor, isRain: true);
                visual.transform.localScale *= 箭雨箭矢缩放 * arrow.Sample.Size;
                arrow.Sprite = visual.GetComponent<SpriteRenderer>();
                arrow.Color = arrow.Sprite.color;
                _rainVisualCount++;
            }
            if (arrow.Sprite == null) return false;
            arrow.Sprite.enabled = visible;
            return visible;
        }

        private Transform PoseRainArrow(SpriteRenderer sprite, Vector3 tip, Vector3 direction, Camera camera, float roll = 0f)
        {
            var transform = sprite.transform;
            var billboard = camera != null ? camera.transform.rotation : _billboardRotation;
            float angle = -90f;
            if (camera != null)
            {
                var screen = camera.WorldToScreenPoint(tip + direction * 0.1f) - camera.WorldToScreenPoint(tip);
                if (screen.x * screen.x + screen.y * screen.y > 0.001f) angle = Mathf.Atan2(screen.y, screen.x) * Mathf.Rad2Deg;
            }
            transform.rotation = billboard * Quaternion.Euler(0f, 0f, angle + roll);
            transform.position = tip - transform.TransformVector(Vector3.right * sprite.sprite.bounds.max.x);
            return transform;
        }

        private static Color RainColor(Color tint, float alpha) => new Color(tint.r, tint.g, tint.b, alpha);

        private ArrowRainAccentBatch GetRainAccents()
        {
            if (_rainAccents == null) _rainAccents = new ArrowRainAccentBatch(_viewRoot);
            return _rainAccents;
        }

        private void ReleaseRainArrow(ref RainArrow arrow)
        {
            if (arrow.Sprite == null) return;
            ReleaseProjectileVisual(arrow.Sprite.gameObject);
            arrow.Sprite = null;
            _rainVisualCount--;
        }

        private void ReleaseRainWave(RainWave wave)
        {
            for (int i = 0; i < wave.Arrows.Length; i++) ReleaseRainArrow(ref wave.Arrows[i]);
        }

        private void CancelRainFlights(int warningId)
        {
            for (int i = _rainWaves.Count - 1; i >= 0; i--)
            {
                var wave = _rainWaves[i];
                if (wave.WarningId != warningId || wave.Confirmed) continue;
                ReleaseRainWave(wave);
                _rainWaves.RemoveAt(i);
            }
            _rainAccents?.Hide();
        }

        private void ClearArrowRain()
        {
            foreach (var wave in _rainWaves) ReleaseRainWave(wave);
            _rainWaves.Clear();
            _rainAccents?.Dispose();
            _rainAccents = null;
            _rainFallbackTick = 0f;
            _rainVisualCount = 0;
        }
    }
}
