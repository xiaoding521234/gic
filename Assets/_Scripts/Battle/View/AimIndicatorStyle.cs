using System;
using UnityEngine;

namespace GIC.Battle
{
    /// <summary>Shared presentation settings for ground targeting and the touch compass.</summary>
    [CreateAssetMenu(fileName = "SkillAimStyle", menuName = "Game/Skill Aim Style")]
    public sealed class AimIndicatorStyle : ScriptableObject
    {
        [Serializable]
        internal sealed class Settings
        {
            [Header("Palette (sRGB)")]
            [SerializeField, ColorUsage(false)] private Color _ink = new Color(0.026f, 0.073f, 0.134f);
            [SerializeField, ColorUsage(false)] private Color _highlight = new Color(0.93f, 0.98f, 1f);
            [SerializeField, ColorUsage(false)] private Color _neutral = new Color(0.43f, 0.82f, 0.97f);
            [SerializeField, ColorUsage(false)] private Color _move = new Color(0.43f, 0.95f, 0.80f);
            [SerializeField, ColorUsage(false)] private Color _hit = new Color(1f, 0.82f, 0.51f);
            [SerializeField, ColorUsage(false)] private Color _cancel = new Color(1f, 0.47f, 0.44f);
            [SerializeField, Range(0f, 1f)] private float _pyroGoldMix = 0.73f;

            [Header("Ground art (world units)")]
            [Tooltip("Maximum stroke width for range rings and rectangular areas.")]
            [SerializeField, Range(0.01f, 0.12f)] private float _edgeStroke = 0.048f;
            [SerializeField, Range(0.01f, 0.12f)] private float _sealStroke = 0.060f;
            [SerializeField, Range(0f, 1.5f)] private float _areaFill = 1f;
            [Tooltip("Width of the direction glyph when the skill has no area width. Does not change hit detection.")]
            [SerializeField, Range(0.10f, 1f)] private float _directionGlyphWidth = 0.54f;
            [SerializeField, Range(0.10f, 0.5f)] private float _contactMarkerRadius = 0.255f;
            [SerializeField, Range(0.10f, 0.5f)] private float _moveMarkerRadius = 0.27f;
            [SerializeField, Range(0f, 0.25f)] private float _lockMarkerPadding = 0.13f;

            [Header("Entrance (no loop)")]
            [SerializeField, Range(0f, 0.35f)] private float _enterSeconds = 0.13f;
            [SerializeField, Range(0f, 1f)] private float _enterOpacity = 0.72f;

            internal Color Ink => _ink;
            internal Color Highlight => _highlight;
            internal Color Neutral => _neutral;
            internal Color Move => _move;
            internal Color Hit => _hit;
            internal Color Cancel => _cancel;
            internal float PyroGoldMix => Mathf.Clamp01(_pyroGoldMix);
            internal float EdgeStroke => Mathf.Clamp(_edgeStroke, 0.01f, 0.12f);
            internal float SealStroke => Mathf.Clamp(_sealStroke, 0.01f, 0.12f);
            internal float AreaFill => Mathf.Clamp(_areaFill, 0f, 1.5f);
            internal float DirectionGlyphWidth => Mathf.Clamp(_directionGlyphWidth, 0.10f, 1f);
            internal float ContactMarkerRadius => Mathf.Clamp(_contactMarkerRadius, 0.10f, 0.5f);
            internal float MoveMarkerRadius => Mathf.Clamp(_moveMarkerRadius, 0.10f, 0.5f);
            internal float LockMarkerPadding => Mathf.Clamp(_lockMarkerPadding, 0f, 0.25f);
            internal float EnterSeconds => Mathf.Clamp(_enterSeconds, 0f, 0.35f);
            internal float EnterOpacity => Mathf.Clamp01(_enterOpacity);

            internal Settings Copy() => (Settings)MemberwiseClone();
        }

        internal const string ResourcePath = "Configs/SkillAimStyle";
        internal static Settings Default { get; } = new Settings();

        [SerializeField] private Settings _settings = new Settings();

        // One snapshot per HUD keeps cached meshes and compass colors in sync.
        internal static Settings Resolve(AimIndicatorStyle selected)
        {
            if (selected == null) selected = Resources.Load<AimIndicatorStyle>(ResourcePath);
            return selected != null && selected._settings != null ? selected._settings.Copy() : Default;
        }
    }
}
