# 53. GIC Character Architecture: One Combat Contract

> 本文描述角色战斗契约的设计边界与现行约定。实际配置与验收以[标杆配置与验收（54）](54-标杆角色配置与文案.md)及三份角色页为准。
>
> 现行口径：同一操控层级的 AI 与手操同价（伙伴体力 10，无手操减免、无势力技能返产）；箭雨按单位中心是否落入 600 × 100 cm 矩形判定；霜袭为施放快照上的 150 cm 线段与受击圆求交；箭矢/水球命中范围为半径 50 cm 真圆。

## 1. Design decision

**Keep the card game; give its most important moments the readability and control of a MOBA.** A player picks a team, invests in its branches, then takes direct control when a decision matters. A character has to be interesting to play, useful when delegated to the AI, and understandable to fight against. Star level can still drive cost and control defaults; it must not determine what a skill is capable of expressing.

For Amber, the proposition is **find a flank, force a step, then use the enemy's new position**. Flight buys access to an angle or a contested resource. Double Shot makes the opponent choose between cover, lateral movement, and continuing their own attack. Arrow Rain denies a route even when it does no damage. Exposed targets give teammates a reason to follow up. Her weakness should be the cost of committing to an exposed angle, not artificially imprecise inputs. Do not start by buffing damage or giving everyone a dash.

| Player decision | Opponent decision | What to observe |
| --- | --- | --- |
| Fly through the contested resource route or hold an angle for an ally | Leave the resource, contest the route, or approach Amber while she is away | Resource contests resolved by positioning rather than uncontested farming |
| Fire now or hold the second skill for the defender's retreat path | Dodge laterally, use a body-blocker, trade at close range | First-only hits and visible escapes, not just total hit rate |
| Rain across an exit rather than at the current target position | Take a different exit, stop, or cross between pulses | Route changes, delayed claims, and allied follow-ups, including zero-damage casts |

The opponent does not have to be able to reactively evade every skill. Label the contract: *reactable threat*, *pre-positioning threat*, or *point-targeted effect*. Each has a different honest defense. Kaeya's short thrust must not pretend it grants the same dodge window as Arrow Rain, and Barbara's targeted revival must not invent a dodge check.

**Base kit first, branches second.** At C0, Amber can already flank, force movement, and cut an exit; her core loop must be fun without drawing her again. A repeat deployment can specialize that loop in route economy, survival, or team information, but should not buy away its basic counterplay. Judge a branch against the alternative use of Mora and field attention at the time of purchase, not just against its sibling in a fully upgraded build.

## 2. 现行实现接缝（核对要点）

| 现行实现 | 约束 | 保留/替换 |
| --- | --- | --- |
| [`Unit.cs:100`](../../Assets/_Scripts/Battle/Unit/Unit.cs#L100) builds `Unit.Skills` in asset list order. [`SkillExecutor.cs:29`](../../Assets/_Scripts/Battle/Flow/SkillExecutor.cs#L29) addresses the list by `ActionData.skillIndex`. `UnitFactory` instantiates a prefab even for replay units. | 定义顺序变化＝输入语义变化：两端必须保持同一技能槽位顺序（联机握手指纹包含槽位顺序）。 | 保留 prefab 适配与共享技能引用；技能身份用稳定 `SkillName`，UI 槽位是摆放。 |
| `EffectCompiler.cs` 与 `TickSkillGeometry`/`TickSkillPreview` 共享量化几何（`TickSkillGeometry` 持有线段参数、虚空裁切与投射物步进；`TickSkillPreview` 用同一量化步长做静止接触预判）。`BattleHeuristics.PredictAimTargets` 走向量线段×圆预判。 | 不同路径不能回答错的问题；AI 与 HUD 必须与结算同几何。 | 几何共享；知识分离（各自只拿许可的可见体）。 |
| 安柏 2A 等分支效果在多系统中消费（结算、宿主表现、客户端揭雾）。 | 视图不得决定命座是否成功；分支效果应是可校验的规则附件。 | 分支写入类型化规则；现有一次性 `GrantItem` 路径保留。 |
| 直接操控伙伴的授权与成本是规则显式输入（`isPlayerDirectControl`、体力层级表、`ResourceGate`）。 | 控制权、本拍实际控制归属与 UI 描述是三件事；跳过一个 AI 节拍不是持久的输入归属契约。 | 权威与成本作为规则输入，不做角色子类；改动仲裁前先测。 |

## 3. The contract

```text
Card/unit authoring assets -> resolve references, units, defaults -> match rules
                                                       |
Player / AI / triggered follow-up -> intent -> admit -> execute at a tick
                                                       |
                                       casts, effects, and state changes
                                                       |
                            facts -> audience projection -> UI/audio/animation
```

Use four concepts, not four new frameworks. These names describe boundaries, not mandatory new assemblies or classes.

| Concept | Owns | Must not own |
| --- | --- | --- |
| `CharacterDefinition` | Role, existing `UnitName`, base stats, movement and body, skill bindings, branch references. Keep `UnitConfig`/`SkillConfig`/`BuffConfig` as authoring assets. | Cooldown clocks, current stats, or platform presentation. |
| `ResolvedKit` | Read-only effective bindings and rule attachments for the actor's current choices; stable `SkillName` is identity, UI slot is placement. Validate against the legal loadout at the execution tick. | Mutable HP/Buff state or edits to the shared assets. |
| `CastState` | Cast/source IDs, execution tick, locked aim and origin, compiled stage parameters, next pulses, and cast-local counters. Read/write owners and lifetime policy must be explicit. | Preview results, animator state, arbitrary callbacks, or an extra set of live stats. |
| `CombatFacts` | Accepted/rejected (private), threatened region, projectile launch/end, pulse, resolved impact, cancel/expiry. Include event identity that survives replay; expose only audience-appropriate fields. | Authority to apply damage, spend resources, or reveal map cells. |

`Unit` and its components remain the owner of existing live stats. Cast state lives in `BattleSimState`; no live stat mirroring. Existing command/`Segment`, `DamagePipeline`, `ResourceGate`, and status handlers remain the effect/application bridge. A `UnitView` may interpolate or display a pending local gesture, but it cannot manufacture `Hit`, play a confirmed damage number, finish a cooldown, or decide that fog has been revealed. Match-scoped rules consume existing systems directly, not the UI event bus.

### 3.1 Skill as a small, finite program

The author says **who can start it, what is locked when, when/where it contacts whom, and what contact changes**. Use known primitives rather than a graph interpreter:

- **Acquire**: `Self`, `Unit`, `Direction`, or `Point`. Ownership, team, dimension, live/corpse eligibility, and obstruction are separate policies. A corpse may stop a projectile even when a particular effect cannot affect corpses. Directional contact never requires the target to be visible to the caster.
- **Schedule**: immediate action, finite delayed pulses, or a finite projectile flight. Separate cast acceptance, irreversible release, impact, and presentation recovery; only lock an actor's movement or skills when a rule says so. An interrupt before release need not delete a detached projectile. Compatibility keeps current Amber movement, costs, and angle lock.
- **Apply**: keep existing typed atoms. Contact produces effects in the declared order; the existing reaction calculation feeds the damage formula, rather than reacting to an already-final damage number. Distinguish `OnContact` from `OnDamageDealt`; Amber's hit Energy is once per cast, not once per victim or once per positive damage number. Explicitly test legacy corpse contact, shield/block, zero contact, and removal of the source; do not infer new behavior from a missing view.
- **Lifetime**: model what expires with the caster, what persists while their corpse remains, and what is detached. Give a follow-up a typed source, deterministic ordering, and a bounded chain. Do not permit a content hook to write into another system's state.

**Time and reads.** Keep 20 Hz. Quantize authoring times to integer inputs before applying the release-speed rate and ceiling to ticks. Tick-zero immediate effects do not inherit the minimum-one-tick delay for scheduled pulses. The cast copies geometry and schedule at acceptance; live effects can explicitly sample the source or target at contact. 2A reads the branch at impact.

**Atomic acceptance.** In the admitted input order: validate the actor and skill binding, action/control rights, CD, and aggregate cost; commit debit, CD, and new cast together or emit a rejection with none of them changed. Keep the existing distinction between an invalid request and an accepted shot that misses. Do not normalize player-vs-AI resource charges: AI autonomy and manual partner casting use the same tier-based cost; a faction-triggered follow-up has its own permissions. A client-provided source flag is not authority.

### 3.2 Shared geometry, separate knowledge

Make the **line endpoint, first contact, target policies, and splash geometry** one query library (`TickSkillGeometry`). The resolver supplies all bodies and their before/after movement. HUD supplies the permitted read model and shows a *stationary forecast*, not a promise. AI supplies the permitted perception and a small number of candidate motion hypotheses when it reasons about lead; it never gets an unobservable blocker, a roll of simulation RNG, or forced knowledge of a future input. An unknown line segment means uncertain, not clear. For a forecast built on an identical fully visible stationary fixture, the resolver, HUD, and AI must agree on geometry and eligible targets.

Use the existing tick order as a parity gate: sealed input, movement/arrivals, separation, due impacts, harvest, then decisions and periodic beats, with the existing early terminal checks. Within impacts, preserve contact fraction and stable ID order (including current within-batch elemental rules). A later change to simultaneous kills, freeze timing, or effect ordering needs a new ruleset and tests.

For fog-safe tells: test that a permitted portion of a reactable attack's tell is visible early enough at the defender's position; if it fails, the playtest variant can publish the threatened visible area and timing without publishing the caster's coordinates. Do not count a tell the defender never saw as reaction time. Current frame sync runs confirmed inputs on both ends; fog-safe UI/AI is a gameplay requirement, not a confidentiality guarantee against an untrusted modified client. Network topology is outside this scope.

### 3.3 Branches modify rules, not executors

Keep 0-3 progression and A/B choices; identify each effect by owner, trigger, patch key, and stacking/lifetime rule. Use typed operations (`AddStat`, `OverrideParam`, `AddStageEffect`, `GrantOnUnlock`) rather than arbitrary scripts or per-character checks. Compile conflicting same-precedence overrides as an error; unrelated attachments compose. Re-evaluating derived effects after a restore must never grant a second item or restart a periodic timer.

| Amber option | Representation | Parity trap |
| --- | --- | --- |
| 1A | Add MoveSpeed (60→70 cm/s); override the fast-harvest count (1→2) on the movement binding | Same node cooldown; not a second trigger or an extra reward when only one charge is left. |
| 1B | Add exploration radius; attach a living-source proximity status rule | Refresh in range, count down outside it; do not conflate public exposure with privately explored terrain. |
| 2A | Attach `RevealTraversedCells` on the first Arrow Rain pulse and `ApplyStatus(Exposed)` on valid contact | First pulse works with no victim; only caster team explores the cells. Repeated hits refresh to six seconds, not accumulate. Bind to the Arrow Rain ability, not to every Burst. |
| 2B | Existing one-time `GrantItem`, on committed upgrade | Prefer equip, repair if valid, otherwise hand; recomputing a kit or restoring a snapshot is not another upgrade. |
| 3A | Team damage modifier keyed by the existing non-stacking group, conditional on exposed target and living source | Other exposure sources qualify. No double multiplier from two Ambers; keep order and conditions of the damage pipeline. |
| 3B | Periodic living-source rule with a stored next execution tick | First attempt is nine seconds after selection. No candidate or dead source skips the attempt; keep sorted candidates, seeded draw, and contestable resource ownership. |

Do not build a declarative language for unique state machines. If a mechanic cannot be expressed clearly with these existing kinds, use one bounded, deterministic typed handler behind the same event and snapshot contracts. Model a new primitive only when it serves a demonstrated mechanic. The aim is to eliminate **shared-path switches on character names**, not all hand-written behavior.

## 4. Proof kit

1. **Amber, ranged and control.** At normal release speed: shots release at ticks +6/+19; rain pulses +22/+25/+28/+31, hit band 600 × 100 cm reading enemy centers. A stationary defender's circle intersects the rain line on tangency. At 50 cm/s, clearing a 25 cm-radius disk from line center needs just over 0.5 s before collision restrictions; movement or input delay can change the outcome. The two-arrow fixture verifies first-only at 300 cm and zero at 600 cm under a given input scenario. Do not turn these into guarantees across blocker, slow, frame pacing, fog, and network conditions.
2. **Kaeya, second author and counterexample.** `Kaeya_Frostgnaw` is a 150 cm short line with authored timing (0.40 s is presentation), per-enemy ice hit and bounded Mora plunder, plus one cast-level Energy reward, evaluated on the cast snapshot. A defender moving 50 cm/s from the center has little margin even with zero input latency; present it as spacing/anticipation, not guaranteed reactive escape. Preserve the shared skill reference used by another unit without tying costs to Kaeya's star level.
3. **Barbara and Kaeya, checks against overfitting.** Barbara's burst chooses live ally -> aura or corpse -> revival; same identity, two valid outcome branches. Barbara's ring disappears on holder death, whereas Kaeya's icicles can keep ticking on a corpse and shatter without healing it. Preserve both policies including holder vs. source ownership. Do not merge them simply because they are both auras.

**Worked case: Amber 2A at tick 100, unblocked line, default release speed.** An admitted Arrow Rain spends 30 Energy, starts a 120-tick Burst cooldown, and publishes its line tell. An invalid or unaffordable cast publishes no tell and starts no cooldown. In the accepted case, the defender is outside the line at 122, inside at 125, outside at 128 and 131. Tick 122 reveals the line's explored cells to the caster's team even with no hit. Tick 125 creates one 40%-Attack fire hit before modifiers and applies the configured exposure (6 s) to the live defender. The other three pulses deal no damage to that defender, the tell ends at 131, and the cast cost is not refunded. The warning, team exploration, target exposure, damage, and animation are five different consequences of one cast, not five checks for Amber in unrelated modules.

**Fun risks worth testing before balance changes.** The same fast-harvest event returns resources and can restore Baron Bunny durability. A 3B node has three charges; if one team took every charge at five Mora, one node every nine seconds would add up to 1.67 Mora/s before interruptions, costs, or losses. That is a ceiling, not net profit. Test the 1A/2B/3B loop for low-risk income plus repeat protection; if it dominates, test one lever at a time (resource exposure/contestation first, then rewards). For 3A, test whether the +50% team bonus rewards a short readable follow-up, or becomes nearly permanent from chained exposure; measure time exposed under actual contention before touching the multiplier. Never accept damage-only dummy results as proof of a healthy build.

## 5. Delivery boundaries

| 工作面 | 内容 | 停止条件 |
| --- | --- | --- |
| **A. 几何一致** | 几何边缘/虚空/tie 夹具；安柏 HUD/AI 静态查询指向与 tick 解析相同的编译形状与命中查询（`TickSkillGeometry`/`TickSkillPreview`）；世界投影各自独立。不改费用、节奏、命中策略与其他角色。 | 录制输入的权威事件或 hash 改变；预期的 AI 选择差异必须单独说明并测试。 |
| **B. 施放状态归属** | 类型化整数阶段数据与稳定 cast 状态放到 `SkillExecutor`/`TickSkillResolver` 之后；2A 附件路径与按受众的 AOE/揭雾事实；验证确定性调度、施放中改分支、在途恢复。 | 旧回放无标注改变、恢复的施放二次授能、或视觉顺序偏离确认时序。 |
| **C. 第二作者** | 凯亚突进试验与芭芭拉指向/光环夹具；只迁移已验平的规则附件；旧槽位作为旧回放加载器；联机协议发送修订输入前需显式技能 ID 与目录握手。 | 突进需要共享路径按角色名分支，或复苏/死亡策略需要几何例外。 |
| **D. 体验验证** | 独立 playtest 规则集：焦点伙伴独占手操、其余 AI；焦点变更须为确认意图；过期排队的 AI 行动不得覆盖已提交的手操（执行时检查）；释放后 AI 在下一决策节拍恢复。手感沿用 50 的预测回滚路线。 | 玩家仍把落空归咎于 UI 不一致、接管或不可见提示；或持续控制全员成为最强策略。 |

**Verification before merge.** Run `ProjectVerification` baseline plus a per-tick trace of `accepted/rejected -> charge -> launch -> contact -> applied outcomes`. Compare a normal run to an identical sealed stream, then restore immediately before a second launch or middle rain pulse and compare the suffix, including RNG, timer and cooldown state, once-per-cast counters, and fact IDs. Cover all eight legal A/B combinations, duplicate commands, branch change in flight, early death/despawn, simultaneous impact/reaction order, range/void endpoints, and hidden blockers. Use actual Tuanjie headless and two-peer checks before claiming engine- or LAN-verified. Test a dense battle at the same workload as baseline; a tick has a 50 ms deadline, and widening the AI candidate search is not part of geometry parity. Cache compiled rules, query local candidates from the existing grid if profiling calls for it, and avoid whole-world snapshots per shot.

**Identity and reproducibility.** Record rules version, ruleset version, and a canonical digest of logical content (resolved values, references, and rules, not VFX or localized text) — 现行实现见 `BattleContentFingerprint` 与 `BattleStartMessage.CurrentRulesVersion`。旧录制按录制时索引语义与兼容资产加载；缺旧资产时给出明确不兼容提示，不靠格式号冒充可复现。只有新版才需要为新状态提供完整恢复以供预测消费。所有能改变未来结果的字段用稳定、排序的序列化；不要用更大的 UI 状态校验和。规则集特性边界在开局固定，绝不在对局中途切换解析器。

**Hands-on acceptance.** First isolate Amber in a straight lane and a choke. Test three scripts: close pre-positioning, mid-range reactive dodge, and rain crossing between pulses. Repeat with a challenger at nominal 100 ms input window and with simulated delayed/bursty delivery; record first cue actually shown, input time, execution tick, and hit/miss, not just ping. At 60 fps, target a first-frame local acknowledgement; account separately for confirmation delay and first damage. Then run a small side-swapped Amber/Kaeya team playtest with and without manual focus. Compare unprompted tell recognition, chosen exits after rain, zero-damage casts that led to a position gain, teammate follow-up, and complaints about unintended AI actions.

**Author acceptance.** A designer can change skill range, timings, and skill-owned costs (such as Energy) in the relevant assets, preview the danger and timeline at 1x and modified release speed, and see original and effective numbers without reading six executors. Tier-based stamina remains a shared rule. After the legacy adapter is in place, reorder a UI binding and replay that the same ID still executes the same skill. Diagnose a rejected cast with one reason and one trace; `accepted but missed` is neither a false acceptance nor an error. Keep design rationale in character sheets; validate that their player-facing numbers and localization use the same data.

## 6. 边界与不做的事

- **不为每个角色建子类**：特化行为放在类型化规则边界之后，不放在角色 prefab 或共享 switch 语句里。
- **不做通用可视化脚本或 ECS 重写**：它们不解决技能读哪个状态、谁拥有输入、对手能做什么防御；保留当前组件结构与编辑器时轴。
- **不机械照搬 MOBA 惯例**：提 tick 率、加普攻或全员常驻手操都不解决预判几何问题；GIC 的决策核心是卡牌投资、自主军团与适时介入。
