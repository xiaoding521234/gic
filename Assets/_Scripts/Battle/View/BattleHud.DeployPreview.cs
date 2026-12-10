using GIC.Data;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace GIC.Battle
{
    public partial class BattleHud
    {
        private GameObject _deployGhost;
        private SpriteRenderer _deploySilhouette;
        private MeshRenderer _deployFootprint;
        private Material _deployAllowed, _deployDenied, _deployPending, _deployModelMaterial;
        private MeshFilter _deployBlueprint;
        private static readonly Mesh[] BlueprintMeshes = new Mesh[3];
        private bool _deployFromDrag;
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
            if (_deployFromDrag)
            {
                ExitAiming();
                ShowDeploymentToast("Battle_DeployRejected");
                return;
            }
            SetDeployTip("Battle_DeployRejected");
        }

        private bool DeployBodyVisible(Unit unit)
        {
            var id = unit.GetUnitComponent<UnitIdentity>();
            return id != null && (_session.Player.Fog?.IsUnitVisibleAt(id.Team, id.UnitID, _session.Sim.GetPosition(unit)) ?? true);
        }

        private BattleTerrainRules.Placement GetDeployPlacement(Vector2Int point, UnitConfig.UnitData data, int? previewCost = null)
        {
            var snapshot = _session?.Player?.LatestSnapshot;
            if (data == null) return BattleTerrainRules.Placement.Unavailable;
            int cost = previewCost ?? (_playedHandCard?.source == (int)HandCardSource.PurchasedFreeDeploy
                ? 0 : data.GetEffectiveDeployCost());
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
            => SetDeployTip(DeployPlacementKey(placement));

        private static string DeployPlacementKey(BattleTerrainRules.Placement placement)
        {
            return placement switch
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
        }

        private void SetDeployTip(string key)
        {
            if (_deployTip == key) return;
            _deployTip = key;
            SetTip(key);
        }

        private void UpdateDeployGhost()
        {
            if (!CombatInputBlocked && !PopupOpen && _camera != null && _board?.Map != null && TryUpdateBuildingDragGhost()) return;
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
            if (_rejectedDeployPoint.HasValue && _rejectedDeployPoint.Value != point) _rejectedDeployPoint = null;
            var placement = pending ? BattleTerrainRules.Placement.Allowed : GetDeployPlacement(point, data);
            if (pending) SetDeployTip("Battle_DeployPending");
            else if (_rejectedDeployPoint.HasValue) SetDeployTip("Battle_DeployRejected");
            else ShowDeployPlacementTip(placement);
            bool allowed = placement == BattleTerrainRules.Placement.Allowed && !_rejectedDeployPoint.HasValue;
            PaintDeployPreview(data, point, allowed, pending);
        }

        private bool TryUpdateBuildingDragGhost()
        {
            UnitConfig.UnitData data = null;
            Vector2 screen = default;
            int? previewCost = null;
            var offer = CanUseBuildingShop ? _shopView.Dragged : null;
            if (offer?.IsGoods == true && offer.card.cardType == CardType.Unit)
            {
                screen = _shopView.DragScreenPoint;
                if (!_shopView.Contains(screen, null) && !IsPointerNearHand(CanvasRect, screen))
                {
                    data = _unitConfig?.GetUnitData(offer.card.AsUnitName());
                    previewCost = offer.cost;
                }
            }
            else if (_handDrag?.slot?.isUnit == true && _handDrag.lifted && _handDrag.inPlayZone)
            {
                data = _unitConfig?.GetUnitData((UnitName)_handDrag.slot.unitValue);
                screen = _handDrag.pointer;
                if (_handDrag.slot.source == (int)HandCardSource.PurchasedFreeDeploy) previewCost = 0;
            }
            if (data == null || data.unitType != UnitType.Building || !TryPickBoardCm(screen, out var point, out _)) return false;
            var placement = GetDeployPlacement(point, data, previewCost);
            if (_handDrag?.lifted == true) ShowDeployPlacementTip(placement);
            PaintDeployPreview(data, point, placement == BattleTerrainRules.Placement.Allowed, false);
            return true;
        }

        private void PaintDeployPreview(UnitConfig.UnitData data, Vector2Int point, bool allowed, bool pending)
        {
            if (_deployGhostData != data || _deployGhost == null) CreateDeployGhost(data);
            _deployFootprint.sharedMaterial = !allowed ? _deployDenied : pending && _deployPending != null ? _deployPending : _deployAllowed;
            if (_deployBlueprint != null)
            {
                _deployBlueprint.sharedMesh = BlueprintMesh(!allowed ? 0 : pending ? 1 : 2);
                _deployBlueprint.transform.localRotation = Quaternion.Euler(0f, pending ? Time.unscaledTime * 34f : 0f, 0f);
            }
            if (_deploySilhouette != null)
                _deploySilhouette.color = _deployBlueprint != null
                    ? !allowed ? new Color(1f,.57f,.50f,.37f) : pending ? new Color(1f,.86f,.64f,.54f) : new Color(.68f,.93f,1f,.54f)
                    : new Color(1f, allowed ? 1f : 0.52f, allowed ? 1f : 0.49f, 0.58f);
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
            float diameter = 2f * DeployUnitExecutor.RadiusOf(data) / CellMetrics.ChunkSizeCm;
            GameObject ring;
            if (data.unitType == UnitType.Building)
            {
                _deployPending = BattleViewFactory.CreateTransparentUnlitMaterial(new Color(1f,.74f,.38f,.88f));
                _deployAllowed.color = new Color(.55f,.94f,1f,.94f);
                ring = new GameObject("Building survey", typeof(MeshFilter), typeof(MeshRenderer));
                ring.transform.SetParent(_deployGhost.transform, false);
                ring.transform.localScale = Vector3.one * diameter;
                _deployBlueprint = ring.GetComponent<MeshFilter>();
                _deployBlueprint.sharedMesh = BlueprintMesh(2);
            }
            else
            {
                ring = BattleViewFactory.CreateRing(_deployGhost.transform, "Footprint", _deployAllowed);
                ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
                ring.transform.localScale = new Vector3(diameter, diameter, 1f);
            }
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
            card.transform.localRotation = data.unitType == UnitType.Building
                ? BattleViewFactory.StandeeFacing(_camera.GetComponent<Camera>() ?? _session.Player.ViewCamera) * Quaternion.Euler(55f, 0f, 0f)
                : Quaternion.Euler(55f, 0f, 0f);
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
            if (_deployPending != null) Destroy(_deployPending);
            if (_deployModelMaterial != null) Destroy(_deployModelMaterial);
            _deployGhost = null;
            _deploySilhouette = null;
            _deployFootprint = null;
            _deployBlueprint = null;
            _deployPending = null;
            _deployAllowed = _deployDenied = null;
            _deployModelMaterial = null;
            _deployGhostData = null;
            _deployTip = null;
        }

        private static Mesh BlueprintMesh(int state)
        {
            if (BlueprintMeshes[state] != null) return BlueprintMeshes[state];
            var points = new List<Vector3>(156);
            var indices = new List<int>(234);
            const int steps = 40;
            for (int i = 0; i < steps; i++)
            {
                if (state == 0 && i % 10 >= 4 || state == 1 && i % 10 >= 7) continue;
                float a = i * Mathf.PI * 2f / steps, b = (i + 1) * Mathf.PI * 2f / steps;
                Line(new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * .483f, new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * .483f, .018f);
            }
            if (state == 0)
            {
                Line(new Vector2(-.12f, -.12f), new Vector2(.12f, .12f), .028f);
                Line(new Vector2(-.12f, .12f), new Vector2(.12f, -.12f), .028f);
            }
            else for (int i = 0; i < 4; i++)
            {
                float a = Mathf.PI * (.25f + .5f * i);
                var axis = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                Line(axis * .39f, axis * .53f, .024f);
            }
            var mesh = new Mesh { name = "Building survey " + state };
            mesh.SetVertices(points);
            mesh.SetTriangles(indices, 0);
            mesh.UploadMeshData(true);
            return BlueprintMeshes[state] = mesh;

            void Line(Vector2 a, Vector2 b, float width)
            {
                var d = (b - a).normalized;
                Vector2 side = new Vector2(-d.y, d.x) * (width * .5f);
                int k = points.Count;
                Add(a - side); Add(a + side); Add(b + side); Add(b - side);
                indices.Add(k); indices.Add(k + 1); indices.Add(k + 2);
                indices.Add(k); indices.Add(k + 2); indices.Add(k + 3);
            }
            void Add(Vector2 p) => points.Add(new Vector3(p.x,0f,p.y));
        }
    }
}
