using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Web of visual ice transitions. Logical support changes at contact, not at the end of this animation.</summary>
    internal sealed class BattleLakeIce : IDisposable
    {
        private static readonly int FieldId = Shader.PropertyToID("_LakeIceField");
        private static readonly int ActiveId = Shader.PropertyToID("_LakeIceActive");
        private static readonly int GridId = Shader.PropertyToID("_LakeIceGrid");
        private static readonly int PatternId = Shader.PropertyToID("_LakeIcePattern");
        private static readonly int ColorId = Shader.PropertyToID("_IceColor");
        private static readonly int DeepColorId = Shader.PropertyToID("_IceDeepColor");
        private static readonly int ClarityId = Shader.PropertyToID("_WaterClarity");

        private readonly int _width, _height, _stride;
        private readonly float _metresPerCell;
        private readonly Color32[] _pixels;
        private readonly Transition[] _cells;
        private readonly List<int> _moving = new List<int>();
        private readonly MaterialPropertyBlock _block = new MaterialPropertyBlock();
        private Texture2D _field;
        private MeshRenderer _renderer;
        private int _frozen;
        private bool _dirty, _visible;

        private struct Transition
        {
            internal float From;
            internal double Start, Duration;
            internal bool Frozen, Moving;

            internal float Amount(double now)
            {
                if (!Moving) return Frozen ? 1f : 0f;
                float t = Mathf.Clamp01((float)((now - Start) / Duration));
                // Formation is fast; retreat opens the fracture lines before the ice shrinks.
                t = Frozen ? 1f - (1f - t) * (1f - t) : t * t * (3f - 2f * t);
                return Mathf.Lerp(From, Frozen ? 1f : 0f, t);
            }
        }

        internal BattleLakeIce(BattleMapData map)
        {
            _width = map.TerrainWidth;
            _height = map.TerrainHeight;
            _metresPerCell = 1f / map.TerrainSubdivision;
            _stride = _width + 2;
            _pixels = new Color32[_stride * (_height + 2)];
            _cells = new Transition[_width * _height];
            SnapTo(map);
        }

        internal bool HasIce => _frozen > 0 || _moving.Count > 0;

        // Snapshots, fresh builds and dimension changes are not Cryo/Pyro impacts.
        internal void SnapTo(BattleMapData terrain)
        {
            _moving.Clear();
            _frozen = 0;
            for (int z = 0; z < _height; z++)
            for (int x = 0; x < _width; x++)
            {
                int i = z * _width + x;
                bool frozen = terrain.GetTerrain(x, z) == TileType.ThinIce;
                _cells[i] = new Transition { Frozen = frozen };
                if (frozen) _frozen++;
                Write(i, new Color32(frozen ? (byte)255 : (byte)0, 0, 0, 0));
            }
        }

        internal void SetCell(int x, int z, bool frozen, double now, Vector2? originMetres = null, bool animate = true)
        {
            if (x < 0 || x >= _width || z < 0 || z >= _height) return;
            int i = z * _width + x;
            ref var cell = ref _cells[i];
            if (cell.Frozen == frozen && (animate || !cell.Moving)) return;
            if (cell.Frozen != frozen) _frozen += frozen ? 1 : -1;
            float from = cell.Amount(now);
            if (!animate)
            {
                if (cell.Moving) _moving.Remove(i);
                cell = new Transition { Frozen = frozen };
                Write(i, new Color32(frozen ? (byte)255 : (byte)0, 0, 0, 0));
                return;
            }

            if (!cell.Moving) _moving.Add(i);
            float variation = BattleTerrainSurface.Hash01(x, z, 78);
            var center = new Vector2(x + 0.5f, z + 0.5f) * _metresPerCell;
            float travel = originMetres.HasValue ? Vector2.Distance(center, originMetres.Value) : 0f;
            // Already settled transitions lead away from the hit; a reversal begins without a jump or another delay.
            float delay = cell.Moving ? 0f : Mathf.Min(0.11f, travel * (frozen ? 0.044f : 0.025f)) + variation * 0.027f;
            cell = new Transition { From = from, Start = now + delay,
                Duration = frozen ? 0.30f + variation * 0.10f : 0.47f + variation * 0.12f, Moving = true, Frozen = frozen };
        }

        internal void Advance(double now)
        {
            for (int n = _moving.Count - 1; n >= 0; n--)
            {
                int i = _moving[n];
                ref var cell = ref _cells[i];
                float age = Mathf.Clamp01((float)((now - cell.Start) / cell.Duration));
                // Early flashes and late fragments only belong to the cells that actually changed.
                float pulse = Mathf.SmoothStep(0f, 1f, age / 0.15f) * (1f - Mathf.SmoothStep(0f, 1f, (age - 0.32f) / 0.68f));
                Write(i, new Color32(Byte(cell.Amount(now)), cell.Frozen ? Byte(pulse) : (byte)0,
                    cell.Frozen ? (byte)0 : Byte(pulse * cell.From), 0));
                if (age < 1f) continue;
                cell.Moving = false;
                int last = _moving.Count - 1;
                _moving[n] = _moving[last];
                _moving.RemoveAt(last);
            }
        }

        internal Color32 SampleCell(int x, int z) => _pixels[(z + 1) * _stride + x + 1];

        private static byte Byte(float value) => (byte)Mathf.RoundToInt(Mathf.Clamp01(value) * 255f);

        private void Write(int i, Color32 color)
        {
            int pixel = (i / _width + 1) * _stride + i % _width + 1;
            var old = _pixels[pixel];
            if (old.r == color.r && old.g == color.g && old.b == color.b) return;
            _pixels[pixel] = color;
            _dirty = true;
        }

        internal void Bind(MeshRenderer renderer, Texture pattern, Color ice, Color cracks, float? clarity)
        {
            _renderer = renderer != null && renderer.sharedMaterial.HasProperty(ActiveId) ? renderer : null;
            _block.Clear();
            if (_renderer == null) return;
            if (pattern != null) _block.SetTexture(PatternId, pattern);
            if (_field != null) _block.SetTexture(FieldId, _field);
            _block.SetColor(ColorId, ice);
            _block.SetColor(DeepColorId, cracks);
            if (clarity.HasValue && renderer.sharedMaterial.HasProperty(ClarityId)) _block.SetFloat(ClarityId, clarity.Value);
            _block.SetVector(GridId, new Vector4(1f / _stride, 1f / (_height + 2), 0f, 0f));
            _visible = false;
            _renderer.SetPropertyBlock(_block);
            Upload();
        }

        internal void Upload()
        {
            if (_renderer == null) return;
            bool show = HasIce;
            if (show)
            {
                if (_field == null)
                {
                    _field = new Texture2D(_stride, _height + 2, TextureFormat.RGBA32, false, true)
                    {
                        name = "Lake ice: coverage / freeze / thaw", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
                        hideFlags = HideFlags.DontSave,
                    };
                    _block.SetTexture(FieldId, _field);
                    _dirty = true;
                }
                if (_dirty)
                {
                    _field.SetPixels32(_pixels);
                    _field.Apply(false, false);
                    _dirty = false;
                }
            }
            if (show == _visible) return;
            _visible = show;
            _block.SetFloat(ActiveId, show ? 1f : 0f);
            _renderer.SetPropertyBlock(_block);
        }

        public void Dispose()
        {
            if (_renderer != null) _renderer.SetPropertyBlock(null);
            if (_field == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(_field);
            else UnityEngine.Object.DestroyImmediate(_field);
        }
    }
}
