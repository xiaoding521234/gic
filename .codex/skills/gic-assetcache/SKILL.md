---
name: gic-assetcache
description: GIC 大资源加载（AssetCache + Addressables）使用规范。触发条件：一切资源加载/图片显示/内存相关的新增、修改与排查——加载背景/立绘/大贴图/CG/头像、图片加载不出来或加载慢有延迟、Preload 预加载、释放资源/释放内存、引用计数、加载回调不触发、Addressables 标记与打包配置。触发词：AssetCache、Addressables、LoadAsync、Release、Preload、LoadPriority、立绘、背景图、大贴图、资源加载、引用计数、Addressable 标记、图加载不出来、加载慢、加载延迟、预加载、内存占用、释放内存、图片不显示、背景不显示、立绘不出来、资源没加载、卡顿与资源有关。凡话题涉及"资源/图片/贴图的加载与显示"即激活，不确定时也激活。
---

# GIC 大资源加载规范

代码：`Framework/AssetCache/`（AssetCache.cs + LoadPriority.cs）。`[Component]` 注册 DI（注入获取：`[Autowired] private AssetCache _assetCache;`）。

**分工**：大贴图/背景/立绘 → Addressables + AssetCache；Configs 与小 Prefab → `Resources.Load`。**禁止直接调 Addressables.LoadAssetAsync**——引用计数/去重/帧预算/优先级队列全在 AssetCache 里。

## API 速查

```csharp
// 异步加载（自动引用计数 + 去重；同地址并发请求只发一次）
_assetCache.LoadAsync<Sprite>(address, sprite => { /* 可能为 null=加载失败 */ }, LoadPriority.High);

// 常驻预加载（进场景前热身；不回调，加载进缓存池）
_assetCache.Preload<Sprite>("WishArt/venti", LoadPriority.Low);

// 释放（减引用计数，归零才真卸载）
_assetCache.Release(address);

// 查询
_assetCache.IsCached(address);   // 已加载完成
_assetCache.IsLoading(address);  // 加载中
```

**Preload 后需要拿资产做后续处理**（Preload 无回调）：轮询 `IsCached` → `LoadAsync` 取件（缓存命中=**同步回调**）→ 用完 `Release` 配对归还（persistent 条目归零不卸载、常驻不变）。先例=SplashScreen.PrewarmHallBackgroundVideo（大厅背景视频解码预热，docs/14 §143）。

LoadPriority：`Low`（后台预热）< `Normal` < `High`（用户正在等的内容，如当前背景）。

## 新增大贴图 checklist

1. 图片放 `Assets/Art/` 对应子目录（背景 PositionBack/、祈愿立绘 Wish/ 等）
2. Inspector 勾 **Addressable**，地址按既有约定：
   - 大厅背景：`PositionBack/{RegionName}/{positionName_snake}_{timeSuffix}`
   - 祈愿立绘：`WishArt/{unitName小写}`（4K 立绘，WishArt 组）
3. 代码用 `AssetCache.LoadAsync<T>(address, cb, priority)`；常驻/必用资源提前 `Preload`
4. **谁 Load 谁 Release**：换出新画面后释放旧地址（见下方模板）

## 异步回调标准模板（防过期结果）

```csharp
private string _pendingAddress;   // 加载中地址
private string _lastAddress;      // 已上屏地址

void UpdateBackground(string address)
{
    if (address == _lastAddress && view.sprite != null) return;  // 已加载跳过
    if (address == _pendingAddress) return;                      // 加载中跳过
    _pendingAddress = address;
    string old = _lastAddress;
    _assetCache?.LoadAsync<Sprite>(address, sprite => {
        if (this == null || view == null) return;        // 等待期间被销毁
        if (_pendingAddress != address) return;          // 等待期间地址已变，丢弃过期结果
        if (sprite == null) { GICLog.Warn($"未找到: {address}"); return; }
        view.sprite = sprite;
        _lastAddress = address;
        if (old != null && old != address) _assetCache?.Release(old);  // 新上屏才释放旧的
    }, LoadPriority.High);
}

// OnDestroy：已上屏 + 仍在加载中的都要释放
if (_lastAddress != null) _assetCache?.Release(_lastAddress);
if (_pendingAddress != null && _pendingAddress != _lastAddress) _assetCache?.Release(_pendingAddress);
```

## 排查

| 症状 | 根因 |
|------|------|
| 回调不触发 | 组件未激活 Awake 未跑→注入 null（懒注入）或 address 未标记 Addressable |
| 快速切换后显示旧图 | 回调没判 `_pendingAddress != address` 丢弃过期结果 |
| 内存涨 | 只 Load 不 Release；或 Preload 常驻资源误 Release |
| 真机黑屏无资源 | 导出 APK 前编辑器不在 Android 平台，Addressables 按 Windows 打包（见 APK 导出记忆） |
