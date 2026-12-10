# GI 物品图标素材库（UI_ItemIcon）

来源：本地原神 7.0 客户端数据块提取（AnimeStudio.CLI + gi70.json AssetMap，2026-10-17）。
命名规律：物品图标 = `UI_ItemIcon_<图标编号>`（Texture2D 版=方形画布，本库存 Texture2D 版）。
**注意：图标编号 ≠ 物品 ID**（例：原粹树脂 id=106 但 icon=UI_ItemIcon_210；本族亦有 21 个编号≠id 条目）——一律以 manifest（icon 为键）或表内 icon 字段为准，勿按编号猜。

## 目录

- `100xxx/`：269 个唯一图标 — 食材/料理材料/区域特产/鱼类等 Material 族
- `currencies/`：8 个货币图标（201 原石 / 202 摩拉 / 203 创世结晶 / 210 原粹树脂 / 221 无主的星辉 / 222 无主的星尘 / 223 纠缠之缘 / 224 相遇之缘）
- `manifest_100xxx.csv` / `currencies_manifest.csv`：图标→中文名映射（**以 icon 文件名为键**，列=icon,id,name,type,rank）
- `preview_all.png`：全库缩略对照表（带编号+中文名）；`preview_five_foods.png`：五食物替换前后对照

## 名称映射来源

- 物品表：GitHub fork `theBowja/GenshinData-1`（Dimbreath GenshinData 3.2 版镜像）的 `ExcelBinOutput/MaterialExcelConfigData.json`（icon 字段对应文件名）
- 中文名：同仓库 `TextMap/TextMapCHS.json`（nameTextMapHash→中文）
- 覆盖：256/269 已定名；13 个为 3.2 版后新增素材（表无条目，CSV 标「未收录」）——需定名时换更新版物品表重跑 join

## 质量说明

- 原始导出 270 个文件：1 个重名导出（`100356 (0)` 与正身哈希一致，未入库）；`UI_ItemIcon_100151` 为近空占位图（maxA=36）属源数据自身
- alpha 特征：maxA=255、角区全透明，**无 GI 图标 ×0.8 半透明陷阱**，无需修正直接可用
- 分辨率：主体 256×256；6 个 128×128（100005/100041/100125/100126/100148/100151）

## 已接线（项目内，2026-10-17）

五食物换官方版（Assets/Resources/UI/Items/ 内容替换）：apple=100001 / raw_meat=100061(兽肉) / egg=100062(鸟蛋) / wheat=100017 / radish=100013(胡萝卜，白萝卜=100014 备选)。
货币五件（mora/primogem/intertwined_fate/acquaint_fate/masterless_starglitter）经 IoU=1.000 验证本就是官方原版，未动。
未换（GI 无对应物）：dandelion_wine（GI 无蒲公英酒物品）、magatama、武器三件、晶体七件、任务物品；stamina=GIC 自创语义（GI 最近似=原粹树脂 210，未换待拍板）。

## 扩充指引（新图标按需提取）

1. AssetMap 定位 blk：`rg -i -A 6 "Name.*UI_ItemIcon_<id>\x22" D:\Tool\AnimeStudio\maps\gi70.json`（\x22=收尾引号边界，防 201 匹配 2010）
2. 导出：`AnimeStudio.CLI.exe <blk> <out> --game GI --names "^UI_ItemIcon_<id>$"`（用 Texture2D 版）
3. 定名：ExcelBinOutput/MaterialExcelConfigData.json（icon 字段）+ TextMapCHS.json（nameTextMapHash→中文名）
