# 原神图标素材库（256 规范版）

从本地《原神》客户端（7.0）提取、经 alpha 修正与超分归一的全量图标源库，供全项目共用。所有图为 **256×256、透明底裸图案（不含底板）**。

| 目录 | 张数 | 内容 |
|---|---|---|
| `skills/` | 547 | 全角色技能图标：`Skill_S_<角色>_01` 元素战技、`Skill_E_<角色>` 元素爆发（去重后只留 HD）、`Skill_A_*` 普攻/武器形态 |
| `talents/` | 868 | `UI_Talent_S_*` 全量：角色命座 `_01..06` + 通用被动/探索天赋（Collect / Combine / Cook / Forge / Expedition…） |
| `monster_skills/` | 235 | `MonsterSkill_E_*` / `MonsterSkill_S_*` 怪物技能图标 |

每目录各有 `README.md`，记录该批次的统计口径与提取管线。

## 怎么用

1. **查图**：按角色内名找 `skills/Skill_S_<内名>_01.png`（战技）与 `skills/Skill_E_<内名>*.png`（爆发）；命座找 `talents/UI_Talent_S_<内名>_01..06.png`。
2. **角色内名不规律，勿按拼音猜**：安柏=`Ambor`、琴=`Qin`、诺艾尔=`Noel`、凯亚=`Kaeya`。完整 132 个内名速查表见 [`skills/README.md`](skills/README.md)。
3. **接入项目**：拷入 `Assets/Resources/UI/Skills/`，按技能语义改为小写下划线名（如 `Skill_S_Kaeya_01.png` → `frostgnaw.png`），然后在 `UnitConfig` 的对应技能条目上接 `icon` 字段。
4. **别选带底板的图**：本库全是裸图案；技能框底板由 `Skill.prefab` 的 Badge 层渲染，带底板图会叠两层。
5. **改完 PNG 必须让 Unity 重新感知**：`AssetDatabase.ImportAsset(path, ForceUpdate)`，并在 `Icons.spriteatlas` 覆盖该目录时调用 `SpriteAtlasUtility.PackAtlases(...)`，否则运行时仍是 Library 里的旧页。

## 素材口径

- **alpha**：原神图标贴图 alpha 整体 ×0.8（最大约 204/255），直接使用会发虚。入库前按 `A≥8 → min(255, round(A×204→255))` 修正；本库已全部修正（原生 255 的图未动）。
- **超分**：`Upscayl digital-art-4x` + 强制终尺寸 `256×256`。同 artwork 的高低清变体（`_HD` 128 版 vs 无后缀 64 版、镜像副本）已按"IoU/像素比对留最高清"去重。
- **细线稿例外**：28~32px 白色细线稿族（UI 属性小图标等）超分会损坏图形，此类保持 raw 原版。

## 重新提取

管线与全部陷阱（AssetMap 定位、`AnimeStudio.CLI` 导出、alpha 修正、去重、超分、图集双跳）见 `.codely-cli/skills/gic-gi-extract/SKILL.md`。做新角色图标前**先查本库防重复解包**。

## 版权

图标为《原神》游戏内资源，版权归米哈游所有，本库仅用于本项目内部开发参考，不对外分发、不用于商业发行素材。
