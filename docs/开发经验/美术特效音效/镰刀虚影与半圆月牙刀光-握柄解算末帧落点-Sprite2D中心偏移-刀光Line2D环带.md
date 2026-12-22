# 镰刀虚影 + 半圆月牙刀光：把握柄解算到「末帧刀刃落在目标」，刀光起点随镰刀起手位置

**用户需求：** 「跨过黑夜的晨曦」打出时生成蓝色镰刀虚影、抡出半圆刀光从上往下斩击目标（左→右），命中同帧造成伤害；斩击播放明亮金属挥砍音效，命中播放沉重砸击音效。预算 Updream 200 / Meowa 30。

**实现：**

- 贴图：`tools/vfx/make_kua_guo_hei_ye.py`（黑底图 alpha=亮度 + 同布局 bloom；命中爆闪用 numpy 本地画放射星芒，0 积分）。缩放过且旋转的图在 `.import` 里开 `mipmaps/generate=true`。
- 挥砍几何：把镰刀贴图平移到「握柄末端 = 节点原点」，枢轴节点旋转即绕握柄抡。把握柄放在 `hitPoint - Rotate(bladeVector, EndRotation)`，让末帧刀刃末端**正好**落在 `target.VfxSpawnPosition`；刀光起始中心 = `hitPoint + Rotate(bladeVector, WindupRotation) - Rotate(bladeVector, EndRotation) - tipOffset*startScale`，即刀光从镰刀起手的刀刃位置出发。这样「武器」和「刀光」是一个动作，而不是两件各播各的特效。顺带：刀光贴图的尖端偏移要按 `tipPx - centerPx` 算，旋转动画会破坏尖端落点，所以刀光只做位移 + 缩放。
- 结构：`KuaGuoHeiYeSlashVfx`（镰刀 + 刀光 + 单条 Tween，`ImpactSeconds = 0.42f`）、`KuaGuoHeiYeImpactVfx`（爆闪 + `Line2D` 火花）、`KuaGuoHeiYeDeChenXiPresentation`（导演，`WaitSwingAsync` → `BeforeDamage(Impact)` → `WaitDissolveAsync`，`finally Abort`）。
- 卡牌：`DamageCmd.Attack(...).WithHitFx()`（无参即去掉原版命中火花）保留默认攻击动作；导演仅在 `LocalContext.IsMe(Owner)` 时创建。
- 测试技巧：`sts2-agent` HTTP `/action` 出牌用 `card_index` 而非 `card_cid`；抓帧用 `PrintWindow(hwnd, hdc, 2)`（`ImageGrab` ~5FPS，BitBlt 对交换链窗口全黑），并把 `/action` POST 写进抓帧脚本（录制线程 + 主线程定时触发），~14–18 FPS 能完整拍到 0.7s 演出。
- 踩坑：Updream 带参考图的 `qwen-image-3.0-pro` 请求 `INTERNAL_ERROR`（不计费），去掉参考图即成功；Meowa `sfx-generate` 长提示词多次失败（退款），把提示词压缩成 `Heavy metal impact boom` 这类短句即成功。
- 预算实际：Updream 20/200（镰刀）；Meowa 13/30（刀光 5 + 斩击 4 + 命中 4）。
- 测试报告：`docs/测试报告/跨过黑夜的晨曦特效音效测试_2026-12-16-16-28-44.md`。

**修订（同日，按反馈重做）：** 首版有三处问题——① 镰刀朝向反且劈到目标右侧；② 刀光呈 C 形。根因与改法：

- **`Sprite2D` 默认以贴图中心为原点**：想让「锚点像素（握柄）」落在旋转枢轴上，偏移量必须是 `(centerPx - anchorPx) * scale`，写成 `-anchorPx * scale` 会让旋转中心整体偏掉（旧版偏移约 (−189, −211)），于是镰刀落点跑到目标右边。这是所有「把贴图某个点当旋转中心」的特效都要检查的一条。
- 落点用**刀刃切点**解算：`R = clamp(0.93·目标高度, 230, 330)`，枢轴 `P = hit - R·(cos θ_end, sin θ_end)`，`θ_end = -0.206 rad`、扫角 `3.02 rad (≈173°)`；`spanAngle = atan2(Cut - Grip)`，`pivot.Rotation = θ - spanAngle`，切点永远在半径 R 的圆弧上，末帧正好落在 `hit`（目标中心），刀刃领先并朝目标。
- 刀光**不再用贴图**，改成以 P 为原点的 4 层加色 `Line2D` 环带（外晕 0.38R/α0.10、柔光 0.25R/α0.20、亮体 0.11R/α0.90、白芯 0.04R），`WidthCurve` 尾部渐细 + `Gradient` 尾部透明；`_Process` 每帧按当前摆角重建 `θ_start → θ` 的点列，弧头 = 刀刃切点，自然跟在镰刀后面形成半圆。整个挥砍由单一计时器驱动（蓄力 0.14s → 二次加速下劈至 0.42s 命中 → 0.30s 淡出）。
- 删掉废弃的 `kua_guo_hei_ye_arc*.png` 与脚本里的 arc 生成；复测报告：`docs/测试报告/跨过黑夜的晨曦特效修复测试_2026-12-16-17-18-57.md`。

**再修订（同日，按第二轮反馈）：** ① 原画的镰刀是「刃尖向后勾」，无论怎么摆都像反向挥砍——把镰刀与光晕精灵 `FlipH = true` 水平镜像即可让刃尖领先并朝目标回勾，锚点同步镜像（`GripU = 1-0.27`、`CutU = 1-0.38`），`spanAngle` 由 `atan2(Cut-Grip)` 自动变号，旋转公式不变；② 圆弧半径整体放大 60%：新增 `SizeScale = 1.6f`，`_radius = clamp(0.93·目标高度, 230, 330) * 1.6`，镰刀缩放与刀光层宽都由 R 推出因此同步放大。复测报告：`docs/测试报告/跨过黑夜的晨曦特效调整测试_2026-12-16-17-34-14.md`。
