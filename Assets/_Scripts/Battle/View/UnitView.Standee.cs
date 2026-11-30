using UnityEngine;
using UnityEngine.Rendering;

namespace GIC.Battle
{
    public partial class UnitView
    {
        private static readonly int PaperOutlineColorId = Shader.PropertyToID("_PaperOutlineColor");
        private static readonly int PaperdollWidthsId = Shader.PropertyToID("_PaperdollWidths");
        private static readonly int PaperdollUvPerHeightId = Shader.PropertyToID("_PaperdollUvPerHeight");
        private static readonly int SpriteUvRectId = Shader.PropertyToID("_SpriteUvRect");
        private static readonly int MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int TintId = Shader.PropertyToID("_Color");

        // Widths are fractions of the same in-world character height, not of the current clip resolution.
        private const float InkStripe = 0.010f;
        private const float PaperStripe = 0.012f;
        private const float CanvasPadding = InkStripe + PaperStripe + 0.003f;
        private static readonly Vector4 PaperdollWidths = new Vector4(InkStripe, PaperStripe, CanvasPadding, 0f);

        private static Mesh _standeeQuad;
        private Sprite _avatarSprite;
        private MaterialPropertyBlock _avatarMpb;
        private Color _paperOutlineColor = Color.white;
        internal Color HighlightedOutlineColor { get; private set; } = Color.white;
        private bool _outlineHighlighted;

        private static MeshRenderer CreateStandeeQuad(Transform parent, string name, Material material)
        {
            if (_standeeQuad == null)
            {
                _standeeQuad = new Mesh { name = "BattleStandeeQuad" };
                _standeeQuad.vertices = QuadCornerOffsets;
                _standeeQuad.uv = new[] { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
                _standeeQuad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
                _standeeQuad.UploadMeshData(true);
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _standeeQuad;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }

        private static bool CanUseRect(Sprite sprite)
            => sprite != null && (!sprite.packed || (sprite.packingMode == SpritePackingMode.Rectangle
                                                     && sprite.packingRotation == SpritePackingRotation.None));

        private void BuildAvatarRenderer(Transform anchor, Sprite sprite, Sprite attackSprite)
        {
            var material = FrostSpriteMaterial;
            // Battle atlases use unrotated rectangles. Do not sample a padded rect over tightly packed neighbours.
            if (_buildingModel == null && material != null && CanUseRect(sprite)
                && (attackSprite == null || CanUseRect(attackSprite)))
            {
                _avatarRenderer = CreateStandeeQuad(anchor, "SpriteSurface", material);
                _avatarMpb = new MaterialPropertyBlock();
                _avatarMpb.SetVector(PaperdollWidthsId, PaperdollWidths);
            }
            else
            {
                _avatarRenderer = anchor.gameObject.AddComponent<SpriteRenderer>();
                _avatarRenderer.sortingOrder = BattleMetrics.AvatarSortingOrder;
                if (material != null) _avatarRenderer.sharedMaterial = material;
            }
            SetAvatarSprite(sprite);
        }

        private void SetAvatarSprite(Sprite sprite)
        {
            _avatarSprite = sprite;
            if (_avatarRenderer is SpriteRenderer fallback)
            {
                fallback.sprite = sprite;
                return;
            }
            if (sprite == null || _avatarRenderer == null) return;

            var texture = sprite.texture;
            var rect = sprite.textureRect;
            var size = rect.size / sprite.pixelsPerUnit;
            var center = (sprite.textureRectOffset + rect.size * 0.5f - sprite.pivot) / sprite.pixelsPerUnit;
            float anchorScale = _avatarSpriteFlipBaseScale.y;
            var uvPerHeight = UvPerStandeeHeight(size.x * anchorScale, size.y * anchorScale);
            var padding = PaddedScale(uvPerHeight);
            _avatarRenderer.transform.localPosition = new Vector3(center.x, center.y, 0f);
            _avatarRenderer.transform.localScale = new Vector3(size.x * padding.x, size.y * padding.y, 1f);

            _avatarMpb.SetTexture(MainTexId, texture);
            _avatarMpb.SetVector(SpriteUvRectId, new Vector4(rect.x / texture.width, rect.y / texture.height,
                rect.width / texture.width, rect.height / texture.height));
            _avatarMpb.SetVector(PaperdollUvPerHeightId, uvPerHeight);
            _avatarRenderer.SetPropertyBlock(_avatarMpb);
        }

        private Vector4 UvPerStandeeHeight(float width, float height) => new Vector4(
            _avatarDisplayHeight / Mathf.Max(0.0001f, Mathf.Abs(width)),
            _avatarDisplayHeight / Mathf.Max(0.0001f, height), 0f, 0f);

        private static Vector3 PaddedScale(Vector4 uvPerHeight) => new Vector3(
            1f + 2f * CanvasPadding * uvPerHeight.x, 1f + 2f * CanvasPadding * uvPerHeight.y, 1f);

        private void ApplyVideoOutlineCanvas()
        {
            var visibleCanvas = _avatarVideoFlip.localScale;
            var uvPerHeight = UvPerStandeeHeight(visibleCanvas.x, visibleCanvas.y);
            _videoRenderer.transform.localScale = PaddedScale(uvPerHeight);
            _videoMaterial.SetVector(PaperdollUvPerHeightId, uvPerHeight);
        }

        private void ApplyAvatarTint(Color tint)
        {
            if (_avatarRenderer is SpriteRenderer sprite) sprite.color = tint;
            else if (_avatarRenderer != null)
            {
                _avatarMpb.SetColor(TintId, tint);
                _avatarRenderer.SetPropertyBlock(_avatarMpb);
            }
            if (_videoMaterial != null) _videoMaterial.color = tint;
        }

        internal void SetOutlineBaseColor(Color hpBarColor)
        {
            _paperOutlineColor = hpBarColor;
            HighlightedOutlineColor = BrightenOutline(hpBarColor);
            ApplyPaperOutlineColor();
        }

        private static Color BrightenOutline(Color color)
        {
            const float requestedGain = 1.16f;
            float peak = Mathf.Max(color.r, Mathf.Max(color.g, color.b));
            float gain = Mathf.Min(requestedGain, 1f / Mathf.Max(peak, 0.001f));

            // At the screen limit, lift all channels together instead of clipping a single channel and shifting the hue.
            var lit = Color.Lerp(color * gain, Color.white, requestedGain - gain);
            lit.a = color.a;
            return lit;
        }

        /// <summary>Brightens the existing paper edge without changing its hue, coverage, or thickness.</summary>
        public void SetSelectedOutline(bool on)
        {
            if (_outlineHighlighted == on) return;
            _outlineHighlighted = on;
            ApplyPaperOutlineColor();
        }

        private void ApplyPaperOutlineColor()
        {
            var color = _outlineHighlighted ? HighlightedOutlineColor : _paperOutlineColor;
            if (_videoMaterial != null) _videoMaterial.SetColor(PaperOutlineColorId, color);
            if (_avatarRenderer is MeshRenderer)
            {
                _avatarMpb.SetColor(PaperOutlineColorId, color);
                _avatarRenderer.SetPropertyBlock(_avatarMpb);
            }
        }
    }
}
