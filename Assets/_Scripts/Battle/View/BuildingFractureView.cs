using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>一次建筑掉角/摧毁所需的纹理与面片快照。只描述表现，不引用 Host 状态。</summary>
    internal struct BuildingFractureSource
    {
        internal Texture Texture;
        internal Material Material;
        internal Vector4 UvRect;
        internal Vector3[] Corners;
        internal Quaternion Rotation;
        internal Color Tint;
        internal float GroundY;
        internal int CornerMask;
        internal bool IsVideo;
        internal bool PackedAlpha;

        internal bool IsValid => Texture != null && Material != null && Corners != null && Corners.Length == 4;

        internal Vector3 Point(Vector2 uv)
        {
            var bottom = Vector3.Lerp(Corners[0], Corners[1], uv.x);
            var top = Vector3.Lerp(Corners[3], Corners[2], uv.x);
            return Vector3.Lerp(bottom, top, uv.y);
        }

        internal Vector3 Center => (Corners[0] + Corners[1] + Corners[2] + Corners[3]) * 0.25f;
    }

    /// <summary>
    /// 建筑立牌本地碎裂 VFX。纹理由原立牌切片，碎片使用 Rigidbody 重力/冲量/旋转和薄 BoxCollider。
    /// 碎片禁止物理碰撞，落地由本组件的世界高度代理完成，因此不依赖也不修改战斗地形 Collider。
    /// 每个根持有并销毁自己的材质、网格及视频帧副本；掉角不淡出，摧毁碎片 6 秒淡出。
    /// </summary>
    public sealed class BuildingFractureView : MonoBehaviour
    {
        internal const float CornerSize = 0.24f;
        private const float CornerLifetime = 12f;
        private const float DestructionLifetime = 6f;
        private const float FragmentThickness = 0.012f;

        private sealed class FragmentPiece
        {
            internal Rigidbody Body;
            internal float FloorOffset;
            internal bool Resting;
        }

        private readonly List<Mesh> _meshes = new List<Mesh>();
        private readonly List<FragmentPiece> _pieces = new List<FragmentPiece>();
        private Material _material;
        private RenderTexture _ownedVideoFrame;
        private Color _initialTint;
        private float _groundY;
        private float _age;
        private float _lifetime;
        private float _fadeSeconds;

        /// <summary>生成指定新缺角对应的三角碎片；已有缺角不会重复生成。</summary>
        internal static BuildingFractureView SpawnCorners(BuildingFractureSource source, int addedMask, int seed)
        {
            if (addedMask == 0) return null;
            return Spawn(source, addedMask, false, seed);
        }

        /// <summary>把当前立牌分成 3×4 刚体碎片，并保留原立牌已经缺失的角落。</summary>
        internal static BuildingFractureView SpawnDestruction(BuildingFractureSource source, int seed)
        {
            return Spawn(source, 0, true, seed);
        }

        private static BuildingFractureView Spawn(BuildingFractureSource source, int cornerMask,
            bool destruction, int seed)
        {
            if (!source.IsValid) return null;
            var root = new GameObject(destruction ? "BuildingDestructionVfx" : "BuildingCornerVfx");
            BattleViewFactory.SetMainWorldLayer(root);
            var view = root.AddComponent<BuildingFractureView>();
            if (!view.Initialize(source, cornerMask, destruction, seed))
            {
                Destroy(root);
                return null;
            }
            return view;
        }

        private bool Initialize(BuildingFractureSource source, int cornerMask, bool destruction, int seed)
        {
            _groundY = source.GroundY;
            _lifetime = destruction ? DestructionLifetime : CornerLifetime;
            _fadeSeconds = destruction ? DestructionLifetime : 0f;
            _initialTint = source.Tint;

            Texture texture = source.Texture;
            if (source.IsVideo)
            {
                // 原 UnitView 会在死亡消散末尾归还/清空 RT；先 Blit 到 VFX 自有纹理，之后完全独立。
                var sourceRt = source.Texture as RenderTexture;
                if (sourceRt == null || !sourceRt.IsCreated()) return false;
                ActionRtPool.SnapshotSize(sourceRt, out int width, out int height);
                _ownedVideoFrame = ActionRtPool.CreateTexture(width, height);
                if (_ownedVideoFrame == null || !ActionRtPool.CopyFrame(sourceRt, _ownedVideoFrame)) return false;
                _ownedVideoFrame.name = "BuildingVfxOwnedVideoFrame";
                texture = _ownedVideoFrame;
            }

            _material = new Material(source.Material) { name = destruction ? "BuildingDestructionVfxMaterial" : "BuildingCornerVfxMaterial" };
            _material.mainTexture = texture;
            SetVector("_SpriteUvRect", source.UvRect);
            SetVector("_PaperdollWidths", Vector4.zero);
            // 开启 FrozenSprite 的图集子矩形采样；零描边宽度 + FragmentMode 禁止碎片长出新纸边。
            SetVector("_PaperdollUvPerHeight", new Vector4(0f, 1f, 0f, 0f));
            SetVector("_BuildingCornerMask", MaskVector(destruction ? source.CornerMask : 0));
            SetFloat("_BuildingCornerSize", CornerSize);
            SetFloat("_BuildingFragmentMode", 1f);
            // 碎片飞出地面前仍按地表裁切；离地的碎片不受原施工容器影响。
            SetFloat("_ConstructionEnabled", 1f);
            SetFloat("_ConstructionGroundY", _groundY - 0.002f);
            SetFloat("_FrozenAmount", 0f);
            SetFloat("_PackedAlpha", source.PackedAlpha ? 1f : 0f);
            SetColor("_Color", _initialTint);

            var random = new System.Random(seed); // 独立视觉随机流，不读取 Host RNG，也不消费 UnityEngine.Random。
            if (destruction) CreateDestructionPieces(source, random);
            else CreateCornerPieces(source, cornerMask, random);
            return _pieces.Count > 0;
        }

        private void CreateCornerPieces(BuildingFractureSource source, int mask, System.Random random)
        {
            for (int bit = 0; bit < 4; bit++)
            {
                if ((mask & (1 << bit)) == 0) continue;
                CreatePiece(source, CornerTriangle(bit), random, false);
            }
        }

        private void CreateDestructionPieces(BuildingFractureSource source, System.Random random)
        {
            const int columns = 3, rows = 4;
            for (int y = 0; y < rows; y++)
            {
                for (int x = 0; x < columns; x++)
                {
                    float u0 = x / (float)columns, u1 = (x + 1) / (float)columns;
                    float v0 = y / (float)rows, v1 = (y + 1) / (float)rows;
                    CreatePiece(source, new[]
                    {
                        new Vector2(u0, v0), new Vector2(u1, v0),
                        new Vector2(u1, v1), new Vector2(u0, v1),
                    }, random, true);
                }
            }
        }

        private void CreatePiece(BuildingFractureSource source, Vector2[] uvs, System.Random random, bool destruction)
        {
            var world = new Vector3[uvs.Length];
            var center = Vector3.zero;
            for (int i = 0; i < uvs.Length; i++)
            {
                world[i] = source.Point(uvs[i]);
                center += world[i];
            }
            center /= uvs.Length;

            var local = new Vector3[uvs.Length];
            var inverseRotation = Quaternion.Inverse(source.Rotation);
            for (int i = 0; i < uvs.Length; i++) local[i] = inverseRotation * (world[i] - center);

            var mesh = new Mesh { name = "BuildingFractureSlice" };
            mesh.vertices = local;
            mesh.uv = uvs;
            mesh.triangles = uvs.Length == 4 ? new[] { 0, 2, 1, 0, 3, 2 } : new[] { 0, 2, 1 };
            mesh.RecalculateBounds();
            _meshes.Add(mesh);

            var go = new GameObject("BuildingFragment");
            go.transform.SetPositionAndRotation(center, source.Rotation);
            BattleViewFactory.SetMainWorldLayer(go);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = BattleMetrics.AvatarSortingOrder + 1;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = new Vector3(Mathf.Max(0.008f, mesh.bounds.size.x),
                Mathf.Max(0.008f, mesh.bounds.size.y), FragmentThickness);
            // Collider 仅描述薄碎片体积；Trigger + detectCollisions=false 确保不碰战斗物理和默认射线。
            box.isTrigger = true;

            var body = go.AddComponent<Rigidbody>();
            body.mass = 0.04f;
            body.useGravity = true;
            body.detectCollisions = false;
            body.drag = 0.08f;
            body.angularDrag = 0.08f;
            body.maxAngularVelocity = 25f;
            body.collisionDetectionMode = CollisionDetectionMode.Discrete;

            var outward = center - source.Center;
            outward.y = 0f;
            if (outward.sqrMagnitude < 0.0001f) outward = source.Rotation * Vector3.right;
            outward.Normalize();
            var normal = source.Rotation * Vector3.forward;
            float impulseScale = destruction ? 0.045f : 0.026f;
            var impulse = (outward * Range(random, 0.35f, 0.75f)
                + Vector3.up * Range(random, 0.75f, 1.15f)
                + normal * Range(random, -0.3f, 0.3f)) * impulseScale;
            body.AddForce(impulse, ForceMode.Impulse);
            body.AddTorque(new Vector3(Range(random, -1f, 1f), Range(random, -1f, 1f),
                Range(random, -1f, 1f)) * (destruction ? 0.006f : 0.003f), ForceMode.Impulse);

            _pieces.Add(new FragmentPiece
            {
                Body = body,
                FloorOffset = Mathf.Max(FragmentThickness, box.bounds.extents.y),
            });
        }

        private void Update()
        {
            _age += Time.deltaTime;
            if (_fadeSeconds > 0f && _material != null)
            {
                var tint = _initialTint;
                tint.a = _initialTint.a * (1f - Mathf.Clamp01(_age / _fadeSeconds));
                SetColor("_Color", tint);
            }
            if (_age >= _lifetime) Destroy(gameObject);
        }

        private void FixedUpdate()
        {
            // 轻量 VFX 专用落地代理：地形没有 Collider 时也不会无限下坠；不为碎片改战斗地形。
            for (int i = 0; i < _pieces.Count; i++)
            {
                var piece = _pieces[i];
                var body = piece.Body;
                if (piece.Resting || body == null) continue;
                float floor = _groundY + piece.FloorOffset;
                if (body.position.y > floor) continue;

                var position = body.position;
                position.y = floor;
                body.position = position;
                var velocity = body.velocity;
                velocity.x *= 0.35f;
                velocity.z *= 0.35f;
                velocity.y = 0f;
                body.velocity = velocity;
                body.angularVelocity *= 0.4f;
                body.useGravity = false;
                if (velocity.sqrMagnitude < 0.008f && body.angularVelocity.sqrMagnitude < 0.09f)
                {
                    body.velocity = Vector3.zero;
                    body.angularVelocity = Vector3.zero;
                    body.Sleep();
                    piece.Resting = true;
                }
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < _meshes.Count; i++) if (_meshes[i] != null) Destroy(_meshes[i]);
            _meshes.Clear();
            if (_material != null) Destroy(_material);
            _material = null;
            if (_ownedVideoFrame != null) ActionRtPool.DestroyTexture(_ownedVideoFrame);
            _ownedVideoFrame = null;
        }

        private void SetFloat(string property, float value)
        {
            if (_material.HasProperty(property)) _material.SetFloat(property, value);
        }

        private void SetVector(string property, Vector4 value)
        {
            if (_material.HasProperty(property)) _material.SetVector(property, value);
        }

        private void SetColor(string property, Color value)
        {
            if (_material.HasProperty(property)) _material.SetColor(property, value);
        }

        internal static Vector4 MaskVector(int mask) => new Vector4(
            (mask & 1) != 0 ? 1f : 0f, (mask & 2) != 0 ? 1f : 0f,
            (mask & 4) != 0 ? 1f : 0f, (mask & 8) != 0 ? 1f : 0f);

        internal static Vector2[] CornerTriangle(int corner)
        {
            float s = CornerSize;
            switch (corner)
            {
                case 0: return new[] { new Vector2(0f, 1f), new Vector2(s, 1f), new Vector2(0f, 1f - s) };
                case 1: return new[] { new Vector2(1f, 1f), new Vector2(1f - s, 1f), new Vector2(1f, 1f - s) };
                case 2: return new[] { new Vector2(1f, 0f), new Vector2(1f - s, 0f), new Vector2(1f, s) };
                default: return new[] { new Vector2(0f, 0f), new Vector2(s, 0f), new Vector2(0f, s) };
            }
        }

        private static float Range(System.Random random, float minimum, float maximum)
            => Mathf.Lerp(minimum, maximum, (float)random.NextDouble());
    }
}
