---
name: gic-map
description: GIC 大地图系统操作规范。触发条件：一切大地图相关操作——更换地图贴图（all_map.jpg）、标定地图（取点器/防呆）、新增区域（至冬/坎瑞亚）、新增锚点/位置、调整相机缩放范围、地图坐标换算、排查锚点错位/图不齐、瓦片化话题、地图界面任何改动、点地图传送/定位。触发词：大地图、换图、新地图、标定、mapOrigin、worldUnitsPerPixel、坐标取点器、MapPickPointTool、MapConfig、RegionData、AnchorData、锚点、区域按钮、至冬、Snezhnaya、viewCenterWorld、MapPlane、垂直画布、瓦片化、地图、地图界面、传送、定位、坐标、位置图标、地图图标。凡话题涉及"游戏内大地图"即激活，不确定时也激活。
---

# GIC 大地图操作规范（2026-08-18 基线）

设计文档见 `docs/13-大地图.md`（本文只记操作流程与铁律）。未决事项/待拍板见 `.codely-cli/HANDOFF-大地图.md`。

## 现状基线

- **坐标系**：固定世界坐标系 + 垂直画布（Unity 2D 约定）——地图平铺 XY 竖直平面 z=0，MapCamera/MapPlane rotation 全 identity，相机沿 -Z 看，世界 **Y 向上 = 北**
- **贴图（瓦片化 v7.0，2026-08-18）**：母版 `Export/all_map_source.jpg` 21900×18576（Unity 外，不进 Assets，瓦片唯一切图源）；编辑器副本 `Assets/Art/Map/Textures/all_map.jpg` 16384×13896（>16384 导入会 OOM 勿覆盖；现在仅作 MapTileBakeTool 无母版时的回退源，不再上屏）；场景 MapPlane 恒挂预览图（运行时底图 + 编辑器瓦片层缺失片的兜底）；全图切 11×10=110 片 2048px 瓦片（4px 重叠边）在 `Assets/Art/Map/Tiles/`，Addressables 组 MapAssets 地址 `MapAssets/Tiles/tile_{x}_{y}`，运行时由 MapTileLayer 按视野动态加载（AssetCache）
- **当前标定**：`MapConfig` mapOrigin=(-108.59, 114.94)、worldUnitsPerPixel=0.0099860（**21900 源图坐标系**，2026-08-18 v7.0 换图时烘焙工具等比换算：0.013348×16384/21900）；世界尺寸 ≈218.7×185.5。**换算唯一基准 = SourcePixel×unit**（勿用 sprite.rect——全图 16384 副本/预览图/源图 21900 三者像素尺寸不同；v7.0 事故：取点器用 sprite.rect×u 自洽显示对、运行时用 21900×u 铺图胀大 34% 锚点全错位）
- **数据**：7 个 RegionData（RegionName 1-7）+ 8 个锚点（挪德 1001-1003 + 蒙德 2001-2004 + 星落湖 2006——2026-09-14 加入，占位 (70,28) 待取点器「锚点重定位」标定）；PositionName 枚举 17 值（含璃月 3001-3007），PositionConfig 实配 9 条
- **工具**：`Tools/地图/坐标取点器`（MapPickPointTool，UITK 窗口）——取点/标定唯一入口（**打开时编辑器自动铺 110 片母版级瓦片层 MapEditorFullRes**——母版 21900 整图进不了编辑器（>16384 OOM），瓦片即母版原生像素；层对象 DontSave 不落盘，关窗/存场景/进 Play 自动销毁）；`Tools/地图/生成地图瓦片`（MapTileBakeTool）——换图后必跑。**地图相关资产路径常量唯一来源 = Editor/Tool/MapPaths.cs**（母版/全图副本/预览图/瓦片目录/MapConfig/MapScreen场景），编辑器工具勿再散落硬编码副本；**瓦片几何唯一公式 = MapTileLayer.GetTileWorldRect**（运行时铺放与编辑器瓦片层共用）
- **区域按钮**：场景 MapScreen 的 Canvas/Scroll View/Viewport/Content 下 7 个按钮，数据驱动挂 `MapScreen.regionButtons` 数组；ChooseMap 是右下角无绑定图标
- **相机**：MapCameraController 场景覆盖 最小 8 / 最大 15 / 默认 8（代码默认 5-45）；上限 15 看不全整图属待拍板项

## 换图工作流（2026-08-18 已在真实换图上验证）

1. 覆盖 `Assets/Art/Map/Textures/all_map.jpg`（**保持路径与文件名不变**；尺寸两边取 4 的倍数；关 mip——大图开 mip Tuanjie 拒绝块压缩，见 docs/14 §8.2）
2. **跑 `Tools/地图/生成地图瓦片`**（幂等：重切瓦片 + 重生成预览图 + 重写 MapConfig 网格字段 + **源图宽变化时自动等比换算 worldUnitsPerPixel** + 场景接线断言）。注意：>4 分钟烘焙须走「外置切图 + 导入已切瓦片」两段式（见铁律 8）
3. 打开 `Tools/地图/坐标取点器` → 选「标定地图」模式（打开即见全图——编辑器临时换上，保存场景会自动还原成预览图防全图进构建）
4. **下拉 A/B 必须与图上点击的两处地点一一对应**（这是 2026-08-18 标定事故的根因：下拉选 A/B 锚点与实际点击的地点不对应，解出 unit=0.5 被静默应用）→ Ctrl+点 A 地点的实际图上位置 → 点 B（自动吸附 B 点约束线，只需点对远近）
5. 面板核对解算值：unit 应与当前 MapConfig 同量级（±3 倍内）→「保存到磁盘」→「应用地图标定到场景」→ **目测确认对齐**（保存后自动重新换上全图供目测）
6. 防呆已内置：点击方向偏差 >3° 拒解算；解算 unit 与当前值比值超 ±3 倍拒写入。被拒时按提示核对，**勿手工硬填绕过**

### 标定自测语义（图不动时的恒等解）

点所选 A/B 锚点的**绿圈中心**应解得 unit 与当前 MapConfig 一致——不是点城市位置。勿硬记具体数值。

## 新增区域工作流（例：至冬）

1. `PositionName` 枚举加地点（至冬用 8000–8999 段）+ `PositionConfig.asset` 加 PositionData
2. 取点器「区域视野中心」模式点一下创建 RegionData（viewCenterWorld 自动写入）
3. 取点器「新建锚点」模式点图建锚点（world 坐标自动写入）
4. 场景 MapScreen：Canvas/Scroll View/Viewport/Content 下复制一个区域按钮（Image 用 `Assets/Art/Map/UI/{region}_map_button.png`，新区域需补按钮图）+ `MapScreen.regionButtons` 数组加一条
5. 位置背景图（`Assets/Art/PositionBack/{RegionName}/{PositionName}_Day|Night`）+ BGM（`Assets/Resources/Audios/Daytime|Night/` 按 audioPrefix 匹配）
6. 本地化表（`TableName.PositionName` 和 `TableName.UIText`，批量用 Tools/Localization/CSV 导出导入）

## 像素 ↔ 世界坐标换算

```
worldX = mapOrigin.x + px × worldUnitsPerPixel
worldY = mapOrigin.y − py × worldUnitsPerPixel    // py 自图片顶部起算，向下增长
```

（取点器点图即得世界坐标，通常无需手算；手算时注意 Y 取负。）

## 铁律（血泪教训）

1. **垂直画布与旧 XZ 同向**：z 直接作 y（恒等迁移），勿做 y=−z 镜像——首轮误做镜像致 Play 黑屏
2. **射线守卫**：不平行 && t>0，勿按相机朝向假设方向符号
3. **git checkout 回滚场景/资产后必须 OpenScene 强制重载**（EditorSceneManager.OpenScene 同路径 Single）+ 断言现场（MapPlane pos/scale），否则磁盘已还原但 SceneView 仍是旧画面，易在错位现场二次返工
4. 新代码**勿再引入 XZ / Euler(90) 旧轴向**
5. 保存到磁盘前看解算数值；域重载会清 Undo 栈（写入走 SerializedObject 可撤销，但跨域重载不可 Undo）
6. 大地图贴图/资产引用判定：禁止文本 GUID 检索（Tuanjie 加密资产 meta 是密文），用 unity_asset get_info 或 AssetDatabase 查真实 GUID
7. **Addressables 组 YAML "文本完好但反序列化为 0 条"**（2026-08-18 实证：编辑器强杀事故后 MapAssets.asset 磁盘 110 条目、缩进/BOM/换行字节扫描全部正常，但 ImportAsset(ForceUpdate) 后内存 entries=0 → 运行时全量 `InvalidKeyException: No Location found for Key=MapAssets/Tiles/...`）。**判定**：组文件文本条目数 vs 内存 `grp.entries.Count` 不一致即此坑（其他组正常可排除 settings 问题）。**修复**：退出 Play → 编辑器脚本内对每片瓦片 `settings.CreateOrMoveEntry(AssetPathToGUID(path), group)` + `entry.address = "MapAssets/Tiles/tile_{x}_{y}"` → `EditorUtility.SetDirty(group)` + `SaveAssets()` → `ImportAsset(ForceUpdate)` 重读验证条目数。禁止手写/外部脚本改组 YAML
8. **编辑器/运行时地图换算必须同源（SourcePixel×unit）**：v7.0 换图事故——烘焙工具更新 sourcePixelWidth=21900 却没换算 unit，运行时按 21900×旧u=292 世界宽铺图（胀 34% 锚点全错位），而取点器用 sprite.rect(16384)×旧u=218.7 自洽显示"位置对"，两套换算分叉掩盖了 bug。**已根治**：①MapTileBakeTool 换图时自动等比换算 unit（old×oldW/newW）②MapPickPointTool.FrameMap 改用 SourcePixel ③MapEditorFullRes 换上/还原后自动调 ApplyMapCalibration 重摆（不再依赖场景保存的 scale——全图 PPU=50 bounds≠预览图，靠保存值兜底必错）

## 未决事项（动手前先问用户）

- 相机缩放上限 15 看不全图（代码默认 5-45 与场景不一致）——瓦片化后全图视野技术上可行（110 片全载 ≈220MB），拍板上限即可
- 点击锚点无确认弹窗、无玩家当前位置标记
- ~~瓦片化~~（2026-08-18 已落地：MapTileLayer + MapTileBakeTool，方案见 docs/13 §9.1 / docs/14 §8.2.1）
