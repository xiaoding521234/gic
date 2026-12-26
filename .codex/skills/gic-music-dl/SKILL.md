---
name: gic-music-dl
description: "GIC 音乐下载流水线（曲名 → QQ 源 FLAC → 位置曲池）。触发条件：一切「下载音乐/找曲子/补 BGM/加背景音乐/填充位置音乐/按图补曲目」类需求——用户报曲名（文字/截图清单/口头「蒙德野外白天来一首」）→ AI 全链路代办下载落库；症状式：位置/战斗地图没音乐、曲池空、想要某势力某位置的音乐、某首原神曲搜不到。凡话题涉及「音乐下载/曲池补全/从音乐站找曲」即激活，不确定时也激活。"
---

# GIC 音乐下载流水线（曲名 → QQ 源 FLAC → 位置曲池）

触发条件：一切"下载音乐/找曲子/补 BGM/加背景音乐/填充位置音乐/按图补曲目"类需求——用户报曲名（文字/截图清单/口头「蒙德野外白天来一首」）→ AI 全链路代办下载落库；症状式：位置/战斗地图没音乐、曲池空、想要某势力某位置的音乐、某首原神曲搜不到。凡话题涉及"音乐下载/曲池补全/从音乐站找曲"即激活，不确定时也激活。

## 规范前提（用户拍板，勿再问）

- **品质下限=OGG，QQ 源优先**（2026-09-14 原话「需要至少为ogg品质」「倾向于用QQ音乐」）：QQ 源 `song_play_url_sq` FLAC 无损优先；QQ 缺曲才回退网易 320k mp3，并如实注明降级。
- **平台下载曲目一律原生响度直转**，不做 loudnorm 归一（2026-09-14 拍板：位置曲库除至冬解包外全为平台血统；仅游戏解包源入库才 loudnorm 对齐）。
- 编码 `ffmpeg -c:a libvorbis -q:a 8`；FLAC 母带存 `.codely-cli/webrefs/music-masters/{目标文件名}.flac`（重编从母带来，勿从 ogg 再压）。

## 流程（全链路，2026-09-14 首批 15 曲实战验证）

1. **曲名核验**（截图 OCR/口述必有噪字，勿直接信）：网易搜索 `https://api.vkeys.cn/v2/music/netease?word={曲名}&page=1&num=6` 认 singer=HOYO-MiX/陈致逸 + 专辑名匹配；**网易/QQ 搜不到 ≠ 不存在——查权威专辑曲目表**：MusicBrainz 开放 API `https://musicbrainz.org/ws/2/release/?query={专辑英文名}&fmt=json`（需自定义 UA）→ 取 release id → `.../release/{id}?inc=recordings+media&fmt=json` 拉全碟曲目表（遇 busy 稍候重试）。实证案例：「情不自禁」两源搜索全空，MB 曲目表证实是官方名 2.1（QQ 曲名实为 Beckoning...）。
2. **QQ 下载**：`https://tang.api.s01s.cn/music_open_api.php?msg={曲名} 原神&type=json`（**搜索词带"原神"限定词能救回中文匹配**——QQ 曲名英文在前）→ 按 singer=陈致逸/HOYO-MiX+song_title 含中文名取 song_mid → 同 URL 加 `&mid={mid}` 取详情 → 核 album_name → curl 下载 `song_play_url_sq` → 尺寸对 `song_size_sq_str` ±10% 核验。批量时分批跑（4-8 曲/批）防工具超时。
3. **编码入库**：母带直转 ogg q8 → `Assets/Resources/Audios/Daytime|Night/{theme_snake}_{daytime|night}_{N}.ogg`（theme=AudioTheme 枚举名 ToSnakeCase，如 MondstadtWilds→`mondstadt_wilds`；N 从 0 连续编号）→ Unity 自然 Refresh 入库（**勿在导入未完成时跑填充**）。
4. **填池**：编辑器脚本按前缀收集 Daytime/Night 目录 + 文件名 Ordinal 排序保编号序 + 幂等填 PositionConfig 对应位置 day/night 池（镜像 PositionConfigEditor.AutoFillAllPositions 单位置版）+ 读回核验逐曲名。
5. **验收**：输出 OGG `-v error` 解码零错 + 时长对官方逐曲吻合；QQ 直链**末帧 header 损坏是通病**（FLAC 尾帧 invalid）——OGG 解码干净+时长吻合+尾部静音区（`volumedetect` 尾 1s max < -60dB）即可放行，不必重下。

## 已知陷阱

- 咪咕 API（api.xcvts.cn）常 502，跳过；meting 加 br 参数反而降质（默认 320k，br=flac 回退 128k），勿加。
- API 瞬时抖动 curl 000 → 重试/放宽超时即通；Fandom 被 Cloudflare 拦（403），查曲目表走 MusicBrainz。
- 163 专辑接口 -462 要绑手机，废弃勿用。
- PS5.1：curl 别名是 Invoke-WebRequest 必须写 `curl.exe`；ffmpeg 尾参裸 `-` 会被 PS 吞，空输出用 `NUL`；中文关键词 [uri]::EscapeDataString。
- QQ 搜索结果 song_title 英文在前（"Whispering Plain 平原的低语"），过滤用 singer + 中文名 match；`song_size_sq_str` 为字符串需 [int] 转换。

## 站点 API 细节

四源品质梯队/端点/鉴权见 web-access skill `references/site-patterns/qjjlb.quanjian.com.cn.md`；位置曲池机制与战斗音乐链路见 gic-audio skill。
