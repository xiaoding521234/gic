---
domain: qjjlb.quanjian.com.cn
aliases: [全剑音乐下载, musicdl, 音乐下载站]
updated: 2026-09-14
---

## 平台特征

用户常用音乐下载站（页面本身 `http://qjjlb.quanjian.com.cn/musicdl/` 是纯前端壳，真正的搜索/取源全部走第三方 JSON API，无登录态）。用户拍板（2026-09-14）：由 AI 接收曲名直接下载，**要求至少 OGG 品质**。

## 有效模式（2026-09-14 首单《旅人的暂歇 Wayfarer's Peace》全链路验证）

页面 JS 内嵌四个源，**按"品质优先"选源**：

| 源 | 搜索 API | 取链接 API | 品质 |
|----|----------|-----------|------|
| **QQ（首选，有无损）** | `https://tang.api.s01s.cn/music_open_api.php?msg={kw}&type=json` → 取 `song_mid`（认准 singer=HOYO-MiX/陈致逸 等官方名防翻唱） | 同 URL 加 `&mid={song_mid}` → `song_play_url_sq`（FLAC 无损，~1349kbps）/ `song_play_url_hq`（192k m4a）/ `_standard`/`_fq` 档 | **FLAC 无损** |
| 网易云 | `https://api.vkeys.cn/v2/music/netease?word={kw}&page=1&num=5` → `id` | `https://api.qijieya.cn/meting/?type=song&id={id}` 得代理 URL，再 `?server=netease&type=url&id={id}` 重定向到 126.net 直链 | **320kbps mp3**（默认即最高；加 `br=flac` 反而降到 128k，勿加） |
| 咪咕 | `https://api.xcvts.cn/api/music/migu?gm={kw}&n=&num={N}&type=json` | 同 URL 把 `n={结果序号}` | 2026-09-14 实测 502（上游挂） |
| 酷狗 | 页面另有 kuwo 源（未实测） | | |

- QQ 的 `song_play_url_sq` 是 http 直链（`isure*.stream.qqmusic.qq.com/F000*.flac`），带 vkey 时效，curl 直接下即可。
- **QQ 搜索中文曲名常匹配不到**（song_title 英文在前，如 "Whispering Plain 平原的低语"；「情不自禁」甚至完全搜不到）：搜索词加「 原神」限定词能救回（`msg=情不自禁 原神`→"Beckoning (Genshin Impact Main Theme Var.) 情不自禁"）。
- **两源都搜不到 ≠ 曲不存在**：网易+QQ 双双无结果时查权威专辑曲目表——MusicBrainz 开放 API（无墙无 CF，需自定义 UA，busy 时稍候重试）：`https://musicbrainz.org/ws/2/release/?query={专辑英文名}&fmt=json` → release id → `.../release/{id}?inc=recordings+media&fmt=json` 拉全碟曲目表（`media[].tracks[].number/title`）。已实证：CWI Disc2 曲目表一次核对全部曲名（2026-09-14 批量 15 曲下载），「情不自禁」即靠它确认官方名。
- **下载站→项目流水线**（位置 BGM）：下载 FLAC → **保留原生响度直转**（2026-09-14 用户拍板：平台下载曲目一律不响度归一——GIC 位置曲库除至冬（解包源）外全为平台血统，用户接受平台母带间的响度差；仅解包源才需 loudnorm 对齐）→ 编码 `libvorbis -q:a 8` OGG → 放 `Assets/Resources/Audios/Daytime|Night/{theme_snake}_{daytime|night}_{N}.ogg` → Unity 自然 Refresh 入库 → 编辑器脚本按前缀填 PositionConfig 曲池（单轮短跑幂等）。FLAC 母带存 `.codely-cli/webrefs/music-masters/`（多代重编从母带来，勿从 ogg 再压）。全流程细则见项目 skill gic-music-dl。
- 项目主题前缀=AudioTheme 枚举名 ToSnakeCase（如 MondstadtWilds→`mondstadt_wilds`）。

## 已知陷阱

- **API 瞬时抖动**：xcvts/vkeys 偶发 curl 000（超时），非墙非代理问题——基线网络正常，重试或放宽 `-m` 即通（2026-09-14 实测 vkeys 首试 000 重试即 200）。
- **meting 加 br=flac 降质**：默认 320k，加 br 参数反而回退 128k——别画蛇添足。
- **QQ vkey 链接可能末帧损坏**：下载的 FLAC 体积与 `song_size_sq_str` 完全一致但末帧 header invalid（EOF 前最后一帧）——若坏在淡出静音区则无听感影响，用 volumedetect 查尾部（-ss 86.5 之类）确认后可放行；否则重取 vkey 再下。
- **curl.exe 后缀**：PS5.1 下 curl 别名是 Invoke-WebRequest，必须写 `curl.exe`；中文关键词用 URL encode。
