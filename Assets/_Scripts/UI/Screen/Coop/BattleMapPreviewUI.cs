using System.Collections.Generic;
using GIC.Data;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GIC.UI
{
    public sealed class BattleMapPreviewUI : MonoBehaviour
    {
        [SerializeField] private RectTransform board;
        [SerializeField] private RawImage terrain;
        [SerializeField] private RectTransform markers;
        [SerializeField] private TMP_Text boardSize;

        private static readonly Color32 FreePin = new Color32(245, 229, 183, 255);
        private static readonly Color32 PinEdge = new Color32(36, 48, 69, 255);
        private readonly List<(Image ring, Image fill, TMP_Text label)> _pins = new();
        private BattleMapConfig _current;
        private Texture2D _terrainTexture;

        public void Refresh(BattleMapConfig config, IEnumerable<PlayerInfo> players)
        {
            if (_current != config)
            {
                _current = config;
                RebuildBoard(config != null ? config.BuildData() : null);
            }
            RefreshPlayersOnly(players);
        }

        public void RefreshPlayersOnly(IEnumerable<PlayerInfo> players)
        {
            var claimed = new Dictionary<int, Color>();
            if (players != null)
            {
                foreach (var player in players)
                {
                    int index = (int)player.SpawnPosition - 1; // Random has no claim until the game starts.
                    if (index >= 0 && index < _pins.Count && !claimed.ContainsKey(index))
                        claimed.Add(index, player.Color.ToColor());
                }
            }

            for (int i = 0; i < _pins.Count; i++)
            {
                var pin = _pins[i];
                bool occupied = claimed.TryGetValue(i, out var color);
                color = occupied ? color : (Color)FreePin;
                pin.fill.color = color;
                var linear = color.linear;
                float luminance = linear.r * 0.2126f + linear.g * 0.7152f + linear.b * 0.0722f;
                pin.label.color = luminance < 0.21f ? Color.white : (Color)new Color32(21, 31, 47, 255);
            }
        }

        private void RebuildBoard(BattleMapData map)
        {
            ReleaseTexture();
            foreach (var pin in _pins)
            {
                pin.ring.gameObject.SetActive(false);
                DestroyPreviewObject(pin.ring.gameObject);
            }
            _pins.Clear();

            bool valid = map != null && map.HasValidTerrainLayout();
            board.gameObject.SetActive(valid);
            boardSize.text = valid ? $"{map.width} \u00d7 {map.height}" : "";
            if (!valid) return;

            var pixels = BattleMapPreviewTerrain.Rasterize(map, out int width, out int height);
            _terrainTexture = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "Lobby Tactical Map",
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp,
            };
            _terrainTexture.SetPixels32(pixels);
            _terrainTexture.Apply(false, true);
            terrain.texture = _terrainTexture;

            var circle = Resources.Load<Sprite>("UI/Backpack/TabGlyphs/disc")
                ?? Resources.GetBuiltinResource<Sprite>("UI/Skin/Knob.psd");
            for (int i = 0; i < map.spawnCenters.Count; i++)
            {
                var center = map.spawnCenters[i];
                var anchor = new Vector2((center.x + 0.5f) / map.width, (center.y + 0.5f) / map.height);
                var ring = AddDisc(markers, $"Spawn{i + 1}", circle, PinEdge, anchor);
                var fill = AddDisc(ring.rectTransform, "Color", circle, FreePin, Vector2.one * 0.5f);
                var label = new GameObject("Number", typeof(RectTransform), typeof(TextMeshProUGUI)).GetComponent<TMP_Text>();
                label.rectTransform.SetParent(ring.rectTransform, false);
                label.rectTransform.anchorMin = Vector2.zero;
                label.rectTransform.anchorMax = Vector2.one;
                label.rectTransform.offsetMin = label.rectTransform.offsetMax = Vector2.zero;
                label.font = boardSize.font;
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.raycastTarget = false;
                label.text = (i + 1).ToString();
                _pins.Add((ring, fill, label));
            }
            FitBoard();
        }

        private static Image AddDisc(RectTransform parent, string name, Sprite sprite, Color color, Vector2 anchor)
        {
            var image = new GameObject(name, typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            image.rectTransform.SetParent(parent, false);
            image.rectTransform.anchorMin = image.rectTransform.anchorMax = anchor;
            image.rectTransform.anchoredPosition = Vector2.zero;
            image.sprite = sprite;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private void OnRectTransformDimensionsChange() => FitBoard();

        private void FitBoard()
        {
            if (_terrainTexture == null || board == null) return;
            var bounds = ((RectTransform)board.parent).rect.size;
            if (bounds.x <= 0f || bounds.y <= 0f) return;
            var footprint = FitInside(bounds, _current.width, _current.height);
            // Pins and terrain use the same rect, within the decorative border.
            board.sizeDelta = footprint;
            float diameter = Mathf.Clamp(Mathf.Min(footprint.x, footprint.y) * 0.125f, 16f, 34f);
            foreach (var pin in _pins)
            {
                pin.ring.rectTransform.sizeDelta = Vector2.one * diameter;
                pin.fill.rectTransform.sizeDelta = Vector2.one * (diameter - 3.5f);
                pin.label.fontSize = diameter * 0.67f;
            }
        }

        internal static Vector2 FitInside(Vector2 viewport, int width, int height)
        {
            float scale = Mathf.Min(viewport.x / width, viewport.y / height);
            return new Vector2(width, height) * scale;
        }

        private void ReleaseTexture()
        {
            if (_terrainTexture == null) return;
            if (terrain != null) terrain.texture = null;
            DestroyPreviewObject(_terrainTexture);
            _terrainTexture = null;
        }

        private void OnDestroy() => ReleaseTexture();

        private static void DestroyPreviewObject(Object item)
        {
            if (Application.isPlaying) Destroy(item);
            else DestroyImmediate(item);
        }
    }
}
