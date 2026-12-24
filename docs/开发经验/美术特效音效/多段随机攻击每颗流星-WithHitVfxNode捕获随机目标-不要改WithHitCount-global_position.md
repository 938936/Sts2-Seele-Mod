# 多段随机攻击每段一颗流星：用 WithHitVfxNode 捕获每次随机目标，不改 WithHitCount

**用户需求：** 「天坠的星辉」每次攻击生成一颗红色流星从目标左上方落向目标，0.5s 命中并造成伤害；每颗流星生成时播放一次指定音效；不要改卡牌原本的 `WithHitCount` 多段随机攻击逻辑。预算 Updream 200 / Meowa 30。

**实现方案：**

- 贴图/音效全本地免费：`tools/vfx/make_tian_zhui_de_xing_hui.py` 用 numpy/PIL 画 `tian_zhui_de_xing_hui_meteor.png`（头在画布正中心、尾朝左上，不能自动裁边）与 `tian_zhui_de_xing_hui_impact.png`，并把用户提供的 WAV 复制到 `Selee/audio/tian_zhui_de_xing_hui.wav`（`.import` 的 `compress/mode=0` 走 PCM）。实际消耗 0/200、0/30。
- 每段随机目标：保持 `DamageCmd.Attack(...).WithHitCount(...).TargetingRandomOpponents(...)` 不动；用 `.WithHitVfxNode(target => { pendingMeteor = TianZhuiDeXingHuiMeteorVfx.Create(target); return null; })`——原版 `AttackCommand.ExecuteInternal` 每段在挑选随机目标后会调用它并传入本次目标（此时 `singleTarget` 已确定），返回的节点加到 `CombatVfxContainer` 则返回 `null` 即可（`AddChildSafely` 支持 null）。`BeforeDamage` 每段调用一次：`await Cmd.Wait(0.5f)` 后 `pendingMeteor.Impact()`，紧接 `CreatureCmd.Damage`，所以命中闪光与伤害同帧。
- 每颗流星音效在 `MeteorVfx.Create` 里调用 `SeleeAudio.PlayTianZhuiDeXingHui()`，正好每颗一次；`finally` 里对尚未命中的 `pendingMeteor` 调 `Abort()`。仅 `LocalContext.IsMe(base.Owner)` 时创建/播音。
- **踩坑：`CombatVfxContainer` 是 `Control`，不要用自身 `ToLocal` 算 Tween 目标。** 设完 `GlobalPosition = start` 后，`this.ToLocal(_hitPoint)` 是相对**自身节点**（原点已在出生点）的坐标，直接当 `position` 目标会让流星飞向左下角 UI 再在命中帧瞬移。正确做法是 Tween `global_position` 直接到目标 `VfxSpawnPosition`（或使用父节点局部坐标）。
- 节奏：`Quad/In` 下落 0.5s，起点在目标左上 `(1,1).normalized * clamp(280 + 0.65*目标高度, 360, 560)`，头在世界坐标定位；命中爆闪 0.20s 自毁，流星本体命中后 0.16s 淡出自毁，避免多段连续命中堆叠。

**验证：** 存档1 BOSS 瀑布巨兽，升级「天坠的星辉+」（2 段）：抓帧见两颗红色流星依次从 BOSS 左上方斜落，各 0.5s 命中，HP 250→243→236；日志 BaseLib Sfx 播放器 Count 1→2（两次重叠音效），无缺资源报错。测试报告：`docs/测试报告/天坠的星辉特效音效测试_2026-12-16-19-14-22.md`。

**再修订（第三轮反馈）：** 特效大小不再随目标 Hitbox 变化，固定为「墨影幻灵」（Vantom）对应的大小。Vantom 的 `Bounds` 为 404×441，但 `Visuals`（SpineSprite）`scale = 0.25`，`NCreature.UpdateBounds` 得 Hitbox 高 ≈ 110.25，旧规则下限 `max(·, 120)` 抬到 120 → 基准半径 `clamp(0.93·120, 230, 330)·1.6 = 368`。`KuaGuoHeiYeDeChenXiPresentation` 新增 `FixedTargetSize = 120f` 并在 `Create` 固定 `_size`，不再读 `targetNode.Hitbox.Size.Y`。报告：`docs/测试报告/跨过黑夜的晨曦特效固定大小测试_2026-12-17-11-53-27.md`。

> 案例：暗潮（2026-12-23）——同一模式也可只驱动**一颗**弹射物。`WithHitVfxNode` 每段只调用 `presentation.NextBounce(target)` 更新下一段弧线（不再每段新建节点），`BeforeDamage` 等 `Cmd.Wait(0.12f)` 后调用同一个 `Impact()`；弹射起点为上一命中点，二次贝塞尔 `control` 交替朝上/朝下；`finally { presentation?.Complete(); }` 区分“最后一段已命中→淡出”与“提前打断→Abort”。细节与负 `ZIndex` / 拖尾历史顺序的坑见 `docs/开发经验/美术特效音效/卡牌自定义特效与音效-代码生成VFX节点-Additive黑底-BaseLib-ModAudio-AutoModAudio.md` 的「案例：暗潮」；测试报告：`docs/测试报告/暗潮特效音效测试_2026-12-23-13-16-07.md`。
