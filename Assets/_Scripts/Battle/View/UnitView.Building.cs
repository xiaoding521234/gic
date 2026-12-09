using System;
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
        private Transform _buildingVfxRoot, _buildingPivot;
        private Camera _buildingCamera;
        private Func<bool> _buildingVfxVisible;
        private bool _buildingFractured, _buildingCore;
        private bool _hasBuildingLamp;
        private float _buildingLampPower;
        private int _buildingCornerMask, _buildingVfxSequence;
        private Vector4 _cornerWeights, _cornerTarget;
        private float _buildingWear, _hitTime, _hitStrength, _repairTime, _buildingCueCooldown;
        private Vector3 _buildingPush;

        internal bool IsBuilding { get; private set; }
        internal bool IsBuildingCollapsing { get; private set; }
        internal bool HasModelCollapse => IsBuildingCollapsing && !_buildingFractured && _buildingModel != null;
        private bool BuildingVisible => !IsFogHidden && !IsDimensionHidden;
        private bool CanPlayBuildingCue => BuildingVisible && !HoldDeathPose && !IsBuildingCollapsing;
        private float BuildingRadius => Mathf.Clamp(Mathf.Max(_cylinderDiameter * 0.60f,
            _buildingModel?.FootprintRadius ?? _avatarDisplayHeight * 0.61f), 0.27f, _buildingCore ? 1.12f : 0.86f);

        internal void ConfigureBuilding(Transform effectsRoot, Camera camera, Func<bool> effectVisibility,
            bool core, Texture2D emission = null)
        {
            IsBuilding = true;
            _buildingCore = core;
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
            SetBuildingDamage(_hp, _maxHp);
        }

        /// <summary>建筑窗灯随昼夜点亮；灯光继承施工、损伤、迷雾和维度的立牌状态。</summary>
        public void SetNightEmission(float factor)
        {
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
            var cue = _construction.Sync(state.isUnderConstruction, state.constructionStartTick, state.constructionFinishTick,
                state.constructionStep, currentTick, !fromSnapshot);
            ApplyBuildingSurface();
            if (!BuildingVisible) return;
            if (cue == ConstructionCue.Started) EmitBuildingCue(BuildingCue.Foundation);
            if (cue == ConstructionCue.Completed) EmitBuildingCue(BuildingCue.Complete);
        }

        internal void AdvanceBuildingVisual(float? tick, float deltaSeconds)
        {
            if (!IsBuilding || IsBuildingCollapsing) return;
            _buildingCueCooldown = Mathf.Max(0f, _buildingCueCooldown - deltaSeconds);
            bool motion = _hitTime > 0f || _repairTime > 0f;
            _hitTime = Mathf.Max(0f, _hitTime - deltaSeconds);
            _repairTime = Mathf.Max(0f, _repairTime - deltaSeconds);
            float before = _construction.Progress;
            bool progressing = _construction.Advance(tick, deltaSeconds);
            if (motion || progressing) ApplyBuildingSurface();
            if (progressing && CanPlayBuildingCue
                && BuildingConstructionVisual.TryGetWorkFace(before, _construction.Progress, out float side))
                EmitBuildingCue(BuildingCue.Work, side: side);
        }

        private float BuildHeight => _construction.BuiltHeight;

        private void ApplyBuildingSurface()
        {
            float repair = _repairTime / 0.54f;
            for (int i = 0; i < 4; i++)
                _cornerWeights[i] = _cornerTarget[i] > 0f ? 1f : Mathf.Min(_cornerWeights[i], repair * repair);
            float hit = _hitTime / 0.24f;
            Vector3 axis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, _buildingPush));
            Vector3 lean = axis * (_hitStrength * 9f * hit * Mathf.Sin((1f - hit) * 9.5f));
            float height = BuildHeight;
            float flash = _hitStrength * hit * hit;
            if (_buildingModel != null)
            {
                _buildingModel.SetStructurePose(height, lean);
                _buildingModel.SetStructureSurface(_buildingWear, repair, flash, _construction.Active);
                return;
            }

            if (_buildingPivot != null) _buildingPivot.localRotation = Quaternion.Euler(lean);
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

        private void EmitBuildingCue(BuildingCue cue, float strength = 1f, float side = 0f)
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
            BuildingSiteVfx.Spawn(site, cue, origin, _buildingPush, strength, NextBuildingVfxSeed(), _buildingCamera);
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

        private void SetBuildingDamage(int hp, int maxHp, int appliedDelta = 0, Vector3 push = default, bool critical = false)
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
                PlayBuildingHit(push, Mathf.Abs(appliedDelta), critical, hp > 0);
                if (CanPlayBuildingCue && added != 0 && hp > 0 && TryGetFractureSource(out var source))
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
            else if (repaired != 0) _cornerWeights = _cornerTarget; // Silent snapshot correction.
            if (changed || appliedDelta != 0) ApplyBuildingSurface();
        }

        internal void PlayBuildingHit(Vector3 push, int damage, bool critical, bool shedDebris)
        {
            if (!IsBuilding || !CanPlayBuildingCue) return;
            push.y = 0f;
            _buildingPush = push.sqrMagnitude > 0.0001f ? push.normalized : transform.right;
            _hitTime = 0.24f;
            _hitStrength = Mathf.Lerp(0.28f, 1f, Mathf.Clamp01(damage / Mathf.Max(1f, _maxHp) * 3f + (critical ? 0.32f : 0f)));
            if (_buildingModel == null && _buildingPivot == null && _tiltGroup != null)
            {
                _buildingPivot = new GameObject("Building impact pivot") { layer = gameObject.layer }.transform;
                _buildingPivot.SetParent(transform, false);
                _tiltGroup.SetParent(_buildingPivot, false);
            }
            ApplyBuildingSurface();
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
                // Keep large-event slots for the actual frame slices before emitting secondary dust and grit.
                if (TryGetFractureSource(out var source))
                    BuildingFractureView.Spawn(EffectSite(), source, 0, true, _buildingPush, NextBuildingVfxSeed());
                EmitBuildingCue(BuildingCue.Collapse);
            }
            if (_buildingModel != null && BuildingVisible) BeginDeathDissolve();
            else
            {
                _buildingFractured = true;
                ApplyRenderables();
            }
            return true;
        }

        internal void SetModelCollapse(float phase)
        {
            // First the roof pitches; then the bottom gives and the whole silhouette settles into the dust.
            float pitch = Mathf.SmoothStep(0f, 1f, phase / 0.68f);
            float drop = Mathf.Clamp01((phase - 0.10f) / 0.90f);
            var push = _buildingPush.sqrMagnitude > 0.001f ? _buildingPush : transform.right;
            var axis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, push));
            _buildingModel.SetStructurePose(BuildHeight * (1f - 0.90f * drop * drop), axis * (pitch * 29f));
            _buildingModel.SetStructureSurface(1f, 0f, 0f, false, 1f - pitch);
            SetDissolveAlpha(Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.49f, 1f, phase)));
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
            corners[2] = Vector3.Lerp(corners[1], corners[2], BuildHeight);
            corners[3] = Vector3.Lerp(corners[0], corners[3], BuildHeight);
        }
    }
}
