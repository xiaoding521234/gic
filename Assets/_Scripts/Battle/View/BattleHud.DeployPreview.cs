using GIC.Data;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private GameObject _deployGhost;
        private SpriteRenderer _deploySilhouette;
        private MeshRenderer _deployFootprint;
        private Material _deployAllowed, _deployDenied, _deployModelMaterial;
        private string _deployTip;
        private UnitConfig.UnitData _deployGhostData;
        private int _deployRequestSequence, _pendingDeployRequest, _deployReplyDeadline;
        private Vector2Int _sentDeployPoint;
        private Vector2Int? _rejectedDeployPoint;

        private void SubmitDeploymentAt(Vector2Int point)
        {
            if (_pendingDeployRequest != 0 || ConstellationConfirmationOpen) return;
            var data = _unitConfig?.GetUnitData((UnitName)_deployAimUnit);
            // 同名角色可能在选点期间登场。此时转入命座确认，不把铺场点击当成升命确认。
            var upgradeTarget = FindUpgradeTarget(data);
            if (upgradeTarget != null)
            {
                EnterCardDeployment(data, upgradeTarget, _playedHandCard);
                return;
            }

            var placement = GetDeployPlacement(point, data);
            if (placement != BattleTerrainRules.Placement.Allowed)
            {
                ShowDeployPlacementTip(placement);
                return;
            }

            if (_constellationSelection == null
                || !_constellationSelection.TryBuildAction(null, _myPlayerId, out var action,
                    (HandCardSource)(_playedHandCard?.source ?? (int)HandCardSource.Unspecified))) return;
            action.deployCell = BattleCell.FromCm(point.x, point.y);
            action.deployAtPoint = true;
            action.deployX = point.x;
            action.deployZ = point.y;
            action.deployRequestId = ++_deployRequestSequence;
            _pendingDeployRequest = action.deployRequestId;
            _sentDeployPoint = point;
            _rejectedDeployPoint = null;
            _deployReplyDeadline = _session.Flow.CurrentTick + BattleMetrics.MaxInputLeadTicks + BattleMetrics.TicksPerSecond;
            SetDeployTip("Battle_DeployPending");
            if (!_session.SubmitAction(action)) RejectDeployPoint();
        }

        private void OnPointDeploymentResolved(ActionData action, bool applied)
        {
            if (action.playerId != _myPlayerId || action.deployRequestId != _pendingDeployRequest) return;
            if (applied) ExitAiming();
            else RejectDeployPoint();
        }

        private void RejectDeployPoint()
        {
            _pendingDeployRequest = 0;
            _rejectedDeployPoint = _sentDeployPoint;
            SetDeployTip("Battle_DeployRejected");
        }

        private bool DeployBodyVisible(Unit unit)
        {
            var id = unit.GetUnitComponent<UnitIdentity>();
            return id != null && (_session.Player.Fog?.IsUnitVisibleAt(id.Team, id.UnitID, _session.Sim.GetPosition(unit)) ?? true);
        }

        private BattleTerrainRules.Placement GetDeployPlacement(Vector2Int point, UnitConfig.UnitData data)
        {
            var snapshot = _session?.Player?.LatestSnapshot;
            if (data == null) return BattleTerrainRules.Placement.Unavailable;
            int cost = _playedHandCard?.source == (int)HandCardSource.PurchasedFreeDeploy
                ? 0 : data.GetEffectiveDeployCost();
            if (data.IsCharacter && IsCharacterHandCoolingDown(snapshot))
                return BattleTerrainRules.Placement.Unavailable;
            var sim = _session?.Sim;
            if (sim != null)
            {
                if (sim.GetMora(_myPlayerId) < cost
                    || !DeployUnitExecutor.PassesBuildingStarGate(sim, _myPlayerId, data)
                    || !DeployUnitExecutor.PassesBuildingLimit(sim, _myPlayerId, data)) return BattleTerrainRules.Placement.Unavailable;
                return DeployUnitExecutor.CheckDeployPoint(sim, _myPlayerId, point, data, DeployBodyVisible);
            }
            if (snapshot == null || _myMora < cost
                || !PassesBuildingStarPreview(data, snapshot) || !PassesBuildingLimitPreview(data, snapshot))
                return BattleTerrainRules.Placement.Unavailable;
            return DeployUnitExecutor.IsDeployPointValid(_board.Map, FogFilteredSnapshot(snapshot), _unitConfig,
                _myPlayerId, point.x, point.y, data) ? BattleTerrainRules.Placement.Allowed : BattleTerrainRules.Placement.Unsupported;
        }

        private void ShowDeployPlacementTip(BattleTerrainRules.Placement placement)
        {
            string key = placement switch
            {
                BattleTerrainRules.Placement.Allowed => "Battle_DeployValid",
                BattleTerrainRules.Placement.OutsideMap => "Battle_DeployEdge",
                BattleTerrainRules.Placement.Unsupported => "Battle_DeployTerrain",
                BattleTerrainRules.Placement.Unstable => "Battle_DeployIce",
                BattleTerrainRules.Placement.Unexplored => "Battle_DeployFog",
                BattleTerrainRules.Placement.OutsideDeployment => "Battle_DeployRange",
                BattleTerrainRules.Placement.Occupied => "Battle_DeployOccupied",
                _ => "Battle_DeployUnavailable",
            };
            SetDeployTip(key);
        }

        private void SetDeployTip(string key)
        {
            if (_deployTip == key) return;
            _deployTip = key;
            SetTip(key);
        }

        private void UpdateDeployGhost()
        {
            if (_state != HudState.Aiming || _deployAimUnit == 0 || CombatInputBlocked || ConstellationConfirmationOpen
                || _camera == null || _board?.Map == null || BrowseUiOpen)
            {
                if (_deployGhost != null) _deployGhost.SetActive(false);
                return;
            }
            if (_pendingDeployRequest != 0 && _session.Flow.CurrentTick >= _deployReplyDeadline) RejectDeployPoint();
            bool pending = _pendingDeployRequest != 0;
            var data = _unitConfig?.GetUnitData((UnitName)_deployAimUnit);
            var point = _sentDeployPoint;
            if (data == null || (!pending && (EventSystem.current?.IsPointerOverGameObject() == true
                || !TryPickBoardCm(Input.mousePosition, out point, out _))))
            {
                if (_deployGhost != null) _deployGhost.SetActive(false);
                SetDeployTip("Battle_TipAimDeploy");
                return;
            }
            if (_deployGhostData != data || _deployGhost == null) CreateDeployGhost(data);
            if (_rejectedDeployPoint.HasValue && _rejectedDeployPoint.Value != point) _rejectedDeployPoint = null;
            var placement = pending ? BattleTerrainRules.Placement.Allowed : GetDeployPlacement(point, data);
            if (pending) SetDeployTip("Battle_DeployPending");
            else if (_rejectedDeployPoint.HasValue) SetDeployTip("Battle_DeployRejected");
            else ShowDeployPlacementTip(placement);
            bool allowed = placement == BattleTerrainRules.Placement.Allowed && !_rejectedDeployPoint.HasValue;
            _deployFootprint.sharedMaterial = allowed ? _deployAllowed : _deployDenied;
            if (_deploySilhouette != null)
                _deploySilhouette.color = new Color(1f, allowed ? 1f : 0.52f, allowed ? 1f : 0.49f, 0.58f);
            if (_deployModelMaterial != null)
                _deployModelMaterial.color = new Color(allowed ? 0.40f : 1f, allowed ? 0.91f : 0.43f,
                    allowed ? 0.70f : 0.37f, 0.44f);
            var world = CmToWorld(point.x, point.y);
            // 预览仍是原来的 XZ 圆，仅抬高面片避免被岸坡切掉。
            world.y = _board.GetVisualSurfaceHeightAtCm(point.x, point.y) + 0.02f;
            _deployGhost.transform.position = world;
            float radius = DeployUnitExecutor.RadiusOf(data) / (float)CellMetrics.ChunkSizeCm;
            float footprintY = _board.GetFootprintHeight(world.x, world.z, radius * 1.07f);
            _deployFootprint.transform.localPosition = Vector3.up * (Mathf.Max(0f, footprintY - world.y) + 0.015f);
            _deployGhost.SetActive(true);
        }

        private void CreateDeployGhost(UnitConfig.UnitData data)
        {
            ClearDeployGhost();
            _deployGhostData = data;
            _deployGhost = new GameObject("DeploymentPreview");
            _deployGhost.transform.SetParent(_highlightRoot != null ? _highlightRoot : _board.transform, false);
            _deployGhost.layer = _board.gameObject.layer;
            _deployAllowed = BattleViewFactory.CreateTransparentUnlitMaterial(new Color(0.28f, 0.96f, 0.60f, 0.97f));
            _deployDenied = BattleViewFactory.CreateTransparentUnlitMaterial(new Color(1f, 0.32f, 0.30f, 0.97f));
            var ring = BattleViewFactory.CreateRing(_deployGhost.transform, "Footprint", _deployAllowed);
            float diameter = 2f * DeployUnitExecutor.RadiusOf(data) / CellMetrics.ChunkSizeCm;
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            ring.transform.localScale = new Vector3(diameter, diameter, 1f);
            ring.layer = _deployGhost.layer;
            _deployFootprint = ring.GetComponent<MeshRenderer>();
            _deployFootprint.sortingOrder = BattleMetrics.AvatarSortingOrder - 1;

            if (data.建筑模型 != null)
            {
                _deployModelMaterial = BattleViewFactory.CreateTransparentUnlitMaterial(Color.white);
                BuildingModelView.Create(_deployGhost.transform, data.建筑模型, data.建筑模型宽度, _deployModelMaterial);
                return;
            }

            var card = new GameObject("Silhouette");
            card.transform.SetParent(_deployGhost.transform, false);
            card.transform.localRotation = Quaternion.Euler(55f, 0f, 0f);
            card.layer = _deployGhost.layer;
            _deploySilhouette = card.AddComponent<SpriteRenderer>();
            var sprite = data.立牌图 != null ? data.立牌图 : data.avatar;
            _deploySilhouette.sprite = sprite;
            _deploySilhouette.sortingOrder = BattleMetrics.AvatarSortingOrder;
            if (sprite == null || sprite.bounds.size.y <= 0.001f) return;
            float height = _session.Player.DeploySpriteHeight(data);
            float scale = height / sprite.bounds.size.y;
            card.transform.localScale = Vector3.one * scale;
            card.transform.localPosition = card.transform.localRotation * new Vector3(
                -sprite.bounds.center.x * scale, -sprite.bounds.min.y * scale, 0f)
                + new Vector3(0f, data.离地高度, data.立牌前移);
        }

        private void ClearDeployGhost()
        {
            if (_deployGhost != null) { _deployGhost.SetActive(false); Destroy(_deployGhost); }
            if (_deployAllowed != null) Destroy(_deployAllowed);
            if (_deployDenied != null) Destroy(_deployDenied);
            if (_deployModelMaterial != null) Destroy(_deployModelMaterial);
            _deployGhost = null;
            _deploySilhouette = null;
            _deployFootprint = null;
            _deployAllowed = _deployDenied = null;
            _deployModelMaterial = null;
            _deployGhostData = null;
            _deployTip = null;
        }
    }
}
