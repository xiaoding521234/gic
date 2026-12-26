---
name: gic-mmd-import
description: GIC 导入 MMD/PMX 模型（模之屋等来源）完整工作流。触发条件：任何导入模型/新模型入库需求——导入 MMD 模型/PMX 文件/模之屋模型、zip 解压中文乱码（攈栔类）、MMD 模型贴图错位/黑衣服/纯黑材质、材质贴图不知该指哪张、FBX 节点名乱码、PMX 转 FBX 后改名、导入后贴图丢失。触发词：MMD、PMX、模之屋、派蒙、MMD模型导入、导入模型、新模型、导个模型、乱码、黑衣服、纯黑、贴图错位、贴图丢了、模型是黑的、Paimon_MMD、衣服.jpg、表情.png、VMD、骨骼日文名。不确定时也激活。
---

# GIC MMD/PMX 模型导入规范

场景：从模之屋等站下载官方/二创 MMD 模型（zip 内 PMX + Texture），导入 GIC 项目（URP）。派蒙模型（Assets/Art/PaimonPet/）为首个实证案例（2026-08-21 两大事故：GBK 误解压乱码链 + 材质贴图错位黑衣服）。

## 标准导入流程（五步）

### 第 1 步：解压防乱码（最常见翻车点）

MMD zip 常见**混合编码**：老条目 Shift-JIS（日文工具链写入，无 UTF-8 标志位）+ 新条目 UTF-8。中文 Windows 上 .NET `ZipFile.OpenRead` / `Expand-Archive` 对无标志位条目**一律按本地 GBK 解码** → 必乱码（`派蒙→攈栔`、`衣服→堖暈`、`表情→昞忣`）。

- ✅ 正确：WinRAR/Bandizip（自带编码检测，猜中 Shift-JIS）；或 PowerShell `ZipArchive` 构造时传 `[Text.Encoding]::GetEncoding(932)`（注意 PS5.1 需先 `Add-Type -AssemblyName System.IO.Compression` + `System.IO.Compression.FileSystem`，`ZipArchiveMode` 类型在后者）
- ❌ 错误：`Expand-Archive`、`ZipFile.OpenRead`（两者无编码参数，用系统默认 GBK）
- 乱码已发生时的判定法：读 zip 中央目录原始文件名字节（node 脚本 ~40 行），对 Shift-JIS(932)/GBK(936) 双解码对比，猜中真实名即真名。特征指纹：日文常用字含 0x5C 第二字节的（如 `表` Shift-JIS = `95 5C`）
- **乱码解压的下游连锁**：PMX 文件名乱码 → 转换出的 FBX 节点名乱码（子资产名、场景节点名全带毒）。所以第 1 步错，后面步步错

### 第 2 步：解析 PMX 材质表（贴图映射的唯一权威源）

**不要按文件名猜贴图归属**。PMX 二进制头部以 UTF-16LE 存有完整「材质名→贴图索引」表，不受外部文件名编码影响：

- 解析要点：`PMX `magic → globals 数组（第 1 字节 0=UTF16/1=UTF8 文本编码，还决定 index 宽度）→ 依次跳过 模型名/注释/顶点(按权重类型 BDEF1/2/4/SDEF 分宽) /面/纹理表/材质表
- 材质条目关键域：名称(日文/英文)、diffuse RGBA、`texIdx`（主贴图）、`sphere`（sphere 贴图 idx）、`toon`（shared#N=tex#M）
- 典型映射（派蒙实证）：皮肤和衣服**共用同一张贴图**（衣服.jpg 2048×2048 是全身贴图：皮肤+白衣+金纹+星空披风都在上面）；披风用披风2.jpg；披风.png 反而是纯渐变遮罩图（误指给衣服=黑衣服事故根因）
- 派蒙映射表（可直接参考）：眼白/脸→脸.jpg、眼睛/头发→头发.jpg、皮肤/衣服→衣服.jpg、披风→披风2.jpg、表情→表情.png；sphere=mc3.png、toon=toon.png

### 第 3 步：资产入库

目录结构（按 PaimonPet 先例）：

```
Assets/Art/{名称}Pet/
  Model/{名称}_MMD.fbx
  Materials/Paimon_{材质名}.mat  (per PMX 材质，URP Lit)
  Textures/MMD/  (原始贴图，文件名保留中文原名)
```

- 贴图入 `Textures/MMD/` 后用 unity_asset rename 改回 PMX 里的真名（若从乱码解压残留改名，**GUID 不变**，材质引用无损）
- URP Lit 材质只设 `_BaseMap`（+ legacy `_MainTex` 同步）即可出正确 PBR 效果；toon/sphere/mc3 不接（MMD 卡通风格需换 shader，见遗留）

### 第 4 步：材质贴图对齐

按第 2 步解析出的 PMX 材质表逐一对齐 `.mat` 的 `_BaseMap`。execute_csharp_script 模板：加载贴图 → `mat.SetTexture("_BaseMap", tex)` → `EditorUtility.SetDirty` → `AssetDatabase.SaveAssets()`。

自检：贴图指错的症状=纯黑（指到渐变/遮罩图）或花衣（指到别的部位贴图）。全部对完后打表输出 8 个材质的 `_BaseMap` 与 PMX 表核对。

### 第 5 步：场景组装 + 闭环断言（P10 铁律）

- MMD 模型骨架缩放惯例：FBX 根下 arm/mesh 两节点 rotation (270,0,0)、scale 100，外层包一个 scale~0.72 的 GameObject 才是游戏世界尺寸
- 场景放好后走「保存→CloseScene→重开→断言」：SMR.sharedMesh 非 null、sharedMaterials 全非 null、bones 0 空引用、rootBone 非空
- SkinnedMeshRenderer 的 bones 数组引用**场景内 Transform**（不是 FBX 子资产），mesh 引用断链只发生在改子资产名后（见下）

## 陷阱专节

### FBX 节点名乱码修复（等长字节替换法）

乱码名 FBX 的子资产（GameObject/Mesh/SkinnedMeshRenderer/Transform）全带乱码名。**等长替换**可字节级直改二进制 FBX：

- `攈栔` UTF-8 = 6 字节 = `Paimon` ASCII 6 字节 → 每处替换长度前缀不变，文件大小不变，安全
- 操作：PowerShell 读字节 → 匹配模式 `E6 94 88 E6 A0 94` → 替换为 `50 61 69 6D 6F 6E` → 写回 → 备份先行（本项目备份在 D:\Download\Paimon_extracted\Paimon_MMD.fbx.bak）
- 替换前必须验证：①统计模式出现次数并看上下文（应全在 NodeAttribute/Geometry/Model/BindPose/Deformer 字符串区，不在几何数据区）②确认无 UTF-16 变体（搜 `08 65 14 68`）
- ⚠️ **改名后果链**：Unity 子资产 fileID 按名字哈希 → 改名 = fileID 变 → 场景对 mesh 的引用断链（dangling null）。必须：`AssetDatabase.ImportAsset(ForceUpdate)` 重导入 → 找到新 Mesh 子资产 → `smr.sharedMesh = newMesh` → 保存场景。注意材质映射在 .meta externalObjects 按材质名（中文，未乱码）走，不受节点改名影响

### MMD 骨骼名是协议，勿动

日文骨骼名（全ての親/センター/グルーブ/上半身/腕/ひじ/足ＩＫ/捩 系列）是 MMD 生态标准骨命名——VMD 动作文件**按骨骼名字符串**绑定，改名=丢掉整个 MMD 动作生态兼容性。与游戏国别无关（MMD 工具链源自日本 MikuMikuDance，miHoYo 官方发布 MMD 模型也遵守）。

### Unity 侧导入配置

- ModelImporter：`materialImportMode=ImportViaMaterialDescription` + `materialLocation=InPrefab`（PMX 转换器默认），材质以 .meta externalObjects 映射到外部 .mat
- 派蒙的表情材质（表情.png）是眨眼/口型等表情用 blendshape 贴图，URP Lit 下不生效属正常

## 遗留（未做，勿重复踩）

- toon/sphere 渲染未接入（现为 URP Lit 纯 PBR 光照）：要 MMD 卡通描边风格需换 shader（UTS 之类），接 toon.png/mc3.png
- 派蒙模型使用规则：允许改造，**禁二次配布、禁商用**——个人 Demo 内部使用 OK，勿打进对外分发的包

## 排查速查

| 症状 | 根因 | 解法 |
|------|------|------|
| 解压出 攈栔/堖暈/昞忣 类乱码名 | zip 老条目 Shift-JIS 被 GBK 误读 | 带编码检测的工具重解压；或按中央目录字节反查真名 |
| 模型衣服纯黑 | 材质误指渐变/遮罩图（披风.png） | 解析 PMX 材质表，`衣服.jpg` 类全身贴图常被皮肤+衣服共用 |
| 模型部分花衣/串图 | 材质贴图互指错位 | 同上，PMX 表逐一对齐 |
| 场景 SMR mesh 显示 null | FBX 子资产改名后 fileID 断链 | 重导入+重接 sharedMesh+保存 |
| 贴图改了名引用断 | 不会断（rename 保 GUID） | 只有跨资产移动+重导入才可能断 |
| 骨骼名想改中文 | MMD 协议名 | 勿动，VMD 按名绑定 |
