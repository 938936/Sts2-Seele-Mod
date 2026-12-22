# 持有状态类全屏边缘光晕特效（canvas shader）

**用户需求：** 持有「星环爆发」时屏幕四周持续呈现蓝色光晕；进入状态（从未持有变为持有）时播放一次语音；状态消失时移除光晕。Updream/Meowa 分别给了 150/50 积分预算。

**实现方案：**

1. **不生成贴图，用程序化 shader**：这类“屏幕边框光晕”本质是矩形圆角的 vignette，AI 生图很难做到无缝、可拉伸。继承 `ColorRect` 写 `SeleeCode/Vfx/XingHuanBaoFaScreenVfx.cs`，`_Ready()` 里 `new ShaderMaterial { Shader = new Shader { Code = ... } }`，shader 用 `UV` 算“到边界的归一化距离”（`max(abs(UV-0.5)*2)` 与圆角 `length` 按 `corner_round` 混合），`smoothstep(edge_start, edge_start+edge_softness, d)` 得到光晕，`render_mode blend_add, unshaded` 直接加色。好处：分辨率无关、无接缝、零积分。
2. **挂载层级是本次最大的坑**：不能挂在 `CombatVfxContainer`。刀光那类一次性特效挂在那里没问题（`ZIndex=-9`，在战场之上），但全屏光晕会被战斗 UI / 全局 UI 里 z=0 的全屏元素**整块遮住**（实测：光晕对象存在、size 1920×1080、材质正常，但边界像素毫无变化）。正确做法是把它 **append 到 `NCombatRoom.Instance` 根节点**：同一 z=0 但子节点顺序在 `CombatUi` 之后 → 盖住战场和战斗 UI；`GlobalUi`（顶栏、卡牌预览、弹窗）在树里更靠后 → 仍在其下方，不会给顶栏/手牌染色。挂在房间根节点上还顺带解决了清理问题：战斗结束房间被释放，光晕必然跟着消失，不会残留到奖励/地图界面。
3. **状态触发与生命周期**：在 `XingHuanBaoFaPower.AfterPowerAmountChanged` 里用 `alreadyActive = base.Amount - amount > 0` 区分“首次进入”和“叠加”，只有首次进入才 `SeleeAudio.PlayXingHuanBaoFaVoice()` + `XingHuanBaoFaScreenVfx.Create()`；`AfterRemoved` 调 `SetActive(false)` 淡出，`_Process` 里 `Mathf.MoveToward` 把 `energy` 归零后 `QueueFreeSafely()`；所有外部引用先判 `GodotObject.IsInstanceValid`。淡出未完成又被重新进入时 `SetActive(true)` 原地复活。
4. **入场观感**：`_Ready` 里给 `flash` 一个 1.0 的初值（约 0.45s 衰减），shader 用它叠一层“带边界偏置的全屏白光”，即“爆发瞬间”的闪光；之后 `energy` 1.7/s 升到 1，进入呼吸式光晕。
5. **音效**：复用 `SeleeAudio`/`AutoModAudio`，文件放 `Selee/audio/xing_huan_bao_fa_voice.mp3`，`PlaySfx(file, volume: 0f)`；`TestMode.IsOn` 时跳过。
6. **多端安全**：只有 `LocalContext.IsMe(base.Owner.Player)` 才播语音/建节点；`TestMode`、`NCombatRoom.Instance == null`（求解器模拟、无战斗场景）直接返回。

**踩过的坑：**

- 挂在 `CombatVfxContainer` 时完全看不见，第一反应是 shader 写错了。排查方式：用 GodotExplorer 确认节点存在（`size=1920x1080`、材质已挂），再用 `explorer_set_property` 把 `z_index` 调到 100 —— 光晕立刻出现，才定位到是层级遮挡而不是 shader/贴图问题。
- `z_index` 是**相对父节点**的：父容器本身 `ZIndex=-9`，再把子节点设成 `-9` 实际是 `-18`（比背景还低），会让排查更混乱。要么改挂点，要么按“相对父节点”换算。
- 2D 全屏加色很容易被渲染管线压缩：把光晕强度提高约 25%，截图边界像素几乎测不出差别（蓝通道 117 → 117）。观感与强度以实机截图/肉眼为准，别只信“调大了参数”。
- 光晕要时刻避免遮挡信息：把节点放在 `GlobalUi` 之下后，顶栏、手牌、卡牌预览区域的像素在开关特效时完全一致（实测 topbar/cards 区域 RGB 不变），只有四周边缘变蓝，这才是想要的效果。

**验证：** 实机（存档1）控制台 `power SELEE-XING_HUAN_BAO_FA_POWER 3 0` 与实打卡牌「如晚星，谧引归途」：四周出现呼吸式蓝色光晕，边界蓝通道 52 → 150、中心与顶栏/手牌不变；`BaseLib` 日志出现一次 `Creating new player for Sfx`；再次叠加（+3）不重复播放语音、不重复建节点；`power ... -6` 与战斗结束后光晕淡出、节点被释放（奖励界面无残留）；`godot.log` 无 shader/缺贴图/音效流错误。

**方案来源：** 阅读 `sts2_src/src/Core/Nodes/Rooms/NCombatRoom.cs`（`CombatVfxContainer.ZIndex = -9`、房间子节点顺序）、`Nodes/NAdditiveOverlayVfx.cs`（原版全屏加色思路）、BaseLib `Audio/ModAudio.cs`（`AutoModAudio`）；用 GodotExplorer 实测不同 `z_index` 的可见性定位遮挡；实机截图像素统计验证。
