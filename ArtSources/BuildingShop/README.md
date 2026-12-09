# Building shop art and interaction

Visual references: [Realm Depot in-game footage](https://www.bilibili.com/video/BV13r4y1n7GN/) (00:05-00:12), [Furnishings tab footage](https://www.bilibili.com/video/BV18T4y1o7hH/) (00:11-00:25), and the [Serenitea Pot wiki](https://wiki.biligame.com/ys/%E5%B0%98%E6%AD%8C%E5%A3%B6%E4%B8%96%E7%95%8C). The shop uses a dark catalog, ivory selection, rarity-tinted art and a paper details surface. It stays compact so the battlefield and hand remain available as drop targets.

- `BuildingShopPanel.prefab` sets the positions of the header, tabs, catalog, detail and footer. `BuildingShopPanelView` binds their content. A new page is shown only when a section exceeds four offers, avoiding a scroll/drag gesture conflict.
- Tap a row to preview, tap its price or Purchase to buy, and hold a row to inspect the card. Drop on the hand to buy, or on the board to buy and deploy a unit. Returning to the panel cancels. The UI never debits resources; the host owns settlement.
- The SVGs are original vector art, not screenshots or extracted UI. `banner.svg` is the shop illustration for the Favonius Banner when no card art is configured. Existing Mora, stars, unit art and lettering are reused.
- Export the SVGs at their declared `width` / `height` as transparent RGBA PNGs. Keep the existing Unity metadata in `Assets/Resources/UI/Battle/BuildingShop/`; `capsule.png` has 37 px left and right sprite borders.
- `ShopGlyphs.ttf` is a renamed, shop-only subset of [Noto Sans SC Medium](https://fonts.google.com/specimen/Noto+Sans+SC) (v2.004 via Google Fonts, SIL OFL 1.1; see `OFL-NotoSansSC.txt`). It covers the glyphs missing from the project's existing TMP atlas for the current shop labels and offers. Do not replace the shared HUD font when updating it.

## Verification

Run `GIC.Editor.BuildingShopUiSelfTest.Run` in Tuanjie (the building shop regression item under `Tools > TG > Battle`). In a battle, open the Protocol Core (both tabs), Good Hunter (a multi-item catalog), and Favonius Banner (upgrades only). Exercise insufficient funds, sellout, restock, and mutually exclusive upgrades. On mouse and touch, test price shortcuts, long presses, hand drops, cancellation inside the panel and legal/illegal battlefield drops. Check 16:9, 4:3, and a phone in landscape so the shop never covers the hand.
