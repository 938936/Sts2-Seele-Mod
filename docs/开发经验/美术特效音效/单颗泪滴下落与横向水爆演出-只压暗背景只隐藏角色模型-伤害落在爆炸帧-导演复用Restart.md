# 单颗泪滴下落 + 横向水爆演出：只压暗背景、只隐藏角色模型，伤害必须落在爆炸帧

**需求：**「溯回海语的摇篮」打出时播放用户提供的语音（4.3s）；背景逐渐变黑（参考「如朝露，消散于晨曦」）、**角色模型逐渐隐形**；敌人群中间上方出现**一颗**泪滴，缓缓下落；开始播放 2.8s 后命中，向左右炸开淡蓝色水爆并覆盖全部敌人、同时播放爆炸音效并结算伤害；爆炸后 1s 内特效消散、背景恢复、角色重新出现；被打断不得残留、立即还原角色。泪滴参考图：深蓝发光水滴。

**素材（Meowa 30 积分预算，实际 10）**

- 泪滴与横向冲击波各生成一张（`image-2.5` detailed 1K，纯黑底）：
  - 泪滴 1:1、冲击波 16:9；`tools/vfx/make_su_hui_hai_yu.py` 做 alpha = `luma^0.72`（泪滴）/`^0.62`（冲击波）、按阈值裁边、加边后高斯模糊派生同布局 bloom。
  - 泪滴要「浅色」：**在派生脚本里把 RGB 向淡蓝 `(0.63,0.86,1.0)` 混合 55%**（alpha 仍取原图亮度，轮廓不变）。运行时 `modulate` 只能乘、不能提亮，想变浅必须在贴图侧做。
  - 泪滴要「窄」：精灵 `Scale = (scale*0.68, scale)` 横向压缩，比重新生成更快。
- 音效：`audio sfx-generate` 连续三次失败（job status=failure），改用**免费离线合成库**：`meowa.py audio sfx-download --id pf_explosionBig/pf_explosion/pf_splash/pf_diveSplash`（0 积分），本地混音：
  - 水花 + 巨型爆炸 + 低通后的中型爆炸（重量）+ 入水尾；
  - 三层 slap echo（0.19/0.41/0.68s，34%/18%/9%）+ `fft_convolve` 与「指数衰减噪声 IR（1.15s，decay 0.34）」卷积做混响 + 整体一阶低通；
  - 总长 2.4s、尾部 0.55s 淡出 —— 之前的 1.8s 版本被反馈「过于短促」，加混响后 RMS 包络是明显的长尾。

**演出（`SuHuiHaiYuDeYaoLanPresentation`）**

- 背景用 `%BgContainer.Modulate` 乘到 0.28（0.9s），**角色只改 `creatureNode.Visuals.Modulate` 的 alpha** → 模型渐隐、血条与能力图标仍可见（与「只压暗背景」同一思路：只动视觉节点，不动整屏）。
- **一颗**泪滴：`TryMeasureGroup()` 取所有可命中敌人的 `VfxSpawnPosition` → 群中心 + 跨度 + 最大高度；起点 = 中心上方 `高度/2 + 320`，落地即群中心。**冲击波只生成一个**，宽度 `max(1100, 跨度 + 760)`，由 `SuHuiHaiYuBurstVfx` 用 `width/1536` 换算 `scale.x`（原先是每个敌人一个泪滴 + 一个冲击波，视觉上泪滴分散且重复）。
- 下落用 `_Process` 里的 `Lerp(t, t*t, 0.45)` 做轻微加速，bloom 用 `sin` 轻微呼吸，避免静态贴图「卡住」。
- 时序与伤害：`OnPlay` 先 `await presentation.WaitFallAsync()`（`Cmd.Wait(FallSeconds=2.8)`）→ 再 `DamageCmd.Attack(...).BeforeDamage(() => { presentation.Impact(); ... })`。**伤害与爆炸严格同帧**，不要在 OnPlay 开头就结算；同时 `.WithAttackerAnim(null, 0f)` + `.WithHitFx()` 关掉默认挥砍/斩击火花，避免和自定义演出打架。
- 恢复：`Impact()` 里 `StartRestore()`，背景与角色在 1s 内回到基准（和冲击波的 1s 淡出同步），`_Process` 归零后 `QueueFreeSafely`。
- 打断：卡牌 `finally { presentation?.Abort(); }` 硬复位（背景/角色立即回基准 + 释放泪滴），`Abort` 先判 `GodotObject.IsInstanceValid(this)`（正常结束时演出可能已自毁）；节点挂 `CombatVfxContainer`（随房间释放）+ 20s 自毁兜底。命中后不截断语音（那是卡牌语音），未命中才 `StopSfx`。

**测试注意**

- CombatSolver 的 `deploymentFastMode = Instant` 会把战斗内 `PrefsSave.FastMode` 读成 Instant（`CombatInstantModePatch`），`Cmd.Wait(2.8)` 直接 0ms 返回、整段演出被跳过。看演出要么把求解器设置改成「跟随游戏」，要么在 `combat_solver_settings.json` 里改 `deploymentFastMode`；`solverDisabled: true` 还能把常驻面板收起。
- 抓帧用 PIL `ImageGrab` + 强制前台（`AttachThreadInput` + `SetForegroundWindow` + `BringWindowToTop`）约 20 FPS；控制台 `screenshot` 更快但**在出牌动作进行中会被 409 拒绝**，只能当单帧快照用。
- `kill all` / `save_and_quit` 都会**排在出牌动作之后**执行，无法用来打断演出；「打断不残留」只能靠代码路径（finally + invalid 保护 + 房间释放 + 20s 兜底）保证，并在测试报告里如实说明。

**验证：** 3 敌遭遇实测：1.0s 时背景变暗、角色消失、一颗淡蓝窄泪滴自敌群中间上方下落；3.4s 爆炸帧冲击波横扫三只敌人、同时跳 40/40/40 伤害；4.3s 时背景与角色已恢复、无残留。

**方案来源：** `SeleeCode/Vfx/SuHuiHaiYuDeYaoLanPresentation.cs`、`SuHuiHaiYuTearVfx.cs`、`SuHuiHaiYuBurstVfx.cs`、`tools/vfx/make_su_hui_hai_yu.py`；参考 `RuZhaoLuChenXiScreenFx`（背景压暗）、`HuaXuWeiShiPresentation`（演出节点/打断）、`docs/开发经验/美术特效音效/卡牌演出式全屏动画-只压暗BgContainer-等音效播完-水晶碎片-Polygon2D-Line2D.md` / `docs/开发经验/美术特效音效/飞行激光与球形爆炸演出-Region裁剪光束-加色球体-战斗计时Instant坑-CombatInstantModePatch.md`。

**复盘：20s 兜底会不会影响「20 秒后再次打出」？（用户提问）**

- 正常流程不会：导演在命中后 1s 内把 `_level` 归零并自毁（`_Process` 里 `_restoring && _level <= 0`），生命周期约 3.8s，20s 兜底根本走不到；下一次出牌拿到的是**全新节点**，`_age` 从 0 开始。
- 但「旧节点卡住没自毁」时有两个真实隐患（比「动画消失」更糟）：
  1. 旧节点还活着时再出牌会 `new` 出**第二个导演**，它捕获的 `_backgroundBase` / `_casterVisualsBase` 是**已经变暗/已经透明的值**；等它结束恢复时，屏幕会永久停在暗色、角色永久隐形。
  2. 旧节点的 20s 兜底在此时触发 `ForceReset()`，会把背景和角色**瞬间拉回正常**，正好打断新一次演出的渐暗/渐隐，看起来像动画被「弹掉」。
- 修复（`SuHuiHaiYuDeYaoLanPresentation`）：
  - 加静态 `_active`，`Create` 发现仍有存活的导演就 **复用并 `Restart()`**（把 `_age`、`_impacted`、`_restoring` 复位，重测敌群、重建泪滴、重播语音、`_target=1`，保留当前 `_level` 以免闪一下亮），不再叠加第二个节点；
  - 基准色只在节点创建时（`_level == 0`）捕获一次，之后**永不重捕**；
  - `Abort()` / 正常自毁 / 20s 兜底都会 `ReleaseIfActive()` 清掉静态槽，下次出牌自然新建；
  - 因此任何 20s 兜底只会作用于「它自己那一次演出」，不会跨到下一次。
- 验证：同一回合连打两张（BOSS 250→210→170），两次演出均完整、结束都完全复原，无残留。
