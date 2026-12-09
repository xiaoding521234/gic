using UnityEngine;

namespace GIC.Battle
{
    public partial class UnitView
    {
        private static readonly int ConstructionEnabledId = Shader.PropertyToID("_ConstructionEnabled");
        private static readonly int ConstructionGroundYId = Shader.PropertyToID("_ConstructionGroundY");
        private static readonly int BuildingCornerMaskId = Shader.PropertyToID("_BuildingCornerMask");
        private static readonly int BuildingCornerSizeId = Shader.PropertyToID("_BuildingCornerSize");

        private Transform _constructionLift;
        private bool _buildingPaperdoll;
        private bool _buildingFractured;
        private float _constructionRiseDistance = 1f;
        private float _constructionProgress = 1f;
        private float _constructionFrom = 1f;
        private float _constructionElapsed;
        private float _constructionDuration;
        private bool _constructionAnimating;
        private bool _constructionEverAnimated;
        private int _buildingCornerMask;
        private int _buildingVfxSequence;

        /// <summary>是否为已接管施工/破碎表现的 2D 建筑；3D 建筑和普通单位恒为 false。</summary>
        public bool IsBuildingPaperdoll => _buildingPaperdoll && _buildingModel == null;

        /// <summary>
        /// 同步施工快照。fromSnapshot=false 用于实时 Summon，可从当前进度渐升；快照/重连传 true，
        /// 未播放过实时动画时直接显示当前进度，绝不补播完整动画。完成后立即落到完工姿态。
        /// 此入口同时无损血事件地校准缺角，快照不会重复生成碎片。
        /// </summary>
        public void SetConstructionState(UnitState state, int currentTick, bool fromSnapshot = true)
        {
            if (state == null || _buildingModel != null || _buildingFractured) return;
            if (!_buildingPaperdoll) _buildingPaperdoll = true;
            if (state.constructionFinishTick <= state.constructionStartTick || state.constructionFinishTick <= 0) return;
            EnsureConstructionLift();

            float authoritative = ConstructionProgress(state.isUnderConstruction, currentTick,
                state.constructionStartTick, state.constructionFinishTick, state.constructionStep);
            if (!state.isUnderConstruction)
            {
                _constructionAnimating = false;
                _constructionProgress = 1f;
            }
            else if (fromSnapshot && !_constructionEverAnimated)
            {
                _constructionAnimating = false;
                _constructionProgress = authoritative;
            }
            else
            {
                if (!_constructionEverAnimated) _constructionProgress = authoritative;
                _constructionEverAnimated = true;
                _constructionAnimating = true;
                _constructionFrom = _constructionProgress; // 每秒快照只校准速度，不回退或重播已显示部分。
                _constructionElapsed = 0f;
                _constructionDuration = Mathf.Max(0.1f,
                    (state.constructionFinishTick - currentTick) * BattleMetrics.TickSeconds);
            }

            SetBuildingDamage(state.hp, state.maxHp, spawnFragments: false);
            ApplyConstructionVisual();
        }

        /// <summary>
        /// 同步建筑血量对应的 75%/50%/25% 缺角。实时伤害在 ApplyHpDelta 后传 spawnFragments=true；
        /// 相同血量重复调用幂等。快照通常由 SetConstructionState 内部调用，不额外生成碎片。
        /// </summary>
        public void SetBuildingDamage(int hp, int maxHp, bool spawnFragments = true)
        {
            if (!IsBuildingPaperdoll || _buildingFractured) return;
            int nextMask = BuildingCornerMaskForHealth(hp, maxHp);
            int addedMask = nextMask & ~_buildingCornerMask;
            _buildingCornerMask = nextMask;
            ApplyBuildingCornerMask();
            if (!spawnFragments || addedMask == 0 || IsFogHidden || IsDimensionHidden) return;
            if (!TryGetFractureSource(out var source)) return;
            BuildingFractureView.SpawnCorners(source, addedMask, NextBuildingVfxSeed(addedMask));
        }

        /// <summary>
        /// 摧毁 2D 建筑立牌并隐藏原面片。返回 true 表示碎片 VFX 已接管，原视图可继续既有消散清理；
        /// 非建筑、3D 模型、无可切片纹理或重复调用返回 false，调用方保留旧死亡行为。
        /// </summary>
        public bool PlayBuildingDestruction()
        {
            if (!IsBuildingPaperdoll || _buildingFractured || IsFogHidden || IsDimensionHidden) return false;
            if (!TryGetFractureSource(out var source)) return false;
            var vfx = BuildingFractureView.SpawnDestruction(source, NextBuildingVfxSeed(15));
            if (vfx == null) return false;

            _buildingFractured = true;
            _constructionAnimating = false;
            ApplyRenderables();
            UpdateVideoPlayback();
            return true;
        }

        private int NextBuildingVfxSeed(int salt)
        {
            int identity = UnitId != null ? UnitId.GetHashCode() : 0;
            int sequence = ++_buildingVfxSequence;
            return unchecked(identity ^ (sequence * 397) ^ (salt * 7919));
        }

        private void EnsureConstructionLift()
        {
            if (_constructionLift != null || _tiltGroup == null) return;
            float top = transform.position.y + _avatarDisplayHeight;
            if (_avatarRenderer != null) top = Mathf.Max(top, _avatarRenderer.bounds.max.y);
            if (_videoRenderer != null) top = Mathf.Max(top, _videoRenderer.bounds.max.y);
            _constructionRiseDistance = Mathf.Max(0.1f, top - transform.position.y + 0.05f);

            var lift = new GameObject("BuildingConstructionLift").transform;
            lift.SetParent(transform, false);
            lift.localPosition = Vector3.zero;
            lift.localRotation = Quaternion.identity;
            _constructionLift = lift;
            // 新容器初始与 root 同变换，保留 AvatarTilt 的后倾、悬浮和前移参数。
            _tiltGroup.SetParent(_constructionLift, false);
        }

        private void AdvanceConstruction()
        {
            if (!IsBuildingPaperdoll || _buildingFractured) return;
            if (_constructionAnimating)
            {
                _constructionElapsed += Time.deltaTime;
                float t = Mathf.Clamp01(_constructionElapsed / Mathf.Max(0.01f, _constructionDuration));
                _constructionProgress = Mathf.Lerp(_constructionFrom, 1f, t);
                if (t >= 1f) _constructionAnimating = false;
            }
            ApplyConstructionVisual();
        }

        private void ApplyConstructionVisual()
        {
            if (!IsBuildingPaperdoll || _constructionLift == null || _buildingFractured) return;
            float sink = (1f - Mathf.Clamp01(_constructionProgress)) * _constructionRiseDistance;
            // 显式使用世界 Y，不把下沉量写进 AvatarTilt 的 localY，因而与 billboard/后倾完全解耦。
            _constructionLift.position = transform.position + Vector3.down * sink;
            float groundY = transform.position.y - 0.002f;
            if (_videoMaterial != null)
            {
                _videoMaterial.SetFloat(ConstructionEnabledId, 1f);
                _videoMaterial.SetFloat(ConstructionGroundYId, groundY);
            }
            if (_avatarRenderer == null) return;
            _avatarMpb ??= new MaterialPropertyBlock();
            _avatarMpb.SetFloat(ConstructionEnabledId, 1f);
            _avatarMpb.SetFloat(ConstructionGroundYId, groundY);
            _avatarRenderer.SetPropertyBlock(_avatarMpb);
        }

        private void ApplyBuildingCornerMask()
        {
            var mask = BuildingFractureView.MaskVector(_buildingCornerMask);
            if (_videoMaterial != null)
            {
                _videoMaterial.SetVector(BuildingCornerMaskId, mask);
                _videoMaterial.SetFloat(BuildingCornerSizeId, BuildingFractureView.CornerSize);
            }
            if (_avatarRenderer == null) return;
            _avatarMpb ??= new MaterialPropertyBlock();
            _avatarMpb.SetVector(BuildingCornerMaskId, mask);
            _avatarMpb.SetFloat(BuildingCornerSizeId, BuildingFractureView.CornerSize);
            _avatarRenderer.SetPropertyBlock(_avatarMpb);
        }

        private bool TryGetFractureSource(out BuildingFractureSource source)
        {
            source = new BuildingFractureSource
            {
                GroundY = transform.position.y,
                CornerMask = _buildingCornerMask,
                Tint = Color.white,
                UvRect = new Vector4(0f, 0f, 1f, 1f),
            };

            if (_videoVisible && _videoRenderer != null && _videoMaterial != null
                && _videoMaterial.mainTexture is RenderTexture && _avatarVideoFlip != null)
            {
                source.Texture = _videoMaterial.mainTexture;
                source.Material = _videoMaterial;
                source.IsVideo = true;
                source.PackedAlpha = _surfacePacked;
                source.Rotation = _avatarVideoFlip.rotation;
                source.Corners = new Vector3[4];
                for (int i = 0; i < 4; i++) source.Corners[i] = _avatarVideoFlip.TransformPoint(QuadCornerOffsets[i]);
                return true;
            }

            if (_avatarSprite == null || _avatarSpriteFlip == null || FrostSpriteMaterial == null) return false;
            var texture = _avatarSprite.texture;
            if (texture == null || texture.width <= 0 || texture.height <= 0) return false;
            var rect = _avatarSprite.textureRect;
            source.Texture = texture;
            source.Material = FrostSpriteMaterial;
            source.UvRect = new Vector4(rect.x / texture.width, rect.y / texture.height,
                rect.width / texture.width, rect.height / texture.height);
            source.Rotation = _avatarSpriteFlip.rotation;
            source.Corners = new Vector3[4];
            var bounds = _avatarSprite.bounds;
            var center = bounds.center;
            var extents = bounds.extents;
            source.Corners[0] = _avatarSpriteFlip.TransformPoint(new Vector3(center.x - extents.x, center.y - extents.y, 0f));
            source.Corners[1] = _avatarSpriteFlip.TransformPoint(new Vector3(center.x + extents.x, center.y - extents.y, 0f));
            source.Corners[2] = _avatarSpriteFlip.TransformPoint(new Vector3(center.x + extents.x, center.y + extents.y, 0f));
            source.Corners[3] = _avatarSpriteFlip.TransformPoint(new Vector3(center.x - extents.x, center.y + extents.y, 0f));
            return true;
        }

        internal static float ConstructionProgress(bool underConstruction, int currentTick,
            int startTick, int finishTick, int step)
        {
            if (!underConstruction && (step >= 10 || currentTick >= finishTick)) return 1f;
            if (finishTick > startTick)
                return Mathf.Clamp01((currentTick - startTick) / (float)(finishTick - startTick));
            return Mathf.Clamp01(step / 10f);
        }

        internal static int BuildingCornerMaskForHealth(int hp, int maxHp)
        {
            if (maxHp <= 0) return 0;
            long current = System.Math.Max(0, hp), maximum = maxHp;
            int mask = 0;
            if (current * 4 <= maximum * 3) mask |= 1;
            if (current * 2 <= maximum) mask |= 2;
            if (current * 4 <= maximum) mask |= 4;
            return mask;
        }

        private static bool BuildingPresentationSelfCheck()
        {
            bool thresholds = BuildingCornerMaskForHealth(100, 100) == 0
                && BuildingCornerMaskForHealth(76, 100) == 0
                && BuildingCornerMaskForHealth(75, 100) == 1
                && BuildingCornerMaskForHealth(50, 100) == 3
                && BuildingCornerMaskForHealth(25, 100) == 7
                && BuildingCornerMaskForHealth(0, 100) == 7;
            bool progress = Mathf.Approximately(ConstructionProgress(true, 0, 0, 200, 0), 0f)
                && Mathf.Approximately(ConstructionProgress(true, 100, 0, 200, 5), 0.5f)
                && Mathf.Approximately(ConstructionProgress(false, 200, 0, 200, 10), 1f);
            bool geometry = BuildingFractureView.CornerTriangle(0).Length == 3
                && BuildingFractureView.CornerTriangle(1).Length == 3
                && BuildingFractureView.CornerTriangle(2).Length == 3;
            return thresholds && progress && geometry;
        }

#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void RunBuildingPresentationSelfCheck()
        {
            if (!BuildingPresentationSelfCheck())
                Debug.LogError("[UnitView.Building] 建筑施工/缺角静态自检失败");
        }
#endif
    }
}
