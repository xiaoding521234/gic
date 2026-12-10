# 原神图标素材库（256 规范版）

从本地《原神》客户端（7.0）提取、经 alpha 修正与超分归一的全量图标源库，供全项目共用。图为**透明底裸图案（不含底板）**，绝大多数 256×256（`item_icons/` 有 6 张原始 128×128）。

| 目录 | 张数 | 内容 |
|---|---|---|
| `skills/` | 547 | 全角色技能图标：`Skill_S_<角色>_01` 元素战技、`Skill_E_<角色>` 元素爆发（去重后只留 HD）、`Skill_A_*` 普攻/武器形态 |
| `talents/` | 868 | `UI_Talent_S_*` 全量：角色命座 `_01..06` + 通用被动/探索天赋（Collect / Combine / Cook / Forge / Expedition…） |
| `monster_skills/` | 235 | `MonsterSkill_E_*` / `MonsterSkill_S_*` 怪物技能图标 |
| `item_icons/` | 277 | 物品图标：`100xxx/` 食材/料理材料/区域特产/鱼类 269 张、`currencies/` 货币 8 张（201 原石 / 202 摩拉 / 203 创世结晶 / 210 原粹树脂 / 221 星辉 / 222 星尘 / 223 纠缠之缘 / 224 相遇之缘）+ 名称映射两份 CSV + `_mapping/`（物品表 + TextMapCHS）+ 两张预览对照图 |

每目录各有 `README.md`，记录该批次的统计口径与提取管线。`item_icons/` 附带 28 MB 名称映射数据（`_mapping/MaterialExcelConfigData.json` + `TextMapCHS.json`），可在本地重跑 join 给新图标定名，无需再联网取表。

## 怎么用

1. **查图**：按角色内名找 `skills/Skill_S_<内名>_01.png`（战技）与 `skills/Skill_E_<内名>*.png`（爆发）；命座找 `talents/UI_Talent_S_<内名>_01..06.png`。
2. **角色内名不规律，勿按拼音猜**：安柏=`Ambor`、琴=`Qin`、诺艾尔=`Noel`、凯亚=`Kaeya`。完整 132 个内名速查表见 [`skills/README.md`](skills/README.md)。
3. **接入项目**：拷入 `Assets/Resources/UI/Skills/`，按技能语义改为小写下划线名（如 `Skill_S_Kaeya_01.png` → `frostgnaw.png`），然后在 `UnitConfig` 的对应技能条目上接 `icon` 字段。
4. **物品图标不能按编号猜物品**：文件名 `UI_ItemIcon_<图标编号>` 与物品 ID 是两套编号（21 例不一致，如原粹树脂 id=106 但图标是 210）。查名一律用 `item_icons/manifest_100xxx.csv` / `currencies_manifest.csv`（**以 icon 文件名为键**，列=icon,id,name,type,rank），或在 `_mapping` 表里按 icon 字段反查。
5. **别选带底板的图**：本库全是裸图案；技能框底板由 `Skill.prefab` 的 Badge 层渲染，带底板图会叠两层。
6. **改完 PNG 必须让 Unity 重新感知**：`AssetDatabase.ImportAsset(path, ForceUpdate)`，并在 `Icons.spriteatlas` 覆盖该目录时调用 `SpriteAtlasUtility.PackAtlases(...)`，否则运行时仍是 Library 里的旧页。
7. **物品图标接入**：拷入 `Assets/Resources/UI/Items/` 按物品语义改小写下划线名（如 `UI_ItemIcon_100061.png` → `raw_meat.png`），接 `ItemConfig` 的 icon 字段；items 目录自成 `Icons.spriteatlas` 打包源之一。

## 素材口径

- **alpha**：原神技能/命座类贴图 alpha 整体 ×0.8（最大约 204/255），直接使用会发虚。入库前按 `A≥8 → min(255, round(A×204→255))` 修正；技能/命座/怪物三库已全部修正（原生 255 的图未动）。**`item_icons/` 例外**：Texture2D 直导出 maxA=255、角区全透明，无此陷阱，未做修正。
- **超分**：`Upscayl digital-art-4x` + 强制终尺寸 `256×256`。同 artwork 的高低清变体（`_HD` 128 版 vs 无后缀 64 版、镜像副本）已按"IoU/像素比对留最高清"去重。
- **细线稿例外**：28~32px 白色细线稿族（UI 属性小图标等）超分会损坏图形，此类保持 raw 原版。

## 重新提取

管线与全部陷阱（AssetMap 定位、`AnimeStudio.CLI` 导出、alpha 修正、去重、超分、图集双跳）见 `.codely-cli/skills/gic-gi-extract/SKILL.md`。做新角色图标前**先查本库防重复解包**。

## 版权

图标为《原神》游戏内资源，版权归米哈游所有，本库仅用于本项目内部开发参考，不对外分发、不用于商业发行素材。
