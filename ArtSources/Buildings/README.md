# Mondstadt building art

Original fan-game artwork, based on architecture in Genshin Impact's Mondstadt. The protocol core is a GIC design, and the alchemy storefront is a GIC expansion of the open station in the square. The playable banner uses GIC's freestanding form with the Favonius blue and gold motif. The cathedral keeps the triple green spires and rose windows. The headquarters uses the crenellated front, red standards and offset belfry, with the existing `Assets/Art/KnightHQ` model as a local architectural reference.

The in-game views on the [Sara](https://wiki.biligame.com/ys/莎拉) and [Timaeus](https://wiki.biligame.com/ys/蒂玛乌斯) pages informed the storefront changes. Good Hunter now has pale canvas with rust trim, green menu pennants, open bottle shelves and a side hearth under its GIC stag sign and red tile roof. The workshop keeps its GIC teal annex and adds the original station's taller faceted pedestal, blue inscriptions, brass circular plate and clamps. Reference screenshots are not shipped as assets.

## Source and export

- `models.py`: architectural geometry, stained glass, lanterns and props.
- `paint.py`: orthographic paint, directional shadow, shingle/stone patterns and aligned RGB lamp pass.
- `plates.py`: distinct card scenes, small portraits, and flat illustrated namecards.
- `motion.py`: per-building piece order, joint pivots, assembly timing and paint/light atlases. Each group is rendered separately so the faces beneath a moving roof, sign or gate are preserved. Idle shutters, fabric and signs share one mesh with their shell; no video or physics is required.
- `foley.py`: original stone, timber, bell, latch and collapse cues.

Run `python3 -B ArtSources/Buildings/render.py` with NumPy and Pillow. Use `--building good_hunter` to isolate one building, or `--assets <directory>` to inspect exports without touching Unity assets. The generated images are committed so the editor/build has no Python dependency. Renders are text-free; the card UI supplies names, frames, stars and other game information.

Each building's `UnitConfig` entry supplies the card, avatar, namecard, static standee and RGB emission map. The standee and lamp map use identical, unrotated full-rect dimensions. In the lamp map black is unlit; the hand-painted RGB zones supply amber, stained glass or teal emission with local spill. Keep this map sRGB, no NPOT scaling or sprite packing. Preserve existing texture GUIDs when re-exporting.

Run `python3 -B ArtSources/Buildings/motion.py` after changing piece geometry; use `--building` to rebake just one. Run `python3 tools/verify-building-motion.py` to check alignment, composition and atlas limits. The atlases under `Assets/Resources/Battle/BuildingMotion` use normalized bottom-origin pivot/rect coordinates; their paint and light rectangles must remain identical. `UnitView` keeps the previous render path for unsupported materials, unfitted assets and freeze effects.

Destruction cuts the currently shown mesh across its painted parts. It keeps the atlas coordinates, damage and construction visibility, and kills emission on impact. The shards land and settle as a single independent effect; assembly tracks are not reused for destruction.

## In-Editor Check

Use `Tools/TG/Check building presentation` for the six building configurations, continuous daylight curve, lamp gating, and existing construction/fracture checks. The cycle starts at 06:00 and uses the existing one game minute per simulated second (24 real minutes per full day); there is no separate wall-clock cycle. Look for sun direction and warmth at 06:00/18:15, amber windows and teal runes at 20:05, and neutral daylight at 12:00. Check a building under construction after dusk, then damage and destroy it. Lamps must remain within the rendered standee, never appear through fog/dimension clipping and go out on collapse. Leaving battle restores the directional key and shader globals; card, avatar and namecard art are unchanged by local battle light.

Test three simultaneous builds, a work-in-progress collapse, a confirmed and a rejected placement on mouse and touch, and a normal versus a quick deployment purchase. Check that reconstruction from a snapshot does not replay work beats or chest opening, and that HQ only opens its gate for a successful dispatch. Check selected buildings through multiple fog/dimension switches and observe the army and UI in a mobile siege; hardware profiling is separate from the asset and managed API checks.
