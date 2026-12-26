---
name: gic-webrefs
description: GIC 网络调研资料库（webrefs）使用规范。触发条件：一切"网络搜索/查资料/找开源方案/下载别人的代码"类需求（去网上查查这个怎么做、参考别家怎么实现、找开源代码、下载这个 GitHub 仓库）；一切"之前下载的资料在哪/网上找的东西放哪了/整理下载的资料"类需求；做任何"业界已有成熟方案"的系统前的网检（先网检拿一手信源再设计）。触发词：webrefs、网络调研、网检、查资料、找开源、开源代码、GitHub 下载、下载仓库、参考源码、资料入库、资料在哪、网上找的。凡话题涉及"从网络获取的参考知识/开源代码/论文/技术文章"即激活，不确定时也激活。
---

# GIC 网络调研资料库使用规范（webrefs）

所有「来源于网络搜索/下载」的第三方资料（源码、论文、文章、API 元数据）的**统一存放地与入库流程**。资料本体在 `.codely-cli/webrefs/`，总索引在 `.codely-cli/webrefs/README.md`。

## 触发条件

- 一切"网络搜索/查资料/找开源方案/下载别人的代码"类需求：如"去网上查查这个怎么做"、"参考别家（VPet/原神/业界）怎么实现"、"找开源代码"、"下载这个 GitHub 仓库"。
- 一切"之前下载的资料在哪/网上找的东西放哪了/整理一下下载的资料"类需求。
- 做任何"业界已有成熟方案"的系统前的网检（gic-pet 铁律 11：先网检拿一手信源再设计）。
- 兜底句：凡话题涉及"从网络获取的参考知识/开源代码/论文/技术文章"即激活，不确定时也激活。

## 核心规则

1. **统一存放地 = `.codely-cli/webrefs/`**（gitignored、本地持久）。网络资料**禁止再散放 `tmp/`**——tmp/ 只放本地产出的工作脚本/中间产物。
2. **按主题建子目录**：现有 `desktop-pet/`（桌宠窗口体制）、`animation-transitions/`（动画过渡/惯性化）、`genshin-unpack/`（原神解包资产归档，大体量）；新调研主题建新子目录，主题内多仓库各占一目录。
3. **入库必登记**：在 `webrefs/README.md` 对应主题表里加一行——来源 URL / license / 获取日期 / **用途结论**（为什么查、当时怎么理解的；结论要写到"未来会话不重读全文也能续上"的程度）。
4. **只作阅读参考**：第三方代码不直接拷进 `Assets/`（license 各异，且本项目实现常已大幅分叉）。
5. **信源分级**：源码 > 失效场景泄漏证据 > GDC/官方演讲 > 社区逆向文章 > 综述帖。
6. **记忆同步**：入库/迁移若使旧记忆的路径引用失效（如原在 tmp/ 的资料），必须 `update_memory` 同步。

## GitHub 开源代码下载流程（2026-08-27 / 09-05 实测）

连通性事实：`api.github.com`、`raw.githubusercontent.com` 直连可用；**archive zip / git clone 直连被重置**——整仓需求走 Clash 代理（`-x http://127.0.0.1:7890`）克隆，或按下面 API 流程（更可控）。

1. 仓库元数据：`curl -s https://api.github.com/repos/{owner}/{repo}` → 存 `{仓库目录}/_github_repo.json`（拿 default_branch / license / stars / 描述）。
2. 文件清单：`curl -s "https://api.github.com/repos/{owner}/{repo}/git/trees/{branch}?recursive=1"` → 存 `_github_tree.json`。
3. 逐文件下载：`curl -s -L https://raw.githubusercontent.com/{owner}/{repo}/{branch}/{path}` 按清单挑选——**源码 + README + LICENSE 必下；跳过演示资产/贴图/模型/数据集/视频**（对照 tree 里的 size 列判断）。
4. **下载清单逐字核对文件树**（2026-09-05 实证：把 `AkBDCollider.cs` 看成不存在的 `AkBoneDynamicsCollider.cs`，下成 404 文本还落了盘）。
5. raw 404 兜底：从 `_github_tree.json` 取该文件 sha，走 `api.github.com/repos/{o}/{r}/git/blobs/{sha}`，`content` 字段 base64 解码落盘。
6. 发现新仓库：`api.github.com/search/repositories?q=关键词`（结果存档进主题目录）。
7. 频率限制：未认证 API 60 次/时，一次调研控制在 ~10 次调用内（raw 直读不占配额）。

## 网页文章/论文下载流程（2026-09-05 实测）

1. 直连 `curl -s -L {url}` 存 `.html` 原样即可（个人站/日本站大多直连可用，如 theorangeduck/hatenablog/hexadrive）。**带浏览器 UA**（`-A "Mozilla/5.0 ..."`）——实测 gameres.com 无 UA 直连 403、带 UA 即成功；旧式 /forum/t/ URL 已失效，找 canonical 文章 URL。
2. 失败再走 Clash 代理 `curl -x http://127.0.0.1:7890`（部分站点如 hogetatu 首篇需代理）。
3. 反爬/动态渲染站点（知乎、微信公众号、B站图文）→ 激活 `web-access` skill 用 CDP 浏览器。
4. **Jina（r.jina.ai）已废**：本网络（AS30058）被 Jina 封匿名访问（401 AuthenticationRequiredError），勿再浪费时间重试。
5. PDF：直链 curl 即可（GoW4 论文 441KB 直连成功）；下载后校验头 4 字节 `%PDF`（0x25 0x50），防把 404/HTML 文本当 PDF 落盘。

## 入库检查清单

- [ ] 资料在 `webrefs/{主题}/` 而不是 tmp/ 或其它散落位置
- [ ] `webrefs/README.md` 索引已登记（URL / license / 日期 / 用途结论）
- [ ] 结论包含"当时怎么理解的"，未来会话可直接续上
- [ ] 旧路径引用（记忆/skill/docs）已同步更新

## 现有主题速查（详情一律以 webrefs/README.md 为准，本节只是指针）

- **animation-transitions/** — 动画过渡/惯性化（2026-09-05，桌宠动作丝滑议题）：GoW4 SIGGRAPH2017 论文 PDF；开源实现×7（portalmk2/InertializationForUnity、Force67/kinema、akasaki1211/MuscleInertialization、grayleafy-Inertialization 弹簧系、Ribosome-rbx/Motion-Matching-for-Human-Skeleton、orangeduck/Motion-Matching 913★、JLPM22/MotionMatching 593★——最后两者为权威运动匹配，JLPM 的 Inertialization.cs+Spring.cs 为 Unity 版可直接对照 PetInertializer）；参考文章 6 篇（Orange Duck 弹簧权威文、日文惯性化实现×3、GameRes 操作手感上下篇）；**notes/genshin-smoothness-research_2026-09-05.md=原神"察觉不到切换"调研笔记（动手前先读它）**；GitHub 搜索元数据×5。
- **desktop-pet/** — 桌宠窗口体制（2026-08-26）：VPet 6 源文件、eSheep 2 源文件、shimeji 搜索元数据。
- **genshin-unpack/** — 原神解包资产归档（2026-09-05 收编）：`gichess/` 77.78 GB（MC mod 时代 GI 解包全家：原神语音包5.7/地图-6.6/大地图原图 all_map.jpg/UI 资产分类/旧 mod jar，原 D:\Picture\gichess）+ `Paimon_extracted/` 提取残留。体重大头=gichess\my\；PS5.1 递归枚举会炸（长路径/特殊字符名），**遍历/统计一律用 robocopy /L**。纯备查源料，Unity 侧资产均有自持副本。
