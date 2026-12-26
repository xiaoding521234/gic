---
name: gic-paimon-retarget
description: 派蒙动画重定向（方案B）操作规范。触发条件：重跑重定向管线、加新 GI 动画到 MMD 模型、派蒙动画动作异常排查（腿/手臂/躯干/裙摆穿帮、动作不对/僵硬/变形/穿模）、骨骼映射问题、腿部方向审计、全身部位审计、RetargetConfig 配置、测试场景动作切换。触发词：重定向、方案B、RetargetPipeline、MMD 动画、GI 动画、动作不对、动作僵硬、穿模、穿帮、变形、膝前弯、腿漂、手臂穿帮、裙摆不动、骨骼、骨骼映射、腿部方向审计、全身部位审计、PaimonLegAudit、PaimonBodyAudit、RetargetConfig、PaimonRetargetTest、待机动作、动画异常。不确定时也激活。
---

# 派蒙动画重定向（方案B）操作规范（2026-08-24 v22 基线）

设计/演化史见 `docs/19-AI派蒙.md` §2.5 + 状态快照 `.codely-cli/HANDOFF-派蒙动画重定向.md`。本文只记操作工作流与铁律。

## 资产地图

| 物 | 位置 |
|---|---|
| 重定向管线 | `Assets/_Scripts/Editor/PaimonRetargetPipeline.cs`（菜单 `Tools/桌宠/方案B: GI动画重定向到MMD骨架`，幂等，日志 `Logs/retarget_log.txt`） |
| 配置 | `Assets/Art/PaimonPet/RetargetConfig.asset`（PetRetargetConfig SO：clips 清单/骨映射规则/阈值全数据化） |
| 产物 | `Assets/Art/PaimonPet/Animations/MMD/Ani_*_MMD.anim` ×97（legacy；2026-08-24 命名看板动作全量转换完成——254 个导出里所有带名字的全身动作；编号过场 C 系列/Beyond 特效/单帧姿势层不转） |
| 测试面板 | **已并入 PaimonPet.unity（2026-08-24 单场景方案，原 PaimonRetargetTest 已删除）**：管线步骤 6 / 菜单 `Tools/桌宠/同步 PaimonPet 动作列表`（PetSceneSyncTool）自动重建 AnimUICanvas 滚动按钮（挂 PetEditorOnly 门：编辑器 Play 可见、构建版自禁用） |
| 腿部审计 | `Tools/桌宠/腿部方向审计`（PaimonLegAudit.cs：标准链+D链 双测，逐 clip） |
| 全身审计 | `Tools/桌宠/全身部位审计`（PaimonBodyAudit.cs：14 部位臂/躯干/颈头/D 链腿/足尖） |
| 手指审计 | `Tools/桌宠/手指方向审计`（PaimonFingerAudit.cs：f0 姿态表+逐 clip seg/seg2 方向误差，日志 `Logs/finger_audit.txt`） |
| 数学自检 | `Tools/桌宠/方案B: 数学自检`（PetRetargetMath，109 断言） |
| 表情清理 | `Tools/桌宠/表情曲线清理(迁移运行时架构)`（PaimonFacePipeline：纯清 blendShape 残留，幂等） |

## 核心事实（勿再踩）

1. **腿部蒙皮全在 D 链**（足D/ひざD/足首D ×LR，各自由 腰キャンセル.L/R 直下引出）；标准链（足.L/ひざ.L/足首.L）**零蒙皮**。审计只查标准链 = 对可视皮肤全盲（v13 漏检事故）。D 链自 v15 起并入代表骨（qPose 方向对齐精确跟踪）。
2. **GI 源曲线存在 q≡-q 符号跳变**（Standby R Thigh@0.27/0.82/1.35s 等实测）。**采样/审计工具只在 GI key 时刻取值**——AnimationMode 均匀采样跨跳变逐分量插值产出假翻转伪影（171°@1.34s 类）。管线 v11 BuildTrack 符号连续化 + key 时刻取值，本体精确。
3. **跟随骨 qWant 是绝对世界旋转**——解局部 `lr = pw⁻¹·qWant` 已除父世界，不存在"父增量双重叠加"（v13 Δ_rel=Δ(自身)·Δ(父)⁻¹ 是错误诊断的回归，已回退 v14）。
4. 运行时姿态与 clip 数据逐骨一致时（0° 差），问题在**重定向输出数据**，不是运行时/组件。
5. **任何姿态审计必须用已知映射矩阵 R**（Standby f0 盆/头/双手正交基，rotY≈150.2°），禁止从骨骼位置重建局部坐标系（多轮被"模型自身前后左右"误导的教训）。
6. **手指骨 v20 双约束重建**：qPose = F2·F1⁻¹（骨段 locDir→R⁻¹·dGi(0) + 扭角 palmLocal→R⁻¹·palmBackGi(0)），骨段/掌心全程精确跟踪 GI（恒等式同 v6）。v17 的 `LookRotation(绑定骨段, 掌背)` 整体替换世界旋转是"掐爪"病根——Blender 导出的 MMD 手指子骨局部偏移沿 local+Y，替换后骨段被掰 ~90°（实测根节弯 82° vs GI 22°）。**禁止用 LookRotation 直接替换任何骨的世界旋转**（子骨局部偏移轴向未知时必歪）。
7. **GI R 手无 `Bip001 R Finger0/01`**——R 拇指链是 `DMZ R 01→DMZ R 02→Finger0Nub`（L 侧才是标准 Finger0/01，骨架实测）。配置表精确规则 親指０/１/２.R → DMZ R 01/02，缺了 R 拇指全静态。
8. **多数 clip 缺 R环指/小指（R Finger3/31/4/41）旋转曲线**（实测仅 Standby 有）——管线对无曲线骨回退 Standby f0 局部（giRefRot），输出=Standby 弯曲随手走，属源数据上限非 bug。审计工具**每帧采样前必须先回 Standby 参考姿势再采样目标 clip**——AnimationMode 不采样无曲线骨，上一 clip 残留末态会报恒定假误差（8 clip 61.2°/140.9° 实证）。

## 工作流

### 重跑管线（改了管线代码或配置后）

1. 停 Play（如在 Play）→ 改 .cs → `start_compilation_pipeline` → `unity_console get` 确认无错
2. 菜单 `Tools/桌宠/方案B: GI动画重定向到MMD骨架`（幂等：重解析→重解算→删旧 clip 重建→**步骤 6 自动同步 PaimonPet**：动画列表注册+测试按钮重建）
3. 查 `Logs/retarget_log.txt`：代表骨清单（应 28+D 链 6）、各 clip 解算精确性（锚位误差=0、rotMax=0.000°）、残差断言全过、`[scene] PaimonPet 已同步` 行
4. ~~跑菜单 `Tools/桌宠/同步 PaimonPet 动作列表`~~ **步骤 6 已自动完成**（2026-08-24 起管线内置；单独重跑也可用该菜单，幂等，默认 clip 按名保留/回退 Standby）
5. 跑 `Tools/桌宠/腿部方向审计` + `Tools/桌宠/全身部位审计` 数值回归
6. 视觉验收交用户目检（编辑器 Play PaimonPet 点 AnimUICanvas 按钮，AI 不截图判定）

### 加新动画

1. 从 `D:\Tool\AnimeStudio\out_kanban\AnimationClip\` 拷 `Ani_*.anim` 进 `Assets/Art/PaimonPet/Animations/`（注意在 AnimationClip 子目录，不在根）
2. `RetargetConfig.asset` 的 clips 数组加名（不含 `Ani_NPC_Kanban_Paimon_` 前缀；兼容 `Ani_Cs_` 命名自动回退）。**清单必须与提取文件实际命名对齐**（GI 状态机名≠文件名：Shy01/Confuse01/Think01/Like01 实际只有 AS/BS/Loop 三段文件）
3. 重跑管线（幂等，会一并重建场景按钮列）。**跑菜单前先 execute_csharp_script 做 AssetDatabase.Refresh + LoadAsset 验证**（新源文件的冷导入叠进管线会超桥 330s 触发无限重试，2026-08-23 事故；预热后 97 clip 管线单轮 ~2 分钟安全）
4. **rot曲线=0 有两个根因**：①源曲线全哈希数字路径（path=纯数字，如 C05_01——真死路，剔除）；②**`m_Compressed: 1` 压缩标志**（2026-08-24 定案：Nod02/ShakeHead02 真根因，binding 存在但 GetEditorCurve 全 null 被误诊为哈希路径）——修复=文件头 `m_Compressed` 改 0（项目与 out_kanban 双侧）+ ImportAsset(ForceUpdate)。管线 ParseClip 对两者都硬拦截抛错（清单含此类 clip 整批失败）
5. **局部曲线 clip 是合法输入**：头链局部（Nod02/ShakeHead02 仅 11 骨）或无腿曲线（Dive 系 15 条）——管线对无曲线骨回退 Standby t0，输出=身体静止仅局部动，属源数据特性非 bug；腿部审计对这批 clip 报 33/33 恒定大误差=跨 clip 残留伪影（见排查节 4）

### 动作异常排查（用户报"某动作某部位不对"）

1. 先跑两个审计菜单拿数值（腿部深查 + 全身 14 部位；手指问题加跑手指方向审计）
2. **单帧大误差且落在 GI 源符号跳变时刻 = 审计伪影**，非输出错误（看 LegAudit 注释备忘列表核对时刻；2026-08-23 新增 ShakeHead01@1.18s、Shy01Loop@1.34s 同签名伪影）
3. **BodyAudit 对非 Standby 系 f0 姿势的 clip 会病态**：它每 clip 用 f0 盆/头/双手 4 点重估 R——Sleep（躺平）/Sit（手在腿上）/Think（手抵下巴）等姿势手距近退化，R 整体歪掉→全部位报 50-170° 大误差是**审计工具病态**非输出回归；以腿部审计（固定 A 期 R）+ 管线断言（精确 0）为准，视觉异常交用户目检
4. **审计工具跨 clip 采样必须每帧先回 Standby 参考姿势**（核心事实 8 的无曲线骨残留陷阱）——恒定数值的多 clip 同签名"误差"（如 61.2°/140.9° 连环报）先怀疑残留伪影。**LegAudit 至今没加这层防护**（只修了手指审计）：对无腿曲线 clip（Dive 系/ShakeHead02）批量跑报 33/33 大误差是残留伪影——单 clip 独立重测（先采 Standby f0 再采目标）或 key 时刻采样即归零（DiveTurn90R 实证 46°→0.2°）
5. 持续多帧/常量偏移 = 真问题：先分清代表骨（数学保证，若错=管线公式回归）还是跟随骨（增量传递，f0 姿势基准不穿=结构性上限）
6. 裙摆/头发/披风物理链（+HairS/+EarB/+AmiceB/PF_*）只传增量不穿姿势基准——待机 OK，Cs 杂技动作下有固有偏差，**除非用户目检看到具体穿帮否则不动**（比例差+刚体跟随的物理上限）
7. 表情不在 clip 里（v4 定案三层运行时架构），表情问题找 PetEmotionController/PetBlinkController，与重定向管线无关

### 已知阈值/残差参考

- 解算断言：锚位误差 <0.0001m、rotMax <0.5°、Standby 参考方向 <20°
- Standby 头残差 <0.02m（对齐质量回归检查）；Cs 系列頭残差 0.05-0.3m 属正常（各 clip 首帧姿势差）
- Cs 躯干"参考方向"诊断 ~6-14° 是比例差结构性放大，非 bug
- C05 f170 頭 96° 是前滚翻动作"指向头"诊断退化，已分级非 bug

## 管线架构一句话（v22）

旋转 = `R⁻¹·(Qg(f)·Qg(0)⁻¹)·R · qPose`（v6 关节角式，54 代表骨含 D 链 6+手指 20；手指 qPose 为 F2·F1⁻¹ 双约束重建——骨段+掌心双跟踪）+ 跟随骨绝对世界追踪（v14）；位置仅腰锚传递 bob/根运动（v10 舞台偏移扣除），其余骨恒绑定（骨长恒定=蒙皮零拉伸）；MMD 网格/权重/bindpose 零改动。输出曲线全 key 用 **v22 C1 Catmull-Rom 有限差分切线**（in=out=(v[n]-v[p])/(t[n]-t[p])，`SmoothKey`）——播放帧率>key 密度（165fps 播 60Hz 密 key）时的正确插值；**勿改回弦切线**（v21 精确线性 C0，高刷下 key 拐点 60Hz 速度脉冲）或零切线 `new Keyframe(t,v)`（周期性过冲回拉）。key 时刻取值不受切线影响→审计天然不回归。运行时播放配套：PetAnimSwapper 开机预热全部 clip（首播冷初始化 150ms 掉帧串根治，2026-08-24）。
