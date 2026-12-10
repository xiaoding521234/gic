using System;
using System.Collections.Generic;
using GIC.Data;
using UnityEngine;

namespace GIC.Battle
{
    internal sealed class BuildingMotion
    {
        internal const string Path = "Battle/BuildingMotion/";
        private static readonly Dictionary<UnitName, BuildingMotion> Cache = new Dictionary<UnitName, BuildingMotion>(6);

        [Serializable]
        internal sealed class Part
        {
            public string id, motion;
            public float start, end, dy, wear;
            public float[] bounds, pivot, uv;
            internal Rect Canvas => new Rect(bounds[0], bounds[1], bounds[2], bounds[3]);
            internal Vector2 Pin => new Vector2(pivot[0], pivot[1]);
            internal bool IdleOverlay => motion == "cloth" || motion == "door" || motion == "sign" || motion == "canopy";
        }

        [Serializable]
        internal sealed class Layout
        {
            public string feature;
            public int width, height;
            public Part[] parts;
        }

        internal readonly Layout Art;
        internal readonly Texture2D Paint, Light;
        internal readonly int ShellIndex, FeatureIndex;

        private BuildingMotion(Layout art, Texture2D paint, Texture2D light)
        {
            Art = art;
            Paint = paint;
            Light = light;
            ShellIndex = Array.FindIndex(art.parts, p => p.id == "shell");
            FeatureIndex = Array.FindIndex(art.parts, p => p.id == art.feature);
        }

        internal static string Key(UnitName kind) => kind switch
        {
            UnitName.FavoniusBanner => "favonius_banner",
            UnitName.GoodHunter => "good_hunter",
            UnitName.AlchemyWorkshop => "alchemy_workshop",
            UnitName.FavoniusCathedral => "favonius_cathedral",
            UnitName.KnightsOfFavonius => "knights_of_favonius",
            UnitName.ProtocolCore => "protocol_core",
            _ => null,
        };

        internal static BuildingMotion Get(UnitName kind)
        {
            if (Cache.TryGetValue(kind, out var cached)) return cached;
            string key = Key(kind);
            if (key == null) return null;
            var data = Resources.Load<TextAsset>(Path + key);
            var paint = Resources.Load<Texture2D>(Path + key + "_paint");
            var light = Resources.Load<Texture2D>(Path + key + "_light");
            var layout = data != null ? JsonUtility.FromJson<Layout>(data.text) : null;
            if (layout?.parts == null || layout.parts.Length < 2 || layout.parts.Length > 12 || paint == null || light == null
                || paint.width != layout.width || paint.height != layout.height || light.width != paint.width || light.height != paint.height)
                return null;
            foreach (var p in layout.parts)
                if (p == null || p.bounds?.Length != 4 || p.uv?.Length != 4 || p.pivot?.Length != 2 || p.end <= p.start)
                    return null;
            var motion = new BuildingMotion(layout, paint, light);
            Cache.Add(kind, motion);
            return motion;
        }

        internal struct Pose
        {
            internal Vector2 Shift, Scale;
            internal float Roll, Alpha, Lamp, Wind, Damage;
        }

        internal static float Smooth(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        internal static Pose Sample(Part part, int index, float progress, float time, float night,
            float wear, float activity, float opening)
        {
            var value = new Pose { Scale = Vector2.one, Alpha = 1f };
            bool building = progress < 1f;
            bool basePart = part.id == "base";
            if (building)
            {
                float t = Mathf.InverseLerp(part.start, part.end, progress);
                float remaining = 1f - t;
                // Reveal the footing in place. Every other joint seats straight down without overshoot.
                if (!basePart) value.Shift.y = Mathf.Clamp(part.dy, 0f, .075f) * remaining * remaining * remaining;
                value.Alpha = basePart ? Mathf.Lerp(.26f, 1f, Smooth(t / .52f)) : Smooth(t / .26f);
                if (part.motion == "cloth" || part.motion == "canopy") value.Scale.y = Mathf.Lerp(.12f, 1f, Smooth(t));
            }

            // 不同表面在不同暮色阈值接通；常亮装置与普通窗灯分开。
            float flicker = .94f + .06f * Mathf.Sin(time * 2.3f + index * 1.7f);
            float darkness = Mathf.Lerp(.07f, .39f, (index % 5) / 4f);
            value.Lamp = building ? 0f : Smooth(Mathf.InverseLerp(darkness, .89f, night)) * flicker;
            if (!building && (part.motion == "bench" || part.motion == "crystal"))
                value.Lamp = Mathf.Clamp01(value.Lamp * .62f + .26f + .085f * Mathf.Sin(time * 2.8f) + .75f * activity);
            else if (!building && part.motion == "door") value.Lamp = Mathf.Max(value.Lamp, opening * .75f + activity * .50f);
            else if (!building && part.id == "facade") value.Lamp = Mathf.Clamp01(value.Lamp + activity * .76f);
            else if (!building && part.motion == "cloth") value.Lamp = Mathf.Clamp01(value.Lamp + activity * .60f);
            value.Lamp *= 1f - .66f * wear;
            value.Damage = Smooth(Mathf.InverseLerp(.14f, .85f, wear)) * part.wear;
            if (!building)
            {
                switch (part.motion)
                {
                    case "cloth": value.Wind = (.55f + .45f * Mathf.Sin(time * 1.35f)) * (.78f + activity); break;
                    case "canopy": value.Wind = .28f + .11f * Mathf.Sin(time * 1.83f); break;
                    case "sign": value.Roll += Mathf.Sin(time * 2.1f) * (3.4f + activity * 5f); break;
                    case "crystal": value.Shift.y += Mathf.Sin(time * 1.92f) * .022f + activity * .018f; break;
                    case "door":
                        float side = part.id == "door_left" ? -1f : 1f;
                        value.Scale.x *= Mathf.Lerp(1f, .16f, opening);
                        value.Roll += side * opening * 2f;
                        break;
                }
            }
            return value;
        }
    }
}
