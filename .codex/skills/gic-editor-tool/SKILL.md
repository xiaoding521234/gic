---
name: gic-editor-tool
description: GIC 编辑器工具（UI Toolkit）开发规范。触发条件：一切"写个工具/编辑器扩展"类需求——新写/修改 Editor 窗口、Inspector、PropertyDrawer、批量填充/批量处理工具、一键工具、Config 编辑器扩展、Sprite 预览、加菜单项/加按钮、Tuanjie UITK 报错（CS0115/CS1729/CS0246/Assert Invalid iteration）。触发词：编辑器工具、EditorWindow、Inspector、CustomEditor、PropertyDrawer、UITK、UI Toolkit、ConfigEditorUITK、EditorPrefs、菜单、MenuItem、Sprite 预览、批量填充、写个工具、做个工具、编辑器扩展、一键、批量处理、工具栏、加个按钮、加个菜单。不确定时也激活。
---

# GIC 编辑器工具规范（UITK 方向，2026-08-16 定稿）

公共层：`Editor/ConfigEditorUITK.cs`。**新写 Editor 工具一律 UITK + 复用 ConfigEditorUITK，不再写 IMGUI OnGUI**（例外：Sprite 字段行用 IMGUI 混排，见下）。

## 工具放置规范

1. **Config 类批量工具 → 对应 Config 的 Inspector 底部**，不建独立窗口/菜单：
   - 列表型 Config：继承 `ConfigInspectorBase`，重写 `BuildTools(SerializedObject)` 返回工具区（参考 UnitConfigEditor/ItemConfigEditor）
   - 非列表型 Config：`[CustomEditor(typeof(XxxConfig))]`，`CreateInspectorGUI()` 底部加 `CreateToolsSection("工具")`
2. **全局性工具才进 Tools 菜单**（现有：快速打开场景/编辑器启动/Localization CSV/存档开关/导出 APK/TMP/丢失脚本/URP/地图坐标取点器/**TG/时轮编辑器**（Tools/TG 组：时轮编辑器/存档初始化/ prefab 化迁移等一次性工具）——地图工具已收敛，用户拍板只留取点器）
3. 菜单项必须显式 priority 分组排序（组间留大间隔形成分隔，如 -68→-20）
4. 开关类菜单用勾选式 Toggle（MenuItem + validate 里 `Menu.SetChecked`），不用成对开/关两项

## 标准骨架（Tuanjie UITK 差异已踩坑）

```csharp
// 窗口：CreateGUI 是按名调用的魔法方法（非虚方法，不加 override！）
private void CreateGUI()
{
    var root = rootVisualElement;
    root.style.paddingLeft = 10; /* ... */
    ConfigEditorUITK.ApplyGameFont(root);   // 必调：游戏字体 zh-cn.ttf
    // ... BuildUI
}
// GetWindow 复用已打开窗口时 CreateGUI 不再触发：
if (rootVisualElement.childCount > 0) { rootVisualElement.Clear(); BuildUI(); }

// Inspector：
public override VisualElement CreateInspectorGUI()
{
    var root = new VisualElement();
    ConfigEditorUITK.ApplyGameFont(root);
    // 全字段默认绘制（根级遍历，勿用 GetEndProperty 配对——会 Assert "Invalid iteration"）：
    var it = so.GetIterator();
    bool enterChildren = true;
    while (it.NextVisible(enterChildren))
    {
        enterChildren = false;
        if (it.name == "m_Script") continue;
        root.Add(ConfigEditorUITK.CreateField(so, it.Copy()));
    }
    root.Bind(so);   // Bind() 在 UnityEditor.UIElements 命名空间，需 using
    return root;
}
```

## ConfigEditorUITK 组件速查

- `CreateList(so, path, ListConfig)`：ListView 绑定数组（bindingPath+根 Bind；NameProvider/BadgeProvider/StarsProvider/OnEdit/OnSelectionChanged）
- `CreateField(so, prop)`：字段分发——Sprite 单值/数组走 IMGUI 预览行，其余 PropertyField
- `CreateToolsSection/CreateSectionHeader/CreateTitleRow/CreatePrimaryButton/CreateToolButton(danger:)/CreateFooterBar/CreateSpriteField`
- `ApplyGameFont(root)`：游戏主字体（zh-cn.ttf），根元素设一次全树继承；缺失静默回退
- `SetBorderRadius/SetBorder`：Tuanjie IStyle 无简写，用这些封装

## Tuanjie 1.9.3 UITK 陷阱清单

| 陷阱 | 正解 |
|------|------|
| override CreateGUI 报 CS0115 | 魔法方法，声明 `protected/private void CreateGUI()` 不加 override |
| PropertyDrawer.CreatePropertyGUI 双参报 CS1729 | 签名单参数（SerializedProperty，无 GUIContent） |
| UITK PropertyField 不路由 CustomPropertyDrawer | 自定义控件在窗口构建点用 CreateField 显式分发 |
| UITK ObjectField 点名称=Ping 而非打开选择器 | 对象选择用 IMGUIContainer+EditorGUILayout.ObjectField |
| IMGUI ObjectField 传高 64 右侧出现双预览 | 字段用 singleLineHeight 手工 GetRect |
| IMGUIContainer 居中父容器内 0 宽 | absolute 填充或有内容 handler |
| VisualElement.Bind()/PropertyField 找不到（CS0246） | `using UnityEditor.UIElements;` |
| so.GetIterator() 配 GetEndProperty() Assert | 根级遍历用 while(it.NextVisible(...)) 不配 end（元素级子属性 element.Copy()+GetEndProperty 正常） |
| UIElements.Cursor 无 MouseCursor 构造 | resize 光标样式放弃（纯外观） |
| 中文伪粗观感差 | 层级用字号+亮度+竖条表达，不用 FontStyle.Bold |
| 内容多的窗口在窗口不够高时控件挤压重叠 | 整面包 ScrollView + 设 minSize |
| DropdownField/EnumField 中文长标签横向溢出压右侧字段值（SDF 游戏字体度量） | 标签极短（1-2 字符，如 A/B），含义放上方说明 Label |
| 重建 UI 重影（保存后/模式切换后叠加一份） | BuildUI 必须幂等，开头 rootVisualElement.Clear() |
| FromFont(动态ttf) 域重载后 TextCore 动态图集失联刷 MissingReferenceException | UITK 中文字体正解=TextCore.FontAsset.CreateFontAsset(zh-cn.ttf)+FontDefinition.FromSDFFont（FromSDFFont 只收 TextCore.FontAsset，TMP_FontAsset 不兼容不能传） |
| SceneView in2DMode=true 强制水平相机（3D 工具用户"看不见地图"） | 先 sv.in2DMode=false 再 LookAtDirect 俯视（MapPickPointTool.FrameMap 已内置） |

## 其它约定

- Editor 日志走 GICLog（P2 统一）
- 路径类设置用 EditorPrefs 持久化（参考 ItemConfigEditor 图标路径）
- 保存语义：PropertyField 绑定后修改实时写入 SerializedObject（可 Ctrl+Z），「保存到磁盘」按钮 SetDirty+SaveAssets
- ListView 结构变更（增删/粘贴）后走 `ApplyAndRefresh(so, lv)`
- 时轮编辑器（2026-10-05 校准+试招扩展，docs/18 决策四十一）：两栏工作区（左=时间轴+clip 面板、右=校准列 540）——动作片实时预览（双 VideoPlayer→ChromaKey Blit 抠色〔Blit 前 GL.Clear 防 Blend 叠影〕+判定时刻竖线+可拖播放头/±1 帧；Edit Mode VideoPlayer 五坑=docs/14 §118，失焦冻结=前台目检为主）+「开一把试招」按钮（反查持有单位→BuildSandbox 沙盒：TierOverrideStars 层级覆盖 5★ 手操+温迪空座木桩+空座即时 Pass；Edit 态启动双条件=MainHall sceneLoaded+SceneTransition 锁释放，docs/14 §119）；时刻编辑全链钳 [0,totalTime]。
