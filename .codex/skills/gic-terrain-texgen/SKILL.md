---
name: gic-terrain-texgen
description: "GIC 地形贴图与变体生成。战斗地形顶面贴图（草地/土地/石砖/圆石等）的 AI 生成工作流：单类贴图 ×3 变体（TileVisualsConfig 哈希轮换）、日辉参考生成配方、像素验收管线。触发条件：生成/返修任何地形顶面贴图或其变体集、报告「变体太像/太散/不自然/拼布感」类观感问题、为璃月/稻妻等新地图铺地形贴图。凡话题涉及地形贴图生成即激活，不确定时也激活。"
---

# GIC 地形贴图与变体生成（gic-terrain-texgen）

战斗地形顶面贴图（草地/土地/石砖/圆石等）的 AI 生成工作流：单类贴图 ×3 变体（TileVisualsConfig 哈希轮换）、日辉参考生成配方、像素验收管线。2026-09-27 蒙德批次四轮返修收敛的全部经验。触发条件：生成/返修任何地形顶面贴图或其变体集、报告「变体太像/太散/不自然/拼布感」类观感问题、为璃月/稻妻等新地图铺地形贴图。凡话题涉及地形贴图生成即激活，不确定时也激活。

## 变体集生成配方（核心，勿绕过）

**前提约束**：地形格是**紧邻连片铺**的——变体=「同一种纹理的三次自然实现」。观感差必须小（拼布感=否决），但不能几乎完全一样（位置复读=否决）。

1. **三张同规格前景物**：同一石子/细节的尺寸、形态、色彩、密度规格写进每张 prompt（如「~20 颗 1/25 格宽小灰褐石、圆润+微扁混合、自然随机散布」）。**禁用体量轴差异化**（大卵石 vs 碎砾让相邻格读成不同地形——dirtNat 批实证被否）。
2. **各挂不同柔和底参考去相关**：三张各用不同的同族底图当参考（同族底图的不同再生成件最佳——保底面族一致又与前景内容去相关）。日辉单参考=**底面近乎复现参考**（与参考全图差仅 2~3），共享底反而是优点（相邻格零色块跳变）。
3. **清除指令**：「Keep the reference's soft mottled soil patches exactly as they are, but clear all existing small stones off the surface, then draw a fresh natural scatter…」。**注意**：清除指令对稀疏参考有效（石子面积 <5%）、对密集参考**失效**（>15% 旧石子残留叠加）——变体参考必须选干净稀疏底（dirtNew_v2 深花密集底实证翻车）。
4. **散布措辞**：natural and casual / completely random unordered positions / no pattern, no line, no trail, no ring, no cluster / uneven irregular spacing。结构化布局词（排成线/成堆/成环）即使写「subtle」也会被执行成人工感（dirtStone 批被否「故意排成线」）。
5. **负面清单**：no grass, no plants, no footprints, no ruts, no cracks, no boulders, no objects, no external shadows, flat even daylight, edges wrap seamlessly。

## 日辉四推论（frontier_sunburst 变体集通用）

①同参考弱指令（「仅排布不同」）会被模型先验收敛吃掉——变体间差异必须靠参考去相关，不能指望 prompt 里的位置词；②体量/数量轴只适用于**非相邻展示**素材（图标族/立牌族）；③结构化布局指令弃用；④变体参考选干净稀疏底。

## 像素验收管线（生成后必跑，识图 AI 仅粗检不可作判据）

工具链历史位置=.codely-cli/tmp/terrain_gen/（tmp 易失，按本节脚本名重建即可）：

| 脚本 | 验收项 | 通过线 |
|---|---|---|
| 连通域检测（lum<168@1024, min 200px²） | 石子计数/顶部面积分布（体量轴执行） | 三张同档 |
| 位置 NN（跨变体石子质心最近邻） | 位置独立不收敛 | >30px（收敛≈<20；SUB 批实证 57~63） |
| 全图两两差（256 均值差） | 观感差量级 | 连片地形=5~12（dirtNew 8~11.5 被判太像、NAT 体量轴被否后 5.0~8.2 过检） |
| 对比度（p50−石子核均值） | 石子游戏内可读 | ≥35 |
| 连通域贴图 strip + 多模态粗检 | 自然性/族内协调 | 仅参考，终判=用户目检 |

## 落库与接线

- 同名替换 `Assets/Art/Battle/Textures/battle_*_top_v{N}.png`，meta 不动（导入设置/材质引用保持），零接线；刷新后编辑器回读尺寸+材质 mainTexture 断言。
- 变体槽位：TileVisualsConfig.asset 顶面变体数组；BattleBoard.ApplyTopVariant 每格确定性哈希轮换——换贴图内容不动配置。
- 顶面贴图方位：mesh 顶面 UV 已按位置重建（u=x+0.5 东、v=z+0.5 北）——**生成贴图直接落库免预处理**（docs/14 §98）。
- 原始母版归档（2026-09-30 拍板）：落地件为处理后衍生时（如草簇裁剪版），raw 生成件复制入 `.codely-cli/gen-assets/terrain/` 并登记其 README；顶面/水面直落件=母版本身，无需归档。

## 蒙德批次返修史（症状→结论速查）

dirtNew 批太像（收敛）→ 结构化批「故意排线/堆堆」否 → 程序拼合被用户明令否决（美术交付禁拼合，须纯 AI 整图）→ NAT 体量轴「紧邻铺一片观感差必须小」否 → **SUB 同族微差批过检**（同规格+不同柔和底参考+独立位置抽）。生成模型选型：日辉（原神截图风格锚定）；积分 ~75/张 1K。
