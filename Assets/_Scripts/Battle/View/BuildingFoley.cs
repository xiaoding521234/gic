using System.Collections.Generic;
using GIC.Data;
using GIC.Framework;
using UnityEngine;

namespace GIC.Battle
{
    internal static class BuildingFoley
    {
        private static readonly Dictionary<string, AudioClip> Clips = new Dictionary<string, AudioClip>(5);
        private static readonly Dictionary<string, float> LastPlay = new Dictionary<string, float>(5);

        internal static void Play(BuildingCue cue, UnitName kind, float strength = 1f)
        {
            string name;
            float volume;
            switch (cue)
            {
                case BuildingCue.Foundation: name = "stone"; volume = .28f; break;
                case BuildingCue.Work:
                    name = kind == UnitName.GoodHunter || kind == UnitName.AlchemyWorkshop || kind == UnitName.FavoniusBanner
                        ? "timber" : "stone";
                    volume = .22f; break;
                case BuildingCue.Complete: name = kind == UnitName.FavoniusCathedral ? "bell" : "lock"; volume = .40f; break;
                case BuildingCue.Upgrade: name = "lock"; volume = .32f; break;
                case BuildingCue.Dispatch: name = "timber"; volume = .28f; break;
                case BuildingCue.Collapse: name = "collapse"; volume = .52f; break;
                case BuildingCue.Hit when strength >= .69f: name = "stone"; volume = .18f; break;
                default: return;
            }
            if (LastPlay.TryGetValue(name, out float last) && Time.unscaledTime - last < .105f) return;
            LastPlay[name] = Time.unscaledTime;
            if (!Clips.TryGetValue(name, out var clip))
                Clips[name] = clip = Resources.Load<AudioClip>("Audios/Building/" + name);
            if (clip != null) AudioManager.Instance?.PlaySFXOneShot(clip, volume);
        }
    }
}
