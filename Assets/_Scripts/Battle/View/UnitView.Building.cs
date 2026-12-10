using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    public partial class UnitView
    {
        private static readonly int BuildingSurfaceId = Shader.PropertyToID("_BuildingSurface");
        private static readonly int BuildingSpriteCanvasId = Shader.PropertyToID("_BuildingSpriteCanvas");
        private static readonly int BuildingCornerMaskId = Shader.PropertyToID("_BuildingCornerMask");
        private static readonly int BuildingEmissionMapId = Shader.PropertyToID("_BuildingEmissionMap");
        private static readonly int BuildingLampPowerId = Shader.PropertyToID("_BuildingLampPower");

        private BuildingConstructionVisual _construction;
        private BuildingAssemblyView _assembly;
        private UnitName _buildingKind;
        private readonly List<string> _buildingUpgrades = new List<string>(3);
        private Transform _buildingVfxRoot;
        private Camera _buildingCamera;
        private Func<bool> _buildingVfxVisible;
        private bool _buildingFractured, _buildingCore;
        private bool _hasBuildingLamp;
        private float _buildingLampPower;
        private float _buildingNight, _operationCooldown;
        private int _buildingCornerMask, _buildingVfxSequence;
        private Vector4 _cornerWeights, _cornerTarget;
        private float _buildingWear, _hitTime, _hitStrength, _repairTime, _buildingCueCooldown;
        private Vector3 _buildingPush;

        internal bool IsBuilding { get; private set; }
        internal bool IsBuildingCollapsing { get; private set; }
        internal UnitName BuildingKind => _buildingKind;
        private bool BuildingVisible => !IsFogHidden && !IsDimensionHidden;
        private bool CanPlayBuildingCue => BuildingVisible && !HoldDeathPose && !IsBuildingCollapsing;
        private float BuildingRadius => Mathf.Clamp(Mathf.Max(_cylinderDiameter * 0.60f,
            _buildingModel?.FootprintRadius ?? _avatarDisplayHeight * 0.61f), 0.27f, _buildingCore ? 1.12f : 0.86f);

        internal void ConfigureBuilding(Transform effectsRoot, Camera camera, Func<bool> effectVisibility,
            UnitName kind, bool core, Texture2D emission = null)
        {
            IsBuilding = true;
            _buildingCore = core;
            _buildingKind = kind;
            _buildingVfxRoot = effectsRoot;
            _buildingCamera = camera;
            _buildingVfxVisible = effectVisibility;
            // 发光贴图使用完整立牌画布 UV，不能用紧密打包 sprite 的图集 UV 代替。
            _hasBuildingLamp = emission != null && _avatarSprite != null && _avatarMpb != null
                && emission.width == _avatarSprite.rect.width && emission.height == _avatarSprite.rect.height
                && _avatarRenderer is MeshRenderer
                && _avatarRenderer.sharedMaterial != null && _avatarRenderer.sharedMaterial.HasProperty(BuildingEmissionMapId);
            if (_hasBuildingLamp)
            {
                _avatarMpb.SetTexture(BuildingEmissionMapId, emission);
                _avatarRenderer.SetPropertyBlock(_avatarMpb);
            }
            if (_buildingModel == null && _avatarSpriteFlip != null && _avatarSprite != null && CanUseRect(_avatarSprite))
                _assembly = BuildingAssemblyView.Create(_avatarSpriteFlip, _avatarSprite.bounds, FrostSpriteMaterial,
                    BuildingMotion.Get(kind), gameObject.layer, NextBuildingVfxSeed());
            SetBuildingDamage(_hp, _maxHp);
        }

        /// <summary>建筑窗灯随昼夜点亮；灯光继承施工、损伤、迷雾和维度的立牌状态。</summary>
        public void SetNightEmission(float factor)
        {
            _buildingNight = factor;
            if (_buildingModel != null)
            {
                _buildingModel.SetNightEmission(factor);
                return;
            }
            if (!_hasBuildingLamp || _avatarRenderer == null) return;
            float power = BattleDaylight.LampPower(factor, _construction.Active, _buildingWear, IsBuildingCollapsing || _hp <= 0);
            if (power == _buildingLampPower || (power > 0f && Mathf.Abs(power - _buildingLampPower) < 0.001f)) return;
            _buildingLampPower = power;
            _avatarMpb.SetFloat(BuildingLampPowerId, power);
            _avatarRenderer.SetPropertyBlock(_avatarMpb);
        }

        internal void SetConstructionState(UnitState state, int currentTick, bool fromSnapshot)
        {
            if (!IsBuilding || IsBuildingCollapsing || state == null || HoldDeathPose || state.hp <= 0) return;
            if (_construction.Matches(state.isUnderConstruction, state.constructionStartTick, state.constructionFinishTick)) return;
            var cue = _construction.Sync(state.isUnderConstruction, state.constructionStartTick, state.constructionFinishTick,
                state.constructionStep, currentTick, !fromSnapshot);
            ApplyBuildingSurface(true);
            if (!BuildingVisible) return;
            if (cue == ConstructionCue.Started) EmitBuildingCue(BuildingCue.Foundation);
            // 长时间追拍只校正姿态；正常完工还播放合拢与音效。
            if (cue == ConstructionCue.Completed && currentTick <= state.constructionFinishTick + BattleMetrics.TicksPerSecond)
            {
                _assembly?.Finish();
                EmitBuildingCue(BuildingCue.Complete);
            }
        }

        internal void WakeProtocolCore()
        {
            if (_buildingCore && CanPlayBuildingCue) _assembly?.Finish(wakeCore: true);
        }

        internal void SyncBuildingUpgrades(List<string> upgrades)
        {
            int count = upgrades?.Count ?? 0;
            if (_buildingUpgrades.Count == count)
            {
                int i = 0;
                while (i < count && _buildingUpgrades[i] == upgrades[i]) i++;
                if (i == count) return;
            }
            _buildingUpgrades.Clear();
            if (upgrades != null) foreach (var id in upgrades) RememberBuildingUpgrade(id);
            _assembly?.SetUpgrades(_buildingUpgrades.Count);
        }

        private bool RememberBuildingUpgrade(string id)
        {
            if (string.IsNullOrEmpty(id) || _buildingUpgrades.Contains(id)) return false;
            _buildingUpgrades.Add(id);
            return true;
        }

        internal void PlayBuildingUpgradeCue()
        {
            if (!IsBuilding || !CanPlayBuildingCue || _construction.Active) return;
            _assembly?.Pulse();
            EmitBuildingCue(BuildingCue.Upgrade);
        }

        internal void PlayBuildingOperation(bool summon = false)
        {
            if (!IsBuilding || !CanPlayBuildingCue || _hp <= 0) return;
            // 召唤只由已完工的模拟建筑发出。
            if (!summon && (_construction.Active || _operationCooldown > 0f)) return;
            _operationCooldown = .42f;
            _assembly?.Pulse(summon);
            // Every production beat has a local motion. Only dispatches and landmark effects add accents.
            if (summon || _buildingKind == UnitName.FavoniusBanner || _buildingKind == UnitName.FavoniusCathedral
                || _buildingKind == UnitName.GoodHunter)
                EmitBuildingCue(summon ? BuildingCue.Dispatch : BuildingCue.Operate);
        }

        internal void AdvanceBuildingVisual(float? tick, float deltaSeconds)
        {
            if (!IsBuilding || IsBuildingCollapsing) return;
            _buildingCueCooldown = Mathf.Max(0f, _buildingCueCooldown - deltaSeconds);
            _operationCooldown = Mathf.Max(0f, _operationCooldown - deltaSeconds);
            bool motion = _hitTime > 0f || _repairTime > 0f;
            _hitTime = Mathf.Max(0f, _hitTime - deltaSeconds);
            _repairTime = Mathf.Max(0f, _repairTime - deltaSeconds);
            float before = _construction.Progress;
            bool progressing = _construction.Advance(tick, deltaSeconds);
            if (motion || progressing) ApplyBuildingSurface();
            RefreshBuildingAssembly();
            AdvanceAssembly(deltaSeconds);
            if (!progressing || !CanPlayBuildingCue) return;
            if (_assembly != null)
            {
                float after = _construction.Progress;
                if (after - before >= .13f) return;
                foreach (var part in _assembly.Parts)
                {
                    if (part.id == "base" || part.id == "shell" || before >= part.end || after < part.end) continue;
                    EmitBuildingCue(BuildingCue.Work, point: _assembly.PartJoint(part));
                    break;
                }
            }
            else if (BuildingConstructionVisual.TryGetWorkFace(before, _construction.Progress, out float side))
                EmitBuildingCue(BuildingCue.Work, side: side);
        }

        private float BuildHeight => _construction.BuiltHeight;
        private bool DrawBuildingParts => _assembly != null && !_buildingFractured && !HoldDeathPose && !IsFrozen && _frostAmount <= .001f;

        private void RefreshBuildingAssembly()
        {
            if (_assembly == null) return;
            bool show = DrawBuildingParts && BuildingVisible;
            if (_assembly.IsVisible != show) ApplyRenderables();
        }

        private void AdvanceAssembly(float delta, bool force = false)
        {
            if (_assembly == null) return;
            float hit = _hitTime / .24f;
            _assembly.Advance(delta, _construction.Progress, _buildingNight, _buildingWear,
                hit * hit * _hitStrength, _repairTime / .54f, force);
        }

        private void ApplyBuildingSurface(bool forceLayers = false)
        {
            float repair = _repairTime / 0.54f;
            for (int i = 0; i < 4; i++)
                _cornerWeights[i] = _cornerTarget[i] > 0f ? 1f : Mathf.Min(_cornerWeights[i], repair * repair);
            float hit = _hitTime / 0.24f;
            float height = BuildHeight;
            float flash = _hitStrength * hit * hit;
            if (_assembly != null)
            {
                RefreshBuildingAssembly();
                if (forceLayers) AdvanceAssembly(0f, true);
                // Keep the fallback material in sync. Freeze and unsupported hardware use it.
            }
            if (_buildingModel != null)
            {
                _buildingModel.SetStructurePose(height, Vector3.zero);
                _buildingModel.SetStructureSurface(_buildingWear, repair, flash, _construction.Active);
                return;
            }

            var surface = new Vector4(height, _construction.Active ? 1f : 0f, _buildingWear, repair);
            if (_videoMaterial != null)
            {
                _videoMaterial.SetVector(BuildingSurfaceId, surface);
                _videoMaterial.SetVector(BuildingCornerMaskId, _cornerWeights);
            }
            if (_avatarRenderer != null && _avatarRenderer.sharedMaterial != null
                && _avatarRenderer.sharedMaterial.HasProperty(BuildingSurfaceId))
            {
                _avatarMpb ??= new MaterialPropertyBlock();
                _avatarMpb.SetVector(BuildingSurfaceId, surface);
                _avatarMpb.SetVector(BuildingCornerMaskId, _cornerWeights);
                if (_avatarRenderer is SpriteRenderer && _avatarSprite != null)
                {
                    var bounds = _avatarSprite.bounds;
                    _avatarMpb.SetVector(BuildingSpriteCanvasId, new Vector4(bounds.min.x, bounds.min.y,
                        1f / Mathf.Max(0.001f, bounds.size.x), 1f / Mathf.Max(0.001f, bounds.size.y)));
                }
                _avatarRenderer.SetPropertyBlock(_avatarMpb);
            }
            // A short warm flash, not a long all-red tint. Frost/corpse/dissolve retain their own tint authority.
            if (!IsFrozen && !HoldDeathPose)
                ApplyAvatarTint(Color.Lerp(Color.white, new Color(1f, 0.63f, 0.40f, 1f), flash * 0.46f));
        }

        private Vector3 BuildingFloor(float radius)
        {
            var pos = transform.position;
            float ground = _groundBoard != null && _groundBoard.Map != null
                ? _groundBoard.GetFootprintHeight(pos.x, pos.z, radius) : pos.y;
            pos.y = Mathf.Max(pos.y, ground) + 0.025f;
            return pos;
        }

        private BuildingEffectSite EffectSite()
            => new BuildingEffectSite(_buildingVfxRoot, gameObject.layer, BuildingFloor(BuildingRadius), BuildingRadius, _buildingVfxVisible);

        private void EmitBuildingCue(BuildingCue cue, float strength = 1f, float side = 0f, Vector3? point = null)
        {
            var site = EffectSite();
            var origin = site.Floor;
            if (cue == BuildingCue.Work || cue == BuildingCue.Complete)
            {
                origin = _buildingModel != null ? _buildingModel.WorkFrontPoint(side) : (_tiltGroup ?? transform).TransformPoint(
                    new Vector3(site.Radius * side, _avatarDisplayHeight * BuildHeight * 0.91f, -0.025f));
                origin.y = Mathf.Max(site.Floor.y, origin.y);
            }
            if (cue == BuildingCue.Hit) origin += Vector3.up * Mathf.Max(0.07f, _avatarDisplayHeight * BuildHeight * 0.58f)
                - _buildingPush * (site.Radius * 0.37f);
            if (cue == BuildingCue.Repair) origin += Vector3.up * (_avatarDisplayHeight * BuildHeight * 0.28f);
            if (cue == BuildingCue.Operate || cue == BuildingCue.Dispatch || cue == BuildingCue.Upgrade)
                origin = _assembly != null ? _assembly.FeaturePoint : site.Floor + Vector3.up * (_avatarDisplayHeight * .56f);
            Color accent = _buildingKind == UnitName.FavoniusCathedral ? new Color(.98f, .82f, .54f)
                : _buildingKind == UnitName.AlchemyWorkshop || _buildingCore ? new Color(.38f, .93f, .87f)
                : _buildingKind == UnitName.FavoniusBanner ? new Color(.47f, .76f, .98f) : new Color(1f, .72f, .41f);
            BuildingSiteVfx.Spawn(site, cue, point ?? origin, _buildingPush, strength, NextBuildingVfxSeed(), _buildingCamera, accent);
            BuildingFoley.Play(cue, _buildingKind, strength);
        }

        private int NextBuildingVfxSeed()
        {
            // A stable, local sequence; neither simulation RNG nor UnityEngine.Random is touched.
            unchecked
            {
                int hash = 17;
                if (UnitId != null) foreach (char c in UnitId) hash = hash * 31 + c;
                return hash ^ (++_buildingVfxSequence * 7919);
            }
        }

        private void SetBuildingDamage(int hp, int maxHp, int appliedDelta = 0)
        {
            if (!IsBuilding || IsBuildingCollapsing) return;
            int nextMask = hp <= 0 && appliedDelta < 0 ? _buildingCornerMask : BuildingConstructionVisual.CornerMask(hp, maxHp);
            int added = nextMask & ~_buildingCornerMask;
            int repaired = _buildingCornerMask & ~nextMask;
            float wear = maxHp > 0 ? 1f - Mathf.Clamp01(hp / (float)maxHp) : 0f;
            bool changed = nextMask != _buildingCornerMask || !Mathf.Approximately(_buildingWear, wear);
            _buildingCornerMask = nextMask;
            _cornerTarget = BuildingFractureView.MaskVector(nextMask);
            _buildingWear = wear;
            if (appliedDelta < 0)
            {
                if (_assembly == null && CanPlayBuildingCue && added != 0 && hp > 0 && TryGetFractureSource(out var source))
                    BuildingFractureView.Spawn(EffectSite(), source, added, false, _buildingPush, NextBuildingVfxSeed());
            }
            else if (appliedDelta > 0 && CanPlayBuildingCue)
            {
                if (_repairTime <= 0f || repaired != 0) _repairTime = 0.54f;
                if (repaired != 0 || _buildingCueCooldown <= 0f)
                {
                    EmitBuildingCue(BuildingCue.Repair);
                    _buildingCueCooldown = 0.16f;
                }
            }
            else if (repaired != 0) _cornerWeights = _cornerTarget; // 初始化或上限变化不播修复。
            if (changed || appliedDelta != 0) ApplyBuildingSurface(true);
        }

        internal void PlayBuildingHit(Vector3 push, int damage, bool critical, bool shedDebris)
        {
            if (!IsBuilding || !CanPlayBuildingCue) return;
            push.y = 0f;
            _buildingPush = push.sqrMagnitude > 0.0001f ? push.normalized : transform.right;
            _hitTime = 0.24f;
            _hitStrength = Mathf.Lerp(0.28f, 1f, Mathf.Clamp01(damage / Mathf.Max(1f, _maxHp) * 3f + (critical ? 0.32f : 0f)));
            ApplyBuildingSurface(true);
            if (!shedDebris || _buildingCueCooldown > 0f) return;
            EmitBuildingCue(BuildingCue.Hit, _hitStrength);
            _buildingCueCooldown = 0.12f;
        }

        internal bool BeginBuildingCollapse()
        {
            if (!IsBuilding || IsBuildingCollapsing) return false;
            IsBuildingCollapsing = true;
            if (BuildingVisible)
            {
                bool hasSource = (_assembly != null && _assembly.TryGetFractureSource(out var source)) || TryGetFractureSource(out source);
                bool textured = hasSource && BuildingFractureView.Spawn(EffectSite(), source, 0, true, _buildingPush, NextBuildingVfxSeed());
                EmitBuildingCue(BuildingCue.Collapse, textured ? 1f : 2f);
            }
            _buildingFractured = true;
            ApplyRenderables();
            return true;
        }

        private bool TryGetFractureSource(out BuildingFractureSource source)
        {
            source = default;
            if (_buildingModel != null) return false;
            source.VisibleHeight = BuildHeight;
            source.DamageCorners = _cornerWeights;
            source.UvRect = new Vector4(0f, 0f, 1f, 1f);
            if (_videoVisible && _videoMaterial != null && _videoMaterial.mainTexture is RenderTexture frame
                && frame.IsCreated() && _avatarVideoFlip != null)
            {
                source.Texture = frame;
                source.Material = _videoMaterial;
                source.PackedAlpha = _surfacePacked;
                source.Corners = new Vector3[4];
                for (int i = 0; i < 4; i++) source.Corners[i] = _avatarVideoFlip.TransformPoint(QuadCornerOffsets[i]);
                return true;
            }
            // A tightly packed/rotated sprite is kept safe by using only generic site debris.
            if (!CanUseRect(_avatarSprite) || _avatarSpriteFlip == null || FrostSpriteMaterial == null) return false;
            var texture = _avatarSprite.texture;
            if (texture == null || texture.width <= 0 || texture.height <= 0) return false;
            var rect = _avatarSprite.textureRect;
            source.Texture = texture;
            source.Material = FrostSpriteMaterial;
            source.UvRect = new Vector4(rect.x / texture.width, rect.y / texture.height,
                rect.width / texture.width, rect.height / texture.height);
            var min = (_avatarSprite.textureRectOffset - _avatarSprite.pivot) / _avatarSprite.pixelsPerUnit;
            var max = min + rect.size / _avatarSprite.pixelsPerUnit;
            source.Corners = new[]
            {
                _avatarSpriteFlip.TransformPoint(new Vector3(min.x, min.y, 0f)),
                _avatarSpriteFlip.TransformPoint(new Vector3(max.x, min.y, 0f)),
                _avatarSpriteFlip.TransformPoint(new Vector3(max.x, max.y, 0f)),
                _avatarSpriteFlip.TransformPoint(new Vector3(min.x, max.y, 0f)),
            };
            return true;
        }

        private void ClampBuildingPickHeight(Vector3[] corners)
        {
            if (!_construction.Active) return;
            float height = _assembly != null && _assembly.IsVisible ? Mathf.Clamp(_assembly.CanvasTop, .12f, 1f) : BuildHeight;
            corners[2] = Vector3.Lerp(corners[1], corners[2], height);
            corners[3] = Vector3.Lerp(corners[0], corners[3], height);
        }
    }
}
