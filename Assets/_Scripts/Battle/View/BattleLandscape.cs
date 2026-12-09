using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>为战区渲染和工坊解析同一套地表、水深和道具笔划。</summary>
    internal sealed class BattleLandscape
    {
        private const float Epsilon = 0.0001f;
        private readonly int _seed;
        internal readonly float GrassScale, GrassCoverage, ShelfWidth, MaximumDepth, Clarity, Pebbles;
        internal readonly List<Prop> Props = new List<Prop>();
        private readonly List<Form> _forms = new List<Form>();
        private readonly Dictionary<Vector2Int, List<CastShadow>> _shadows = new Dictionary<Vector2Int, List<CastShadow>>();
        private readonly float _width, _height;

        internal struct Paint
        {
            internal float Rock, Trail, Depth;
        }

        internal struct Prop
        {
            internal BattleSceneryKind Kind;
            internal Vector2 Position;
            internal float Size, Angle;
            internal int Seed;
        }

        private struct Form
        {
            internal Vector2 Center, InverseSize, Axis;
            internal float Strength, Range;
            internal BattleLandformKind Kind;
        }

        private struct CastShadow
        {
            internal Vector2 Centre;
            internal float Radius, Strength;
        }

        internal BattleLandscape(BattleMapData map, BattleLandscapeProfile profile)
        {
            _width = map.width;
            _height = map.height;
            _seed = profile.seed;
            GrassScale = Mathf.Clamp(profile.grassScale, 0.1f, 1.3f);
            GrassCoverage = Mathf.Clamp01(profile.grassCoverage);
            ShelfWidth = Mathf.Clamp(profile.shelfWidth, 0.6f, 5f);
            MaximumDepth = Mathf.Clamp(profile.maximumDepth, 0.18f, 1.2f);
            Clarity = Mathf.Clamp01(profile.waterClarity);
            Pebbles = Mathf.Clamp01(profile.shorePebbles);

            if (profile.landforms != null)
            foreach (var entry in profile.landforms)
            {
                if (_forms.Count >= 96) break;
                if (entry.kind < BattleLandformKind.Rock || entry.kind > BattleLandformKind.Basin) continue;
                if (!Valid(entry.center, entry.radii, entry.rotation) || !Finite(entry.strength) || entry.strength <= 0f) continue;
                float angle = entry.rotation * Mathf.Deg2Rad;
                _forms.Add(new Form { Center = entry.center, Axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)),
                    InverseSize = new Vector2(1f / entry.radii.x, 1f / entry.radii.y),
                    Range = Mathf.Max(entry.radii.x, entry.radii.y) * 1.22f, Kind = entry.kind,
                    Strength = Mathf.Min(6f, entry.strength) });
            }
            if (profile.scenery != null)
            {
                // 优先保留手摆地标和水下细节，再用剩余预算生成成片装饰。
                for (int priority = 0; priority < 2; priority++)
                for (int i = 0; i < profile.scenery.Count && Props.Count < 512; i++)
                {
                    var patch = profile.scenery[i];
                    bool primary = patch.count == 1 || patch.kind == BattleSceneryKind.RiverStone;
                    if ((priority == 0) == primary) AddPatch(patch, i, map);
                }
            }
            foreach (var prop in Props) AddShadow(prop);
        }

        internal Paint Sample(float x, float z, bool lake)
        {
            var p = new Vector2(x, z);
            float shoreNoise = Mathf.Sin(x * 1.64f + z * 1.43f) * 0.077f + Mathf.Sin(z * 3.83f - x * 2.73f) * 0.045f;
            var paint = new Paint();
            foreach (var form in _forms)
            {
                bool waterOnly = form.Kind == BattleLandformKind.Shoal || form.Kind == BattleLandformKind.Basin;
                if (waterOnly != lake) continue;
                Vector2 d = p - form.Center;
                if (d.sqrMagnitude > form.Range * form.Range) continue;
                float u = (d.x * form.Axis.x + d.y * form.Axis.y) * form.InverseSize.x;
                float v = (d.y * form.Axis.x - d.x * form.Axis.y) * form.InverseSize.y;
                float radial = Mathf.Sqrt(u * u + v * v) + shoreNoise;
                if (radial >= 1f) continue;
                if (form.Kind == BattleLandformKind.Rock)
                {
                    paint.Rock = Mathf.Max(paint.Rock, (1f - Smooth(0.18f, 0.98f, radial)) * Mathf.Clamp01(form.Strength));
                    continue;
                }
                float w = 1f - Smooth(0.05f, 1f, radial);
                switch (form.Kind)
                {
                    case BattleLandformKind.Trail: paint.Trail = Mathf.Max(paint.Trail, w * Mathf.Clamp01(form.Strength)); break;
                    case BattleLandformKind.Shoal: paint.Depth -= w * form.Strength; break;
                    case BattleLandformKind.Basin: paint.Depth += w * form.Strength; break;
                }
            }
            return paint;
        }

        internal float BedDepth(float x, float z, float shore)
        {
            float d = Smooth(0f, ShelfWidth, shore);
            float undulation = (BattleTerrainSurface.MeadowField(x * 1.38f - 7f, z * 1.38f) - 0.5f) * 0.21f;
            return Mathf.Clamp(d * (MaximumDepth + undulation) + Sample(x, z, true).Depth * Smooth(0f, 0.82f, shore),
                0.17f * Smooth(0f, 1.25f, shore), 1.2f);
        }

        internal bool IsPlayable(Vector2 p) => p.x >= 0f && p.y >= 0f && p.x < _width && p.y < _height;

        internal float Shadow(float x, float z)
        {
            float cloud = Mathf.Sin(x * 0.214f + z * 0.305f + _seed * 0.041f)
                + 0.56f * Mathf.Sin(x * 0.43f - z * 0.168f + 1.6f)
                + 0.27f * Mathf.Sin(x * 0.81f + z * 0.63f);
            float shade = 0f;
            if (_shadows.TryGetValue(ShadowBucket(x, z), out var shadows))
            {
                var p = new Vector2(x, z);
                foreach (var shadow in shadows)
                {
                    var v = p - shadow.Centre;
                    float along = v.x * -0.50f + v.y * 0.866f;
                    float across = v.x * 0.866f + v.y * 0.50f;
                    float distance = (along * along * 0.51f + across * across) / (shadow.Radius * shadow.Radius);
                    shade = Mathf.Max(shade, (1f - Smooth(0.28f, 1f, distance)) * shadow.Strength);
                }
            }
            return Mathf.Max(shade, Smooth(0.45f, 1.47f, cloud) * 0.20f);
        }

        private static Vector2Int ShadowBucket(float x, float z) => new Vector2Int(Mathf.FloorToInt(x * 0.5f), Mathf.FloorToInt(z * 0.5f));

        private void AddShadow(Prop prop)
        {
            if (prop.Kind == BattleSceneryKind.RiverStone) return;
            bool tree = prop.Kind == BattleSceneryKind.JadeGrove || prop.Kind == BattleSceneryKind.GoldenGrove;
            float radius = prop.Size * (tree ? 0.45f : 0.48f);
            var shadow = new CastShadow { Centre = prop.Position + new Vector2(-0.14f, 0.22f) * prop.Size,
                Radius = radius, Strength = tree ? 0.47f : 0.35f };
            var low = ShadowBucket(shadow.Centre.x - radius * 1.45f, shadow.Centre.y - radius * 1.45f);
            var high = ShadowBucket(shadow.Centre.x + radius * 1.45f, shadow.Centre.y + radius * 1.45f);
            for (int z = low.y; z <= high.y; z++)
            for (int x = low.x; x <= high.x; x++)
            {
                var key = new Vector2Int(x, z);
                if (!_shadows.TryGetValue(key, out var bucket)) _shadows.Add(key, bucket = new List<CastShadow>());
                bucket.Add(shadow);
            }
        }

        internal static Vector4 Grade(Paint paint, float shadow, float clarity, bool lake)
            => new Vector4(paint.Rock, paint.Trail, shadow, lake ? 0.01f + 0.99f * clarity : 0f);

        private void AddPatch(BattleSceneryPatch patch, int index, BattleMapData map)
        {
            if (!Valid(patch.center, patch.radii, patch.rotation) || patch.count <= 0 || !Finite(patch.scale)
                || patch.kind < BattleSceneryKind.JadeGrove || patch.kind > BattleSceneryKind.Waystone) return;
            int count = Mathf.Clamp(patch.count, 1, 64);
            float theta = patch.rotation * Mathf.Deg2Rad;
            float cos = Mathf.Cos(theta), sin = Mathf.Sin(theta);
            int salt = unchecked(_seed ^ (index * 421) ^ ((int)patch.kind * 73));
            for (int i = 0; i < count && Props.Count < 512; i++)
            {
                float radius = count == 1 ? 0f : Mathf.Sqrt((i + 0.08f + Rand(i, salt, 9) * 0.75f) / count);
                float a = (i + Rand(i, salt, 10) * 0.31f) * 2.399963f + Rand(0, salt, 11) * 6.283185f;
                float u = Mathf.Cos(a) * radius * patch.radii.x, v = Mathf.Sin(a) * radius * patch.radii.y;
                var pos = patch.center + new Vector2(u * cos - v * sin, v * cos + u * sin);
                if (!IsPlayable(pos)) continue;
                int sub = map.TerrainSubdivision;
                var type = map.GetBaseTerrain(Mathf.FloorToInt(pos.x * sub), Mathf.FloorToInt(pos.y * sub));
                if (patch.kind == BattleSceneryKind.RiverStone ? !BattleTerrainSurface.IsWater(type)
                    : !BattleTerrainSurface.IsLand(type)) continue;
                // 给核心和资源点留出视线；不改变它们的通行范围。
                if (patch.kind != BattleSceneryKind.RiverStone && patch.kind != BattleSceneryKind.Scrub
                    && (Near(pos, map.spawnCenters, 1.33f) || NearResource(pos, map.resourceNodes))) continue;
                Props.Add(new Prop { Position = pos, Kind = patch.kind, Seed = salt + i * 43,
                    Angle = a + theta, Size = Mathf.Clamp(patch.scale, 0.04f, 6f) * (count == 1 ? 1f : 0.67f + 0.52f * Rand(i, salt, 12)) });
            }
        }

        private static bool Near(Vector2 p, List<BattleCell> cells, float radius)
        {
            if (cells != null)
                foreach (var cell in cells)
                    if ((new Vector2(cell.x + 0.5f, cell.y + 0.5f) - p).sqrMagnitude < radius * radius) return true;
            return false;
        }

        private static bool NearResource(Vector2 p, List<ResourceNodeState> nodes)
        {
            if (nodes != null)
                foreach (var node in nodes)
                    if (node != null && (new Vector2(node.cell.x + 0.5f, node.cell.y + 0.5f) - p).sqrMagnitude < 0.6f * 0.6f) return true;
            return false;
        }

        private static float Rand(int i, int seed, int axis) => BattleTerrainSurface.Hash01(i, seed, axis);
        private static bool Finite(float n) => !float.IsNaN(n) && !float.IsInfinity(n);
        private static bool Valid(Vector2 point, Vector2 size, float yaw) => Finite(point.x) && Finite(point.y)
            && Finite(size.x) && Finite(size.y) && size.x > Epsilon && size.y > Epsilon && Finite(yaw);
        internal static float Smooth(float lo, float hi, float x)
        {
            float t = Mathf.Clamp01((x - lo) / (hi - lo));
            return t * t * (3f - 2f * t);
        }
    }
}
