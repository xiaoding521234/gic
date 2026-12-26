---
name: gic-gi-extract
description: GIC 本地原神资源提取（gi-extract）使用规范。触发条件：一切"从原神里提取/导出/挖资源"类需求——提取技能图标、角色图标、命座图标、UI 素材、贴图、插画；查某个资源在游戏文件里的内部名/叫什么/在哪；原神解包；外部 AI 工具处理好的图标素材落地项目（透明底核验/降 256/内容替换/强制重导入）；判定图标图案内容对不对、有没有残留；症状式：按角色名在 AssetMap 搜不到（内名陷阱）、提取出的图标半透明（alpha 陷阱）、图标带/不带底板。触发词：提取图标、原神解包、AssetMap、AnimeStudio、内部名、内名、图标落地、新角色图标、技能图标接线、换技能图标、透明底、半透明、抠底板、底板、Upscayl、超分、白线稿、图标素材、官方素材。凡话题涉及"本地原神资源提取/定位/图标素材落地"即激活，不确定时也激活。
---

# GIC 本地原神资源提取（gi-extract）

从本地《原神》客户端提取任意资源（技能图标、命座图标、贴图、插画等）。也适用于"在游戏文件里找某个资源叫什么/在哪"的定位需求。

## 触发条件

一切"从原神里提取/导出/挖资源"类需求：提取技能图标、角色图标、命座图标、UI 素材、贴图、插画；查某个资源在游戏文件里的内部名；原神解包。外部 AI 工具处理好的图标素材落地项目（透明底核验/降 256/内容替换/强制重导入）；判定图标图案内容对不对、有没有残留。症状式：按角色名在 AssetMap 里搜不到（内名陷阱）、提取出的图标半透明（alpha 陷阱）、图标带/不带底板。凡话题涉及"本地原神资源提取/定位/图标素材落地"即激活，不确定时也激活。

## 资产地图与工具（本机现状）

- **全量 AssetMap**：`D:\Tool\AnimeStudio\maps\gi70.json`（987MB，279 万条目）。条目字段：Name / Container / **Source（blk 绝对路径）** / PathID / Type / Hash / Offset。**只覆盖 Streaming 侧 1925 个 blk**（`YuanShen_Data\StreamingAssets\AssetBundles\blocks\`）；Persistent 侧（522 blk、仅 1.2GB）不在图内，需 CLI 直扫
- **提取工具**：`D:\Tool\AnimeStudio\AnimeStudio-net10-1ccfbc16bf7fe625e8295bac8074ac3b1b9a065b\AnimeStudio.CLI.exe`（.NET，net9/net10 两版）。GUI 同目录
- **AssetMap 可能过期**：地图是某时刻快照（当前这份建于 2026-08-21，游戏 8-27 热更过但 blk 未变），如果 rg 命中与 CLI 实际导出对不上，重新扫或直接 CLI 全量扫 blk
- 归档位置：提取产物入 `webrefs/genshin-unpack/extracted/<主题>/`（alpha 修正后）+ README 登记 webrefs/README.md 索引；**图标三库（skills 547 / talents 868 / monster_skills 235）已迁入仓库 `ArtSources/GenshinIcons/`（2026-12-10，随 git 供全项目共用），更新图标改那边**

## 操作流程（四步）

### 1. AssetMap 定位

```powershell
# 搜资源名（PS5.1 无引号安全写法；"Name.*" 里 .* 必须写全，两个点不够跨 `" "`）
rg -i -c "Name.*关键词" "D:\Tool\AnimeStudio\maps\gi70.json"
rg -i -A 8 -m 5 "Name.*精确资源名" "D:\Tool\AnimeStudio\maps\gi70.json"   # 拿 Source blk 路径
# 枚举某角色的全部贴图类资产（-U 多行按条目匹配）
rg -U -o "\{[^{}]*<角色内名>[^{}]*\}" "D:\Tool\AnimeStudio\maps\gi70.json"
```

### 2. CLI 导出（单 blk 秒级）

```powershell
& "D:\Tool\AnimeStudio\AnimeStudio-net10-...\AnimeStudio.CLI.exe" "<Source 里的 blk 路径>" "<输出目录>" --game GI --names "<正则>"
```

- `--names` 是正则（如 `"Anbi|Kaeya"`）；**不要传** `--types "Texture2D|Sprite"`（会报 invalid format 然后只导 Sprite），省略 `--types` 时 Texture2D+Sprite 双版本都会出（分 `Texture2D\`/`Sprite\` 子目录）
- **用 Texture2D 版**（规整方形画布）；Sprite 版是紧裁剪的奇数尺寸
- 大范围扫（无图可依）可直接把 blk 目录当 input，522 文件（Persistent）≈数分钟，Streaming 1925 文件=长任务走后台

### 3. alpha 修正（GI 图标专属坑）

GI 图标类贴图 alpha 整体 ×0.8（max≈204/255），直接入库会发虚半透明。修正：`A≥8 → min(255, round(A×255/204))`。非图标类（插画等）max=255 不用动——先采样 maxA（150~220 区间才修正）。

### 4. 与项目图比对验证（判定"同 artwork"）

项目现有旧图标多为**深色底板烘焙版**（角透明≈20%），游戏提取=**裸图形**（角透明≈50-70%）：
- IoU/像素 diff 都会被底板淹没失效 → 用**拼图对照表 + analyze_multimedia 内容判定**（每行：参考图 vs 候选，问"哪格是同一 artwork"）
- 裸图形之间互比则 IoU+RGB diff 直接有效（同 artwork 镜像副本 IoU≈90-100%）
- **2026-09-10 用户拍板：Fandom/网络图库一律不用**，官方素材只认本地游戏提取；比对佐证只做多模态内容判定，不做网络下载

### 3b. 超分到目标尺寸（Upscayl，2026-09-10 用户指定工具）

统一用本地 **Upscayl**（`D:\Ai\Upscayl`），不走在线超分工具。内置 CLI：
```powershell
& "D:\Ai\Upscayl\resources\bin\upscayl-bin.exe" -i <输入文件或目录> -o <输出文件或目录> -n digital-art-4x -m "D:\Ai\Upscayl\resources\models" -f png -r 256x256
```
- 模型选 `digital-art-4x`（2D 图标/线稿最合适；其余：upscayl-standard/high-fidelity/remacri/ultramix/ultrasharp/lite）
- 4x 超分后 `-r 256x256` 强制终尺寸（64px 源正好 4x=256 不重采样；100/128px 源超分后降采样到 256）
- alpha 透明自动保持（实测 corner 透明像素保留）；支持目录批量（-i 目录 -o 目录，文件名保持）
- **冗余图标先去重再选规范版**：同 artwork 多分辨率变体（`_HD` 128 版 vs 无后缀 64 版）或镜像副本（U 系列）——逐对比对（IoU+RGB diff），只留最高清源进交付目录（2026-09-10 用户拍板"优先使用高清晰的"）
- **细密线稿勿超分（2026-10-07 拍板「这些小图标都不需要超分，直接用官方的即可」）**：28~32px 白色细线稿图标族（UI 属性小图标，如 UI_Icon_SP/MaxHp 族）Upscayl digital-art-4x 会损坏图形（SP 实证、用户目检否决）——此类 raw 原版直接入库（40px 级显示槽轻微放大属预期）；超分仍适用于 64px+ 大图标/角色技能图标（2026-09-10 各批实证无损）。判定：线宽≤2px 的纯白线稿=raw 直入；带渐变/光晕的彩色图标=超分照旧。

### 3c. AI 处理图落地协议（用户外部 AI 工具处理好的图入项目，2026-09-10 实证）

1. **下载+透明底核验**：`curl.exe -o` 落 `.codely-cli/tmp`（PS5.1 里 `curl` 是 Invoke-WebRequest 别名，必须显式 `curl.exe`）。判"真透明底"三件样：`Format32bppArgb`、alpha=0 占比（背景约 70-80%）、主体 alpha 满值 255（边缘少量半透明=正常抗锯齿）
2. **尺寸归一 256**：图标全库 256 一档标准；1024 大图高质量降回 256（`Graphics.InterpolationMode=HighQualityBicubic + PixelOffsetMode=Half`）——同显示尺寸下 1024 白占 16× 显存零收益
3. **内容替换落地**：同名覆盖目标 PNG（guid/meta 不变零风险）；GDI+ 落盘走"内存副本→临时路径→`Move-Item -Force`"（FromFile 锁源+Save 同路径必炸）
4. **强制重导入**：`AssetDatabase.ImportAsset(path, ForceUpdate)`——shell 改 Assets 下 PNG Unity 不感知，不重导入用户看到的是旧缓存；回读验证 texture 尺寸/sprite rect/importer 类型/ppU

### 4b. 内容验证工具箱（识图 AI 不可信——2026-09-10 用户拍板原话"不要相信识图的ai，经常不准确"）

判定"图案是什么/箭头是否残留/主体是否损伤"**不得以识图 AI 读数为证据**，用像素脚本三件套（PS + System.Drawing，实测可用）：

- **连通域分析**：阈值 ≥16/≥64 双档 BFS 标注，输出每簇 count+bbox——定位独立元素（箭头/菱形/杂散块）及归属
- **行区段打印**：每行每簇 `[C簇号 起x-止x]`——看形状结构、元素间距、是否相连
- **ASCII 渲染**：`#≥192 +≥96 .≥48 :≥16 ≥1`，关键区 1:1 或全图 2x 降采样——直接目视形状，比识图可靠
- **与原图 diff**：removed/added bbox+count、Δalpha 分桶（1-15/16-47/48-127/≥128）；**不同源图先做 ±1px 偏移搜索再 diff**（AI 重渲染常有 ~1px 错位，直接 diff 会假报主体大面积损伤）
- 多模态识图仅垫深色合成图后作粗检参考；识图与像素数据冲突时信像素；最终验收一律交用户目检
- **抠底板（带底图→透明底）勿猜阈值**：badge_candidate2 参照图逐像素距离法一步到位（K=45）——按与参照底板色的像素距离二值化，比手调阈值稳

## 命名规律（GI 资源内部名）

| 系列 | 含义 |
|---|---|
| `Skill_S_<角色>_01` | 元素战技图标（`_HD` 后缀=128 高清变体） |
| `Skill_E_<角色>(_01)` | 元素爆发图标 |
| `Skill_A_00..04` | 通用普攻武器图标：00=拳 01=单手剑 **02=弓** 03=交叉矛 04=双手剑；法器按元素另有命名 |
| `UI_Talent_S_<角色>_01..06` | 命座 C1-C6 图标 |
| `UI_Talent_U_<角色>_01/02` | **E/Q 技能的镜像缩略图，不是被动天赋图标** |
| `UI_Talent_S_<通用名>` | 通用被动图标（Collect/Combine/Cook/Forge/Expedition…），瞄准/滑翔类不在其中（资源名未定位，但项目现有图已验证即官方原画） |
| `UI_AvatarIcon_<角色>`(+_Side/_Card/_Circle) | 头像系列 |
| `Gcg_CardFace_*` / `UI_Gcg_*` | 七圣召唤卡面 |
| `UI_ItemIcon_<编号>` | 物品/材料/货币图标（**编号≠物品ID**：原粹树脂 id=106/icon=210、纠缠之缘=223 非 403；定名一律走 MaterialExcelConfigData 的 icon 字段，勿凭记忆猜） |

**角色内名≠角色拼音/英文名**，必须先验证再搜：安柏=`Ambor`（Anbi 零命中陷阱）、琴=`Qin`、诺艾尔=`Noel`。拿不准时先用已知角色对照（凯亚=Kaeya 是全拼写，Ambor 却是缩合——无规律可循，逐个验）。

## 陷阱清单（实测踩过）

1. **PS5.1 rg 引号**：含 `"` 的 pattern 会被吞并炸正则——pattern 一律不含双引号（用 `Name.*` 形式）；`&`/`|` 也不能裸拼
2. **PS 函数返回二维数组被解卷**：`return $m` 后 `$m1[$y,$x]` 变成取两元素切片（恒真）——遮罩/矩阵别过函数边界，主作用域内联
3. **GDI+ 已销毁位图**：`$fix=$raw` 后 `$raw.Dispose()` → DrawImage 报 "Parameter is not valid"，且空图静默继续——Dispose 前确认没有别名引用
4. **rg `$` 行尾锚**：AssetMap 的 Name 行以 `",` 结尾，`Skill_A_0[0-4]$` 永远零命中——别加 `$`
5. **Persistent vs Streaming**：图内零命中≠游戏没有——Persistent 侧直扫兜底
6. **长任务**：Streaming 全量扫走 run_in_background + 日志落盘
7. **GDI+ Rectangle 构造绑定**：`New-Object System.Drawing.Rectangle(0,0,w,h)` 报 "System.Object[] → UInt32" 转换异常（Bitmap 同款写法正常）——改用 `[System.Drawing.Rectangle]::new()`；带 Rectangle 参数的 DrawImage 重载同坑，裁剪先 `Clone([rect], format)` 再用简单重载
8. **识图 AI 与像素/用户目检冲突时信像素**（2026-09-10 用户拍板，详见 4b）——识图失效两型："白底渲染骗报图案丢失"（透明底白线稿单图分析必中）、"形状语义读错"
9. **提亮/增亮禁动 alpha 覆盖范围**（2026-09-10 命座图标实证，用户拍板回退）：alpha 半提升会把抗锯齿边缘+极淡纹理+噪点一起实体化=糊成一坨。只提**既有实体像素（alpha≥128）**的 RGB 亮度；低 alpha 区一律不动。若某区域"暗"的根因是 alpha 本来就低（柔光/半透明设计），先出对比图让用户拍方向再动手
10. **图集双跳陷阱（2026-09-10 凯亚批实证）**：Skills/Items 图标运行时由 **Icons.spriteatlas**（打包 Skills+Items 两文件夹）供图——shell 换 PNG 后除 ImportAsset 外还要 `SpriteAtlasUtility.PackAtlases(全部图集, activeBuildTarget)` 强制重打包防 Library 旧页；像素验证读回必须按 `sp.uv`（图集页真实坐标）取区域——`sp.rect` 是源图自身矩形（恒 (0,0,256,256)），按它读=读到页上别人的图案（多张 sprite 同 rect 假象）；紧凑打包时区域≠256 方形属正常（读回的是 tight bbox）。**图集归属反查（2026-10-18 元素批实证，详 docs/14 §159）**：`.spriteatlas` 文本 rg 搜路径**恒零命中**（packables=guid 引用不含路径）、`FindProperty("m_Packables")` 读恒 arraySize=0 也不可靠——**唯一正解=`AssetDatabase.GetDependencies(图集路径, false)` 反查目标 png**；ImportAsset 后回读 `sprite.textureRect` 仍旧尺寸=Library 旧页在供旧图，PackAtlases 后翻新+各 sprite 区域互异才闭环

## 物品图标（UI_ItemIcon）提取与素材库（2026-10-17 实证）

素材库=`ArtSources/GenshinIcons/item_icons/`（随 git；100xxx 食材/材料/特产/鱼类全族 269 唯一图标 + 货币 8 件 + manifest 两份〔**以 icon 文件名为键**〕+ `_mapping/`=MaterialExcelConfigData.json+TextMapCHS.json；扩充定名直接复用 `_mapping` 重跑 join）。

- **定位 blk**：`rg -i -A 6 "Name.*UI_ItemIcon_<id>\x22" gi70.json`（`\x22`=收尾引号边界，防 201 匹配 2010）；**导出**：`CLI <blk> <out> --game GI --names "^UI_ItemIcon_<id>$"`，取 Texture2D 版——同 blk 常有重名 `(0)` 导出（占位小图或哈希一致副本），取正身；100xxx 全族只聚在 3 个 blk
- **定名映射**（游戏文件内 Excel 均哈希名不可直提，Persistent 直扫也零命中）：GitHub fork `theBowja/GenshinData-1`（Dimbreath GenshinData 3.2 镜像）`ExcelBinOutput/MaterialExcelConfigData.json`（icon+nameTextMapHash）+ `TextMap/TextMapCHS.json`；jsdelivr 单文件 ≤20MB 上限（TextMapCHS 24.8MB 走 raw --retry 实成）；UIGF-org/GenshinData `TextMapFull/*.7z`=现版本全量 TextMap 兜底；3.2 表覆盖不到 3.2 后新增素材（CSV 标未收录）
- **alpha 干净**：Texture2D 直导出 maxA=255 角区全透明，**无 ×0.8 半透明陷阱**（该陷阱只在旧 Sprite 提取路径出现过）；个别占位图标（100151 maxA=36）属源数据自身
- **已接线**：五食物换官方版（apple=100001 / raw_meat=100061 兽肉 / egg=100062 鸟蛋 / wheat=100017 / radish=100013 胡萝卜，白萝卜=100014 备选）；**货币五件 IoU=1.000 本就是官方原版勿再换**（mora=202 / primogem=201 / intertwined_fate=223 / acquaint_fate=224 / masterless_starglitter=221）；创世结晶 GenesisCrystal=1007 实装（icon=203）；GI 无蒲公英酒物品（dandelion_wine 维持自创图）
- 内容替换后必走：`ImportAsset(ForceUpdate)` + `PackAtlases` + 回读（压缩图集页 GetPixels 不可行——sprite 在位+textureRect 区域互异即可，见陷阱 10 退化验证）

## 角色技能图标落地流水线（新角色转正重复执行，2026-09-10 六角色实证）

用户按「角色名：源图A（槽A），源图B（槽B）…」给映射，"通用X"=改接共享通用图。已跑通六角色（安柏/凯亚/芭芭拉/丽莎/诺艾尔/行秋），单角色约十分钟零返工；素材基本都在 **`ArtSources/GenshinIcons/skills/`** 与 **`ArtSources/GenshinIcons/talents/`** 库（随 git，132 内名速查表在 `ArtSources/GenshinIcons/skills/README.md`；2026-12-10 从 webrefs 迁入仓库）。

1. **取事实**：读 `docs/units/{势力}/{角色}.md`（技能清单+类型+图标短名）→ rg UnitConfig 该角色 skillID 段的 icon 状态（**`skillID: 3` 会被 `skillID: 3001…` 子串误匹配**，须带 `\b` 或看行尾逗号核对）→ icon 三态：有 guid=内容替换；`fileID: 0`=空引用，需新建文件+显式接线；技能条目整个缺失=数据缺口回问用户。guid 比对一律 `AssetDatabase.AssetPathToGUID`（meta 是密文）
2. **定文件名**：个人技能=枚举 `ToSnakeCase` 全名（`Xingqiu_RaindeepGate`→`xingqiu_raindeep_gate`）；`Common_*`=短名通用图（walk/teleport/fly/amphibious），**共享 sprite 接线**（多单位 icon 字段指同一文件，勿按角色复制文件）
3. **槽位语义词**（skillType 值）：移动=1、战技 Normal=2、爆发 Burst=3、命座 Talent=4、延奏 Enso=6、变奏 Henka=7、契约 Contract=8。用户口中的"通用战技"=catalyst_skill（法器角色）、"通用瞬移"=teleport、"通用两栖"=amphibious、"通用移动"=walk
4. **落盘**：旧图备份 `tmp/{角色}_icon_backup` → Copy-Item + MD5 校验
5. **Unity 一镜到底**（单个 exec_editor_script，模式见六角色批）：`ImportAsset(ForceUpdate)`——**新文件先 ImportAsset 触发首导**（`AssetImporter.GetAtPath` 对未注册文件返回 null）再配 TextureImporter（textureType=Sprite/ppu=100/maxSize=2048/alphaIsTransparency/无 mipmap）+ SaveAndReimport → 接线：`SerializedObject(cfg)` → `unitDataList` 按 `unitName.enumValueFlag==<角色值>` 找元素 → `skills` 按 `skillID.enumValueFlag` 匹配 → `icon.objectReferenceValue = AssetDatabase.LoadAssetAtPath<Sprite>(路径)` → ApplyModifiedProperties+SetDirty+SaveAssets 写穿 → `SpriteAtlasUtility.PackAtlases(全部图集, activeBuildTarget)` → 按 `sp.uv`（图集页真坐标）读回 alpha 分布对比源图（陷阱 10：`sp.rect` 恒源图矩形）
6. **收尾**：改指型接线后 rg 旧 guid 查孤儿（图集文件夹打包记录不算引用）；更新"技能图标体系"记忆的接线现状/待拍板；画面验收一律交用户目检

## 成果案例

- 安柏全套（2026-09-10）：`webrefs/genshin-unpack/extracted/ambor_skills/`（含与项目图标的逐张验证结论）
- 通用图标批次（2026-09-10）：武器五图 claymore/sword/polearm/gauntlet/catalyst_skill + teleport（=Skill_S_Chasca_03）新入库、walk（=Chevreuse_07）/reveal（=Mika_05）/constellation 换源；fly.png 换源=UI_Talent_S_Liuyun_07（闲云 Crane Form 滑翔速度被动，用户 AI 工具移除右下角提升双箭头，1024 透明底降回 256 内容替换落地，【目检】通过）
- 凯亚四技能（2026-09-10 晚）：frostgnaw←Skill_S_Kaeya_01（带白光晕，源 100×100 maxA=226 在修正窗外未修，Upscayl 后 238）、glacial_waltz←Skill_E_Kaeya_01_HD、hidden_strength（延奏）←UI_Talent_S_Qin_02、coldblooded_blade（变奏）←UI_Talent_S_Kaeya_05；内容替换法+ImportAsset+PackAtlases+sp.uv 读回验证全链绿
- 五角色批（2026-09-10 晚，流水线成形）：芭芭拉（战技改接 catalyst_skill、延奏**新建** heartfelt_devotion=C1 原空引用）、丽莎（移动改接 teleport、延奏**新建** rose_mark=C3 原空引用）、诺艾尔（C4/凝光C3/C6/万叶C1 借图×4 内容替换）、行秋（两栖**新建通用** amphibious=夜兰S借图、爆发**新建** feiyun_commerce=C1、契约**新建** raindeep_gate=E_HD——Contract 槽首次接图）；UnitConfig 空引用补接×6。注：raindeep_gate（Skill_E_Xingqiu_01_HD）与 protective_heart（UI_Talent_S_Noel_06）带光晕、maxA=240/248 在 alpha 修正窗外未修（源真值，同 frostgnaw 性质——偏暗属预期，要提亮可 ×255/对应 maxA）

## 场景建筑提取（2026-10-28 骑士团总部实锤；战斗接入=docs/18 决策九十四+docs/14 §178）

提取蒙德城等**静态场景建筑**（无骨架无动画）——与角色模型批互补，无需 FBX 烘焙管线。

1. **定位**：蒙德城建筑=`Area_MdBuild_*`（`Bld_Md` 前缀零命中勿再试）；野外/尘歌壶摆件=`Property_Ani_Build_*`。AssetMap 探路用已知锚点（Windmill/KnightHQ→发现 `Area_MdBuild` 前缀）。主 mesh= Lod0~2+窗面 `Window01..05_Lod0`+`Col`/`ShadowMesh`。
2. **导出**：mesh 用 CLI `--types Mesh --export_type Convert` 直接出 .obj（无蒙皮场景件 obj 足用）；贴图同 CLI Convert 出 png；材质 `--types Material --export_type JSON` 拿 `m_TexEnvs`。
3. **⚠️ 多 g 组陷阱**：AssetStudio 导出 obj 含多个 g 组（无 usemtl），Unity 导入生成多子 MeshFilter——`GetComponentInChildren` 只拿第一组=碎块丢主楼。正解=obj 全组 `GetComponentsInChildren` 逐组挂子物体，**总 bounds 与源 obj v 行 min/max 逐位断言**才闭环。
4. **⚠️ 材质槽映射真源（勿凭名字猜）**：OBJ 不保存 MeshRenderer 材质槽——多子网格/多材质建筑必须导出原始 GameObject JSON（`--types GameObject --export_type JSON --names "<建筑名>"`）读 `m_MeshRenderer.m_Materials` 的 PathID 列表（顺序=submesh 序）；逐 PathID 在 AssetMap 反查材质名，再从材质 JSON 拿 `_MainTex/_BumpMap` PathID 反查贴图名提取。**按名字猜或全铺同一图集=屋顶大量异样小贴图根因**。
5. **贴图/材质配置**：场景 Diffuse alpha 全满（无图标 ×0.8 陷阱）；Diffuse=Default+Repeat wrap；Normal=NormalMap；材质复刻用 URP Simple Lit（GI 卡渲非 PBR，Lit 发塑料）。屋顶等各槽贴图名与材质可跨族（如 Roof_05 材质配 Roof04_Normal）——一律以材质 JSON 引用为准。
6. **接入战斗**：UnitData 加 `建筑模型`(GameObject)+`建筑模型宽度`(格)；`Battle/View/BuildingModelView.cs` 等比缩放/居中/贴地+材质克隆；状态链由 UnitView 单源驱动（血条/冻结 tint/消散/迷雾维度门/拾取）。尺寸回读=按原始包围盒 X 缩放（骑士团 1.000×1.452×1.246 格）。
7. **验证**：`capture_asset` 出八向/顶视预览交用户目检（屋顶小贴图=材质槽错配指纹）；像素多样性客观检+内容判定交用户。

## 音效提取（Wwise pck，2026-10-25 UI 音效库实证）

GI 音频在 `YuanShen_Data\StreamingAssets\AudioAssets\`（Banks0~31.pck≈音效/Minimum.pck/Streamed/Music/语言包）。**pck 布局**：AKPK 头（[0x04]=头长、[0x0C]=语言表长、索引起 0x1C+语言表长）→ u32 条目数 + 每条 20 字节 `[fileId u32][B u32][size u32][offset u32][E u32]`；每条目=一个微型 BNK（BKHD v134 起），按段落分三类：`BKHD|DIDX|DATA`=单 wem 音频库（DIDX 槽 `{fileId u32, off u32, size u32}`，off 相对 DATA 段首）、`BKHD|HIRC`=事件图片段、`BKHD|HIRC|STID`=多音族描述（名字全混淆为 SB_Structure_N，**无语义名**）。

**命名真源=AssetBundle 侧**：GI 的 Sound/Event 对象名在 pck 里全被 FNV 哈希化，唯一名字源是 blk 里的 `WwiseAudioClip` MonoBehaviour（`AnimeStudio.CLI.exe <blk> <out> --game GI --names "WwiseAudioClip|WwiseStateClip" --export_type Raw` 导出 .dat 原始字节，内含 `Play_xxx/Stop_xxx` 事件名字符串——CLI 的 Convert/JSON 导出对该类型会炸「read 48 bytes but expected 140」typetree 不匹配，**必须 Raw**）。**哈希公式（已对社区 wwnames 表 8 对全验证）：FNV-1 32bit（先乘后异或）+ 名字转小写**；名字表=`.codely-cli/tmp/gi-sfx/harvested_names.txt`（4464 收割名）+社区 `wwiser-utils wwnames/Genshin Impact (PC).txt`。

**事件图提取（HIRC v134）**：段内容=`u32 count` + 对象 `{u8 type; u32 len; data[len]}`（**对象头 5 字节，ID 属于 data 前 4 字节——推进错 4 字节=每 bank 只解出 1 对象**）；类型 2=Sound（data+9=sourceID 即 wemID、+25=DirectParentID）、3=Action（+6=targetID）、4=Event（ID 后 varint(7bit) 计数 + N×u32 actionID）、5=RanSeq（尾部 playlist 启发式）、7=ActorMixer（尾部 children、+11=DirectParentID）。全库规模≈12.5 万 bank/86 万对象/13.6 万 Sound→wem 映射。**听声辨识（analyze_multimedia 音频模态 400 不可用时的替代）**：`generate_prompt_from_media`（file_upload→CDN→豆包多模态）按时间槽拼盘逐段转述——montage 每槽 1.2 秒（`-t 1.2 -af apad=whole_dur=1.2`，注意 `-t` 在 apad 后生效=无间隙槽）、家族分批 ~30 槽/次；家族发现=按 sound_parents 上溯到根再分族。wem 解码=`vgmstream-cli <file.wem> -o out.wav`（Platinum 4-bit ADPCM 直解，无需 ww2ogg）。

**成果与工具链（2026-10-25）**：`Assets/Resources/Audios/UI/` 22 件官方 UI 音效（18 枚举+4 祈愿）已入库，消费=gic-audio skill「UiSfx」节；全套提取脚本+图 JSON（sound_to_wem/events/actions/wem_index 等）在 `.codely-cli/tmp/gi-sfx/`（可再生，勿当素材源）；vgmstream=`.codely-cli/tmp/gi-sfx/vgmstream/`。**再提取新音效最短路径**：已知事件名→FNV 碰撞 events.json→graph 到 wem→wem_index.json 定位→切片+vgmstream；无名时→按家族树上溯+听声拼盘圈选。

## 完整角色模型+动画提取（2026-09-14 安柏全链路实证）

提取角色**蒙皮完整模型**（网格+骨架+权重+动画）——图标流水线只管 2D 贴图，本节是 3D 角色全链路。陷阱原理全在 docs/14 §55，本节只记操作。

### AssetMap 定位（角色资产分布规律）

| 资产 | 特征 | 安柏实例 |
|---|---|---|
| 骨架 prefab（Animator） | `Avatar_<体型>_<武器>_<内名>` | blk 02050112 |
| 网格 bundle | 与 prefab 同 blk 或相邻，Mesh 名=Body/Face/Brow/Bang/Pupil/Face_Eye/EyeStar/EffectMesh(+LOD) | 同 blk 双套（本体+皮肤） |
| 贴图 | `Avatar_..._Tex_<部位>_Diffuse/Lightmap/Shadow_Ramp` | blk 00945879（本体）/05199465（皮肤） |
| 动画 | `Ani_Avatar_<体型>_<武器>_<内名>_*`（战斗全量）+ `Ani_Avatar_NPC_...`（待机表情，可能散在别的 blk） | blk 04161624 |

- **同名 Mesh 去重陷阱**：`allowDuplicates`（CLI.dll.config 临时改 True，跑完恢复）控制重复名导出，重名文件按导出序拿 `(0)/(1)` 后缀；**bundle 分组靠导出日志批次顺序辨认**（含 Fur/Hat_On=皮肤套、含 Eff_Model=本体套），勿用贴图占用评分（贴图几乎全画满，无区分度）。
- **导出命令**：`& CLI <blk> <out> --game GI --types Mesh --export_type JSON --names '^(Body|Face|...)$'`（动画 `--names '<内名>'`；**勿用 --containers**，无 container 资产会 ArgumentNullException 崩）。

### 重建流水线（已实证 skinErr=0.00000）

1. **Mesh JSON → 紧凑二进制**：node 脚本 `.codely-cli/tmp/ambor/mesh2bin.cjs`（m_Vertices 平铺、m_Skin={weight[4],boneIndex[4]}/顶点、m_BindPose 键序 M00,M10,M20,M30…=**行主序** v[r*4+c]→m{r}{c}；m_Indices uint16、firstByte/2=偏移）。
2. **骨架绑定姿势重建**：FBX 骨位置塌缩不可用——**bindpose 逆矩阵=骨骼真实矩阵**；Bip001 归零（其无绑定矩阵）、逐骨按"父骨当前矩阵"下推。
3. **挂骨**：`m_BoneNameHashes[k]=CRC32(骨骼路径)`（与 .anim path 同构）→ Transform 精确映射，勿模糊匹配。
4. **变体归一**：同一骨骼在不同网格 bindpose 差常量 X=S_ref⁻¹·S_m（共享骨对比解出）——**按变体分别归一**后 `bp·X⁻¹`。
5. **动画落地**：.anim 复制进 Assets 时 `m_Legacy: 0→1` 文本翻转；Animation 组件挂模型根（Bip001 父节点，path 根=Bip001）。
6. **物理骨链**（FBX 缺失）：平铺兜底骨挂 modelRoot、local=bindpose——蒙皮精确、动画静态。**2026-09-15 勘误**：物理骨曲线其实是可读 TRS，当年「压缩哈希不可读」归因记反——压缩的是主体骨骼，见下方 TMR 节「Avatar 动画格式陷阱」。
7. **终验**：逐顶点 `Σw·(boneWorld·bp)·v ≈ v`（编辑器内算，应=0）；贴图按部件名配（Body→Body_Diffuse、Bang→Hair+alphaClip、Pupil/EyeStar/Face_Eye/Brow→Face、Brow 透明）；目检交用户。

### 成果案例

- 安柏全模型（2026-09-14~15；**产物已迁移**：自提版 `AmberExtract/` 2026-09-15 删除，现行=`Assets/Art/AmberTMR/`，见下节 TMR 路线）：本体+女巫皮肤双预制体、154 动画、12 部件 skinErr 全 0。**关键教训：网格 bundle 归属必须用「角色骨架路径全集 CRC32 覆盖率」验证**（正确 bundle 对角色 rig 覆盖率=100%，错的角色=45~62%）——首版按 blk 混装批次顺序猜测归属，实际装成了别的弓系角色网格（用户目检识破）。正确 bundle 在**动画 blk 内**（04161624，与 Ani_Avatar_* 动画混装，--names 内名匹配不到裸名 Body/Face）。材质现状=Hair_Diffuse 全铺近似方案（Body_Diffuse 提取件 alpha 几乎全 0、UV 直接映射不成立，疑似 GI shader 内有 UV 变换，精确配色需接 GI 卡渲 shader 未做）。

## TMR 提取包导入路线（2026-09-15 安柏实证，自提的互补选项）

The Models Resource（用户拍板=GI 模型获取指定站）的 zip = fbx+dae+png：**fbx 自带官方骨架+网格+morph，无需重建管线**。dae 不入库仅存档；原始 zip 存 `D:\Tool\<角色>Model\TMR\`。安柏实例=`Assets/Art/AmberTMR/`（已取代自提版）。

**⚠️ Avatar 动画格式陷阱（2026-09-15 安柏实证，2026-09-19 代差勘定+harness 管线落地）——CLI 直导一律不完整**：

- **新角色（6.x 代，如 Odette）动画=ACL 轨道直存骨 TRS binding** → harness 管线**全解全出**（主体骨骼+骨级物理全量动画；Tuanjie ModelImporter 数据级 112 主体骨曲线+目检"衣服摆动正常"双实证）。
- **老角色（1.0 代=主切片全员：安柏/凯亚/芭芭拉/丽莎/诺艾尔/行秋/琴）动画=Unity Humanoid muscle 压缩+mihoyo 私有 binding** → ACL 解压能解出全部曲线（安柏 Standby 实测 287 曲线/122 帧全在内存），但 muscle binding 在 AnimeStudio `ModelConverter.ReadCurveData` else 分支被**行级丢弃**，只出物理骨 88 条（头发/裙摆/腿带——目检实证摆动正常、躯干静止）。**修复路径=上游提 issue（首选）或自研 muscle 烘焙（可抄 Perfare 原版 humanoid 实现）**。
- **动画 FBX 烘焙唯一正确管线（2026-09-19 实证；CLI 的三种姿势全都做不到）**：自建 harness（net10 console 反射调 AnimeStudio.dll 内部 API）——`LoadFiles(骨架blk+动画blk 同载) → ModelConverter(GameObject, options, clips[]) → Fbx.Exporter.Export`。工程=`.codely-cli/tmp/AnimHarnessProj/`；坑与命令全录=webrefs/gi-animation-extraction/README.md（fbxVersion 必须=3、原生 dll 须同目录、options 须手构）。**产物 FBX 白模（网格+骨架+动画同源）自洽可目检——勿嫁接 TMR（厘米/米单位失配拉柱子）**。
- **CLI 旧姿势判死**：`--types AnimationClip --export_type Convert` 的 .anim=物理骨+常量（主体丢）；`--types Animator`/`GameObject` 的 FBX=纯骨架无动画（ExportAnimator 第三参数 animationList 从未被 CLI 用过）——**勿再用 CLI 直接导 Avatar 动画**。
- **目检载体与黑屏排障**：见 docs/14 §67（无灯/SMR 剔除/材质三因；编辑器非 Play 读 smr.bounds 塌缩≠模型坏，勿误删白模）。
- **位置曲线单位失配=拉伸变形主因**（2026-09-15 实证、2026-09-19 TMR 嫁接再撞）：clip 位置值是 GI 骨架厘米制（+HairB L B01 常量 -0.126），TMR 骨架米制（同骨 rest -0.0013）→ 播放时物理骨被甩约百倍远、蒙皮随骨拉出。证据链与修复方向见 docs/14 §56。

1. **动画挂点**：Animation 组件挂**骨架根节点**（如 `Avatar_Girl_Bow_Ambor`，clip path 以 `Bip001/` 起点）而非 prefab 根——挂错层=曲线全不中；空 path 曲线=挂点自身变换，属正常（安柏 30 条曲线 29+1 空 path）。
2. **EyeStar 条带默认隐藏**（双实证：派蒙 2026-08-25 + 安柏 TMR 2026-09-15，用户目检原话「眼睛显示的是四角星星」）：星形瞳孔贴条几何大于虹膜，URP Lit 不透明渲染=四角星糊满双眼；官方默认眼神无星形（"星星眼"仅特写/特定表情）；接线保留、重新激活节点即恢复（派蒙接线见 PetGIModelSetupTool 注释）。
3. **UV1 副本层**（派蒙包有 Body_UV1/Face_UV1、安柏包无）：lightmap UV 重复网格，关闭渲染防重叠。
4. 材质：复制既有 .mat 配方换贴图 GUID（观感零漂移）；SMR 一律 `updateWhenOffscreen=true`（docs/14 §55 纯黑坑）。
