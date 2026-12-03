using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    internal sealed class ArrowRainAccentBatch
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _uv = new List<Vector3>();
        private readonly List<Color32> _colors = new List<Color32>();
        private readonly List<int> _indices = new List<int>();
        private readonly Mesh _mesh;
        private readonly Material _material;
        private readonly MeshRenderer _renderer;

        internal ArrowRainAccentBatch(Transform parent)
        {
            var shader = Resources.Load<Shader>("Materials/ArrowRainAccents");
            if (shader == null) return;
            var go = new GameObject("ArrowRainAccents");
            go.transform.SetParent(parent, false);
            BattleViewFactory.SetMainWorldLayer(go);
            _renderer = go.AddComponent<MeshRenderer>();
            _renderer.sortingOrder = BattleMetrics.ProjectileSortingOrder - 1;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.enabled = false;
            _material = new Material(shader);
            _renderer.sharedMaterial = _material;
            _mesh = new Mesh { name = "ArrowRainAccents" };
            _mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = _mesh;
        }

        internal void Begin()
        {
            _vertices.Clear();
            _uv.Clear();
            _colors.Clear();
            _indices.Clear();
        }

        internal void Add(Vector3 center, Vector3 x, Vector3 y, Color color, bool ring = false)
        {
            if (_renderer == null || color.a <= 0.005f) return;
            var space = _renderer.transform;
            center = space.InverseTransformPoint(center);
            x = space.InverseTransformVector(x);
            y = space.InverseTransformVector(y);
            int index = _vertices.Count;
            _vertices.Add(center - x - y); _vertices.Add(center + x - y);
            _vertices.Add(center + x + y); _vertices.Add(center - x + y);
            float shape = ring ? 1f : 0f;
            _uv.Add(new Vector3(-1f, -1f, shape)); _uv.Add(new Vector3(1f, -1f, shape));
            _uv.Add(new Vector3(1f, 1f, shape)); _uv.Add(new Vector3(-1f, 1f, shape));
            for (int i = 0; i < 4; i++) _colors.Add(color);
            _indices.Add(index); _indices.Add(index + 1); _indices.Add(index + 2);
            _indices.Add(index); _indices.Add(index + 2); _indices.Add(index + 3);
        }

        internal void Flush()
        {
            if (_renderer == null) return;
            _renderer.enabled = _indices.Count > 0;
            if (!_renderer.enabled) return;
            _mesh.Clear();
            _mesh.SetVertices(_vertices);
            _mesh.SetUVs(0, _uv);
            _mesh.SetColors(_colors);
            _mesh.SetTriangles(_indices, 0);
        }

        internal void Hide()
        {
            if (_renderer != null && _renderer.enabled) _renderer.enabled = false;
        }

        internal void Dispose()
        {
            if (_renderer != null)
            {
                Hide();
                Object.Destroy(_renderer.gameObject);
            }
            Object.Destroy(_mesh);
            Object.Destroy(_material);
        }
    }
}
