---
name: gic-ui-9slice
description: GIC AI生成UI素材→9切片sprite落地流水线。触发条件：一切"生成/替换UI面板、弹窗背景、按钮底图、对话框底图、HUD底板"并接入 prefab 的需求；一切 9 切片/九宫格/spriteBorder 相关操作与排查——素材做好了怎么切、图被拉伸变形、边框拉伸后粗细不均、圆角拉伸后变直角、按钮图渲染破碎错位、AI 生成图怎么处理成 sprite、生成的图四周黑边/透明背景、角部装饰被拉变形。触发词：9切片、九宫格、9-slice、spriteBorder、border、拉伸不变形、面板素材、弹窗素材、按钮素材、按钮底图、对话框背景、UI素材、生成素材、切图、素材变形、拉伸变形、渲染破碎、黑底、透明背景、pixelsPerUnitMultiplier、角饰、圆角、素材接入、替换素材。凡话题涉及"AI生成UI素材/9切片落地"即激活，不确定时也激活。
---

# GIC UI 素材 9 切片流水线

覆盖：AI 生成 UI 面板/按钮图 → 裁剪降采样 → 9 切片 border 测量 → 导入器配置 → prefab 接入 → 读回断言。
生成环节委托 TJGenerators（`unity-sprite-generation`/`unity-image-generation` skill 管"生成"），**本 skill 管"落地与接入"**。

## 全流程七步

### Step 0 现状调研（先查谁在用）
- `.codelyignore` 屏蔽 `Assets/**/*.png`、`*.prefab`、`*.asset`——**search_file_content/glob 在这些路径静默零命中**（易误判"无引用"）。查素材 guid 引用/资产内容一律 shell `rg --no-ignore`：
  ```powershell
  rg -l --no-ignore "<素材guid>" "D:\Tuanjie_editor\gic\Assets" -g "*.prefab" -g "*.unity"
  ```
- 读 prefab YAML 时注意：**注意共用 prefab 的连带效应**——换共享 prefab 上的图会改所有用途（2026-09-02 实证：模态弹窗与 toast 共用一个 prefab，toastPrefab 为空时兜底 popupPrefab）。需要两套外观时先拆分 prefab 再改。

### Step 1 生成（委托 image-generator 子代理）
- `generator_id=frontier-game-design`；`is_segmentation=true`（有 alpha 通道）；`outputFormat=png`
- 面板用 `imageSize: square_hd`；横长按钮用 `landscape_16_9`
- prompt 要点（原神简约风）：`Genshin Impact style ... flat matte, thin golden bronze border with uniform thickness along all four edges, subtle corner accents, no text, no icons, no ornaments in the center, isolated on transparent background`。**中心必须纯色**（9 切片中心要拉伸，中心有渐变/纹理/装饰都会拉花）
- 素材是 prefab 源图不是场景资产：**不要调 place_assets_in_scene**，提交完等 bg_task_done

### Step 2 alpha 核验（勿信 analyze_multimedia 的"黑底"结论）
- `analyze_multimedia` 把透明像素渲染成**纯黑**，会把有 alpha 的图误判成"黑底无透明"——用 C# 读像素核验（四角 `a==0`、透明占比、中心色值）：
  ```csharp
  var bytes = File.ReadAllBytes(path); var tex = new Texture2D(2,2,TextureFormat.RGBA32,false);
  tex.LoadImage(bytes); var px = tex.GetPixels32(); // 统计 a==0 / a<250 / 中心色
  ```

### Step 3 后处理：裁剪→降采样→写盘→导入（编辑器脚本）
- **alpha 包围盒裁剪**（frontier 生成的图按钮四周有大片留白）
- **预乘 alpha 区域平均降采样**——透明像素的 RGB 是杂色（实测 (71,112,76)），直平均会渗出绿边。模板：
  ```csharp
  // 每 dst 像素映射 src 区域：ar+=p.r*a; aa+=a; dst=(ar/aa, ag/aa, ab/aa, aa/n)
  ```
- 目标尺寸：面板长边 512（显示 900×500 时 border 40 比例合适）；横长按钮宽 500（= 显示宽 250 的 **2x 资产**，保线条清晰，见 Step 5）
- **替换现有素材首选原地覆盖同路径**：GUID/meta 不变 → prefab/图集引用零改动、无需重接线（2026-09-03 实证：medium_popup 与确认钮均原地覆盖）；新素材另起新路径才需要 Step 6 接线
- 写盘 `Assets/Resources/UI/<分类>/` → `AssetDatabase.ImportAsset` → `TextureImporter`：`textureType=Sprite` + `spriteImportMode=Single` + `spriteBorder`（Step 4 测）+ `alphaIsTransparency=true` + `mipmapEnabled=false`

### Step 4 border 测量算法（已验证）
对**最终尺寸**图逐行/列扫"首个不透明像素（a>16）的缩进"：
- `borderLeft = max(所有行的左缩进) + 4px 余量`（最大值天然覆盖圆角半径+角部菱饰外沿；中点行缩进=纯边线厚度）
- 四边同理；clamp 到各自维度的 45% 以内
- Unity `spriteBorder=(左, 下, 右, 上)`；**border 必 ≥ 角饰外沿**，否则角饰落入拉伸区变形（面板实测：角饰 ~35px → border 40）
- **盲区（2026-09-03 实证）：max-inset 只测角部缩进，测不出"贴边直角矩形+均匀线厚"**——重生成面板 inset≈0 → border=4 < 金线厚 6px，线内侧落入拉伸区会被拉花。补测：中段行/列从边缘起的暖色 run 深度=线厚，`border=max(缩进,线厚)+4`
- **噪点陷阱**：非内部像素 max-over-rows 深度对孤立噪点极敏感（四边齐顶 25% 上限假象）——用亮像素分布交叉验证（角区计数、beyond-Npx=0 判定无大角饰）
- 内部纯色时 border **宁大勿小**：oversize 只多保留原生边（视觉无差），undersize 才拉花

### Step 5 尺寸适配（最关键陷阱）
**Sliced sprite 的 border 按原生像素渲染，与显示矩形大小无关**。border 上下合计 > 显示高度 → 渲染破碎（重叠/中心消失）。两种解法：
| 情形 | 解法 |
|------|------|
| 深端头弧线按钮（border 上下合计 94 > 显示高 65） | `Image.pixelsPerUnitMultiplier=2`——2x 资产按 1x 比例渲染（border 渲染尺寸=border_px/multiplier），线条仍清晰 |
| 普通粗边框面板 | sprite 尺寸做到 ≈ 显示尺寸即可，无需 multiplier |
- 亮底按钮配深字（`#3B4155`），深底按钮配米字；Image.color 设白色让素材本色显示（原 tint 会染色）

### Step 6 prefab 接入 + 读回断言
```csharp
var root = PrefabUtility.LoadPrefabContents(prefabPath);
try { /* Find(path).GetComponent<Image>() 改 sprite/type/color/multiplier/文字色
         PrefabUtility.SaveAsPrefabAsset(root, prefabPath); */ }
finally { PrefabUtility.UnloadPrefabContents(root); }
```
- **层级路径先读 YAML 确认**（实证：ButtonContainer 在 Panel 下而非根下，Find 错路径 NRE）
- 保存后**重开 LoadPrefabContents 再断言** sprite 引用/类型/multiplier/文字色；场景引用（如 Boot 的 PopupManager 字段）用 SerializedObject.FindProperty 断言
- 改共享 prefab 前先拆分（CopyAsset）再改，拆分副本读回断言未被连带改动

### Step 7 收尾
- 新 sprite 会被 `Assets/SpriteAtlases/UICommon.spriteatlas` 自动登记，git 提交时**必须包含图集变更**与所有 `.meta`
- 生成源图 `Assets/TJGenerators/History/` 随 git 提交（项目惯例）
- 无 C# 改动不需要编译管线；控制台无错误即技术验收完成，**画面效果交用户目检**

## AI 生成素材验收门槛与形状派生（2026-09-03 实证增补）

### 验收门槛（像素级，不达标不落盘）
AI 生成图整体观感 OK ≠ 无局部缺陷（首版中弹窗底边缺一块即漏网，用户目检才发现）。落地前程序化门：
- **四边连续性**：中间 80% 逐列/行扫最外不透明像素，缩进 >4px 记缺口（底边缺口 = 9 切片后边框断裂）
- **关键线覆盖**：边框线色（暖色 r>90 && r>b+30）在边条带内覆盖率 ≥95%
- **img2img 形状保真不可控**（实测纵横比 4.85→3.94、行宽偏 27px）：与参考素材逐行轮廓比对（宽度+中心偏移），偏差 >10px 拦截

### 形状一致性需求 → 色映射派生（胜过反复 roll AI）
"以 A 素材形状为标准出 B"：直接以 A 像素为基底重着色——轮廓/alpha 逐像素同源，形状一致性 100%：
- 像素分类：warmth = r−b；≥30 = 金线保留原样；≤5 = 填充重映射（目标色 + 0.3×(像素−填充均值)，保留 30% 明暗结构）；中间带线性混合
- border/尺寸直接抄 A 的 meta 值（同轮廓同 border）
- 适用：同形异色对（确认/取消钮）、缺陷素材重制（形状没毛病只是配色/局部缺陷时，先想派生再想重 roll）

## 铁律速查

1. 9 切片中心必须纯色，prompt 明写 no ornaments in the center
2. border ≥ 角饰/圆角半径（max 缩进法测量 + 余量）
3. border 合计超出显示矩形 → pixelsPerUnitMultiplier 或缩小 sprite，禁止硬上
4. 降采样必须预乘 alpha，透明区杂色 RGB 不可直平均
5. "黑底图"先怀疑是透明（analyze_multimedia 渲染黑），C# 读像素定论
6. Assets 二进制/prefab 搜索走 `rg --no-ignore`，codelyignore 静默吞结果
7. 共享 prefab 换素材=全用途连带变化，两套外观先拆分
8. 亮底深字、深底米字；Image.color=白
9. 提交含 .meta + 图集 + History 源图
10. AI 生成素材落地前过像素验收门（四边连续性/线覆盖/轮廓比对），不达标不落盘
11. 形状一致性用色映射派生（同源轮廓），img2img 保形不可靠
12. border = max(角部缩进, 线厚) + 4；内部纯色宁大勿小

## 与其他 skill 的分工

| skill | 职责 |
|-------|------|
| unity-sprite-generation / unity-image-generation | 生成环节（调 TJGenerators 出图） |
| **本 skill** | 9 切片落地：裁剪/降采样/border/导入器/prefab 接入/断言 |
| gic-map / gic-audio 等 | 各自系统，UI 素材接入 prefab 的部分仍走本 skill |

## 现状索引（2026-09-03）

- 中弹窗：`PopupDialog.prefab`（模态消息）+ `InputPopupDialog.prefab`（输入框）→ `medium_popup.png`（border 24，2026-09-03 重生成版：底边缺口修复）+ `popup_button_confirm/cancel.png`（mult=2，确认钮深字 #3B4155；确认钮 2026-09-03 起由取消钮色映射派生，同形 border 46,46,45,46）
- 轻提示：`ToastDialog.prefab` → `bottom.png`（拆分产物，Boot.toastPrefab 指向）
- 素材目录：`Assets/Resources/UI/Popup/`；生成源图：`Assets/TJGenerators/History/`（含形状漂移失败尝试 Sprite_20260903_001453，作门槛拦截记录）
