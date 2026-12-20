# 安柏 3B「循迹觅宝」资源命座设计

> 范围：安柏 3B 命座选项；其余命座、战技、爆发、移动与既有资源点规则不变。

## 1. 名称与定位

- 3B 名称：**循迹觅宝**。
- Tag：**资源**（`SkillTag.Resource = 5004`）。
- 内部语义名：`Amber_C3B_TreasureHunt`；技能数值 ID `3001012`；资产 GUID `5c585437e7264bc0bb3f2e0b0ebcc733`。稳定的分支选择 ID、快照和协议引用依赖这些 ID。
- 玩家描述模板：
  `·每{C3DiscoveryInterval}秒在自身{C3DiscoveryRadius}厘米内发现一处隐藏摩拉堆，每处可采集{C3DiscoveryCharges}次`

设计目的：让 3B 与 1A、2B 形成资源流协同，并延长安柏在地图原生资源耗尽后的玩法生命周期。

## 2. 生成方式与边界

触发前节点不存在；触发时在安柏附近空格生成摩拉堆，并在生成当拍公开。该方式不依赖地图预置隐藏点或独立的节点池/揭示状态，也不绕过移动、读条、快速采集、装备恢复与双方争抢。

## 3. 周期规则

- 选择 3B 后不立即生成；首次触发为选择后 9 秒，之后每 9 秒一次。
- 每个安柏单位独立记录 `nextDiscoveryTick`，按稳定单位顺序结算。
- 到点时先推进下一周期，再判断存活与候选格，防止死亡或失败积累补发。
- 安柏死亡时跳过当次；复活后按下一既定窗口触发，不补发死亡期间节点。
- 多个安柏互不共享计时；生成的节点为中立资源，不设归属。
- 发现逻辑位于 `BattleResolver.ResolveHarvestTick`，Live、客户端同构 Sim 与 ReplayRunner 共用同一逐 tick 入口。

## 4. 位置选择

- 以安柏连续 cm 坐标为圆心，候选格心欧氏距离 `<= 300cm`。
- 候选格必须满足：
  - `Map.HasTile` 且 Fly 可通行，保证安柏能够接近采集；
  - 当前没有存活资源点，不覆盖地图原生堆或其他发现的堆；
  - 允许与单位同格，因为资源点不占体积、不参与阻挡。
- 候选格按 `(distanceSquared, x, y)` 全序排序后，由战斗种子 RNG 抽取，禁止 `UnityEngine.Random`、字典序随机或墙钟随机。
- 没有候选格时跳过本轮，下一周期重试；不推迟到同帧反复搜索，不覆盖既有节点。
- 未采完的节点持续存在；不设数量上限或生命周期。地图无候选格是自然停止条件。

## 5. 资源点规则

- 新节点类型使用 `ResourceNodeKind.MoraPile`。
- `remainingCharges = 3`，普通读条时间使用资源点默认值 3 秒。
- 每次采集获得 `ResourceNodeMetrics.MoraPerHarvest = 5` 摩拉，余量归零后按既有规则消散。
- 普通读条、安柏移动快速采集、1A 双倍采集、采集额外体力/元能、兔兔伯爵耐久恢复均复用现有链路。
- 发现后为中立资源，双方均可采集；发现者不享有独占权。
- 发现不等于破雾：节点是否渲染由既有迷雾规则决定，AI 采集感知规则不变。

## 6. 配置与文本

技能参数全部数据驱动：

| 参数 | 值 | 含义 |
|---|---:|---|
| `C3DiscoveryInterval` | 9 | 发现周期（秒） |
| `C3DiscoveryRadius` | 300 | 发现半径（cm） |
| `C3DiscoveryCharges` | 3 | 每处可采次数 |

- 3B 资产不携带 AttackSpeed 原子，不引用 `C3ReleaseSpeed/C3CooldownReduction`。
- 战技与爆发冷却统一由 `BattleMetrics.SkillCooldownTicks(SkillType, SkillData)` 解析（战技默认 3 秒、爆发默认 6 秒，可由 `SkillData.cooldownSeconds` 覆盖；安柏战技 4 秒）；HUD 与 Host 共用该入口。3B 不影响该解析。
- 枚举参数值与“冷却”Tag 保留供其他角色使用，安柏 3B 不消费。
- Tag 复用 `SkillTag.Resource = 5004`，同步 Shared Data 与 zh-Hans、zh-TW、en、ja、ru 五语言。
- 五语言同步 SkillName、SkillDescription、SkillParamName、SkillTag；角色文档和资源总文档同步；卡片墙与升命弹窗直接读取技能资产，不新增专用 UI。
- 图标使用既有摩拉物品图标。

## 7. Host、协议与表现

- `BattleSimState` 提供运行时新增节点 API：校验空格、复制节点、禁止覆盖；采集仍由 `TryHarvestResourceNode` 扣减。
- 每单位发现计时状态按 `unitId` 排序，纳入快照与状态 hash。
- `ResourceNodeDiscovered` 命令（`BattleCommandType.ResourceNodeDiscovered = 26`）携带完整节点数据（kind/cell/remainingCharges/harvestSeconds），用于发现当拍即时表现。
- `BattlePlayer` / `BattleBoard` 提供单节点 Upsert/重建入口并刷新迷雾显隐；采集命令继续处理后续减件与消散，每秒快照继续全量自愈。
- 节点 kind、采集秒数、余量和发现计时均进入确定性校验。
- ReplayRunner 在分离后、AI 前调用 `ResolveHarvestTick`，发现调度复用同一逐 tick 入口。

## 8. 验证要点

1. 选择 3B 当拍不生成；第 9 秒首次发现，之后每 9 秒一处。
2. 节点只落在 300cm 内合法空格，不覆盖其他堆；无候选时跳过且不补发。
3. 每处恰可采 3 次，每次 5 摩拉，采空消失；普通采集与快速采集均可消费。
4. 死亡跳过、复活不补发；多个安柏各自计时；节点可被双方采集。
5. 1A 对新节点可双倍采集，兔兔伯爵正常恢复耐久；发现本身不破雾。
6. 3B 只影响发现机制，不改变战技/爆发 CD、释放速度与数值。
7. Host、客户端、快照、命令流、逐秒 hash 与 ReplayRunner 一致；同一 seed 重放选点一致。
8. 五语言名称、Tag、参数和描述完整，卡片墙与升命弹窗显示“循迹觅宝/资源”。
