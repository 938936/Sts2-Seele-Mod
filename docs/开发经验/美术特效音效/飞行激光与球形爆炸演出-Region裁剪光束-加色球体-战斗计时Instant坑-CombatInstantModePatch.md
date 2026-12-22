# 飞行激光 + 球形爆炸演出：区域裁剪光束、加色球体，以及"战斗计时被强制 Instant"的坑

**需求**：「化虚为实」打出时播放音效 1；从角色模型右侧中部射出一束白色柔光激光，0.6s 后命中目标模型中心；命中瞬间停掉音效 1、播放音效 2、在目标中心生成球形爆炸并同时结算伤害；伤害后 0.6s 内淡出；动画被打断不得残留。

**素材**

- 爆炸球只有一张 AI 图（Meowa `image-2.5` detailed 1K 1:1，纯黑底，5 积分），后处理用 `tools/vfx/make_hua_xu_wei_shi.py`：
  - `hua_xu_wei_shi_orb.png`：alpha = `luma^0.78`（黑底自然透明），按 alpha 阈值裁边；
  - `hua_xu_wei_shi_orb_bloom.png`：同一张图 + 96px 加边 + `GaussianBlur(26)`，几何与球体对齐，运行时加色叠加当柔光；
  - `hua_xu_wei_shi_beam.png`：**本地 PIL 生成**的横向高斯光束条（核心 σ≈3、内层 σ≈13、外层 σ≈46），沿 X 均匀，免费且比生成图更可控。
- 音效直接用用户给的 wav（44100/16bit/双声道），放 `Selee/audio/`，Godot 自动生成 `.import`（`compress/mode=0` 走 PCM）。

**光束怎么"射出去"**（`HuaXuWeiShiBeamVfx`）

- 一个 `Node2D` 放在起点并 `Rotation = (target-origin).Angle()`，子节点 `Sprite2D`：
  `RegionEnabled = true`、`Centered = false`、`Offset = (0, -texH/2)`、`Scale = (length/texW, height/texH)`。
- 因为纹理沿 X 是均匀的，**改 `RegionRect` 宽度就等于改光束长度**，左端天然锚在枪口，不需要 tween 位置 + 缩放两条轨道。
- `_Process` 里按 `_elapsed / travel` 线性推进（激光匀速最像激光），末端再挂一张 `liang_zi_aura` 当头灯随进度移动 → 读起来是"光向前推进"而不是"一根线慢慢变长"。
- 叠两层同纹理（宽 172px 的柔光层 + 34% 宽的高亮芯层）+ 枪口光斑，就是"白色激光 + 柔光边缘"，全程 Additive。

**爆炸怎么"一帧炸开"**（`HuaXuWeiShiBurstVfx`）

- 三层加色：orb（0.3→1 缩放，Expo/Out 0.10s）、bloom（更大更淡）、flash（`liang_zi_aura` 白闪 0.12s）。
- 时间轴固定 0.10 展开 + 0.05 停留 + 0.45 淡出 = **0.60s**，与卡牌等待的 0.6s 对齐；白闪单独更短（0.13s），否则球体细节会被洗白。
- 白闪一开始写成 0.18s / 1.15 倍时，命中帧整块糊成白色，球体要 0.15s 后才看得出来；缩到 0.12s / 0.95 后立刻能看清球体。

**时序与打断**

- 卡牌先等飞行（0.6s），再 `DamageCmd.Attack(...).BeforeDamage(() => { presentation.Impact(); return Task.CompletedTask; })`，保证"爆炸生成"和"伤害结算"同一帧；`WithAttackerAnim(null, 0f)` + `WithHitFx(null)` 关掉默认挥砍动画/音效和斩击火花，避免和自定义演出打架。
- 演出节点挂在 `NCombatRoom.CombatVfxContainer`；卡牌 `finally` 调 `Abort()`（未命中就截断音效 + 淡出光束 + 释放），节点另有 `_Process` 20s 自毁兜底，房间销毁时随房间一起释放。
- 实测飞行途中 `kill all` 结束战斗，胜利界面无任何残留（`docs/测试报告/化虚为实特效音效测试_2026-12-11-17-48-45.md`）。

**关于计时：Instant 是游戏机制，不要绕过**

- 上一版曾发现：`BeforeDamage` 里 `Cmd.Wait(0.6f)` 在实机里 0ms 返回，激光瞬间打满（`CombatSolver` 的 `CombatInstantModePatch` 会把 Combat/Commands 命名空间内对 `PrefsSave.FastMode` 的读取改写成 `Instant`，`Cmd.Wait` 正好在这些命名空间里）。
- 当时的做法是把演出计时改成 `GetTree().CreateTimer(...)` 强行固定时长——**这是错的**：Instant 就是用来跳过动画做快速测试/自动部署的，演出不能绕开它。
- 最终实现：飞行与淡出都回到 `await Cmd.Wait(...)`，玩家/工具选择 Instant 时动画如预期被压缩；只在 `TestMode.IsOn` / 房间为空时不生成演出（`Create` 返回 null）。代价是：开着「Instant 部署」的求解器配置下手动出牌也看不到完整演出，需要看演出时把 CombatSolver 的部署速度切回跟随游戏。

**素材与预算**：Meowa 实际 5/25 积分（1 张球体，一次成功）；其余全部本地 PIL 生成/派生，Updream 未使用。

**验证**：`dotnet build` + `dotnet publish -c Debug`，非 Instant 模式实测 0.60s 命中、伤害 32（12+20）、2 层量子坍缩、约 0.6s 淡出、飞行途中 `kill all` 无残留；Instant 模式下动画如预期被跳过，伤害与能力照常结算。
