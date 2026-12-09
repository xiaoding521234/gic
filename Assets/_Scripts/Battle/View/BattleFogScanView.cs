using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    /// <summary>放大镜只提示正在探查，不显示进度；共用一块面向相机的网格。</summary>
    internal sealed class BattleFogScanView : IDisposable
    {
        internal const string ShaderName = "GIC/Battle/Exploration Fog";

        private readonly BattleBoard _board;
        private readonly List<BattleCell> _cells = new();
        private readonly List<Vector3> _positions = new();
        private readonly List<Vector2> _uvs = new();
        private readonly List<Color32> _colors = new();
        private readonly List<int> _indices = new();
        private GameObject _root;
        private Mesh _mesh;
        private Material _material;
        private bool _missingShader;

        internal BattleFogScanView(BattleBoard board) => _board = board;

        internal void Begin() => _cells.Clear();

        internal void Add(BattleCell cell) => _cells.Add(cell);

        internal void Draw(Camera camera, float time)
        {
            if (camera == null || _cells.Count == 0 || !_board.CanDrawFogMarkers)
            {
                if (_root != null) _root.SetActive(false);
                return;
            }
            if (_missingShader) return;
            if (_root == null && !Build()) return;
            _root.SetActive(true);
            _material.SetFloat("_FogTime", time);
            var rotation = Quaternion.Inverse(_board.transform.rotation) * camera.transform.rotation;
            var right = rotation * Vector3.right * 0.25f;
            var up = rotation * Vector3.up * 0.25f;
            _positions.Clear(); _uvs.Clear(); _colors.Clear(); _indices.Clear();
            foreach (var cell in _cells)
            {
                var p = _board.CellToWorld(cell);
                p.y = Mathf.Max(p.y, _board.OverlayPlane) + 0.19f;
                int first = _positions.Count;
                var color = new Color32(0, (byte)((cell.x * 53 + cell.y * 97) & 255), 0, 255);
                Vertex(p - right - up, Vector2.zero); Vertex(p + right - up, Vector2.right);
                Vertex(p + right + up, Vector2.one); Vertex(p - right + up, Vector2.up);
                _indices.Add(first); _indices.Add(first + 2); _indices.Add(first + 1);
                _indices.Add(first); _indices.Add(first + 3); _indices.Add(first + 2);

                void Vertex(Vector3 point, Vector2 uv)
                {
                    _positions.Add(point); _uvs.Add(uv); _colors.Add(color);
                }
            }
            _mesh.Clear();
            _mesh.indexFormat = _positions.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
            _mesh.SetVertices(_positions);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
        }

        private bool Build()
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null || !shader.isSupported) { _missingShader = true; return false; }
            _material = new Material(shader);
            _material.SetFloat("_Mode", 2f);
            _mesh = new Mesh { name = "Fog scan markers" };
            _mesh.MarkDynamic();
            _root = new GameObject("Fog scan markers") { layer = _board.gameObject.layer };
            _root.transform.SetParent(_board.transform, false);
            _root.AddComponent<MeshFilter>().sharedMesh = _mesh;
            var renderer = _root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = BattleMetrics.FogOverlaySortingOrder + 1;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return true;
        }

        public void Dispose()
        {
            Release(_root);
            Release(_mesh);
            Release(_material);

            static void Release(UnityEngine.Object item)
            {
                if (item == null) return;
                if (Application.isPlaying) UnityEngine.Object.Destroy(item);
                else UnityEngine.Object.DestroyImmediate(item);
            }
        }
    }
}
