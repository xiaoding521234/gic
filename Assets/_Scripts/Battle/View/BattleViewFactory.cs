using UnityEngine;
using TMPro;
using GIC.Data;

namespace GIC.Battle
{
    /// <summary>
    /// 战斗世界层程序化视觉工厂（2026-09-18 统一化批次：世界 Quad 基元 + Unlit 材质 + 世界 TMP 字体的唯一出口，
    /// 收口 UnitView×3 + BattleHud×2 的手搓样板与 4 处 Shader.Find 重复，docs/14 §63）。
    /// 材质生命周期归调用方：独立材质须持有引用并在 OnDestroy Destroy（Destroy 物体不销材质，§63①）。
    /// </summary>
    public static class BattleViewFactory
    {
        internal const float StandeeTiltDegrees = 55f;

        internal static Quaternion StandeeFacing(Camera camera)
        {
            if (camera == null) return Quaternion.identity;
            var forward = camera.transform.forward;
            forward.y = 0f;
            return forward.sqrMagnitude > 0.001f ? Quaternion.LookRotation(forward, Vector3.up) : Quaternion.identity;
        }

        private static Shader _unlitShader;

        /// <summary>URP Unlit（已核验在 GraphicsSettings→Always Included Shaders 清单内，构建不被剥离，docs/14 §63③）</summary>
        public static Shader UnlitShader
        {
            get
            {
                if (_unlitShader == null)
                {
                    _unlitShader = Shader.Find("Universal Render Pipeline/Unlit");
                    if (_unlitShader == null) _unlitShader = Shader.Find("Unlit/Color");
                }
                return _unlitShader;
            }
        }

        private static TMP_FontAsset _worldTextFont;

        /// <summary>世界空间 TMP 字体（zh-cn SDF——世界 TMP 无 UGUI 默认字体链，须显式指定防 tofu，docs/14 §62①③）</summary>
        public static TMP_FontAsset WorldTextFont =>
            _worldTextFont != null ? _worldTextFont
            : (_worldTextFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/zh-cn SDF"));

        /// <summary>新建 Unlit 纯色材质（调用方负责持有与 OnDestroy 释放）</summary>
        public static Material CreateUnlitMaterial(Color color)
        {
            var material = new Material(UnlitShader);
            material.color = color;
            return material;
        }

        /// <summary>新建 Unlit 贴图材质（不透明——迷雾批任务迷雾混沌盖消费：贴图可空=纯色兜底；
        /// 调用方负责持有与 OnDestroy 释放）</summary>
        public static Material CreateUnlitTexturedMaterial(Texture2D texture, Color tint)
        {
            var material = new Material(UnlitShader);
            if (texture != null) material.mainTexture = texture;
            material.color = tint;
            return material;
        }

        /// <summary>新建 Unlit 半透明材质（URP Unlit 透明态全套写入——等价编辑器 Surface=Transparent 的
        /// ShaderGUI 落值；不设 _Surface 时 OutputAlpha 把 alpha 强制成 1，半透明失效。
        /// 首个消费者=瞄准高亮推荐/不推荐分色，2026-09-23。调用方负责持有与 OnDestroy 释放）</summary>
        public static Material CreateTransparentUnlitMaterial(Color color)
        {
            var material = new Material(UnlitShader);
            material.color = color;
            material.SetFloat("_Surface", 1f);     // 透明面（IsSurfaceTypeTransparent→alpha 输出有效）
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); // 透明面跳过 SSAO 洗色（UnlitForwardPass 同名分支）
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return material;
        }

        /// <summary>新建 Unlit 半透明贴图材质（docs/47 追拍「摩拉堆直接用摩拉素材」：带 alpha 贴图的
        /// 立式小件——透明面参数与 CreateTransparentUnlitMaterial 同款+mainTexture；调用方负责持有与
        /// OnDestroy 释放）</summary>
        public static Material CreateTransparentUnlitTexturedMaterial(Texture2D texture, Color tint)
        {
            var material = CreateTransparentUnlitMaterial(tint);
            if (texture != null) material.mainTexture = texture;
            return material;
        }

        /// <summary>新建 Unlit 贴图 cutout（alpha clip）材质（2026-10-28 摩拉堆返修二「顶件像在水下」）：
        /// **硬边贴图件与透明水面/雾面/立牌混排的业界正解（HD-2D 路线）**——不透明面+_ALPHATEST_ON+
        /// ZWrite=On 进 AlphaTest 队列（2450）：件先画并写深度，后画的透明面（水面 3000）depth test
        /// 自动剔除件身后的像素=「世界坐标高于水面就正确盖住水面」由 Z-buffer 机制保证（透明材质
        /// 不写深度、透明件之间只按 sortingOrder 排与高度无关=本返修病灶根因；调研=Unity 官方
        /// Renderer.sortingOrder/Camera.transparencySortMode 文档+Octopath HD-2D billboard 深度管线）。
        /// 边缘半透明像素按 _Cutoff 硬切（硬边图标小件可接受；锯齿明显时调低 cutoff）。
        /// 调用方负责持有与 OnDestroy 释放</summary>
        public static Material CreateCutoutUnlitTexturedMaterial(Texture2D texture, Color tint, float cutoff = 0.5f)
        {
            var material = new Material(UnlitShader);
            material.color = tint;
            if (texture != null) material.mainTexture = texture;
            material.SetFloat("_Surface", 0f);      // 不透明面（AlphaTest 属 opaque 族）
            material.SetFloat("_AlphaClip", 1f);    // SurfaceOptions→Alpha Clipping
            material.EnableKeyword("_ALPHATEST_ON"); // URP 14 Unlit 片元 clip 分支
            material.SetFloat("_Cutoff", cutoff);
            material.SetFloat("_ZWrite", 1f);       // 写深度=与透明面正确遮挡的机制载体
            material.SetOverrideTag("RenderType", "TransparentCutout");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.AlphaTest;
            return material;
        }

        private static Shader _chromaKeyShader;

        /// <summary>立牌动画视频 ChromaKey shader（GIC/Battle/ChromaKeyVideo，B-S3 视频路线）——
        /// 已登记 GraphicsSettings Always Included Shaders 防构建剥离（同 URP Unlit 清单纪律，docs/14 §63③）；
        /// 找不到返回 null（调用方自然回落静态立牌）</summary>
        public static Shader ChromaKeyShader
        {
            get
            {
                if (_chromaKeyShader == null)
                {
                    _chromaKeyShader = Shader.Find("GIC/Battle/ChromaKeyVideo");
                    if (_chromaKeyShader == null)
                        Debug.LogWarning("[BattleViewFactory] ChromaKeyVideo shader 未找到（未导入/被剥离），立牌动画视频将回落静态立牌");
                }
                return _chromaKeyShader;
            }
        }

        /// <summary>新建立牌动画视频 ChromaKey 材质（消费 VideoPlayer→RT 的绿幕画面运行时抠色；
        /// _Color 承载尸体灰/受击闪红 tint（UnitView.RefreshTint 写入，同 SpriteRenderer.color 语义；
        /// 冻结配色 2026-10-02 起由 _FrozenAmount 霜化接管——tint 置白）。
        /// 调用方负责持有与 OnDestroy 释放）</summary>
        public static Material CreateChromaKeyMaterial()
        {
            return new Material(ChromaKeyShader);
        }

        // 瞄准格底图（白芯+内嵌黑边环；运行时生成免资产文件）
        private static Texture2D _aimCellTexture;

        /// <summary>瞄准格底图（128×128，白芯+向内黑边环 12px，Clamp+Bilinear）：黑边 rgb=0 乘任意
        /// tint 恒黑——推荐/不推荐两色共享同一张；填充区 rgb=1×tint=色块本色；全图 alpha=1
        /// （透明度由材质 _BaseColor.a 承载）。2026-09-24 拍板：色块带内嵌黑边更明显。</summary>
        public static Texture2D AimCellTexture
        {
            get
            {
                if (_aimCellTexture != null) return _aimCellTexture;
                const int size = 128, border = 12;
                var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BattleAimCellTexture",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                var pixels = new Color32[size * size];
                for (int y = 0; y < size; y++)
                {
                    for (int x = 0; x < size; x++)
                    {
                        bool rim = x < border || y < border || x >= size - border || y >= size - border;
                        byte v = rim ? (byte)0 : (byte)255;
                        pixels[y * size + x] = new Color32(v, v, v, 255);
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                _aimCellTexture = tex;
                return tex;
            }
        }

        private static Texture2D _skillAimCellTexture;

        /// <summary>技能可选格的淡底与四角刻线；物品、装备保持原贴片。</summary>
        internal static Texture2D SkillAimCellTexture
        {
            get
            {
                if (_skillAimCellTexture != null) return _skillAimCellTexture;
                const int size = 96;
                var pixels = new Color32[size * size];
                for (int z = 0; z < size; z++)
                    for (int x = 0; x < size; x++)
                    {
                        float a = Mathf.Abs((x + 0.5f) * (2f / size) - 1f);
                        float b = Mathf.Abs((z + 0.5f) * (2f / size) - 1f);
                        float edge = Mathf.Max(Mathf.Max(a, b) - 0.94f, (a + b - 1.65f) * 0.7071f);
                        float fill = 1f - Mathf.SmoothStep(0f, 1f, (edge + 0.04f) / 0.05f);
                        float corner = Mathf.SmoothStep(0f, 1f, (Mathf.Min(a, b) - 0.53f) / 0.06f);
                        float rim = (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(edge + 0.052f) / 0.048f)) * corner;
                        float cut = (1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(edge + 0.052f) / 0.095f)) * corner;
                        byte v = (byte)Mathf.RoundToInt(Mathf.Lerp(255f - 236f * cut, 255f, rim));
                        byte alpha = (byte)Mathf.RoundToInt(Mathf.Max(fill * 39f, cut * 197f + rim * 58f));
                        pixels[z * size + x] = new Color32(v, v, v, alpha);
                    }
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BattleSkillAimCell",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                return _skillAimCellTexture = texture;
            }
        }

        private static Texture2D _aimMarkerTexture;

        /// <summary>预计命中竖线纹理（96×256 竖向，Clamp+Bilinear）：横向=实心亮芯（|dx|≤18px 全亮
        /// 平台）+ 光肩平滑淡出（18→46px）——2026-10-15 二轮拍板「只看见描边未看见光柱」加亮加宽
        /// （首版 64px 细高斯淡到看不见）；纵向=底亮顶淡幂次渐变（pow 1.2），软边非生硬直线。
        /// v=0=柱底（全亮）→ v=1=柱顶（淡出）</summary>
        public static Texture2D AimMarkerTexture
        {
            get
            {
                if (_aimMarkerTexture != null) return _aimMarkerTexture;
                const int w = 96, h = 256;
                var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
                {
                    name = "BattleAimMarkerTexture",
                    wrapMode = TextureWrapMode.Clamp,
                    filterMode = FilterMode.Bilinear,
                };
                var pixels = new Color32[w * h];
                float center = (w - 1) * 0.5f;
                for (int y = 0; y < h; y++)
                {
                    float v = y / (float)(h - 1);
                    float vertical = Mathf.Pow(1f - v, 1.2f); // 底亮顶淡（缓于首版 1.45）
                    for (int x = 0; x < w; x++)
                    {
                        // 实心亮芯平台 + 光肩（SmoothStep 18→46px）——软边非硬线但芯恒亮
                        float t = Mathf.Clamp01((Mathf.Abs(x - center) - 18f) / 28f);
                        float horizontal = 1f - t * t * (3f - 2f * t);
                        float a = horizontal * vertical;
                        pixels[y * w + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                    }
                }
                tex.SetPixels32(pixels);
                tex.Apply(false, true);
                _aimMarkerTexture = tex;
                return tex;
            }
        }

        private static Sprite _soulGlowSprite;

        /// <summary>灵魂柔光晕 sprite（决策九十一，2026-10-25）：128² 白色软圆（径向 SmoothStep
        /// 0.30→0.85 淡出、30% 亮芯）——tint 承色（灵魂蓝×光晕不透明度，SpriteRenderer.color）。
        /// 静态缓存（域重载随 static 归零自然重建）；消费=UnitView.SetSoulVisual 挂倾斜组子级
        /// （幽灵立牌的柔光底，与立牌同平面随幽浮同漂）</summary>
        public static Sprite SoulGlowSprite()
        {
            if (_soulGlowSprite != null) return _soulGlowSprite;
            const int s = 128;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                name = "BattleSoulGlowTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[s * s];
            float center = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = x - center, dy = y - center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy) / center;
                    float a = 1f - Mathf.SmoothStep(0.30f, 0.85f, d); // 亮芯+柔和淡出
                    pixels[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _soulGlowSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return _soulGlowSprite;
        }

        private static Sprite _leyLineGradientSprite;

        /// <summary>地脉滤镜渐变 sprite（决策九十一）：4×256 白 RGB、alpha 顶 0→底 1（垂直渐变）
        /// ——BattlePlayer 阴间滤镜层消费（顶片 y 翻转承滤镜顶色、底片承滤镜底色=下沉感）。
        /// 静态缓存（域重载归零重建）</summary>
        public static Sprite LeyLineGradientSprite()
        {
            if (_leyLineGradientSprite != null) return _leyLineGradientSprite;
            const int w = 4, h = 256;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "LeyLineGradientTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[w * h];
            for (int y = 0; y < h; y++)
            {
                byte a = (byte)Mathf.RoundToInt(y / (float)(h - 1) * 255f); // v=0 底亮 → v=1 顶淡
                for (int x = 0; x < w; x++)
                    pixels[y * w + x] = new Color32(255, 255, 255, a);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _leyLineGradientSprite = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.5f), 100f);
            return _leyLineGradientSprite;
        }

        private static Sprite _leyLineVignetteSprite;

        /// <summary>地脉滤镜暗角 sprite（决策九十一）：256² 径向（中心透明→0.55 半径起 SmoothStep
        /// 到边缘实心）——四缘压暗的「阴间」包边。静态缓存</summary>
        public static Sprite LeyLineVignetteSprite()
        {
            if (_leyLineVignetteSprite != null) return _leyLineVignetteSprite;
            const int s = 256;
            var tex = new Texture2D(s, s, TextureFormat.RGBA32, false)
            {
                name = "LeyLineVignetteTexture",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[s * s];
            float center = (s - 1) * 0.5f;
            for (int y = 0; y < s; y++)
            {
                for (int x = 0; x < s; x++)
                {
                    float dx = (x - center) / center, dy = (y - center) / center;
                    float d = Mathf.Sqrt(dx * dx + dy * dy); // 0=中心 → ~1.41 角点
                    float a = Mathf.SmoothStep(0.55f, 1.0f, d); // 中心 55% 内透明，四缘实
                    pixels[y * s + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(a * 255f));
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            _leyLineVignetteSprite = Sprite.Create(tex, new Rect(0, 0, s, s), new Vector2(0.5f, 0.5f), s);
            return _leyLineVignetteSprite;
        }

        /// <summary>主世界战斗渲染层名（2026-10-25 维度泄漏修复拍板 A：世界特效 quad/圆盘统一挂
        /// BattleMain 层——相机 cullingMask 切地脉视角时一并隐藏，根治「切地脉见主世界箭矢」；
        /// ProjectSettings/TagManager layer 9；灵魂立牌树=BattleLeyLine〔layer 10，BattlePlayer.CreateView 落层〕）</summary>
        public const string LayerBattleMain = "BattleMain";

        /// <summary>地脉渲染层名（灵魂立牌树整树挂载）</summary>
        public const string LayerBattleLeyLine = "BattleLeyLine";

        /// <summary>维度→渲染层名映射（2026-10-26 fix-batch2 ②b：加新维度=枚举值+此处一行 case；
        /// 层未配置时 NameToLayer&lt;0=调用方静默退回旧行为）</summary>
        public static string DimensionLayerName(BattleDimension dimension)
        {
            switch (dimension)
            {
                case BattleDimension.LeyLine: return LayerBattleLeyLine;
                case BattleDimension.MainWorld:
                default: return LayerBattleMain;
            }
        }

        /// <summary>世界件挂主世界层（TagManager 未配层时静默退回 Default=旧行为）</summary>
        public static void SetMainWorldLayer(GameObject go)
        {
            int layer = LayerMask.NameToLayer(LayerBattleMain);
            if (layer >= 0 && go != null) go.layer = layer;
        }

        /// <summary>世界层纯色 Quad（基元 + 去 Collider + 挂材质；姿态/缩放由调用方补——既有调用点世界系/本地系两种用法）</summary>
        public static GameObject CreateQuad(Transform parent, string name, Material sharedMaterial)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
            quad.transform.SetParent(parent, false);
            quad.GetComponent<MeshRenderer>().sharedMaterial = sharedMaterial;
            SetMainWorldLayer(quad); // 维度渲染层（2026-10-25 泄漏修复：瞄准贴片/范围块/箭雨 cue 等全走本工厂）
            return quad;
        }

        /// <summary>圆盘扇面分段数（中心顶点+24 段圆周）</summary>
        private const int DiscSegments = 24;

        /// <summary>共享圆盘 mesh（工厂持有常驻——Destroy 物体不销 mesh，共享单实例免释放）</summary>
        private static Mesh _discMesh;

        /// <summary>世界层纯色圆面片（程序化扇面 mesh：中心顶点+24 段圆周，直径 1、法线 -Z 与 Quad 同向；
        /// 单位受击圆柱的底座圆盘可视化——视觉即判定，直径=BattleMetrics.UnitCylinderDiameter，docs/18 决策二。
        /// localScale x/y 语义与 Quad 一致（旋转 90° 平铺后=地面直径），支持非均匀缩放出椭圆（尸体压扁）。
        /// mesh=工厂静态共享单实例（全单位同构，2026-09-28 批6 收口：原每调用 new Mesh=同构 mesh ×N 份
        /// 且无持有者释放——共享根治 §63① mesh 条款）</summary>
        public static GameObject CreateDisc(Transform parent, string name, Material sharedMaterial)
        {
            if (_discMesh == null)
            {
                var vertices = new Vector3[DiscSegments + 1];
                var triangles = new int[DiscSegments * 3];
                vertices[0] = Vector3.zero;
                for (int i = 0; i < DiscSegments; i++)
                {
                    float angle = 2f * Mathf.PI * i / DiscSegments;
                    vertices[i + 1] = new Vector3(Mathf.Cos(angle) * 0.5f, Mathf.Sin(angle) * 0.5f, 0f);
                    int next = i + 1 == DiscSegments ? 1 : i + 2;
                    triangles[i * 3] = 0;
                    triangles[i * 3 + 1] = next;
                    triangles[i * 3 + 2] = i + 1;
                }

                _discMesh = new Mesh { name = "BattleDiscMesh" };
                _discMesh.vertices = vertices;
                _discMesh.triangles = triangles;
                _discMesh.RecalculateNormals();
                _discMesh.RecalculateBounds();
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _discMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = sharedMaterial;
            SetMainWorldLayer(go); // 维度渲染层（2026-10-25 泄漏修复）
            return go;
        }

        /// <summary>底座盘描边环 mesh（内径 0.465/外径 0.535 归一化——localScale=盘径即等比带宽：
        /// 盘缘 0.5 平分环带，外露黑边=盘径×3.5%〔首版 7% 用户目检「太粗了，砍一半」2026-10-06〕；
        /// 拍板「底部圆盘加不透明黑色描边」。共享单实例常驻（同 _discMesh；环宽随盘径等比=
        /// 核心 0.8 大盘描边自动加粗，免参数化缓存）</summary>
        private static Mesh _discOutlineMesh;

        /// <summary>描边环共享不透明黑材质（常驻单实例免释放——环靠 opaque 深度天然画于水面之上，
        /// 与透明盘的 sortingOrder 排序体系正交；Cull Off=薄带环绕向免究恒可见）</summary>
        private static Material _discOutlineMaterial;

        /// <summary>底座盘描边环共享黑材质（不透明 Geometry 队列——黑边不透出底下的地形/水面；
        /// 懒建常驻单实例勿 Destroy，同 _discMesh 生命周期口径）</summary>
        public static Material DiscOutlineMaterial
        {
            get
            {
                if (_discOutlineMaterial == null)
                {
                    _discOutlineMaterial = new Material(UnlitShader)
                    {
                        color = Color.black,
                        renderQueue = (int)UnityEngine.Rendering.RenderQueue.Geometry,
                    };
                    _discOutlineMaterial.SetFloat("_Cull", 0f); // Cull Off——双面渲染，环带绕向免究
                }
                return _discOutlineMaterial;
            }
        }

        /// <summary>世界层圆环面片（程序化双圈带状 mesh：内圈 0.465+外圈 0.535 各 DiscSegments 段；
        /// mesh=工厂静态共享单实例〔全单位同构，§63① mesh 条款〕；姿态/缩放由调用方补——
        /// localScale=(盘径,盘径,1) 即盘缘平分环带=外露描边 3.5% 盘径；支持非均匀缩放出椭圆（尸体压扁）。
        /// 消费方=UnitView 底座盘不透明黑描边（2026-10-06 拍板）</summary>
        public static GameObject CreateRing(Transform parent, string name, Material sharedMaterial)
        {
            if (_discOutlineMesh == null)
            {
                int segs = DiscSegments;
                var vertices = new Vector3[segs * 2];
                var triangles = new int[segs * 6];
                for (int i = 0; i < segs; i++)
                {
                    float angle = 2f * Mathf.PI * i / segs;
                    var dir = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                    vertices[i] = dir * 0.465f;         // 内圈
                    vertices[segs + i] = dir * 0.535f;  // 外圈
                    int next = (i + 1) % segs;
                    int inA = i, inB = next, outA = segs + i, outB = segs + next;
                    int t = i * 6; // 段四边形（法线 RecalculateNormals 补；绕向交由材质 Cull Off 免究）
                    triangles[t] = inA; triangles[t + 1] = inB; triangles[t + 2] = outB;
                    triangles[t + 3] = inA; triangles[t + 4] = outB; triangles[t + 5] = outA;
                }
                _discOutlineMesh = new Mesh { name = "BattleDiscOutlineMesh" };
                _discOutlineMesh.vertices = vertices;
                _discOutlineMesh.triangles = triangles;
                _discOutlineMesh.RecalculateNormals();
                _discOutlineMesh.RecalculateBounds();
            }

            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = _discOutlineMesh;
            go.AddComponent<MeshRenderer>().sharedMaterial = sharedMaterial;
            return go;
        }
    }
}
