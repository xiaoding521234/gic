using System.Collections.Generic;
using UnityEngine;
using GIC.Data;

namespace GIC.Battle
{


    /// <summary>只读本队的模拟探索账本，驱动雾面、探查提示和单位/资源显隐。</summary>
    public class BattleFog : MonoBehaviour
    {
        private BattleFogMode _mode = BattleFogMode.None;
        private BattleBoard _board;
        private BattlePlayer _player;
        private System.Func<string> _localPlayerIdResolver;
        private System.Func<string, GIC.Data.TeamType> _teamOfResolver;

        private const float DissolveTicks = 5f;
        private bool _boardReady, _identityResolved, _fogMeshDirty;
        private TeamType _myTeam = TeamType.A;
        private BattleFogExploration.TeamGrid _grid;
        private int _openRevision = -1;
        private bool[] _opened;
        private float[] _finishAt;
        private Color32[] _surface;
        private readonly List<BattleCell> _fogCells = new List<BattleCell>();
        private BattleFogScanView _scans;

        /// <summary>敌方特效门控注册表（2026-10-17 追拍二「敌方安柏射出的箭矢应当只有飞到已探索格
        /// 才显示」）：CreateProjectileVisual 全箭矢工厂单点注册；对象销毁按 Unity null 探测自动剪除
        /// （无需显式反注册）</summary>
        private readonly List<ProjectileFogGate> _projectiles = new List<ProjectileFogGate>();

        private class ProjectileFogGate
        {
            public GameObject Go;
            public Renderer[] Renderers;   // 注册时缓存（箭矢=单 MeshRenderer；缓存防逐帧 GetComponents）
            public TeamType OwnerTeam;
            public Vector3 FogOffset;
            public bool Hidden;
        }

        public bool Active => _mode != BattleFogMode.None && _boardReady;
        public BattleFogMode Mode => _mode;

        public void Init(BattleFogMode mode, BattleBoard board, BattlePlayer player,
            System.Func<string> localPlayerIdResolver, System.Func<string, TeamType> teamOfResolver)
        {
            _mode = mode;
            _board = board;
            _player = player;
            _localPlayerIdResolver = localPlayerIdResolver;
            _teamOfResolver = teamOfResolver;
            _identityResolved = false;
        }

        public void OnBattleBuilt()
        {
            var map = _board?.Map;
            if (map == null) return;
            _identityResolved = false;
            _boardReady = true;
            _fogMeshDirty = true;
            _openRevision = -1;
            _grid = null;
            int count = map.width * map.height;
            _opened = new bool[count];
            _finishAt = new float[count];
            System.Array.Fill(_finishAt, -1f);
            _surface = new Color32[count];
            Update();
        }

        public void Clear()
        {
            _boardReady = false;
            _grid = null;
            _projectiles.Clear();
            _scans?.Dispose();
            _scans = null;
            if (_board != null) _board.ClearFogOverlay();
        }

        private void OnDestroy() => Clear();

        private void Update()
        {
            if (!Active || _player == null || _board == null || _board.Map == null) return;
            ResolveIdentity();
            if (!_identityResolved) return;
            _grid = _player.FogSimulation?.FogFor(_myTeam);
            RefreshPresentation();
            EvaluateUnitHiding();
            EvaluateResourceNodeVisibility();
        }

        private void LateUpdate()
        {
            if (Active && _board != null && _board.Map != null) EvaluateProjectileFog();
        }

        // ==================== 消费方 API ====================

        /// <summary>该格是否已探索（未激活/越界=true 直通——越界格不参与雾语义）</summary>
        public bool IsExplored(int x, int y)
        {
            if (!Active || _board == null || _board.Map == null) return true;
            if (!_board.Map.InBounds(x, y)) return true;
            return _identityResolved && (_player?.FogSimulation?.IsFogExplored(_myTeam, new BattleCell(x, y)) ?? false);
        }

        public bool IsExplored(BattleCell cell) => IsExplored(cell.x, cell.y);

        internal bool IsAlliedTeam(TeamType team)
        {
            ResolveIdentity();
            return _identityResolved && team == _myTeam;
        }

        /// <summary>该单位对本端是否可见（迷雾过滤单出口）：我方/队友恒可见；敌方=所在格已探索；
        /// 视野暴露的敌方恒可见（追拍七「无法隐身」+追拍八「所有人可见」——瞄准/预判等规划期消费方
        /// 同享现身）。未激活=true 全可见。消费方=瞄准候选/预判描边/执行预览行（规划期单位类零泄露口径）</summary>
        public bool IsUnitVisible(UnitState unit)
            => unit == null || IsUnitVisibleAt((TeamType)unit.team, unit.unitId, unit.position);

        internal bool IsUnitVisibleAt(TeamType team, string unitId, BattleCell cell)
        {
            if (!Active || team == _myTeam) return true;
            if (_player != null && _player.Views.TryGetValue(unitId, out var view)
                && IsExposed(view)) return true;
            return IsExplored(cell);
        }

        /// <summary>该 unitId 是否敌方（本端视角；视图查无=按非敌方处理=不隐藏——防误吞我方反馈）。
        /// 消费方=伤害数字归属方判定（追拍二：敌方施放且目标隐藏才隐藏数字，我方命中恒显）</summary>
        public bool IsEnemyActor(string unitId)
        {
            if (!Active || _player == null || string.IsNullOrEmpty(unitId)) return false;
            foreach (var v in _player.Views.Values)
                if (v != null && v.UnitId == unitId)
                    return v.OwnerTeam != _myTeam;
            return false;
        }

        /// <summary>敌方特效门控注册（CreateProjectileVisual 全箭矢工厂单点调用）：ownerTeam=施法者
        /// 阵营——我方/队友=恒显零门控；敌方=逐帧按当前位置所在格探索态显隐（飞到已探索格才显示，
        /// 追拍二）。对象销毁由 EvaluateProjectileFog 的 null 探测自动剪除</summary>
        public void RegisterProjectileVisual(GameObject go, TeamType ownerTeam, Vector3 fogOffset = default)
        {
            if (!Active || _board == null || _board.Map == null || go == null) return;
            if (IsAlliedTeam(ownerTeam)) return;
            var gate = new ProjectileFogGate
            {
                Go = go,
                Renderers = go.GetComponentsInChildren<Renderer>(),
                OwnerTeam = ownerTeam,
                FogOffset = fogOffset,
            };
            _projectiles.Add(gate);
            RefreshProjectileFog(gate); // 首帧也遮住未探索格，不等 Update。
        }

        /// <summary>移除箭矢的迷雾门控（2026-10-20 审查批#15 箭矢池化）：回池箭复用时会重新注册，
        /// 陈旧门控须随回池注销——null 探测只清已销毁对象、不清失活池件（渲染器复位由
        /// CreateProjectileVisual 池件出仓时重置 enabled）</summary>
        public void UnregisterProjectileVisual(GameObject go)
        {
            if (go == null) return;
            for (int i = _projectiles.Count - 1; i >= 0; i--)
                if (_projectiles[i].Go == go)
                    _projectiles.RemoveAt(i);
        }

        /// <summary>召唤首帧也按本队账本过滤，不让隐藏单位先闪一下。</summary>
        public void OnUnitSummoned(UnitState state)
        {
            if (!Active || state == null || state.isSoul != 0) return;
            if (_player != null && _player.Views.TryGetValue(state.unitId, out var view) && view != null)
                view.SetFogHidden(view.OwnerTeam != _myTeam && !IsExposed(view) && !IsExplored(state.position));
        }

        /// <summary>该敌方单位是否处于视野暴露（安柏变奏「全面侦查」，追拍七；追拍八拍板「解除隐身
        /// 应当是清除掉这个buff，因此是所有人可见」）：**持有即对所有人可见**（不按施加者阵营过滤——
        /// 敌方给自己人上暴露，本端同样看得见）。按视图徽章判（UnitView.Buffs=快照权威+ApplyBuffBadge
        /// 命令流增量，施加即生效）</summary>
        private bool IsExposed(UnitView view)
        {
            if (view == null || view.Buffs == null) return false;
            foreach (var b in view.Buffs)
                if (b != null && b.type == (int)BuffType.VisionExposed) return true;
            return false;
        }

        private void ResolveIdentity()
        {
            if (_identityResolved) return;
            var id = _localPlayerIdResolver?.Invoke();
            if (string.IsNullOrEmpty(id)) return;
            _myTeam = _teamOfResolver?.Invoke(id) ?? TeamType.A;
            _identityResolved = true;
        }

        internal static Color32 SurfaceState(float progress, float dissolve)
        {
            progress = Mathf.Clamp01(progress);
            float left = 1f - progress;
            // R 控制雾团疏密，G 保留对战雾底；A 只在规则确认开格之后衰减。
            return new Color32(Byte(progress), Byte(Mathf.Lerp(0.62f, 1f, left * left)), 0,
                Byte(1f - Mathf.SmoothStep(0f, 1f, dissolve)));

            static byte Byte(float value) => (byte)Mathf.RoundToInt(value * 255f);
        }

        private void RefreshPresentation()
        {
            var map = _board.Map;
            float clock = _player.FogVisualTick;
            int revision = _grid?.OpenRevision ?? 0;
            if (_openRevision != revision)
            {
                for (int i = 0; i < _opened.Length; i++)
                {
                    bool open = _grid?.WorkAt(i) == BattleFogExploration.RequiredWork;
                    if (open && !_opened[i] && _openRevision >= 0) _finishAt[i] = clock;
                    _opened[i] = open;
                }
                _openRevision = revision;
                _board.RebuildGrassDecor((x, z) => _opened[z * map.width + x], _player.ViewCamera);
            }

            bool mission = _mode == BattleFogMode.Mission;
            float fraction = Mathf.Clamp01(clock + 1f - (_player.FogSimulation?.CurrentTick ?? 0));
            if (_scans == null) _scans = new BattleFogScanView(_board);
            _scans.Begin();
            for (int i = 0; i < _opened.Length; i++)
            {
                if (_opened[i])
                {
                    float dissolve = _finishAt[i] < 0f ? 1f : Mathf.Clamp01((clock - _finishAt[i]) / DissolveTicks);
                    if (_finishAt[i] >= 0f && dissolve >= 1f) { _finishAt[i] = -1f; _fogMeshDirty = true; }
                    _surface[i] = SurfaceState(1f, dissolve);
                }
                else
                {
                    int work = _grid?.WorkAt(i) ?? 0;
                    int rate = _grid?.RateAt(i) ?? 0;
                    float progress = (work - rate * (1f - fraction)) / BattleFogExploration.RequiredWork;
                    _surface[i] = SurfaceState(progress, 0f);
                    if (rate <= 0) continue;
                    var cell = new BattleCell(i % map.width, i / map.width);
                    if (mission || map.HasTile(cell.x, cell.y)) _scans.Add(cell);
                }
            }
            if (_fogMeshDirty)
            {
                _fogMeshDirty = false;
                _fogCells.Clear();
                for (int i = 0; i < _opened.Length; i++)
                    if (!_opened[i] || _finishAt[i] >= 0f) _fogCells.Add(new BattleCell(i % map.width, i / map.width));
                if (mission) _board.RebuildMissionFog(_fogCells);
                else _board.RebuildSkirmishFog(_fogCells);
            }
            float seconds = clock * BattleMetrics.TickSeconds;
            _board.UpdateFogSurface(_surface, seconds);
            _scans.Draw(_player.ViewCamera, seconds);
        }

        /// <summary>单位隐藏评估（每帧）：敌方单位所在格（视觉位置）未探索=隐藏。走进已探索区现身、
        /// 走进迷雾消失；我方/队友恒可见（SetFogHidden 幂等直通）。视野暴露的敌方不隐藏（追拍七
        /// 「解除隐身并无法隐身」+追拍八「所有人可见」）</summary>
        private void EvaluateUnitHiding()
        {
            var views = _player.Views;
            if (views == null) return;
            foreach (var view in views.Values)
            {
                if (view == null) continue;
                if (view.IsSoulView) { view.SetFogHidden(false); continue; } // 灵魂永不雾隐（决策九十一：地脉视角可见性与雾无关；防御复位）
                bool hidden = view.OwnerTeam != _myTeam
                    && !IsExposed(view) // 视野暴露（追拍八）：解除隐身=所有人可见
                    && !IsExplored(_board.WorldToCell(view.transform.position));
                view.SetFogHidden(hidden);
            }
        }

        /// <summary>资源点隐藏评估（每帧，2026-10-28 返修拍板「摩拉堆在迷雾中应当隐藏」）：未探索格
        /// 堆件整体隐藏——探索过永久可见（探索集单调，与单位口径一致）；采集角色透视=AI 感知层
        /// 豁免（CompanionBrain 采集候选不查探索账本——核心透视 IsUnitVisibleTo 同构），客户端
        /// 渲染无透视（透视≠揭雾：堆可见不揭格）。幂等直通（BattleBoard 侧隐藏态缓存零开销）</summary>
        private void EvaluateResourceNodeVisibility()
        {
            if (_board == null) return;
            _board.ApplyResourceNodeFogVisibility(cell => IsExplored(cell));
        }

        /// <summary>敌方特效门控评估（每帧，追拍二）：注册表内敌方特效按**当前位置**所在格探索态显隐
        /// ——箭矢飞进已探索格即显示、飞回迷雾即隐藏（逐格平滑跟随）；销毁对象 null 探测剪除。
        /// 我方特效不注册（恒显）</summary>
        private void EvaluateProjectileFog()
        {
            if (_projectiles.Count == 0) return;
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                var p = _projectiles[i];
                if (p.Go == null) { _projectiles.RemoveAt(i); continue; } // 已销毁（Destroy 后 Unity null）
                RefreshProjectileFog(p);
            }
        }

        private void RefreshProjectileFog(ProjectileFogGate p)
        {
            var cell = _board.WorldToCell(p.Go.transform.position - p.FogOffset);
            bool hidden = !_identityResolved || (p.OwnerTeam != _myTeam
                && (!_board.Map.HasTile(cell.x, cell.y) || !IsExplored(cell)));
            if (hidden == p.Hidden) return;
            p.Hidden = hidden;
            foreach (var r in p.Renderers)
                if (r != null) r.enabled = !hidden;
        }
    }
}
