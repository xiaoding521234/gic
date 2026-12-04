using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        [Header("落箭预警")]
        [SerializeField, InspectorName("敌方填充透明度"), Range(0.04f, 0.35f)] private float _enemyWarningFillAlpha = 0.22f;
        [SerializeField, InspectorName("友方填充透明度"), Range(0.02f, 0.18f)] private float _alliedWarningFillAlpha = 0.08f;
        [SerializeField, InspectorName("预警边框像素"), Range(1f, 4f)] private float _warningBorderPixels = 2f;

        private const float CenterLineWarningHalfWidth = 0.07f;
        private static Color FriendlyTickWarningColor => Palette != null ? Palette.瞄准已选色 : Color.yellow;
        private static readonly int WarningTint = Shader.PropertyToID("_Tint");
        private static readonly int WarningMetrics = Shader.PropertyToID("_Metrics");
        private static readonly int WarningTiming = Shader.PropertyToID("_Timing");
        private static readonly int WarningStyle = Shader.PropertyToID("_Style");

        private sealed class LineWarning
        {
            public GameObject Visual;
            public Mesh Mesh;
            public MeshRenderer Renderer;
            public Material Material;
            public TeamType Team;
            public readonly List<(BattleCell Cell, Vector2[] Vertices)> Patches = new List<(BattleCell, Vector2[])>();
            public readonly List<Vector3> Vertices = new List<Vector3>();
            public readonly List<Vector2> UV = new List<Vector2>();
            public readonly List<Color> Weights = new List<Color>();
            public readonly List<int> Indices = new List<int>();
            public Vector2 Start, End, Direction;
            public float HalfWidth;
            public int Id, LastImpactTick, TerrainRevision = -1;
            public bool Allied, Styled, MeshDirty = true;
            public WarningPatchState[] PatchStates;
            public RainCast Rain;
            public LineWarningVfxPlan.Frame Frame;

            public void Dispose()
            {
                if (Visual != null) { Visual.SetActive(false); Destroy(Visual); }
                Destroy(Mesh);
                Destroy(Material);
            }
        }

        private struct WarningCoverage
        {
            internal int Count;
            internal LineWarning Primary;
        }

        private struct WarningPatchState
        {
            internal bool Visible;
            internal int Count, PrimaryId;
        }

        private readonly Dictionary<BattleCell, WarningCoverage> _warningCoverage = new Dictionary<BattleCell, WarningCoverage>();

        private void BeginLineWarning(BattleCommand command, int tick, ArrowRainVfxPlan.Cadence cadence)
        {
            if (command.originX * 10 == command.hitX && command.originZ * 10 == command.hitY) return;
            var from = BoardCmToWorld(command.originX, command.originZ);
            var to = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
            var warning = new LineWarning { Start = new Vector2(from.x, from.z), End = new Vector2(to.x, to.z),
                Team = (TeamType)command.visibilityScope, Id = command.tickEffectId, LastImpactTick = int.MinValue };
            warning.Direction = (warning.End - warning.Start).normalized;
            warning.HalfWidth = command.value > 0 ? command.value / (2f * MmPerCell) : CenterLineWarningHalfWidth;
            BuildWarningPatches(warning, command.value);
            if (warning.Patches.Count == 0) return;
            warning.PatchStates = new WarningPatchState[warning.Patches.Count];

            var visual = new GameObject("ArrowRainWarning");
            visual.transform.SetParent(_viewRoot, false);
            BattleViewFactory.SetMainWorldLayer(visual);
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sortingOrder = BattleMetrics.AimOverlaySortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;
            var mesh = new Mesh { name = "ArrowRainWarning" };
            mesh.MarkDynamic();
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            var shader = Resources.Load<Shader>("Materials/SkillLineWarning");
            bool styled = shader != null && shader.isSupported;
            var material = styled ? new Material(shader) : BattleViewFactory.CreateTransparentUnlitMaterial(Color.white);
            if (!styled) GICLog.Warn("[BattlePlayer] 落箭预警着色器缺失或不支持，使用静态范围提示");
            renderer.sharedMaterial = material;
            warning.Visual = visual;
            warning.Mesh = mesh;
            warning.Renderer = renderer;
            warning.Material = material;
            warning.Styled = styled;
            if (cadence != null && cadence.ImpactTicks.Length > 0
                && cadence.ImpactTicks[cadence.ImpactTicks.Length - 1] == command.lastImpactTick)
            {
                warning.Rain = new RainCast(command, cadence);
                _rainFallbackTick = _rainWaves.Count == 0 && _lineWarnings.Count == 0
                    ? tick : Mathf.Max(_rainFallbackTick, tick);
            }
            _lineWarnings.Add(command.tickEffectId, warning);
        }

        private void BuildWarningPatches(LineWarning warning, int widthMm)
        {
            var dir = (warning.End - warning.Start).normalized;
            float halfWidth = widthMm > 0 ? widthMm / (2f * MmPerCell) : CenterLineWarningHalfWidth;
            var side = new Vector2(-dir.y, dir.x) * halfWidth;
            var min = _board.WorldToCell(new Vector3(Mathf.Min(warning.Start.x, warning.End.x) - halfWidth, 0f,
                Mathf.Min(warning.Start.y, warning.End.y) - halfWidth));
            var max = _board.WorldToCell(new Vector3(Mathf.Max(warning.Start.x, warning.End.x) + halfWidth, 0f,
                Mathf.Max(warning.Start.y, warning.End.y) + halfWidth));
            var shape = new[] { warning.Start - side, warning.Start + side, warning.End + side, warning.End - side };
            var poly = new List<Vector2>(8);
            var scratch = new List<Vector2>(8);
            for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    if (!_board.Map.HasTile(x, z)) continue;
                    var cell = new BattleCell(x, z);
                    var center = _board.CellToWorld(cell);
                    poly.Clear();
                    poly.AddRange(shape);
                    ClipWarningEdge(ref poly, ref scratch, true, center.x - 0.5f, 1);
                    ClipWarningEdge(ref poly, ref scratch, true, center.x + 0.5f, -1);
                    ClipWarningEdge(ref poly, ref scratch, false, center.z - 0.5f, 1);
                    ClipWarningEdge(ref poly, ref scratch, false, center.z + 0.5f, -1);
                    float area = 0f;
                    for (int i = 2; i < poly.Count; i++)
                    {
                        var a = poly[i - 1] - poly[0];
                        var b = poly[i] - poly[0];
                        area += a.x * b.y - a.y * b.x;
                    }
                    if (Mathf.Abs(area) > 0.000001f) warning.Patches.Add((cell, poly.ToArray()));
                }
        }

        private static bool PrecedesWarning(LineWarning a, LineWarning b)
            => b == null || (a.Allied != b.Allied ? !a.Allied
                : a.Frame.NextImpactTick != b.Frame.NextImpactTick ? a.Frame.NextImpactTick < b.Frame.NextImpactTick : a.Id < b.Id);

        private void UpdateLineWarnings(float tick)
        {
            _warningCoverage.Clear();
            foreach (var warning in _lineWarnings.Values)
            {
                warning.Allied = IsAlliedTickEffect(warning.Team);
                warning.Frame = LineWarningVfxPlan.Sample(warning.Rain?.Cadence, tick,
                    warning.Rain?.NextImpact ?? 0, warning.LastImpactTick);
                foreach (var patch in warning.Patches)
                {
                    if (!ShowTickEffectInCell(patch.Cell, warning.Allied) || !_board.Map.HasTile(patch.Cell.x, patch.Cell.y)) continue;
                    _warningCoverage.TryGetValue(patch.Cell, out var coverage);
                    coverage.Count++;
                    if (PrecedesWarning(warning, coverage.Primary)) coverage.Primary = warning;
                    _warningCoverage[patch.Cell] = coverage;
                }
            }
            foreach (var warning in _lineWarnings.Values)
            {
                UpdateLineWarningMaterial(warning);
                UpdateLineWarningMesh(warning);
            }
        }

        private void UpdateLineWarningMaterial(LineWarning warning)
        {
            var tint = warning.Allied ? FriendlyTickWarningColor : new Color(1f, 0.20f, 0.10f);
            if (!warning.Styled)
            {
                tint.a = warning.Allied ? 0.10f : 0.22f;
                warning.Material.color = tint;
                return;
            }
            var frame = warning.Frame;
            warning.Material.SetColor(WarningTint, tint);
            warning.Material.SetVector(WarningMetrics, new Vector4((warning.End - warning.Start).magnitude,
                warning.HalfWidth, _warningBorderPixels, 0f));
            warning.Material.SetVector(WarningTiming, new Vector4(frame.Charge, frame.Urgency, frame.Pulse, frame.Confirmed > 0 ? 1f : 0f));
            warning.Material.SetVector(WarningStyle, new Vector4(warning.Allied ? _alliedWarningFillAlpha : _enemyWarningFillAlpha,
                warning.Allied ? 0.55f : 0.86f, warning.Allied ? 1f : 0f, 0f));
        }

        private void UpdateLineWarningMesh(LineWarning warning)
        {
            bool dirty = warning.MeshDirty || warning.TerrainRevision != _board.Map.TerrainRevision;
            for (int i = 0; i < warning.Patches.Count; i++)
            {
                var cell = warning.Patches[i].Cell;
                var state = new WarningPatchState();
                if (ShowTickEffectInCell(cell, warning.Allied) && _warningCoverage.TryGetValue(cell, out var coverage))
                    state = new WarningPatchState { Visible = true, Count = coverage.Count, PrimaryId = coverage.Primary.Id };
                var previous = warning.PatchStates[i];
                dirty |= state.Visible != previous.Visible || state.Count != previous.Count || state.PrimaryId != previous.PrimaryId;
                warning.PatchStates[i] = state;
            }
            if (!dirty) return;
            warning.MeshDirty = false;
            warning.TerrainRevision = _board.Map.TerrainRevision;
            warning.Vertices.Clear();
            warning.UV.Clear();
            warning.Weights.Clear();
            warning.Indices.Clear();
            var side = new Vector2(-warning.Direction.y, warning.Direction.x);
            foreach (var patch in warning.Patches)
            {
                if (!ShowTickEffectInCell(patch.Cell, warning.Allied) || !_warningCoverage.TryGetValue(patch.Cell, out var coverage)) continue;
                var weights = LineWarningVfxPlan.OverlapWeights(coverage.Count, coverage.Primary == warning);
                var color = new Color(weights.x, weights.y, 0f, 1f);
                float y = _board.GetDecalHeight(patch.Cell, 0.04f);
                int first = warning.Vertices.Count;
                foreach (var p in patch.Vertices)
                {
                    warning.Vertices.Add(warning.Visual.transform.InverseTransformPoint(new Vector3(p.x, y, p.y)));
                    warning.UV.Add(new Vector2(Vector2.Dot(p - warning.Start, warning.Direction), Vector2.Dot(p - warning.Start, side)));
                    warning.Weights.Add(color);
                }
                for (int i = 2; i < patch.Vertices.Length; i++)
                {
                    warning.Indices.Add(first); warning.Indices.Add(first + i - 1); warning.Indices.Add(first + i);
                }
            }
            warning.Mesh.Clear();
            warning.Renderer.enabled = warning.Indices.Count > 0;
            if (!warning.Renderer.enabled) return;
            warning.Mesh.SetVertices(warning.Vertices);
            warning.Mesh.SetUVs(0, warning.UV);
            warning.Mesh.SetColors(warning.Weights);
            warning.Mesh.SetTriangles(warning.Indices, 0);
        }

        private static void ClipWarningEdge(ref List<Vector2> poly, ref List<Vector2> output, bool x, float edge, int sign)
        {
            if (poly.Count == 0) return;
            output.Clear();
            var a = poly[poly.Count - 1];
            float da = ((x ? a.x : a.y) - edge) * sign;
            foreach (var b in poly)
            {
                float db = ((x ? b.x : b.y) - edge) * sign;
                if ((da >= 0f) != (db >= 0f)) output.Add(Vector2.LerpUnclamped(a, b, da / (da - db)));
                if (db >= 0f) output.Add(b);
                a = b;
                da = db;
            }
            (poly, output) = (output, poly);
        }
    }
}
