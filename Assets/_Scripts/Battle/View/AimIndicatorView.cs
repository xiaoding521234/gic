using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static GIC.Battle.AimIndicatorArt;

namespace GIC.Battle
{
    /// <summary>Reusable ground decals. Input, hit and visibility rules live in the HUD.</summary>
    internal sealed class AimIndicatorView : IDisposable
    {
        private static readonly int Opacity = Shader.PropertyToID("_Opacity");
        private static readonly Quaternion OnGround = Quaternion.Euler(90f, 0f, 0f);
        private readonly Material _ink;
        private readonly AimIndicatorStyle.Settings _style;
        private readonly Stamp _range, _path, _seal;
        private readonly Batch _batch = new Batch();
        private readonly bool _linearColors = QualitySettings.activeColorSpace == ColorSpace.Linear;
        private (float Radius, Color Tint) _rangeShape;
        private (float Length, float Reach, float Width, Color Tint, PathKind Kind) _pathShape;
        private readonly List<Vector2> _sectorRim = new List<Vector2>();
        private Color _sectorTint;
        private bool _isSectorPath;
        private (float Radius, Color Tint, SealKind Kind) _sealShape;
        private float _openedAt, _opacity = -1f;
        private bool _visible;

        private sealed class Stamp
        {
            internal readonly Transform Transform;
            internal readonly Mesh Mesh;
            internal readonly MeshRenderer Renderer;

            internal Stamp(Transform parent, string name, int order, Material ink)
            {
                var go = new GameObject(name);
                BattleViewFactory.SetMainWorldLayer(go);
                Transform = go.transform;
                Transform.SetParent(parent, false);
                Mesh = new Mesh { name = name };
                Mesh.MarkDynamic();
                go.AddComponent<MeshFilter>().sharedMesh = Mesh;
                Renderer = go.AddComponent<MeshRenderer>();
                Renderer.sharedMaterial = ink;
                Renderer.sortingOrder = order;
                Renderer.shadowCastingMode = ShadowCastingMode.Off;
                Renderer.receiveShadows = false;
                Renderer.enabled = false;
            }

            internal void Place(Vector3 point, Quaternion rotation)
            {
                Transform.SetPositionAndRotation(point, rotation);
                Renderer.enabled = true;
            }

            internal void Release()
            {
                if (Transform != null) UnityEngine.Object.Destroy(Transform.gameObject);
                UnityEngine.Object.Destroy(Mesh);
            }
        }

        internal static AimIndicatorView Create(Transform parent, AimIndicatorStyle.Settings style)
        {
            var shader = Resources.Load<Shader>("Materials/SkillAimInk");
            if (shader == null || !shader.isSupported)
            {
                Debug.LogWarning("[BattleHud] SkillAimInk shader is missing or unsupported.");
                return null;
            }
            return new AimIndicatorView(parent, shader, style);
        }

        private AimIndicatorView(Transform parent, Shader shader, AimIndicatorStyle.Settings style)
        {
            _style = style;
            _ink = new Material(shader) { name = "Skill Aim Ink" };
            _range = new Stamp(parent, "Aim Range", BattleMetrics.AimRadiusBlockSortingOrder, _ink);
            _path = new Stamp(parent, "Aim Path", BattleMetrics.AimOverlaySortingOrder, _ink);
            _seal = new Stamp(parent, "Aim Seal", BattleMetrics.AimOverlayTopSortingOrder, _ink);
        }

        internal void ShowRange(Vector3 center, float radius, Color tint)
        {
            if (radius <= 0f) { _range.Renderer.enabled = false; return; }
            if (_rangeShape != (radius, tint))
            {
                _rangeShape = (radius, tint);
                _batch.Clear();
                Range(_batch, _style, radius, tint);
                Upload(_range);
            }
            _range.Place(center, OnGround);
        }

        internal void ShowPath(Vector3 start, Vector3 end, float activeLength, float width, Color tint, PathKind kind)
        {
            var axis = new Vector2(end.x - start.x, end.z - start.z);
            float reach = axis.magnitude;
            if (reach < 0.003f) { HidePath(); return; }
            activeLength = Mathf.Clamp(activeLength, 0f, reach);
            if (_isSectorPath || _pathShape != (activeLength, reach, width, tint, kind))
            {
                _isSectorPath = false;
                _pathShape = (activeLength, reach, width, tint, kind);
                _batch.Clear();
                Path(_batch, _style, activeLength, reach, width, tint, kind);
                Upload(_path);
            }
            _path.Place(start, Along(axis / reach));
        }

        internal void ShowSector(Vector3 center, Vector2Int start, IReadOnlyList<Vector2Int> rim, Color tint)
        {
            const float unitsPerMm = 1f / TickSkillGeometry.CellMm;
            bool changed = !_isSectorPath || tint != _sectorTint || _sectorRim.Count != rim.Count;
            for (int i = 0; !changed && i < rim.Count; i++)
                changed = _sectorRim[i] != (Vector2)(rim[i] - start) * unitsPerMm;
            if (changed)
            {
                _isSectorPath = true;
                _sectorTint = tint;
                _sectorRim.Clear();
                foreach (var point in rim) _sectorRim.Add((Vector2)(point - start) * unitsPerMm);
                _batch.Clear();
                Sector(_batch, _style, _sectorRim, tint);
                Upload(_path);
            }
            _path.Place(center, OnGround);
        }

        internal void ShowSeal(Vector3 center, float radius, Color tint, SealKind kind)
        {
            if (radius <= 0f) { HideSeal(); return; }
            if (_sealShape != (radius, tint, kind))
            {
                _sealShape = (radius, tint, kind);
                _batch.Clear();
                Seal(_batch, _style, radius, tint, kind);
                Upload(_seal);
            }
            _seal.Place(center, OnGround);
        }

        internal void HidePath() => _path.Renderer.enabled = false;
        internal void HideSeal() => _seal.Renderer.enabled = false;

        internal void Hide()
        {
            _visible = false;
            _range.Renderer.enabled = false;
            HidePath();
            HideSeal();
        }

        internal void UpdateEntrance(float now)
        {
            if (!_range.Renderer.enabled && !_path.Renderer.enabled && !_seal.Renderer.enabled) { Hide(); return; }
            if (!_visible) { _visible = true; _openedAt = now; }
            float age = Mathf.Max(0f, now - _openedAt);
            float duration = _style.EnterSeconds;
            float enter = duration > 0f ? Mathf.SmoothStep(_style.EnterOpacity, 1f, Mathf.Clamp01(age / duration)) : 1f;
            if (_opacity != enter)
            {
                _opacity = enter;
                _ink.SetFloat(Opacity, enter);
            }
        }

        private static Quaternion Along(Vector2 axis) => Quaternion.LookRotation(Vector3.down, new Vector3(-axis.y, 0f, axis.x));

        private void Upload(Stamp stamp)
        {
            if (_linearColors)
                for (int i = 0; i < _batch.Colors.Count; i++) _batch.Colors[i] = _batch.Colors[i].linear;
            var mesh = stamp.Mesh;
            mesh.Clear();
            mesh.SetVertices(_batch.Points);
            mesh.SetColors(_batch.Colors);
            mesh.SetTriangles(_batch.Indices, 0);
        }

        /// <summary>Releases the meshes and material owned by this match.</summary>
        public void Dispose()
        {
            _range.Release(); _path.Release(); _seal.Release();
            UnityEngine.Object.Destroy(_ink);
        }
    }
}
