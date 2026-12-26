---
name: gic-wish
description: GIC 祈愿系统（WishManager/WishFlowController/WishDrawController）开发规范。触发条件：一切祈愿/抽卡相关——新增或修改卡池、改祈愿动画/特效/射击/倒计时表现、命运之缘与星辉里程碑、纠缠之线/相遇之线差异化、祈愿 UI、祈愿音效、派蒙祈愿反应、改祈愿数值与本地化；症状式：祈愿没声音、射击没反应、卡池改了不生效、纠缠表现不对、抽卡流程卡住、揭示动画不对。触发词：祈愿、抽卡、许愿、卡池、命运之缘、相遇之缘、纠缠之缘、相遇之线、纠缠之线、星辉、WishPoolConfig、WishManager、WishDrawController、PlanShot、祈愿表现、圆环风暴、命运之线。凡话题涉及"祈愿/抽卡"即激活，不确定时也激活。
---

# GIC 祈愿系统操作规范（2026-09-12 建，自项目记忆沉淀）

机制设计与数值权威=docs/12-祈愿系统.md（本文只记操作流程与陷阱，不重复设计数值）；架构速查=docs/17 §3 祈愿行。

## 三层架构（2026-08-14 状态机重构）

WishPoolConfig(SO) 卡池权重 → WishManager（货币消耗+存档+命运之缘消耗/星辉里程碑）→ WishFlowController（纯 C#，State: Idle/Drawing/Revealing/Finished）`PlanShot()` 一次性预计算全部业务返回 WishShotResult（有序 WishRevealStep 列表）→ WishDrawController.`PlayStepsCoroutine()` 纯动画播放零业务调用。

**Why**：旧代码 6 个 bool 标志位管时序，3 个 bug 全源于业务逻辑与动画协程交错——**表现层禁调 WishManager**。

常用工作流：
- **新增卡池**：建 WishPoolConfig asset 拖到 CharacterEntry.pool（数值口径 docs/12 §2.1）
- **新增动画步骤**：PlanShot 加 step 类型 + PlayStepsCoroutine 加 case（StepType 枚举见 docs/12 §10.2）
- **UI 布局**：WishScreen 场景 Canvas/WishDrawRoot 下改

## 关键拍板（细节以 docs/12 现版为准，勿凭本条）

- **命运之缘物品化**（docs/12 §4.3，2026-09-06）：相遇之缘(ItemName.AcquaintFate=1004)/纠缠之缘(1002)为背包物品，射击自动消耗（纠缠优先→粉线/金线/白线）；星辉累计每 20 赠相遇、每 200 赠纠缠（按跨越档位差值）；新档初始 0/0；纠缠差异化=升级必升 1-4 档（权重 10/40/40/10）+ 射击倒计时 12 秒。
- **纠缠之线表现 v2**（docs/12 §6.7，2026-09-07 拍板"叠加不改"）：相遇揭示表现（金色抖动发光/星级色光柱/边缘泛光）对纠缠完全保留，差异化只做叠加（瞄准期圆环风暴+暗幕+倒计时染粉/呼吸色）；**v1 粉色发光/抖动倍率/粉色光柱已全部回退，勿再提案粉色替换**。
- **音效缺口**（docs/12 §6.7 末，2026-09-07 拍板默认不做）：shootSFX/cardHitSFX 场景未赋值——全祈愿射击/命中无声是**已知缺口非 bug**，勿误判修"没声音"；要做时 generate_sound_effect 三条+接线+响度自检。
- **派蒙祈愿反应**：新反应类型按 docs/19 §6.5 PetWishAutoRunner 反应规则表扩展。

## 陷阱

1. **事件必须延一帧经 InputCoroutine 发**（docs/14 §33）：AutoRunner/PlayerObserver 在 StartWish 返回后才挂订阅，StartWish 内同步发会漏第一发（OnIntertwinedAimStart 实证）。
2. **ItemName/ItemDescription 双层错位**历史事故（docs/14 §28）——改祈愿/物品本地化先读 gic-localization skill 双层结构铁律。
3. 表现层改 UI 属性（字号/颜色/布局）在场景/编辑器里改，不在代码运行时设置（docs/20 §1.3）。
