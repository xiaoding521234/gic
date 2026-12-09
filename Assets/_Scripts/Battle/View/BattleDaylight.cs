using UnityEngine;

namespace GIC.Battle
{
    /// <summary>战斗世界的光照曲线。只消费对局时钟，不推进模拟或改动全局环境设置。</summary>
    internal sealed class BattleDaylight
    {
        private static readonly int AmbientId = Shader.PropertyToID("_GicBattleAmbientDelta");
        private static readonly int KeyId = Shader.PropertyToID("_GicBattleKey");
        private static BattleDaylight _owner;
        private static readonly Vector3 NoonKey = new Vector3(0.321f, 0.766f, -0.556f);
        private static readonly Vector3 MoonKey = new Vector3(-0.49f, 0.79f, 0.37f).normalized;

        private static readonly Look Moon = new Look(0f, new Vector3(0.28f, 0.40f, 0.66f),
            MoonKey, new Color(0.58f, 0.72f, 1f), 0.39f, 1f);

        private static readonly Look[] Looks =
        {
            Moon,
            Moon.At(285f),
            new Look(360f, new Vector3(0.91f, 0.77f, 0.70f), new Vector3(0.73f, 0.45f, -0.51f),
                new Color(1f, 0.77f, 0.59f), 0.82f),
            new Look(495f, new Vector3(1.02f, 0.99f, 0.95f), new Vector3(0.58f, 0.71f, -0.40f),
                new Color(1f, 0.94f, 0.82f), 1f),
            new Look(720f, Vector3.one, NoonKey, new Color(1f, 0.96f, 0.88f), 1f),
            new Look(960f, Vector3.one, new Vector3(-0.28f, 0.84f, -0.46f),
                new Color(1f, 0.96f, 0.88f), 1f),
            new Look(1095f, new Vector3(1.01f, 0.73f, 0.61f), new Vector3(-0.80f, 0.38f, -0.46f),
                new Color(1f, 0.64f, 0.45f), 0.8f),
            new Look(1185f, new Vector3(0.47f, 0.46f, 0.68f), new Vector3(-0.74f, 0.59f, 0.33f),
                new Color(0.74f, 0.66f, 0.97f), 0.49f),
            Moon.At(1260f),
            Moon.At(1440f),
        };

        internal readonly struct Look
        {
            internal readonly float Minute;
            internal readonly Vector3 Ambient, Key;
            internal readonly Color KeyColor;
            internal readonly float KeyStrength, Lamps;

            internal Look(float minute, Vector3 ambient, Vector3 key, Color keyColor, float strength, float lamps = 0f)
            {
                Minute = minute;
                Ambient = ambient;
                Key = key;
                KeyColor = keyColor;
                KeyStrength = strength;
                Lamps = lamps;
            }

            internal Look At(float minute) => new Look(minute, Ambient, Key, KeyColor, KeyStrength, Lamps);
        }

        private Light _key;
        private Quaternion _originalRotation;
        private Color _originalColor;
        private float _originalIntensity;
        internal float Lamps { get; private set; }

        internal static float MinutesAtSecond(int seconds) => (RTSFlowController.BattleClockStartMinutes
            + (long)Mathf.Max(0, seconds) * BattleMetrics.BattleClockMinutesPerSecond) % 1440;

        internal static Look Sample(float minutes)
        {
            float t = Mathf.Repeat(minutes, 1440f);
            for (int i = 1; i < Looks.Length; i++)
            {
                var b = Looks[i];
                if (b.Minute <= t) continue;
                var a = Looks[i - 1];
                float v = Blend(a.Minute, b.Minute, t);
                float lamps = Mathf.Max(1f - Blend(320f, 460f, t), Blend(1095f, 1205f, t));
                return new Look(t, Vector3.Lerp(a.Ambient, b.Ambient, v), Vector3.Lerp(a.Key, b.Key, v).normalized,
                    Color.Lerp(a.KeyColor, b.KeyColor, v), Mathf.Lerp(a.KeyStrength, b.KeyStrength, v), lamps);
            }
            return Moon;
        }

        private static float Blend(float a, float b, float t) => Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(a, b, t));

        internal static float LampPower(float night, bool underConstruction, float wear, bool ruined)
            => underConstruction || ruined ? 0f : Mathf.Clamp01(night) * (1f - 0.48f * Mathf.Clamp01(wear));

        internal void Apply(float minutes, Light key)
        {
            if (_owner != this)
            {
                _owner?.RestoreKey();
                _owner = this;
            }
            if (_key != key)
            {
                RestoreKey();
                _key = key;
                if (_key != null)
                {
                    _originalRotation = _key.transform.rotation;
                    _originalColor = _key.color;
                    _originalIntensity = _key.intensity;
                }
            }

            var look = Sample(minutes);
            var ambient = look.Ambient - Vector3.one;
            Shader.SetGlobalVector(AmbientId, new Vector4(ambient.x, ambient.y, ambient.z, 0f));
            Shader.SetGlobalVector(KeyId, new Vector4(look.Key.x, look.Key.y, look.Key.z, 1f));
            Lamps = look.Lamps;
            if (_key == null) return;
            _key.transform.rotation = Quaternion.LookRotation(-look.Key);
            _key.color = look.KeyColor;
            _key.intensity = _originalIntensity * look.KeyStrength;
        }

        internal void Reset()
        {
            RestoreKey();
            if (_owner != this) return;
            Shader.SetGlobalVector(AmbientId, Vector4.zero);
            Shader.SetGlobalVector(KeyId, Vector4.zero);
            _owner = null;
        }

        private void RestoreKey()
        {
            if (_key != null)
            {
                _key.transform.rotation = _originalRotation;
                _key.color = _originalColor;
                _key.intensity = _originalIntensity;
            }
            _key = null;
        }
    }
}
