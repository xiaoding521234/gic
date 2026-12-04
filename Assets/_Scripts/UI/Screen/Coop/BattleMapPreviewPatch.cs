using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    internal sealed class BattleMapPreviewPatch : MaskableGraphic
    {
        private Texture _texture;
        private int _mask, _split;
        public override Texture mainTexture => _texture != null ? _texture : base.mainTexture;

        internal void Init(int mask, int split, Texture texture, Material patchMaterial, Color tint)
        {
            _mask = mask;
            _split = split;
            _texture = texture;
            material = patchMaterial;
            color = tint;
            raycastTarget = false;
            SetAllDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_split == 0) return;
            var rect = GetPixelAdjustedRect();
            int full = (1 << (_split * _split)) - 1;
            if (_mask == full)
            {
                Quad(0f, 0f, 1f, 1f);
                return;
            }

            for (int z = 0; z < _split; z++)
            for (int x = 0; x < _split; x++)
                if ((_mask & (1 << (z * _split + x))) != 0)
                    Quad((float)x / _split, (float)z / _split, (x + 1f) / _split, (z + 1f) / _split);

            // 纹理在一个区块内只铺一遍，而不是每个细格重铺。
            void Quad(float u0, float v0, float u1, float v1)
            {
                int i = mesh.currentVertCount;
                Vertex(u0, v0); Vertex(u0, v1); Vertex(u1, v1); Vertex(u1, v0);
                mesh.AddTriangle(i, i + 1, i + 2);
                mesh.AddTriangle(i + 2, i + 3, i);
            }

            void Vertex(float u, float v)
                => mesh.AddVert(new Vector3(rect.xMin + u * rect.width, rect.yMin + v * rect.height), color, new Vector2(u, v));
        }
    }
}
