# Mondstadt building art

Original fan-game artwork, based on the architecture and palette of Genshin Impact's Mondstadt. The protocol core and alchemy storefront are new interpretations for this game, not official assets. The two landmarks follow the cathedral's triple green spires and rose windows and the headquarters' crenellated front, red standards and offset belfry. The inn uses a stag sign and red awning; the workshop uses a teal annex, glassware and a luminous crafting stone.

## Source and export

- `models.py`: architectural geometry, stained glass, lanterns and props.
- `paint.py`: orthographic paint, directional shadow, shingle/stone patterns and aligned RGB lamp pass.
- `plates.py`: distinct card scenes, small portraits, and flat illustrated namecards.

Run `python3 -B ArtSources/Buildings/render.py` with NumPy and Pillow. Use `--building good_hunter` to isolate one building, or `--assets <directory>` to inspect exports without touching Unity assets. The generated images are committed so the editor/build has no Python dependency. Renders are text-free; the card UI supplies names, frames, stars and other game information.

Each building's `UnitConfig` entry supplies the card, avatar, namecard, static standee and RGB emission map. The standee and lamp map use identical, unrotated full-rect dimensions. In the lamp map black is unlit; the hand-painted RGB zones supply amber, stained glass or teal emission with local spill. Keep this map sRGB, no NPOT scaling or sprite packing. Preserve existing texture GUIDs when re-exporting.

## In-Editor Check

Use `Tools/TG/Check building presentation` for the six building configurations, continuous daylight curve, lamp gating, and existing construction/fracture checks. The cycle starts at 06:00 and uses the existing one game minute per simulated second (24 real minutes per full day); there is no separate wall-clock cycle. Look for sun direction and warmth at 06:00/18:15, amber windows and teal runes at 20:05, and neutral daylight at 12:00. Check a building under construction after dusk, then damage and destroy it. Lamps must remain within the rendered standee, never appear through fog/dimension clipping and go out on collapse. Leaving battle restores the directional key and shader globals; card, avatar and namecard art are unchanged by local battle light.
