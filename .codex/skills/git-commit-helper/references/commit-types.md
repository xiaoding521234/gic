# Conventional Commits 类型详解

## 类型定义

### feat — 新功能
新增功能、文件、组件、接口、配置项。
```
feat: 角色标签 TagChip 方形背景 + 自动换行
feat: 新增 LightPillarEffect UGUI 光柱特效
```

### fix — Bug 修复
修复错误行为、崩溃、异常、逻辑错误。
```
fix: TextCombiner 回调泄漏，存储委托引用正确取消注册
fix: 背包分页切换时卡牌残留未清除
```

### refactor — 重构
不改变外部行为的代码结构调整：重命名、提取方法、合并/拆分类、架构调整。
```
refactor: 删除 ItemTag 枚举，ItemSubType 成为唯一分类
refactor: 卡牌/背包架构重构为数据驱动设计
```

### docs — 文档
仅文档变更：README、CLAUDE.md、CODELY.md、注释。
```
docs: 更新 CLAUDE.md 架构文档
docs: 补充 BackpackScreen 使用说明
```

### style — 格式
空格、缩进、换行、分号等风格调整，无逻辑变更。
```
style: 统一缩进为4空格
```

### chore — 杂项
构建配置、依赖更新、.gitignore、EditorSettings 等。
```
chore: 更新 .gitignore 排除 screenshots/
chore: 升级 TextMeshPro 包版本
```

### test — 测试
新增或修改测试代码。
```
test: 新增 CardPool 对象池单元测试
```

### perf — 性能
以性能优化为目的的变更。
```
perf: CardPool 替代全量 destroy/respawn，减少 GC
```

## 判断优先级

当一次变更涉及多个类型时，按以下优先级选择标题类型：
1. `fix` — 修复优先（用户可见的错误）
2. `feat` — 新功能次之
3. `refactor` — 重构再次
4. `docs` / `chore` / `style` — 辅助变更

其余类型在正文中以 `-` 条目列出。

## 示例

### 单一变更
```
fix: SaveManager 加载时未处理空 ownedNormalItems 列表
```

### 多项变更
```
feat: 角色标签 TagChip 方形背景 + 自动换行 + TextCombiner 回调泄漏修复

- 新增 TagChip 组件：方形/圆角背景 + 本地化文本
- 新增 WrapLayoutGroup：自动换行布局组
- TextCombiner: 修复 StringChanged 回调泄漏
- 补全 UIText 本地化表缺失条目（5 语言）
```

### 纯重构
```
refactor: 删除 Category 枚举，改用 BackpackTab + ItemSubType 分类体系

- 新增 BackpackTab 枚举（7 分页）
- 新增 ItemSubType 枚举 + ToBackpackTab() 映射
- SaveManager 不再按 PreciousItem 分流
- 更新本地化资产 + BackpackScreen 场景
```
