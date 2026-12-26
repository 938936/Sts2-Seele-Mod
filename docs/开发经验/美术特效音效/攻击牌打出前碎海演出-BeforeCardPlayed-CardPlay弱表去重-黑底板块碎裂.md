# 攻击牌打出前碎海演出（BeforeCardPlayed + CardPlay 弱表去重 + 黑底板块碎裂）

**用户需求：** 为「七拳碎海」添加不重复既有卡牌的蓄力特效与音效；在第七张攻击牌即将打出时，参考《崩坏3》动画短片「希儿」02:26–02:29，先让背景变黑，再出现白蓝强光与冲向镜头的碎裂板块。

**实现方案：**

1. **能力前演出与攻击前演出分开。** 卡牌 `OnPlay` 创建 `QiQuanSuiHaiCastPresentation`，等待 0.70s 让七个块状拳印依次收束，再按原逻辑施加能力；第七拳则由 `QiQuanSuiHaiPower.BeforeCardPlayed` 在 `Amount == 1`、本人的 Attack、本地玩家时触发。原版 `CardModel.Play` 明确在 `OnPlay` 之前调用 `Hook.BeforeCardPlayed`，所以这里是“即将打出”，不是伤害后的补播。
2. **多实例不能重复播。** `PowerInstanceType.Instanced` 会让多个 1 层实例都收到钩子。`QiQuanSuiHaiFinisherPresentation` 用 `ConditionalWeakTable<CardPlay, Task>` 按本次出牌共享同一个演出 Task；后续实例只等待同一 Task，不重建节点、不重复播音效，也不长期强引用 `CardPlay`。
3. **黑场只压背景。** 导演缓存 `%BgContainer.Modulate`，0.32s 内乘到约 0.025，角色、敌人和 UI 不变。碎裂 0.18s 后把控制交还给原攻击，让伤害在碎片飞散时发生；碎裂后 0.58s 开始用 0.50s 还原背景。未释放前中断会立即还原并停止音效，释放后导演自计时清理；`_ExitTree` 再兜底还原。
4. **碎裂视觉要与「如朝露」拉开。** `QiQuanSuiHaiShatterVfx` 先画放射状不规则裂纹，再在爆点生成 7 块不规则大板块和 34 块小碎片。碎片用普通混合的深蓝黑 `Polygon2D`、暗蓝厚截面和**单侧**加色亮边，向外飞行同时放大、旋转，形成冲向镜头的透视；不使用矛头水晶、全轮廓描边、蝴蝶、刀光或水波。后层 `BackCombatVfxContainer` 只放放射光柱，前层 `CombatVfxContainer` 放白闪、光核和不透明板块。
5. **蓄力不是通用圆环。** `QiQuanSuiHaiChargeVfx` 用七个带指节凹槽的块状拳印，从宽弧线逐一压向中心；每个落点只有一个短促八边形压力脉冲，最后压成白蓝光点。音效也采用七次低频拳压与上升滑音，峰值约 0.68s，对应 0.70s 能力获得点。
6. **计时与快速部署。** 卡牌/钩子等待只用 `Cmd.Wait`，Instant 模式自然跳过。所有尺寸固定，敌人位置只决定爆点，爆点再钳制到视口中部，避免目标贴边导致整段演出出屏。
7. **素材与预算。** 画面全部程序化，复用 `soft_glow.png`，Updream 0 积分。Meowa 只生成两段 2s 音效共 8 积分；`tools/vfx/make_qi_quan_sui_hai.py` 本地混合七段低频拳压、压力滑音和基岩碎裂，输出 PCM WAV 并设 `compress/mode=0`。

**踩过的坑：**

- 不能用 `AfterCardPlayedLate` 做“即将打出”：该钩子在卡牌与伤害完成后才执行，本次必须放在 `BeforeCardPlayed`。
- `Instanced` 能力不能只靠 `Amount == 1` 防重，因为两个实例可以同时是 1；按 `CardPlay` 弱引用去重才可靠。
- 黑底上用全加色碎片会把碎片洗成另一场水晶爆发；大板块主体必须普通混合，只给切边加色。
- 初次抓帧未设置进程 DPI 感知，`ImageGrab` 只得到 1708×960 并截掉右侧 Boss；抓帧脚本先 `SetProcessDpiAwareness(2)` 才得到完整 2562×1440。
- 直接 HTTP 出牌在本环境使用 `card_index`，不是 `card_cid`；连续出牌要等新 state 可行动，不能沿用上一下标或在动作未稳定时重发。

**验证：** 实机前六张「打击」各 8 点并扣层 7→1，第七张触发黑场碎裂并造成 18 点，Boss 202→184、能力移除、背景恢复；Instant 模式仍完整结算且无残留。详见 `docs/测试报告/七拳碎海特效音效测试_2026-12-26-06-09-57.md`。

**方案来源：** 用户提供的卡图与演示视频；原版 `CardModel.Play`、`Hook.BeforeCardPlayed`、`AfterCardPlayed` 调度顺序；项目 `RuZhaoLuChenXiScreenFx` 的背景还原方式与既有演出导演模式；构建与实机抓帧验证。
