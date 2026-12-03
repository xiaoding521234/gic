// ============================================
// UnitConfigEditor - UI Toolkit 版 Inspector 与编辑窗口
// ============================================
// UnitDataEditorWindow 布局（与 IMGUI 版一致）：
//   左=单位属性字段（排除 skills）；右=技能 ListView + 选中技能字段编辑区；
//   左右分栏可拖拽。旧版 customParamsListWithMenu 从未被渲染（死 UI），不再重建，
//   选中技能的 customParams 由默认数组 PropertyField 绘制。
// 保存语义：绑定后修改即时写入 SerializedObject（可 Ctrl+Z 撤销），
// "保存到磁盘"负责落盘；不再有"未保存更改"拦截弹窗。

using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using GIC.Framework;
using GIC.Data;
using GIC.Tool;
using GIC.Battle;

namespace GIC.Editor
{
    [CustomEditor(typeof(UnitConfig))]
    public class UnitConfigEditor : ConfigInspectorBase
    {
        private const string VOICE_ROOT_PATH = "Assets/Resources/Audios/Voices/";

        protected override string ListPropertyName => "unitDataList";
        protected override string ListHeaderTitle => "单位数据列表";

        protected override string GetElementName(SerializedProperty element)
            => ((UnitName)element.FindPropertyRelative("unitName").intValue).GetInspectorName();

        protected override string GetElementBadge(SerializedProperty element)
            => GetCombinedTag(
                element.FindPropertyRelative("unitType"),
                element.FindPropertyRelative("factions"));

        protected override int GetElementStars(SerializedProperty element)
            => element.FindPropertyRelative("starLevel").intValue;

        protected override void EditElement(int index)
            => UnitDataEditorWindow.OpenWindow((UnitConfig)target, index);

        protected override VisualElement BuildTools(SerializedObject so)
        {
            var config = (UnitConfig)target;
            var section = ConfigEditorUITK.CreateToolsSection("批量填充工具");
            section.Add(ConfigEditorUITK.CreateToolButton("自动加载所有角色语音", () => AutoFillAllVoices(config)));
            section.Add(ConfigEditorUITK.CreateToolButton("仅加载缺失的语音", () => AutoFillMissingVoices(config)));
            section.Add(ConfigEditorUITK.CreateToolButton("自动加载所有图片", () => AutoFillAllImages(config)));
            section.Add(ConfigEditorUITK.CreateToolButton("仅加载缺失的图片", () => AutoFillMissingImages(config)));
            return section;
        }

        private string GetCombinedTag(SerializedProperty unitTypeProperty, SerializedProperty factionsProperty)
        {
            string typeName = ((UnitType)unitTypeProperty.intValue).GetInspectorName();
            string factionName = GetFirstFactionDisplayName(factionsProperty);

            if (!string.IsNullOrEmpty(factionName) && !string.IsNullOrEmpty(typeName))
                return $"{factionName}{typeName}";
            if (!string.IsNullOrEmpty(typeName)) return typeName;
            if (!string.IsNullOrEmpty(factionName)) return factionName;
            return "未知";
        }

        private string GetFirstFactionDisplayName(SerializedProperty factionsProperty)
        {
            if (factionsProperty == null || factionsProperty.arraySize == 0) return "";
            int enumValue = factionsProperty.GetArrayElementAtIndex(0).intValue;
            return ((FactionType)enumValue).GetInspectorName();
        }

        #region autoFillVoices（logicAnd IMGUI versionConsistent，logVia GICLog）

        private void AutoFillAllVoices(UnitConfig config)
        {
            int success = 0, fail = 0;
            var warnings = new List<string>();

            foreach (var unitData in config.unitDataList)
            {
                if (unitData == null) continue;
                if (LoadVoicesForUnit(unitData, warnings)) success++; else fail++;
            }

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            GICLog.Info($"语音加载完成: 成功 {success}, 失败 {fail}");
            if (warnings.Count > 0)
                GICLog.Warn($"语音加载警告 ({warnings.Count}):\n" + string.Join("\n", warnings));
        }

        private void AutoFillMissingVoices(UnitConfig config)
        {
            int loaded = 0, skipped = 0;
            var warnings = new List<string>();

            foreach (var unitData in config.unitDataList)
            {
                if (unitData == null) continue;
                if (unitData.voices != null && IsVoiceDataComplete(unitData.voices))
                {
                    skipped++;
                    continue;
                }
                if (LoadVoicesForUnit(unitData, warnings)) loaded++; else skipped++;
            }

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            GICLog.Info($"语音加载完成: 加载 {loaded}, 跳过 {skipped}");
            if (warnings.Count > 0)
                GICLog.Warn($"语音加载警告 ({warnings.Count}):\n" + string.Join("\n", warnings));
        }

        private bool LoadVoicesForUnit(UnitConfig.UnitData unitData, List<string> warnings)
        {
            string folderPath = Path.Combine(VOICE_ROOT_PATH, unitData.unitName.ToString());

            if (!Directory.Exists(folderPath))
            {
                warnings.Add($"[{unitData.unitName}] 目录不存在: {folderPath}");
                return false;
            }

            string[] guids = AssetDatabase.FindAssets("t:AudioClip", new[] { folderPath });
            if (guids.Length == 0)
            {
                warnings.Add($"[{unitData.unitName}] 无音频文件");
                return false;
            }

            unitData.voices ??= new UnitConfig.UnitVoiceData();

            // 构建 SkillName snake_case → SkillName 映射
            var skillNameMap = new Dictionary<string, SkillName>();
            foreach (SkillName skill in Enum.GetValues(typeof(SkillName)))
            {
                if (skill == SkillName.None) continue;
                skillNameMap[skill.ToString().ToSnakeCase()] = skill;
            }

            var genericMap = new (string prefix, Action<UnitConfig.UnitVoiceData, AudioClip[]> setter)[]
            {
                ("go_war",         (v, c) => v.onGoWar        = CreateAudioClipRandom(c)),
                ("choose_high_hp", (v, c) => v.onChooseHighHP = CreateAudioClipRandom(c)),
                ("choose_low_hp",  (v, c) => v.onChooseLowHP  = CreateAudioClipRandom(c)),
                ("hit_light",      (v, c) => v.onHitLight     = CreateAudioClipRandom(c)),
                ("hit_heavy",      (v, c) => v.onHitHeavy     = CreateAudioClipRandom(c)),
                ("die",            (v, c) => v.onDie          = CreateAudioClipRandom(c)),
            };

            var genericClips = new Dictionary<string, List<AudioClip>>();
            var skillClips = new Dictionary<SkillName, List<AudioClip>>();
            var unmatched = new List<string>();

            foreach (string guid in guids)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guid);
                string fileName = Path.GetFileNameWithoutExtension(assetPath);
                var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(assetPath);
                if (clip == null) continue;

                bool matched = false;
                foreach (var (prefix, _) in genericMap)
                {
                    if (fileName.StartsWith(prefix + "_") || fileName == prefix)
                    {
                        if (!genericClips.ContainsKey(prefix))
                            genericClips[prefix] = new List<AudioClip>();
                        genericClips[prefix].Add(clip);
                        matched = true;
                        break;
                    }
                }
                if (matched) continue;

                // 技能语音：最长前缀匹配
                string skillPrefix = null;
                SkillName matchedSkill = SkillName.None;

                foreach (var kvp in skillNameMap)
                {
                    if (fileName.StartsWith(kvp.Key + "_"))
                    {
                        if (skillPrefix == null || kvp.Key.Length > skillPrefix.Length)
                        {
                            skillPrefix = kvp.Key;
                            matchedSkill = kvp.Value;
                        }
                    }
                }

                if (skillPrefix != null)
                {
                    if (!skillClips.ContainsKey(matchedSkill))
                        skillClips[matchedSkill] = new List<AudioClip>();
                    skillClips[matchedSkill].Add(clip);
                    continue;
                }

                if (fileName.StartsWith("move_skill_") || fileName == "move_skill")
                {
                    warnings.Add($"[{unitData.unitName}] 未映射的 move_skill: {fileName}");
                    continue;
                }

                unmatched.Add(fileName);
            }

            // 填充通用语音
            foreach (var (prefix, setter) in genericMap)
            {
                if (genericClips.TryGetValue(prefix, out var clips) && clips.Count > 0)
                    setter(unitData.voices, clips.ToArray());
            }

            // 填充技能语音
            if (skillClips.Count > 0)
            {
                var entries = new List<UnitConfig.SkillVoiceEntry>();
                foreach (var kvp in skillClips)
                {
                    if (kvp.Value.Count > 0)
                        entries.Add(new UnitConfig.SkillVoiceEntry
                        {
                            skillName = kvp.Key,
                            voices = CreateAudioClipRandom(kvp.Value.ToArray())
                        });
                }
                unitData.voices.skillVoices = entries.ToArray();
            }

            if (unmatched.Count > 0)
                warnings.Add($"[{unitData.unitName}] 未匹配文件: {string.Join(", ", unmatched)}");

            return true;
        }

        private AudioClipRandom CreateAudioClipRandom(AudioClip[] clips)
        {
            var random = new AudioClipRandom();
            foreach (var clip in clips)
                random.AddClip(clip);
            return random;
        }

        private int CountFilledVoiceGroups(UnitConfig.UnitVoiceData voices)
        {
            int count = 0;
            if (voices.onGoWar != null && voices.onGoWar.Count > 0) count++;
            if (voices.onChooseHighHP != null && voices.onChooseHighHP.Count > 0) count++;
            if (voices.onChooseLowHP != null && voices.onChooseLowHP.Count > 0) count++;
            if (voices.onHitLight != null && voices.onHitLight.Count > 0) count++;
            if (voices.onHitHeavy != null && voices.onHitHeavy.Count > 0) count++;
            if (voices.onDie != null && voices.onDie.Count > 0) count++;
            return count;
        }

        private bool IsVoiceDataComplete(UnitConfig.UnitVoiceData voices)
        {
            return CountFilledVoiceGroups(voices) == 6;
        }

        #endregion

        #region autoFillImages（logicAnd IMGUI versionConsistent，logVia GICLog）

        private const string AVATAR_PATH = "Resources/UI/Avatars/";
        private const string CARD_PATH = "Resources/UI/Cards/";
        private const string NAMECARD_PATH = "Resources/UI/NameCards/";

        private void AutoFillAllImages(UnitConfig config)
        {
            int success = 0, fail = 0;
            var missing = new List<string>();

            foreach (var unitData in config.unitDataList)
            {
                if (unitData == null) continue;
                if (LoadImagesForUnit(unitData, missing))
                    success++;
                else
                    fail++;
            }

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            GICLog.Info($"图片加载完成: 成功 {success}, 失败 {fail}");
            if (missing.Count > 0)
                GICLog.Warn($"缺失的图片文件 ({missing.Count}个):\n" + string.Join("\n", missing));
            EditorUtility.DisplayDialog("完成", $"图片加载完成\n成功: {success}\n失败: {fail}\n缺失文件数: {missing.Count}", "确定");
        }

        private void AutoFillMissingImages(UnitConfig config)
        {
            int loaded = 0, skipped = 0;
            var missing = new List<string>();

            foreach (var unitData in config.unitDataList)
            {
                if (unitData == null) continue;

                bool needsUpdate = false;

                if (unitData.avatar == null)
                {
                    var sprite = LoadSprite(AVATAR_PATH, unitData.unitName.ToString().ToSnakeCase(), missing);
                    if (sprite != null && !IsNullSprite(sprite, AVATAR_PATH))
                    {
                        unitData.avatar = sprite;
                        loaded++;
                    }
                    needsUpdate = true;
                }

                if (unitData.nameCard == null)
                {
                    var sprite = LoadSprite(NAMECARD_PATH, unitData.unitName.ToString().ToSnakeCase(), missing);
                    if (sprite != null && !IsNullSprite(sprite, NAMECARD_PATH))
                    {
                        unitData.nameCard = sprite;
                        loaded++;
                    }
                    needsUpdate = true;
                }

                if (unitData.cards == null || unitData.cards.Count == 0)
                {
                    LoadCardsForUnit(unitData, missing);
                    loaded++;
                    needsUpdate = true;
                }

                if (!needsUpdate) skipped++;
            }

            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();
            GICLog.Info($"图片加载完成: 加载 {loaded}, 跳过 {skipped}");
            if (missing.Count > 0)
                GICLog.Warn($"缺失的图片文件 ({missing.Count}个):\n" + string.Join("\n", missing));
            EditorUtility.DisplayDialog("完成", $"图片加载完成\n加载: {loaded}\n跳过: {skipped}\n缺失文件数: {missing.Count}", "确定");
        }

        private bool LoadImagesForUnit(UnitConfig.UnitData unitData, List<string> missing)
        {
            string baseName = unitData.unitName.ToString().ToSnakeCase();
            bool allSuccess = true;

            var avatar = LoadSprite(AVATAR_PATH, baseName, missing);
            if (avatar != null && !IsNullSprite(avatar, AVATAR_PATH))
                unitData.avatar = avatar;
            else
                allSuccess = false;

            var nameCard = LoadSprite(NAMECARD_PATH, baseName, missing);
            if (nameCard != null && !IsNullSprite(nameCard, NAMECARD_PATH))
                unitData.nameCard = nameCard;
            else
                allSuccess = false;

            LoadCardsForUnit(unitData, missing);

            return allSuccess;
        }

        private void LoadCardsForUnit(UnitConfig.UnitData unitData, List<string> missing)
        {
            string baseName = unitData.unitName.ToString().ToSnakeCase();

            if (unitData.cards == null)
                unitData.cards = new List<Sprite>();
            else
                unitData.cards.Clear();

            int skinIndex = 0;
            while (true)
            {
                string fileName = skinIndex == 0 ? baseName : $"{baseName}_{skinIndex}";
                var sprite = LoadSprite(CARD_PATH, fileName, missing);

                if (sprite != null && !IsNullSprite(sprite, CARD_PATH))
                {
                    unitData.cards.Add(sprite);
                    skinIndex++;
                }
                else
                    break;
            }

            if (unitData.cards.Count == 0)
            {
                Sprite nullSprite = LoadSprite(CARD_PATH, "null", missing);
                if (nullSprite != null)
                {
                    unitData.cards.Add(nullSprite);
                    GICLog.Warn($"角色 {unitData.unitName} 没有真实卡片，已添加 null 占位");
                }
            }
        }

        private Sprite LoadSprite(string folderPath, string fileName, List<string> missing)
        {
            string cleanPath = folderPath.Replace("Resources/", "");
            string fullPath = $"{cleanPath}{fileName}";
            var sprite = Resources.Load<Sprite>(fullPath);

            if (sprite != null)
            {
                if (IsNullSprite(sprite, folderPath))
                {
                    missing?.Add($"{folderPath}{fileName}");
                    return sprite;
                }
                return sprite;
            }

            Sprite nullSprite = Resources.Load<Sprite>($"{cleanPath}null");
            if (nullSprite != null)
            {
                missing?.Add($"{folderPath}{fileName}");
                return nullSprite;
            }

            return null;
        }

        private bool IsNullSprite(Sprite sprite, string folderPath)
        {
            if (sprite == null) return false;
            string cleanPath = folderPath.Replace("Resources/", "");
            string nullSpritePath = $"{cleanPath}null";
            string assetPath = AssetDatabase.GetAssetPath(sprite);
            return assetPath != null && (
                assetPath.Contains($"{nullSpritePath}.png") ||
                assetPath.Contains($"{nullSpritePath}.jpg") ||
                assetPath.Contains($"{nullSpritePath}.jpeg") ||
                assetPath.Contains($"{nullSpritePath}.psd")
            );
        }

        #endregion
    }

    // ============================================
    // UnitDataEditorWindow - UI Toolkit 版编辑窗口（左右分栏 + 技能子列表）
    // ============================================

    public class UnitDataEditorWindow : EditorWindow
    {
        private static readonly Color SplitterBase = new Color(0.45f, 0.45f, 0.45f, 0.5f);
        private static readonly Color SplitterHot = new Color(0.25f, 0.5f, 0.85f, 0.9f);

        private UnitConfig targetConfig;
        private int elementIndex = -1;
        private SerializedObject serializedObj;
        private string unitDisplayName = "";

        private ListView skillsList;
        private ScrollView skillEditorScroll;

        private VisualElement mainRow;
        private VisualElement leftPane;

        private float splitRatio = 0.45f;
        private bool isDraggingSplit = false;

        private string SkillsPath => $"unitDataList.Array.data[{elementIndex}].skills";

        public static void OpenWindow(UnitConfig config, int index)
        {
            var window = GetWindow<UnitDataEditorWindow>("编辑单位数据");
            window.targetConfig = config;
            window.elementIndex = index;
            window.serializedObj = new SerializedObject(config);

            var listProp = window.serializedObj.FindProperty("unitDataList");
            if (listProp != null && index < listProp.arraySize)
            {
                var element = listProp.GetArrayElementAtIndex(index);
                window.unitDisplayName = ((UnitName)element.FindPropertyRelative("unitName").intValue).GetInspectorName();
            }

            window.minSize = new Vector2(800, 600);
            var main = EditorGUIUtility.GetMainWindowPosition();
            window.position = new Rect(
                main.x + (main.width - 1200) / 2,
                main.y + (main.height - 900) / 2,
                1200, 900);

            // GetWindow 复用已打开的窗口时，CreateGUI 不会再触发，需手动重建
            if (window.rootVisualElement.childCount > 0)
            {
                window.rootVisualElement.Clear();
                window.BuildUI();
            }
        }

        // CreateGUI 为按名调用的魔法方法（Tuanjie 中非虚方法），不加 override
        protected void CreateGUI() => BuildUI();

        private void BuildUI()
        {
            var root = rootVisualElement;
            root.style.paddingLeft = 10;
            root.style.paddingRight = 10;
            root.style.paddingTop = 8;

            ConfigEditorUITK.ApplyGameFont(root);

            if (targetConfig == null || serializedObj == null)
            {
                root.Add(new Label("无数据可编辑"));
                return;
            }

            var listProp = serializedObj.FindProperty("unitDataList");
            if (elementIndex < 0 || elementIndex >= listProp.arraySize)
            {
                root.Add(new Label("单位数据不存在，可能已被删除"));
                return;
            }

            var element = listProp.GetArrayElementAtIndex(elementIndex);
            int starLevel = element.FindPropertyRelative("starLevel").intValue;
            root.Add(ConfigEditorUITK.CreateTitleRow($"编辑: {unitDisplayName}", starLevel));

            // ===== 主行：左=单位属性 / 分栏条 / 右=技能配置 =====
            mainRow = new VisualElement();
            mainRow.style.flexDirection = FlexDirection.Row;
            mainRow.style.flexGrow = 1f;
            root.Add(mainRow);

            BuildLeftPane();
            var divider = BuildSplitDivider();
            mainRow.Add(divider);
            BuildRightPane();

            root.Bind(serializedObj);

            root.Add(ConfigEditorUITK.CreateFooterBar(
                "修改即时生效（可 Ctrl+Z 撤销），保存到磁盘后写入文件", SaveToDisk));

            ApplySplit();
        }

        private void BuildLeftPane()
        {
            leftPane = new VisualElement();
            leftPane.style.minWidth = 280;
            mainRow.Add(leftPane);

            leftPane.Add(ConfigEditorUITK.CreateSectionHeader("单位属性"));

            var scroll = new ScrollView();
            var element = serializedObj.FindProperty("unitDataList").GetArrayElementAtIndex(elementIndex);

            // 绘制所有属性，排除 skills 和 displayName（Sprite 走预览控件）
            var it = element.Copy();
            var end = element.GetEndProperty();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren) && !SerializedProperty.EqualContents(it, end))
            {
                enterChildren = false;
                if (it.name == "skills") continue;
                if (it.name == "displayName") continue;
                scroll.Add(ConfigEditorUITK.CreateField(serializedObj, it.Copy()));
            }
            leftPane.Add(scroll);
        }

        private void BuildRightPane()
        {
            var rightPane = new VisualElement();
            rightPane.style.flexGrow = 1f;
            rightPane.style.minWidth = 350;
            mainRow.Add(rightPane);

            rightPane.Add(ConfigEditorUITK.CreateSectionHeader("技能配置"));

            var rightRow = new VisualElement();
            rightRow.style.flexDirection = FlexDirection.Row;
            rightRow.style.flexGrow = 1f;
            rightPane.Add(rightRow);

            // 技能列表（点击行选中；类型徽标 + 技能名）
            var skillsPane = new VisualElement();
            skillsPane.style.width = Length.Percent(45f);
            rightRow.Add(skillsPane);

            skillsList = ConfigEditorUITK.CreateList(serializedObj, SkillsPath, new ConfigEditorUITK.ListConfig
            {
                HeaderTitle = "技能列表（SkillConfig 资产引用；顺序=skillIndex 勿重排）",
                NameProvider = skillElement => (skillElement.objectReferenceValue as SkillConfig)?.data.skillID.GetInspectorName() ?? "（空引用）",
                BadgeProvider = skillElement => (skillElement.objectReferenceValue as SkillConfig)?.data.skillType.GetInspectorName(),
                OnSelectionChanged = SelectSkill,
            });
            skillsPane.Add(skillsList);

            // 选中技能编辑区
            var editorPane = new VisualElement();
            editorPane.style.flexGrow = 1f;
            editorPane.style.paddingLeft = 8;
            rightRow.Add(editorPane);

            skillEditorScroll = new ScrollView();
            editorPane.Add(skillEditorScroll);
            ShowSkillHint("请选择左侧技能进行编辑");
        }

        private VisualElement BuildSplitDivider()
        {
            var divider = new VisualElement();
            divider.style.width = 5;
            ConfigEditorUITK.SetBorderRadius(divider, 2);
            divider.style.backgroundColor = SplitterBase;

            divider.RegisterCallback<PointerEnterEvent>(_ => divider.style.backgroundColor = SplitterHot);
            divider.RegisterCallback<PointerLeaveEvent>(_ =>
            {
                if (!isDraggingSplit) divider.style.backgroundColor = SplitterBase;
            });
            divider.RegisterCallback<PointerDownEvent>(e =>
            {
                isDraggingSplit = true;
                divider.style.backgroundColor = SplitterHot;
                divider.CapturePointer(e.pointerId);
                e.StopPropagation();
            });
            divider.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (!isDraggingSplit) return;
                UpdateSplit(e.position);
            });
            divider.RegisterCallback<PointerUpEvent>(e =>
            {
                isDraggingSplit = false;
                divider.ReleasePointer(e.pointerId);
                divider.style.backgroundColor = SplitterHot; // 指针仍在其上
            });
            return divider;
        }

        private void UpdateSplit(Vector3 panelPosition)
        {
            if (mainRow == null) return;
            var local = mainRow.WorldToLocal(panelPosition);
            float width = mainRow.resolvedStyle.width;
            if (width > 1f)
                splitRatio = Mathf.Clamp(local.x / width, 0.3f, 0.7f);
            ApplySplit();
        }

        private void ApplySplit()
        {
            leftPane.style.width = Length.Percent(splitRatio * 100f);
        }

        #region skillSelectEditArea

        private void ShowSkillHint(string message)
        {
            skillEditorScroll.Clear();
            skillEditorScroll.Add(new HelpBox(message, HelpBoxMessageType.Info));
        }

        private void SelectSkill(int index)
        {
            if (skillEditorScroll == null) return;

            var skillsProp = serializedObj.FindProperty(SkillsPath);
            if (index < 0 || skillsProp == null || index >= skillsProp.arraySize)
            {
                ShowSkillHint("请选择左侧技能进行编辑");
                return;
            }

            skillEditorScroll.Clear();
            var skillProp = skillsProp.GetArrayElementAtIndex(index);
            var sc = skillProp.objectReferenceValue as SkillConfig;
            if (sc == null)
            {
                ShowSkillHint("空引用槽——请绑定 SkillConfig 资产（Resources/Configs/Skills/）");
                return;
            }

            // 技能独立化（2026-09-23）：编辑对象=SkillConfig 资产本体（独立 SerializedObject，
            // 修改直写资产；通用技能共享资产——改一处全角色生效）
            var scSo = new SerializedObject(sc);
            var dataProp = scSo.FindProperty("data");
            var it = dataProp.Copy();
            var end = dataProp.GetEndProperty();
            bool enterChildren = true;
            while (it.NextVisible(enterChildren) && !SerializedProperty.EqualContents(it, end))
            {
                enterChildren = false;
                if (it.name == "effects") continue; // 效果原子走专用按 kind 显字段编辑（B-2）
                skillEditorScroll.Add(ConfigEditorUITK.CreateField(scSo, it.Copy()));
            }

            BuildEffectsEditor(scSo, sc);
            skillEditorScroll.Bind(scSo);

            var pingBtn = new Button(() =>
            {
                EditorGUIUtility.PingObject(sc);
                Selection.activeObject = sc;
            }) { text = "在 Project 中定位资产" };
            pingBtn.style.marginTop = 8;
            skillEditorScroll.Add(pingBtn);
        }

        // ==================== 效果原子编辑（B-2，docs/29 §5） ====================

        private ListView effectsList;
        private VisualElement effectAtomCard;
        private SerializedObject effectsSo;
        private int selectedEffectIndex = -1;

        /// <summary>效果原子列表 + 选中编辑卡 + 校验行（union 按行展示，选中后按 kind 显字段）</summary>
        private void BuildEffectsEditor(SerializedObject scSo, SkillConfig sc)
        {
            effectsSo = scSo;
            selectedEffectIndex = -1;

            skillEditorScroll.Add(ConfigEditorUITK.CreateSectionHeader(
                "效果原子（B-1 数据驱动——加/改效果零代码；底部 +/右键 增删）"));

            effectsList = ConfigEditorUITK.CreateList(scSo, "data.effects", new ConfigEditorUITK.ListConfig
            {
                HeaderTitle = "效果原子列表",
                NameProvider = DescribeEffectAtom,
                BadgeProvider = el =>
                {
                    var trigger = (SkillEffectTrigger)el.FindPropertyRelative("trigger").intValue;
                    return trigger switch
                    {
                        SkillEffectTrigger.OnCast => "施放",
                        SkillEffectTrigger.OnHit => "每目标命中",
                        SkillEffectTrigger.OnContact => "单次接触",
                        SkillEffectTrigger.OnDeploy => "登场/升命",
                        _ => "消散", // OnVanish（B-3 预留）
                    };
                },
                OnSelectionChanged = idx =>
                {
                    selectedEffectIndex = idx;
                    RebuildEffectAtomCard();
                },
            });
            effectsList.style.maxHeight = 170;
            skillEditorScroll.Add(effectsList);

            effectAtomCard = new VisualElement();
            effectAtomCard.style.marginTop = 6;
            skillEditorScroll.Add(effectAtomCard);

            skillEditorScroll.Add(BuildEffectsValidation(sc));
        }

        /// <summary>列表行文本：kind 中文名 + 关键载荷摘要（Damage→参数键 / ApplyBuff→Buff 名 / EnergyGain→值…）</summary>
        private static string DescribeEffectAtom(SerializedProperty el)
        {
            var kind = (SkillEffectKind)el.FindPropertyRelative("kind").intValue;
            string summary = kind switch
            {
                SkillEffectKind.Damage or SkillEffectKind.Heal or SkillEffectKind.EnergyGain =>
                    $"参数: {((SkillParamKey)el.FindPropertyRelative("paramKey").intValue)}" +
                    (kind == SkillEffectKind.EnergyGain || kind == SkillEffectKind.Heal
                        ? $"（缺省值 {el.FindPropertyRelative("value").intValue}）" : ""),
                SkillEffectKind.ApplyBuff =>
                    $"Buff: {((BuffType)el.FindPropertyRelative("buffType").intValue)}",
                SkillEffectKind.TriggerSkill =>
                    $"触发: {((SkillType)el.FindPropertyRelative("targetSkillType").intValue)}",
                SkillEffectKind.MoraPlunder =>
                    $"参数: {((SkillParamKey)el.FindPropertyRelative("paramKey").intValue)}",
                SkillEffectKind.Revive =>
                    $"参数: {((SkillParamKey)el.FindPropertyRelative("paramKey").intValue)}",
                SkillEffectKind.StatBoost =>
                    $"属性: {((StatType)el.FindPropertyRelative("statType").intValue)} 参数: {((SkillParamKey)el.FindPropertyRelative("paramKey").intValue)}",
                SkillEffectKind.EnergyOverflowTransfer => "",
                _ => "",
            };
            // 条件后缀（B-3 ② 存活态分叉——复苏/增益分支可视性）
            var condition = (SkillEffectCondition)el.FindPropertyRelative("condition").intValue;
            string conditionText = condition != SkillEffectCondition.None ? $" · 条件: {condition.GetInspectorName()}" : "";
            // 命座层后缀（B8 批：minConstellation>0 显示生效层）
            int minC = el.FindPropertyRelative("minConstellation").intValue;
            string minCText = minC > 0 ? $" · C{minC}起" : "";
            return $"{kind.GetInspectorName()}{(summary.Length > 0 ? " · " + summary : "")}{minCText}{conditionText}";
        }

        /// <summary>选中效果的按 kind 显字段编辑卡（字段全建+显隐切换——kind 变化不丢绑定）</summary>
        private void RebuildEffectAtomCard()
        {
            if (effectAtomCard == null || effectsSo == null) return;
            effectAtomCard.Clear();

            var effectsProp = effectsSo.FindProperty("data.effects");
            if (effectsProp == null || selectedEffectIndex < 0 || selectedEffectIndex >= effectsProp.arraySize)
            {
                effectAtomCard.Add(new HelpBox("选中上方列表行编辑效果（右键/底部 + 新增）", HelpBoxMessageType.Info));
                return;
            }

            var el = effectsProp.GetArrayElementAtIndex(selectedEffectIndex);

            // 公共字段：触发时机 / 类型 / 目标筛选（OnCast 语义）/ 作用条件（B-3 ② 存活态分叉）
            var triggerField = new PropertyField(el.FindPropertyRelative("trigger"), "触发时机");
            var kindField = new PropertyField(el.FindPropertyRelative("kind"), "效果类型");
            var filterField = new PropertyField(el.FindPropertyRelative("targetFilter"), "目标筛选(施放时)");
            var conditionField = new PropertyField(el.FindPropertyRelative("condition"), "作用条件(存活态)");
            var statTypeField = new PropertyField(el.FindPropertyRelative("statType"), "属性类型(StatBoost)");
            var minConstellationField = new PropertyField(el.FindPropertyRelative("minConstellation"), "生效命座层(0=固有)");
            effectAtomCard.Add(triggerField);
            effectAtomCard.Add(kindField);
            effectAtomCard.Add(filterField);
            effectAtomCard.Add(conditionField);
            effectAtomCard.Add(statTypeField);
            effectAtomCard.Add(minConstellationField);

            // 载荷字段（按 kind 部分有效——全建后显隐切换，kind 值变化时同步）
            var paramKeyField = new PropertyField(el.FindPropertyRelative("paramKey"), "主参数键");
            var paramKey2Field = new PropertyField(el.FindPropertyRelative("paramKey2"), "第二参数键(叠层上限)");
            var paramKey3Field = new PropertyField(el.FindPropertyRelative("paramKey3"), "第三参数键(持续秒数)");
            var valueField = new PropertyField(el.FindPropertyRelative("value"), "直读值(机制常量)");
            var elementField = new PropertyField(el.FindPropertyRelative("element"), "元素(物理=施法者元素)");
            var elementLayersField = new PropertyField(el.FindPropertyRelative("elementLayers"), "元素层数(0=纯伤害不反应不附着)");
            var buffTypeField = new PropertyField(el.FindPropertyRelative("buffType"), "Buff 类型");
            var targetSkillTypeField = new PropertyField(el.FindPropertyRelative("targetSkillType"), "触发技能类型");
            foreach (var f in new[] { paramKeyField, paramKey2Field, paramKey3Field, valueField, elementField, elementLayersField, buffTypeField, targetSkillTypeField })
                effectAtomCard.Add(f);

            void ApplyVisibility()
            {
                var kind = (SkillEffectKind)el.FindPropertyRelative("kind").intValue;
                bool isDeploy = (SkillEffectTrigger)el.FindPropertyRelative("trigger").intValue == SkillEffectTrigger.OnDeploy;
                bool isCast = (SkillEffectTrigger)el.FindPropertyRelative("trigger").intValue == SkillEffectTrigger.OnCast;
                filterField.style.display = isCast ? DisplayStyle.Flex : DisplayStyle.None;
                // 命座被动载荷：OnDeploy 触发时显示（B8 批）
                statTypeField.style.display = isDeploy && kind == SkillEffectKind.StatBoost
                    ? DisplayStyle.Flex : DisplayStyle.None;
                minConstellationField.style.display = isDeploy ? DisplayStyle.Flex : DisplayStyle.None;

                paramKeyField.style.display = kind switch
                {
                    SkillEffectKind.Damage or SkillEffectKind.Heal or SkillEffectKind.ApplyBuff
                        or SkillEffectKind.EnergyGain or SkillEffectKind.MoraPlunder or SkillEffectKind.Revive
                        or SkillEffectKind.StatBoost
                        => DisplayStyle.Flex, _ => DisplayStyle.None };
                paramKey2Field.style.display = kind == SkillEffectKind.ApplyBuff ? DisplayStyle.Flex : DisplayStyle.None;
                paramKey3Field.style.display = kind == SkillEffectKind.ApplyBuff ? DisplayStyle.Flex : DisplayStyle.None;
                valueField.style.display = kind switch
                {
                    SkillEffectKind.Heal or SkillEffectKind.EnergyGain or SkillEffectKind.ApplyBuff
                        => DisplayStyle.Flex, _ => DisplayStyle.None };
                elementField.style.display = kind is SkillEffectKind.Damage or SkillEffectKind.AttachElement
                    ? DisplayStyle.Flex : DisplayStyle.None;
                // 层数（决策七十四铺路）：Damage=来袭层数 / AttachElement=附着层数——同 element 两 kind 显示
                elementLayersField.style.display = kind is SkillEffectKind.Damage or SkillEffectKind.AttachElement
                    ? DisplayStyle.Flex : DisplayStyle.None;
                buffTypeField.style.display = kind == SkillEffectKind.ApplyBuff ? DisplayStyle.Flex : DisplayStyle.None;
                targetSkillTypeField.style.display = kind == SkillEffectKind.TriggerSkill ? DisplayStyle.Flex : DisplayStyle.None;
            }

            ApplyVisibility();
            // kind/trigger 值变化 → 显隐即时同步（绑定写回后回调）
            kindField.RegisterValueChangeCallback(_ => ApplyVisibility());
            triggerField.RegisterValueChangeCallback(_ => ApplyVisibility());
        }

        /// <summary>技能级效果校验行：effects 空=占位提示；判定轨有产出但无 OnHit 效果=空打警告</summary>
        private static VisualElement BuildEffectsValidation(SkillConfig sc)
        {
            var data = sc.data;
            var issues = new List<string>();

            // Talent 空效果=参数载体型命座被动（B8 批：芭芭拉命座——参数由歌声之环 Buff 消费），
            // 合法形态不算占位问题；其余空效果=占位不可施放照旧提示
            if (data != null && !data.HasEffects && data.skillType != SkillType.Talent)
                issues.Add("无效果原子——未注册专属类时运行时=UnimplementedSkill 占位（不可施放）");

            // 命座被动校验（B8 批）：OnDeploy 只被 Talent 命座技能消费；minConstellation 超上限永不生效
            if (data != null && data.effects != null)
            {
                for (int i = 0; i < data.effects.Count; i++)
                {
                    var atom = data.effects[i];
                    if (atom.trigger == SkillEffectTrigger.OnDeploy && data.skillType != SkillType.Talent)
                        issues.Add($"第 {i + 1} 原子 OnDeploy：仅 Talent 命座技能消费（ConstellationApplier），其它类型无人消费");
                    if (atom.trigger == SkillEffectTrigger.OnDeploy
                        && (atom.minConstellation < 0 || atom.minConstellation > ConstellationApplier.MaxConstellation))
                        issues.Add($"第 {i + 1} 原子 生效命座层 {atom.minConstellation} 越界（0~{ConstellationApplier.MaxConstellation}）——永不生效");
                }
            }

            if (data != null && (data.skillType == SkillType.Normal || data.skillType == SkillType.Burst))
            {
                var timeline = data.timeline;
                var judgmentClips = timeline != null
                    ? SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineProjectile)
                        .Count + SkillTimelineQuery.JudgmentClips(timeline, SkillJudgmentKind.LineBurst).Count
                    : 0;
                bool hasHitEffect = data.effects != null && data.effects.Exists(e => e != null
                    && (e.trigger is SkillEffectTrigger.OnHit or SkillEffectTrigger.OnContact));

                if (judgmentClips > 0 && !hasHitEffect)
                    issues.Add("判定轨有 clip 但无命中或接触效果——命中将无任何产出（空打）");
                if (judgmentClips == 0 && hasHitEffect)
                    issues.Add("声明了命中或接触效果，但判定轨无 clip——走无时轮合并兜底（单发/单段）");
            }

            // 参数引用完整性（2026-09-27 复审批2 修复）：原子引用的参数键不在参数表=运行时静默按
            // 缺省值 0 处理（治疗/获能变 0、群体半径 0 跳过）——编辑期暴露（每原子报首缺）
            if (data != null && data.effects != null)
            {
                for (int i = 0; i < data.effects.Count; i++)
                {
                    var atom = data.effects[i];
                    string label = $"第 {i + 1} 原子（{atom.kind}）";
                    var miss = MissingParamRefIssue(data, atom.paramKey, label + " 主参数键")
                        ?? MissingParamRefIssue(data, atom.paramKey2, label + " 第二参数键")
                        ?? MissingParamRefIssue(data, atom.paramKey3, label + " 第三参数键")
                        ?? MissingParamRefIssue(data, atom.radiusKey, label + " 范围半径键");
                    if (miss != null) issues.Add(miss);
                }
            }

            // 消耗声明校验（统一消耗模型 C-2）：costs=运行时消耗唯一真源（EnergyCost 参数仅描述渲染）
            if (data != null && (data.HasEffects || data.HasCosts)) // 占位技能（无效果无消耗）不查
            {
                bool quota = data.skillType == SkillType.Normal || data.skillType == SkillType.Burst
                    || data.skillType == SkillType.Move;
                bool hasStaminaCost = data.costs != null && data.costs.Exists(c => c != null && c.kind == CostKind.Stamina);
                if (quota && !hasStaminaCost)
                    issues.Add($"{data.skillType} 技能缺 Stamina 消耗条目——C-2 起消耗全走 costs（配额行动 10 体力）");
                if (data.GetInt(SkillParamKey.EnergyCost, 0) > 0
                    && (data.costs == null || !data.costs.Exists(c => c != null && c.kind == CostKind.Energy)))
                    issues.Add("EnergyCost 参数已声明但 costs 无元能条目——运行时以 costs 为准（参数仅描述渲染），请补元能条目防漂移");
                if (data.costs != null)
                {
                    foreach (var cost in data.costs)
                    {
                        if (cost == null) { issues.Add("消耗声明含空条目"); continue; }
                        if (cost.amount <= 0) issues.Add($"消耗条目 {cost.kind} 数量≤0");
                        if (cost.kind == CostKind.AnyItem && cost.subType == ItemSubType.Currency)
                            issues.Add("AnyItem 配了 Currency 子类型——货币不经物品消耗链（恒不可匹配）");
                        if (cost.kind == CostKind.Item && cost.item == ItemName.None)
                            issues.Add("Item 消耗未指定物品");
                        // 体力声明=基准值校验（D 批次操控分层，docs/32 §5.2）：Stamina 实际扣值按施法者
                        // 层级强制换算（眷属0/伙伴10/魔神10，AI与手操同价），声明值仅作基准/校验。
                        int staminaBaseline = UnitTierHelper.StaminaCostOf(UnitTier.Companion);
                        if (cost.kind == CostKind.Stamina && cost.amount != staminaBaseline)
                            issues.Add($"Stamina 条目数量 {cost.amount}≠基准 {staminaBaseline}——" +
                                       "体力按施法者层级换算（眷属0/伙伴10/魔神10），声明值=基准值，请改回基准防口径漂移");
                    }
                }
            }

            if (issues.Count == 0)
                return new HelpBox("✓ 效果配置校验通过", HelpBoxMessageType.None);

            var box = new HelpBox("⚠ " + string.Join("；", issues), HelpBoxMessageType.Warning);
            box.style.whiteSpace = WhiteSpace.Normal;
            box.style.marginTop = 6;
            return box;
        }

        /// <summary>参数键引用完整性（2026-09-27 复审批2）：键非 None 且参数表缺该键 → 返回 issue 文案
        /// （null=通过）——运行时 GetInt 缺键按缺省 0 静默处理的配置错误源头，编辑期拦截</summary>
        private static string MissingParamRefIssue(SkillConfig.SkillData data, SkillParamKey key, string label)
        {
            if (key == SkillParamKey.None) return null;
            if (data.customParams != null && System.Array.Exists(data.customParams, p => p.key == key)) return null;
            return $"{label} {key} 不在参数表——运行时按缺省值 0 处理（效果静默变空）";
        }

        #endregion

        private void SaveToDisk()
        {
            if (serializedObj == null || targetConfig == null) return;
            serializedObj.ApplyModifiedProperties();
            EditorUtility.SetDirty(targetConfig);
            AssetDatabase.SaveAssets();
            GICLog.Info($"单位数据 '{unitDisplayName}' 已保存到磁盘");
        }

        private void OnDestroy()
        {
            serializedObj?.Dispose();
        }
    }
}
