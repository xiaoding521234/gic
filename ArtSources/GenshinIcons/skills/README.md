# 全角色技能图标库（256 规范版）— 本地原神提取（2026-09-10）

## 概况

**547 张**全部 256×256、透明底裸图案，覆盖**全原神角色池（7.0 客户端）**的技能图标：
- `Skill_S_<角色>_01`（元素战技）×259
- `Skill_E_<角色>(_01)(_HD)`（元素爆发）×272（含 HD 变体，去重后仅留高清版）
- `Skill_A_*`（普攻武器/形态图标）×27：拳/单手剑/弓/矛/双手剑 + 法器元素形态（Catalyst_MD 等）+ 特殊形态

126 张无后缀 E 图与 `_HD` 版同 artwork 已按"优先高清"拍板剔除；420 张执行了 alpha×255/204 修正（GI 图标 0.8 透明坑），127 张原生 255 未动。全部经 Upscayl（digital-art-4x + `-r 256x256`）超分。

## 角色内名速查（提取/搜索用）

132 个角色 ID（不规律，**勿按拼音猜**，搜不到时先验内名）：

Aino Albedo Alhatham Aloy Alyosha **Ambor(安柏)** Arlecchino Ayaka Ayato Baizhuer Barbara Beidou Bennett BubbleGun(玩法) Candace Charlotte Chasca Chevreuse Chiori Chongyun Citlali Clorinde Collei **Columbina** Cyno Dahlia Dehya Diluc Diona Dori Durin Emilie Escoffier Eula Faruzan Feiyan Fischl Flins Flyout(玩法) Freminet Furina Gaming Ganyu Gorou GravityBomb(玩法) GravityDash(玩法) Heizo Hutao Iansan Ifa Illuga Ineffa Itto Jahoda Kachina **Kaeya** Kaveh Kazuha Keqing Kinich Klee Kokomi Lanyan Lauma Layla Linette Liney Linnea **Lisa** LittleIdol(玩法) Liuyun Lohen LunarisDropDown(玩法) MarionetteNew(玩法) Mavuika Mika Mizuki Momoka Mona Mualani Nahida Navia Nefer Neuvillette Nicole Nilou Ningguang **Noel(诺艾尔)** NPCIntelligence(玩法) Odette Olorun PlayerElectric/Fire/Grass/Ice/Rock/Water/Wind(主角七形态) Prune **Qin(琴)** Qiqi Razor Rosaria Sara Sayu Sethos Shenhe Shinobu Shougun(雷神) Sigewinne SkirkNew Sucrose Tartaglia Tighnari Tohma Varesa Varka Venti Wanderer Wriothesley Xiangling Xiao Xilonen **Xingqiu** Xinyan Yae Yaoyao Yelan Yoimiya Yunjin Zhongli Zibai(兹白)

（加粗=项目已转正角色；括号=非角色玩法/怪物/占位 ID，图标已随全量带出但不对应角色）

## 管线（gic-gi-extract skill 全流程）

AssetMap（gi70.json）窗口捕获 673 个 `Skill_*` Texture2D → 23 个 blk 逐个 AnimeStudio.CLI 导出 → alpha 修正（maxA∈[150,220] 判定）→ HD 去重（同 artwork 留最高清）→ Upscayl digital-art-4x `-r 256x256` → 尺寸/坏图校验交付。**547/547 全绿零坏图**。

上游原始导出（含 Sprite 副本、126 张低清 E 版、424 张 MonsterSkill_* 怪物技能图标）保留在 `D:\Tool\AnimeStudio\out_all_skills\`（工作目录，非归档）；怪物技能图标规范版已入库 `../monster_skills/`。

## 使用

- 项目接入：拷入 `Assets/Resources/UI/Skills/` 按技能名小写下划线重命名（参照 9/9 批 18 张惯例），UnitConfig icon 字段接线；底板由 Skill.prefab Badge 层渲染（勿选带底板图）
- 转正新角色时按内名速查表定位 `Skill_S/E_<内名>` 两张即可
