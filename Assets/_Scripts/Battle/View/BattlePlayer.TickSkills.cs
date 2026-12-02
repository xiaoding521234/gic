using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    public partial class BattlePlayer
    {
        private RTSFlowController _tickSkillFlow;
        private const float MmPerCell = CellMetrics.CellSizeCm * 10f;
        private const float WarningHalfWidth = 0.07f;
        private static Color FriendlyTickWarningColor => Palette != null ? Palette.瞄准已选色 : Color.yellow;

        private sealed class LiveArrow
        {
            public GameObject Visual;
            public Vector3 From, To, Offset;
            public float Speed, Age;
            public int LaunchTick;
        }

        private sealed class LineWarning
        {
            public GameObject Visual;
            public Mesh Mesh;
            public Material Material;
            public TeamType Team;
            public readonly List<(BattleCell Cell, Vector2[] Vertices)> Patches = new List<(BattleCell, Vector2[])>();
            public Vector2 Start, End;
            public int VisibleCells = -1;
            public float Flash;

            public void Dispose()
            {
                if (Visual != null) { Visual.SetActive(false); Destroy(Visual); }
                Destroy(Mesh);
                Destroy(Material);
            }
        }

        private readonly Dictionary<int, LiveArrow> _liveArrows = new Dictionary<int, LiveArrow>();
        private readonly Dictionary<int, LineWarning> _lineWarnings = new Dictionary<int, LineWarning>();
        private readonly HashSet<GameObject> _tickRainArrows = new HashSet<GameObject>();
        private readonly List<(GameObject Visual, int Frame)> _endingArrows = new List<(GameObject, int)>();

        private void PlayTickSkillEffect(BattleCommand command, int tick)
        {
            if (_board == null || _board.Map == null || _viewRoot == null) return;
            switch (command.metadata)
            {
                case BattleCommand.EffectKindTickProjectileLaunch:
                {
                    var from = BoardCmToWorld(command.originX, command.originZ);
                    var to = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
                    to.y = from.y;
                    float height = command.arrowHeightY > 0 ? command.arrowHeightY / 1000f : BattleMetrics.ArrowFlightHeight;
                    var offset = _views.TryGetValue(command.actorUnitId, out var caster) && caster != null
                        ? caster.ProjectileOriginWorld(height) - caster.transform.position : Vector3.up * height;
                    var visual = CreateProjectileVisual(from + offset, to + offset, ResolveArrowTint(command.reactionKind),
                        command.actorUnitId, (TeamType)command.visibilityScope, offset, anchorAtTip: true);
                    _liveArrows.Add(command.tickEffectId, new LiveArrow { Visual = visual, From = from, To = to,
                        Offset = visual.transform.position - from, Speed = command.speedCm / (float)CellMetrics.CellSizeCm,
                        LaunchTick = tick });
                    break;
                }
                case BattleCommand.EffectKindTickProjectileEnd:
                    if (_liveArrows.TryGetValue(command.tickEffectId, out var arrow))
                    {
                        _liveArrows.Remove(command.tickEffectId);
                        if (arrow.Visual == null) break;
                        var stop = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
                        stop.y = arrow.From.y;
                        arrow.Visual.transform.position = stop + arrow.Offset;
                        _endingArrows.Add((arrow.Visual, Time.frameCount)); // 实际停点保留一帧。
                    }
                    break;
                case BattleCommand.EffectKindTickLineWarning:
                    BeginLineWarning(command);
                    break;
                case BattleCommand.EffectKindTickCastCancel:
                    if (_liveArrows.Remove(command.tickEffectId, out var canceledArrow))
                        ReleaseProjectileVisual(canceledArrow.Visual);
                    if (_lineWarnings.Remove(command.tickEffectId, out var canceledWarning))
                        canceledWarning.Dispose();
                    break;
                case BattleCommand.EffectKindTickLineImpact:
                    _lineWarnings.TryGetValue(command.tickEffectId, out var warning);
                    PlayTickRainImpact(command, TickLineSpans(command), IsAlliedTickEffect((TeamType)command.visibilityScope));
                    if (warning == null) break;
                    if (tick >= command.lastImpactTick)
                    {
                        warning.Dispose();
                        _lineWarnings.Remove(command.tickEffectId);
                    }
                    else
                    {
                        warning.Flash = 0.10f;
                        warning.VisibleCells = -1; // 落箭可能融冰，下一帧重取表面高度。
                    }
                    break;
            }
        }

        private Vector3 TickPointToWorld(Vector2Int mm) => _board.ContinuousCellToWorld(mm.x / MmPerCell, mm.y / MmPerCell);

        private List<TickSkillGeometry.CellSpan> TickLineSpans(BattleCommand command)
        {
            var spans = new List<TickSkillGeometry.CellSpan>();
            TickSkillGeometry.Trace(_board.Map, new Vector2Int(command.originX * 10, command.originZ * 10),
                new Vector2Int(command.hitX, command.hitY), spans);
            return spans;
        }

        private bool IsAlliedTickEffect(TeamType team)
        {
            if (_fog != null && _fog.Active) return _fog.IsAlliedTeam(team);
            string me = _localPlayerIdResolver?.Invoke();
            return !string.IsNullOrEmpty(me) && _teamOfResolver?.Invoke(me) == team;
        }

        private bool ShowTickEffectInCell(BattleCell cell, bool allied)
            => allied || _fog == null || _fog.IsExplored(cell);

        private void BeginLineWarning(BattleCommand command)
        {
            if (command.originX * 10 == command.hitX && command.originZ * 10 == command.hitY) return;
            var from = BoardCmToWorld(command.originX, command.originZ);
            var to = TickPointToWorld(new Vector2Int(command.hitX, command.hitY));
            var warning = new LineWarning { Start = new Vector2(from.x, from.z), End = new Vector2(to.x, to.z),
                Team = (TeamType)command.visibilityScope };
            BuildWarningPatches(warning);
            if (warning.Patches.Count == 0) return;

            var visual = new GameObject("ArrowRainWarning");
            visual.transform.SetParent(_viewRoot, false);
            BattleViewFactory.SetMainWorldLayer(visual);
            var filter = visual.AddComponent<MeshFilter>();
            var renderer = visual.AddComponent<MeshRenderer>();
            var mesh = new Mesh { name = "ArrowRainWarning" };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            var material = BattleViewFactory.CreateTransparentUnlitMaterial(Color.white);
            renderer.sharedMaterial = material;
            renderer.sortingOrder = BattleMetrics.AimOverlaySortingOrder;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            warning.Visual = visual;
            warning.Mesh = mesh;
            warning.Material = material;
            _lineWarnings.Add(command.tickEffectId, warning);
            UpdateLineWarning(warning, 0f);
        }

        private void BuildWarningPatches(LineWarning warning)
        {
            // 提示射线而非单位中心的通用判定宽度；逐格裁切，保证斜线和格缘连续。
            var dir = (warning.End - warning.Start).normalized;
            var side = new Vector2(-dir.y, dir.x) * WarningHalfWidth;
            var min = _board.WorldToCell(new Vector3(Mathf.Min(warning.Start.x, warning.End.x) - WarningHalfWidth, 0f,
                Mathf.Min(warning.Start.y, warning.End.y) - WarningHalfWidth));
            var max = _board.WorldToCell(new Vector3(Mathf.Max(warning.Start.x, warning.End.x) + WarningHalfWidth, 0f,
                Mathf.Max(warning.Start.y, warning.End.y) + WarningHalfWidth));
            var poly = new List<Vector2>(8);
            var scratch = new List<Vector2>(8);
            for (int z = min.y; z <= max.y; z++)
                for (int x = min.x; x <= max.x; x++)
                {
                    if (!_board.Map.HasTile(x, z)) continue;
                    var cell = new BattleCell(x, z);
                    var center = _board.CellToWorld(cell);
                    poly.Clear();
                    poly.Add(warning.Start - side); poly.Add(warning.Start + side);
                    poly.Add(warning.End + side); poly.Add(warning.End - side);
                    ClipWarningEdge(ref poly, ref scratch, true, center.x - 0.5f, 1);
                    ClipWarningEdge(ref poly, ref scratch, true, center.x + 0.5f, -1);
                    ClipWarningEdge(ref poly, ref scratch, false, center.z - 0.5f, 1);
                    ClipWarningEdge(ref poly, ref scratch, false, center.z + 0.5f, -1);
                    if (poly.Count >= 3) warning.Patches.Add((cell, poly.ToArray()));
                }
        }

        private void UpdateLineWarning(LineWarning warning, float dt)
        {
            bool allied = IsAlliedTickEffect(warning.Team);
            warning.Flash = Mathf.Max(0f, warning.Flash - dt);
            var color = allied ? FriendlyTickWarningColor : new Color(1f, 0.13f, 0.08f);
            color.a = warning.Flash > 0f ? 0.92f : allied ? 0.44f : 0.68f;
            warning.Material.color = color;

            int visible = 0;
            foreach (var patch in warning.Patches)
                if (ShowTickEffectInCell(patch.Cell, allied)) visible++;
            if (warning.VisibleCells == visible) return; // 单局探索只增不减。
            warning.VisibleCells = visible;
            warning.Mesh.Clear();
            if (visible == 0) return;

            var vertices = new List<Vector3>();
            var triangles = new List<int>();
            foreach (var patch in warning.Patches)
            {
                if (!ShowTickEffectInCell(patch.Cell, allied)) continue;
                float y = _board.GetDecalHeight(patch.Cell, 0.04f);
                int first = vertices.Count;
                foreach (var p in patch.Vertices)
                    vertices.Add(warning.Visual.transform.InverseTransformPoint(new Vector3(p.x, y, p.y)));
                for (int i = 2; i < patch.Vertices.Length; i++)
                {
                    triangles.Add(first); triangles.Add(first + i - 1); triangles.Add(first + i);
                }
            }
            warning.Mesh.SetVertices(vertices);
            warning.Mesh.SetTriangles(triangles, 0);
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

        private void UpdateTickSkillVisuals()
        {
            for (int i = _endingArrows.Count - 1; i >= 0; i--)
            {
                var ended = _endingArrows[i];
                if (Time.frameCount == ended.Frame) continue;
                ReleaseProjectileVisual(ended.Visual);
                _endingArrows.RemoveAt(i);
            }
            foreach (var arrow in _liveArrows.Values)
            {
                if (arrow.Visual == null) continue;
                arrow.Age = _tickSkillFlow != null
                    ? Mathf.Max(0f, _tickSkillFlow.PresentationTick - arrow.LaunchTick) * BattleMetrics.TickSeconds
                    : arrow.Age + Time.deltaTime * _playbackSpeed;
                arrow.Visual.transform.position = Vector3.MoveTowards(arrow.From, arrow.To, arrow.Speed * arrow.Age) + arrow.Offset;
            }
            foreach (var warning in _lineWarnings.Values) UpdateLineWarning(warning, Time.deltaTime);
        }

        private void ClearTickSkillVisuals()
        {
            foreach (var arrow in _liveArrows.Values) ReleaseProjectileVisual(arrow.Visual);
            _liveArrows.Clear();
            foreach (var arrow in _endingArrows) ReleaseProjectileVisual(arrow.Visual);
            _endingArrows.Clear();
            foreach (var warning in _lineWarnings.Values) warning.Dispose();
            _lineWarnings.Clear();
            foreach (var arrow in _tickRainArrows)
            {
                if (arrow == null) continue;
                _fog?.UnregisterProjectileVisual(arrow);
                arrow.SetActive(false);
                Destroy(arrow); // 不回池，防止旧协程触及下一局复用的池件。
            }
            _tickRainArrows.Clear();
        }
    }
}
