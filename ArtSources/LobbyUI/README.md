# Lobby UI Art

These are editable vector sources for the Genshin-inspired multiplayer and player-profile controls. They are original geometric drawings, not screenshots or extracted official button textures. The existing project font, portrait art, glass transitions, and BoxShadow component remain in use.

## Runtime Assets

- PNG exports: `Assets/Resources/UI/Lobby/`.
- Export size and nine-slice borders: `manifest.json` (left, bottom, right, top).
- Every PNG is an RGBA Sprite, 100 pixels per unit, bilinear, clamp, no mipmaps.
- Primary and secondary capsules, fields, and tiles each have normal, hover/focus, pressed, and disabled artwork. Keyboard focus deliberately shares hover artwork.
- Glyphs are white on transparent backgrounds. The prefab supplies their gold or muted tint. Medallions are separate sprites, so stretching a button never stretches its icon.
- Only straight strokes and flat gradients cross the nine-slice stretch region. Decorative marks stay inside fixed end caps or corners.

## Controls

- `Assets/Resources/Prefabs/UI/Button/OrnamentPrimaryButton.prefab`.
- `Assets/Resources/Prefabs/UI/Button/OrnamentSecondaryButton.prefab`.
- `Assets/Resources/Prefabs/UI/Button/OrnamentDropdown.prefab`.

`OrnamentButton` inherits standard uGUI Button behavior. Sprite swaps and serialized foreground/accent palettes handle pointer, keyboard, interactable, and CanvasGroup states without changing layout, fonts, or materials at runtime. Shadows use the existing BoxShadow component.

Small sprites are added to UICommon through the editor import hook in `LobbyPresentationAssets`, or the menu `Tools/TG/联机界面/补齐控件图集`. The backdrop and header illustration stay outside that atlas. No SVG runtime package or new shader is needed.

Export revised SVGs at the exact dimensions in the manifest, keep transparency, and retain the existing PNG metadata. Run `python3 tools/verify-lobby-assets.py` for static checks, then run the lobby regression menu in Tuanjie for import, sprite-state, and interaction checks. Browser layout images are not engine screenshots.
