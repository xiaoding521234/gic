using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    public partial class UnitView
    {
        private static readonly int BurstId = Shader.PropertyToID("_Burst");
        private static Mesh _burstMesh;
        private static Material _burstMaterial;
        private MeshRenderer _frostBurst;
        private MaterialPropertyBlock _burstBlock;
        private bool _burstPlaying;

        private void ShowFrostBurst(float phase, bool thaw)
        {
            if (phase >= 1f || _tiltGroup == null || _buildingModel != null || IsSoulView || HoldDeathPose)
            {
                _burstPlaying = false;
                if (_frostBurst != null) _frostBurst.enabled = false;
                return;
            }
            if (_frostBurst == null)
            {
                if (IsFogHidden || IsDimensionHidden) return;
                if (_burstMaterial == null)
                {
                    var shader = Shader.Find("GIC/Battle/Frost Burst");
                    if (shader == null || !shader.isSupported) return;
                    _burstMaterial = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
                }
                if (_burstMesh == null) _burstMesh = BuildFrostBurst();
                var go = new GameObject("Cryo shards and mist") { layer = gameObject.layer };
                go.transform.SetParent(_tiltGroup, false);
                go.transform.localPosition = new Vector3(0f, 0f, -0.03f);
                go.transform.localScale = Vector3.one * _avatarDisplayHeight;
                go.AddComponent<MeshFilter>().sharedMesh = _burstMesh;
                _frostBurst = go.AddComponent<MeshRenderer>();
                _frostBurst.sharedMaterial = _burstMaterial;
                _frostBurst.sortingOrder = BattleMetrics.AvatarSortingOrder + 1;
                _frostBurst.shadowCastingMode = ShadowCastingMode.Off;
                _frostBurst.receiveShadows = false;
                _burstBlock = new MaterialPropertyBlock();
            }
            _burstPlaying = true;
            SetFrostBurstVisibility();
            _burstBlock.SetVector(BurstId, new Vector4(phase, thaw ? 1f : 0f, 0f, 0f));
            _frostBurst.SetPropertyBlock(_burstBlock);
        }

        private void SetFrostBurstVisibility()
        {
            if (_frostBurst != null)
                _frostBurst.enabled = _burstPlaying && !IsFogHidden && !IsDimensionHidden && !HoldDeathPose && !IsSoulView;
        }

        private static Mesh BuildFrostBurst()
        {
            var mesh = new Mesh { name = "Shared Cryo burst", hideFlags = HideFlags.HideAndDontSave };
            var vertices = new List<Vector3>();
            var motion = new List<Vector4>();
            var style = new List<Vector4>();
            var indices = new List<int>();
            var colors = new List<Color32>();
            for (int i = 0; i < 15; i++)
            {
                float angle = (i + 0.65f * Noise(i, 2)) * (2f * Mathf.PI / 15);
                var axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var across = new Vector2(-axis.y, axis.x);
                float length = Mathf.Lerp(0.046f, 0.142f, Noise(i, 3));
                Vector2 origin = new Vector2(0f, 0.47f) + Vector2.Scale(axis, new Vector2(0.17f, 0.29f));
                Vector2 velocity = axis * Mathf.Lerp(0.23f, 0.68f, Noise(i, 4));
                int s = vertices.Count;
                Add(axis * length, 255); Add(across * (length * 0.36f), 128);
                Add(axis * (-length * 0.51f), 198); Add(across * (-length * 0.38f), 148);
                Add(Vector2.zero, 255);
                Tri(s, s + 1, s + 4); Tri(s + 1, s + 2, s + 4);
                Tri(s + 2, s + 3, s + 4); Tri(s + 3, s, s + 4);

                void Add(Vector2 p, byte shade) => Vertex(origin, p, velocity, Noise(i, 5) * 0.23f, false,
                    new Color32(shade, 239, 255, 221));
            }
            for (int i = 0; i < 5; i++)
            {
                var origin = new Vector2((i - 2) * 0.12f, 0.06f + Noise(i, 11) * 0.13f);
                var velocity = new Vector2((i - 2) * 0.18f, 0.22f + Noise(i, 12) * 0.19f);
                int start = vertices.Count;
                Vertex(origin, Vector2.zero, velocity, 0.05f, true, new Color32(169, 220, 251, 120));
                for (int j = 0; j < 12; j++)
                {
                    float a = j * (2f * Mathf.PI / 12);
                    Vertex(origin, new Vector2(Mathf.Cos(a) * 0.32f, Mathf.Sin(a) * 0.105f),
                        velocity, 0.05f, true, new Color32(186, 228, 252, 0));
                    Tri(start, start + 1 + j, start + 1 + (j + 1) % 12);
                }
            }
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, motion);
            mesh.SetUVs(1, style);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0, false);
            mesh.bounds = new Bounds(new Vector3(0f, 0.42f, 0f), new Vector3(2.7f, 2.4f, 0.14f));
            mesh.UploadMeshData(true);
            return mesh;

            void Tri(int a, int b, int c) { indices.Add(a); indices.Add(b); indices.Add(c); }
            void Vertex(Vector2 origin, Vector2 p, Vector2 velocity, float delay, bool mist, Color32 color)
            {
                vertices.Add(new Vector3(origin.x, origin.y, mist ? 0.003f : 0f));
                motion.Add(new Vector4(velocity.x, velocity.y, delay, mist ? 1f : 0f));
                style.Add(new Vector4(p.x, p.y, 0f, 0f));
                colors.Add(color);
            }
            float Noise(int a, int salt) => BattleTerrainSurface.Hash01(a, salt, 791);
        }
    }
}
