# 卡牌自定义特效与音效（代码生成VFX节点 + BaseLib ModAudio）

**用户需求：** 给「诞生=终末」加演示效果：打出时一道淡蓝色刀光横扫所有敌人，若存在量子坍缩敌人则延迟后在其身上出现 X 型刀光并失去生命值；横扫与失去生命值各配一个斩击音效。

**实现方案：**

1. **VFX 不必做成 `.tscn`**：继承 `Node2D` 写纯 C# 节点，在 `_Ready()` 里动态创建 `Sprite2D`，用 `CreateTween()` 做位移/缩放/透明度动画，动画结束 `QueueFreeSafely()` 自销毁。`SeleeCode/Vfx/DanShengSweepVfx.cs`、`DanShengCrossSlashVfx.cs` 即此模式。
2. **黑底素材 + Additive 混合**：AI 生成刀光时要求“纯黑背景 + 淡蓝色发光刀光”，再给 `Sprite2D.Material` 设置 `new CanvasItemMaterial { BlendMode = CanvasItemMaterial.BlendModeEnum.Add }`，黑底会自然变透明，发光边缘叠加效果最好；即使生图工具不支持透明通道也可用。
3. **挂载位置**：横扫用敌方所有可命中怪物的 `NCreature.VfxSpawnPosition` 计算包围范围，`NCombatRoom.Instance.CombatVfxContainer.AddChildSafely(node)`；单敌 X 刀光用 `enemy.GetCreatureNode().VfxSpawnPosition`，同样挂到 `CombatVfxContainer`（该容器 `ZIndex=-9`，位于战斗场景之上）。
   - 刀光长度和终点必须按最右敌人计算，不能写死屏幕宽度：`endRight = min(maxEnemyX + 90, max(viewportRight - 80, maxEnemyX + 20))`，节点最终中心为 `endRight - bladeWidth/2`，动画从 `startOffset = (minEnemyX - 120) - endRight` 移动到 `0`。否则刀光会越过最右侧怪物、伸出屏幕。
4. **时序对齐**：`AttackCommand.BeforeDamage(async () => { 播放横扫 + 音效; await Cmd.Wait(0.14f); })` 让刀光与伤害数字同时出现，而不是在 `OnPlay` 开头播放（那会早于攻击动画和命中）。第二段 `await Cmd.Wait(0.26f)` 后再生成 X 刀光、播放出血音效、`await Cmd.Wait(0.08f)` 后调用 `CreatureCmd.Damage`。
5. **自定义音效走 BaseLib**：`new AutoModAudio(MainFile.ResPath + "/audio")`，音频文件放 `Selee/audio/*.mp3`，`PlaySfx("文件名.mp3", volume: -2f, pitchVariation: 0.035f)`；BaseLib 会按 `NCombatRoom` 挂载播放器、自动处理 SFX 音量与播放器池。
6. **安全兜底**：所有 VFX 入口先判 `TestMode.IsOn` 和 `NCombatRoom.Instance == null`，避免测试模式/求解器模拟/无战斗场景时创建节点；音效同样判 `TestMode.IsOn`。求解器只镜像 `OnPlay` 的数值逻辑，不执行本模组的 `OnPlay`，因此不会重复播放。
7. **素材与导入**：Meowa 生成时用 `--remove-bg standard` 得到带 alpha 的 PNG；再用 PIL 按 alpha 阈值裁掉透明边并留 16px 边距。新增 PNG/MP3 后必须 `godot --headless --import` 生成 `.import`，再 `dotnet publish -c Debug` 才会进 PCK。

**验证：** 实机（存档1，BOSS 瀑布巨兽）打出「诞生=终末」：截图可见淡蓝色刀光横扫全屏，约 0.3s 后敌人身上出现 X 型刀光并溅出红色血滴，敌人 250 → 214（9×1.25 直伤 11 + 10% 最大生命 25）；`godot.log` 无贴图/音效/动画报错，BaseLib 日志出现 `Creating new player for Sfx`。

**方案来源：** 阅读 `sts2_src/src/Core/Commands/VfxCmd.cs`、`Nodes/Vfx/NBigSlashVfx.cs`、`NThinSliceVfx.cs`、`Commands/Builders/AttackCommand.cs`（`BeforeDamage`/`WithHitVfxNode` 时序）与 BaseLib `Audio/ModAudio.cs`、`AutoModAudio`；用 Meowa image-2.5 / sfx-generate 生成素材；实机截图与日志验证。

---

> 案例：春风化雨（2026-12-22）

**用户需求：** 参考卡图（希儿举着发光法杖站在雨中草地上）与卡牌效果（获得格挡与星环能级），为「春风化雨」添加 1–2 秒的音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材分工**：Meowa `image-2.5` detailed 1K 1:1 生成一张纯黑底绿→青发光 S 形风带（5 积分，`tools/vfx/source/chun_feng_wind_raw.png`），`tools/vfx/make_chun_feng_hua_yu.py` 本地裁边并派生 `chun_feng_wind.png` / `chun_feng_wind_bloom.png`（黑底直接当加色素材，RGB 不变），同时用 PIL/numpy 本地画雨滴、叶片（茎在底边中点）、四角星屑（0 积分）。音效用 Meowa `audio sfx-generate` 各 2 秒（风+雨 4 积分、祝福水铃 4 积分，共 13/25 积分；Updream 未使用）。
- **结构**：`ChunFengHuaYuPresentation : Node2D` 挂在 `CombatVfxContainer`，`GlobalPosition = caster.VfxSpawnPosition`；后层风带 + 柔光挂 `BackCombatVfxContainer`（单独保存 `_backRoot`，`Finish/Abort` 时显式释放），前层镜像风带、雨滴与飘叶粒子挂在导演自身（`Node2D` 子节点坐标即相对角色中心）。`ChunFengHuaYuImpactVfx : Node2D` 在 0.55s 祝福帧生成：径向闪光、两层圆形光环、脚边两圈椭圆涟漪、7 株三叶新芽（`Sprite2D.Offset = (0, -贴图高/2)` 让茎基做轴）、星屑/水珠/叶片粒子。整段 `TotalSeconds = 1.6f`，0.55s 时同帧播水铃并结算格挡/星环能级，`WaitFinishAsync` 用导演时钟 `_finished` 与 `Cmd.Wait` 兜底，`finally` 调 `Abort()`。
- **音效**：`SeleeAudio.PlayChunFengWind()` 返回 `AudioStreamPlayer?` 供打断时 `StopSfx`；`PlayChunFengBless()` 在祝福帧播放。
- **加色素材的亮度控制**：AI 风带本身高光接近白色，Additive + bloom 再叠加角色自身的施法光和格挡护盾会直接过曝。首版抓帧角色被洗白；最终把后层风带峰值 alpha 降到 0.52、bloom 0.18、柔光 0.24，前层风带 0.24 / bloom 0.10，命中闪光 0.38、柔光 0.16，星屑 14 个且缩小，新芽尺寸约 0.7 倍，画面才有层次。
- **抓帧方法**：`sts2-agent` 的 `/action` POST 会等 `OnPlay` 的 `Cmd.Wait` 全部结束才返回，必须像镰刀案例那样用后台线程 POST `play_card`、主线程同时 `PrintWindow` 抓帧；本机 2562×1440 窗口 PrintWindow 约 2–4 FPS，1.6s 演出只能抓到 0.5s 间隔的 3–4 帧，但足以覆盖风带、祝福帧和淡出。首版与调参后各抓一轮对比。

**踩过的坑：**

1. `Presentation` 若继承 `Node` 就没有 `GlobalPosition`，子 `Sprite2D` 的坐标会落到容器原点；继承 `Node2D` 并把 `GlobalPosition` 设为角色中心，前层子节点直接用相对坐标最稳。
2. 新芽叶片的缩放不要既乘在叶子 Sprite 上又乘在父 `Node2D` 的目标缩放上，否则尺寸平方级放大。
3. `godot --headless --import` 首次导入新 MP3 可能超过 3 分钟并在 shell 中提前返回；确认 `.import` 生成、Godot 进程退出后再构建。游戏运行时 `dotnet publish` 会因 `Selee.dll` 被锁定失败，需先 `save_and_quit` 并结束 `SlayTheSpire2` 进程。
4. 出牌动作进行中控制台 `run_console_command` 返回 409，无法用 `kill all` 在普通出牌中途制造打断；Instant 路径可验证提前释放，其余打断依赖 `finally/Abort` 与容器释放。

**验证：** 实机 `SEAPUNK_NORMAL`：普通速度抓帧确认 0.51s 风带环绕、1.04s 光环/涟漪/新芽/雨滴与护盾同帧、1.61s 淡出、2.06s 无残留；格挡 0→11、星环能级 15+20=35；Instant 模式 152ms 完成并触发星环爆发；`godot.log` 无缺贴图/音频报错且有 `Creating new player for Sfx`。测试报告：`docs/测试报告/春风化雨特效音效测试_2026-12-22-21-53-50.md`。

---

> 案例：量子化（2026-12-22，2026-12-23 修订为轨道光带版）

**用户需求：** 参考卡图（Q 版希儿被蓝青色半透明丝带与星屑环绕）与卡牌效果（获得格挡 + 量子叠加），为「量子化」添加 0.8–1.5 秒的音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。**后续反馈：** 初版丝带形状与「春风化雨」过于相似，要求做出区分。

**最终方案（轨道光带版）：**

- **概念**：「原子轨道叠加 → 量子化锁闭 → 晶格护盾」。0–0.52s 三条不同倾角/半径/颜色的闭合椭圆轨道围绕角色展开并加速旋转，每条轨道由淡色轨道线 + 宽柔光/短亮芯双层彗尾弧 + 沿轨道运行的方形量子位“电子”组成；同时 26 个方形量子位顺时针弹出成环，脚下升起方形像素尘，青色与紫色两个错位六边形（叠加态）反向旋转并逐渐对齐。0.52s 卡牌结算格挡/量子叠加的同一帧，轨道整体外扩增亮，六边形晶格护盾锁定，冲击环扩散，方形量子位向外爆散；0.52–1.30s 护盾短暂保持后与轨道、量子位环一起消散，1.30s 完全结束（导演多留 0.18s 收尾）。
- **与「春风化雨」的区分（修订重点）**：彻底删除 AI 丝带贴图与前后镜像飘带逻辑；「春风化雨」是 S 形飘带 + 雨滴/涟漪/新芽，「量子化」改为三条几何椭圆轨道 + 方形数据单元 + 六边形晶格，轮廓是“原子轨道玫瑰线”而非 S 形，运动是沿闭合轨道高速绕行而非从外向内卷动。
- **轨道分层与前后遮挡**：每条轨道用 `Line2D` 在 `_Process` 里按当前相位重建：淡色完整椭圆放 `BackCombatVfxContainer`（后层），下半圈再在前景画一条略亮的轨道线；彗尾弧按相对椭圆中心的 `rel.Y <= 0` 拆成后层/前景两段；量子位头也各有一份后层/前景精灵，按 `rel.Y` 切换可见。这样轨道上半被角色挡住、下半压在角色前面，形成环绕感。轨道不整体旋转，只有彗尾相位与倾角微动，避免“前后半圈”随旋转错位。
- **素材分工**：初版曾用 Meowa `image-2.5` 生成蓝青丝带（5 积分），修订后已删除丝带贴图与 `process_ribbon`，不再使用；`tools/vfx/make_liang_zi_hua.py` 只用 PIL 本地画 64×64 实心/空心方形量子位 `liang_zi_hua_qubit.png` / `liang_zi_hua_qubit_hollow.png`（0 积分），轨道、护盾、冲击环全部 C# 程序化绘制。
- **音效**：Meowa `audio sfx-generate` 生成 2 秒“上升数字微光”与 2 秒“水晶钟锁闭”两段原始素材（各 4 积分）。`make_liang_zi_hua.py` 用 miniaudio 解码后本地合成混音：取上升段 0–0.56s（增益 1.35），在 0.52s 叠入锁闭段，并叠加本地合成的 130→520Hz 上升正弦体、120→52Hz 低频冲击、4ms 噪声“锁定”点击、E6/B6/E7/G#7 水晶钟分音与尾部星屑 ping，最终 1.30s、峰值 0.86、首尾淡入淡出，写为 `Selee/audio/liang_zi_hua.wav`（PCM）。单文件整段播放，打断时 `SeleeAudio.StopSfx` 直接停。
- **结构**：`LiangZiHuaPresentation : Node2D`（导演，挂 `CombatVfxContainer`）负责 1.30s 时钟、SFX 与打断；`LiangZiHuaVfx : Node2D` 用 `_Process` 手动时间轴驱动全部视觉，`Impact()` 由卡牌在格挡/能力结算前调用。后层（柔光、轨道上半）挂在 `_backRoot`（`BackCombatVfxContainer`，`_ExitTree` 释放），前层挂 VFX 节点。
- **时序**：`ImpactSeconds = 0.52f`、`TotalSeconds = 1.30f`；卡牌 `OnPlay` 先 `WaitBuildAsync()`（`Cmd.Wait(0.52)`）→ `presentation?.Impact()` → `CreatureCmd.GainBlock` / `PowerCmd.Apply` → `WaitFinishAsync()`（`Task.WhenAny(_finished.Task, Cmd.Wait(剩余+0.08))`），`finally { presentation?.Abort(); }`。Instant 模式下 `Cmd.Wait` 立即返回，`Abort()` 停音效并释放节点。
- **亮度控制**：轨道线 alpha 约 0.22、彗尾柔光 0.26、亮芯 0.95（线宽 7.5 / 2.2）、柔光底 0.18（命中 +0.08）、命中闪光 0.30、冲击环 0.85、护盾外六边形线宽 5.2 + 内层 2.4；抓帧确认角色层次清晰，未出现过曝洗白。

**踩过的坑：**

1. 本机 2562×1440 下 `PrintWindow` 约 0.53–0.9s/帧，1.3s 演出只能抓到 3–4 帧。可通过调整后台触发延迟让关键帧落在命中前/命中后：延迟 0.35s 时帧落在 play +0.54/+1.19/+1.93s；延迟 0.65s 时落在 +0.47/+1.19/+1.93s，正好覆盖“轨道展开完成”和“护盾锁定后”。
2. 若临时改 `ImpactSeconds/TotalSeconds` 做慢速调试，VFX 内 Impact 后的子时间段（`Step(ie, 0.36f, 0.78f)` 等）以及按绝对时间 `t` 写的淡出（`Step(t, 0.86f, TotalSeconds)`）不会自动同比放大，轨道甚至可能在命中前就开始淡出；慢速只适合看起手/命中瞬间，真实时长必须单独复测。
3. Meowa `--out` 指定的路径不会直接作为输出文件，实际文件落在 `tools/vfx/source/<job 目录>/01_primary.*`；生成后需复制到稳定的 `*_raw.*` 文件名并清理 job 目录。
4. `AddChildSafely` 是扩展方法，在类内部必须写成 `this.AddChildSafely(...)`，直接写 `AddChildSafely(...)` 编译报 CS0103。
5. 测试环境启动后游戏设置里 Selee 与 Selee.SolverCompat 处于禁用状态（日志 `Skipping loading mod Selee, it is set to disabled in settings`），角色选择界面看不到希儿；需先退出游戏、备份并临时把 `settings.save` 里两个 mod 的 `is_enabled` 设为 `true`，测试结束再恢复原设置并清理 `STS2_ENABLE_DEBUG_ACTIONS`。
6. 不要把控制台 `solver speed instant` 与 `act play_card` 放在同一并行工具调用块：两者执行顺序不确定，本次出牌先按普通速度跑完（1339ms）；必须先等 `solver status` 确认 `speed=instant` 再单独出牌（之后实测 64ms）。

**验证（轨道光带版）：** 实机 `SEAPUNK_NORMAL`：普通速度第一次 `play_card` HTTP 耗时 1.42s（含 1.30s 演出），+0.54s 见三条原子轨道光带/量子位环/错位叠加六边形，+1.19s 见晶格护盾/轨道/量子位爆散与「量子叠加」飘字，+1.93s 无残留；第二次普通出牌 1.46s，+0.47s 清晰可见命中前三条倾斜椭圆轨道与彗尾弧，+1.19s 护盾，+1.93s 无残留。第一次格挡 0→7、量子叠加 3→5、能量 3→2；第二次 7→14、5→7、2→1；第三次普通速度 14→21、7→9、1→0；Instant 模式 64ms，格挡 21→28、量子叠加 9→11、能量 3→2，截图无残留。`godot.log` 有 `Creating new player for Sfx`，无缺贴图/音频/Tween 报错；PCK 848 个条目，已无 `liang_zi_hua_ribbon.png`。测试报告：`docs/测试报告/量子化轨道版特效音效测试_2026-12-23-09-54-03.md`（初版记录：`docs/测试报告/量子化特效音效测试_2026-12-22-23-50-00.md`）。预算：Meowa 实际 13/25 积分（丝带初版 5，已弃用 + 两段音效 4+4）；Updream 0/200。

---

> 案例：暗潮（2026-12-23）

**用户需求：** 参考卡图（四颗带月牙弧与放射尖刺的绯红旋转能量环）与卡牌效果（失去 2 点生命，对随机敌人造成 3 点伤害 5 次），为「暗潮」添加音效和特效，**需要有弹射效果**；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材（Updream 0 / Meowa 4）**：能量环直接取自卡图右下角完整的一颗（`an_chao.png` 裁剪 `(1206, 946, 1926, 1666)`，四周补 80px 黑边到 880×880），黑底保留、Additive 叠加；`tools/vfx/make_an_chao.py` 用同一布局高斯模糊派生 `an_chao_orb_bloom.png`，用 numpy 本地画 `an_chao_impact.png`（白热核心 + 绯红放射尖刺 + 两道细长十字光）。音效 Meowa `audio sfx-generate` 各 1 秒：`an_chao_launch.mp3`（旋转能量环发射/弹射 whoosh）2 积分、`an_chao_hit.mp3`（沉闷冲击 + 金属共振）2 积分。
- **结构**：`AnChaoPresentation : Node` 挂 `CombatVfxContainer` 做导演；`AnChaoOrbVfx` 复用**同一颗**能量环（Additive 核心 + 同布局 bloom + 4 个历史残影 + 4 层加色 `Line2D` 渐细拖尾，宽度固定 `OrbWidth = 196`）；`AnChaoImpactVfx` 每次命中生成绯红爆闪 + 两层扩散冲击环 + 11 根径向火花（固定尺寸，不随敌人 Hitbox 缩放）。
- **单颗弹射物与 5 段随机目标对齐**：卡牌保留 `WithHitCount(5)` / `TargetingRandomOpponents` 不动，`.WithHitFx()` 去掉原版斩击火花，`.WithHitVfxNode(target => { presentation ??= AnChaoPresentation.Create(Owner.Creature); presentation.NextBounce(target); return null; })` 每段捕获真实随机目标并让能量环从上一命中点出发；`.BeforeDamage(async () => { await presentation.WaitBounceAsync(); presentation.Impact(); })` 等 `Cmd.Wait(0.12f)` 后命中，`Impact()` 与伤害同帧。`finally { presentation?.Complete(); }`：最后一段已命中则淡出，未命中（打断/Instant 提前结束）则 `Abort()` 停 whoosh 并快速溶解；`FreeAfter` 对“尚未入树”的 Instant 情况直接 `QueueFreeSafely`。
- **弧线弹射**：每段用二次贝塞尔 `from → control → to`，`control = 中点 + upPerp * clamp(dist*0.24, 72, 155) * sign`，`sign` 按弹射序号正负交替，使弧线上下交替；`upPerp` 取指向屏幕上方的垂线。同一目标（单敌）时 `dist < 40`，固定向上/向下 150px 绕出再落回，仍能看出循环弹射。`from` 初始取施法者 `Hitbox` 右侧 78%、高度 46% 处（右手），之后更新为上一次实际命中点。
- **音效节奏**：第一段 `PlayAnChaoLaunch()`（-2dB），后续每段 `PlayAnChaoBounce()`（同素材 -6.5dB、pitchVariation 0.10），新 whoosh 开始前 `StopSfx` 上一段；`Impact()` 再停 whoosh 并播 `PlayAnChaoHit()`（-2.5dB），避免 1 秒素材在 0.2 秒节奏里叠成一团。
- **踩过的坑：** ① `CombatVfxContainer` 自身 z 已在战斗场景之上，子节点再设负 `ZIndex`（`-1/-2`）会继续下叠到场景后面，导致拖尾、残影、bloom 全不可见；去掉负 `ZIndex`，靠 `AddChild` 顺序（拖尾→残影→bloom→核心）分层。② 拖尾历史列表用 `Add` 追加到末尾，但采样代码把下标 0 当最新，`oldestAge` 恒为 0、可见性恒 false；改为 `Insert(0, ...)` 保持“新→旧”。`Line2D` 用 `ClearPoints()/AddPoint()` 重建点列（与 `KuaGuoHeiYeSlashVfx` 一致），点坐标要减去能量环当前 `GlobalPosition`。③ 本机抓帧脚本必须先 `SetProcessDpiAwareness(2)` 再 `PrintWindow`，否则窗口被当成 1708×960 且约 1.3s/帧；DPI 感知后为 2562×1440、约 0.04s/帧，用 numpy 转 RGB + PIL JPEG 可达 15–18 FPS。

**验证：** 实机存档 1：多敌 `EXOSKELETONS_NORMAL` 普通速度抓帧可见能量环从希儿右手射出，拖尾/残影沿上下交替弧线在 4 个敌人间弹射 5 次，每次命中爆闪 + 双层冲击环 + 火花；玩家 70→68，敌人 27/29/30/26→24/26/27/20。单敌 `WATERFALL_GIANT_BOSS` 固定大小循环弹射，5 次伤害数字均为 3。`solver speed instant` 85ms 完成，HP 68→66、敌人总伤害 15，无 Tween/节点/资源报错。`godot.log` 有 `Creating new player for Sfx`，无缺贴图/异常；PCK 878 个条目含全部新资源。测试报告：`docs/测试报告/暗潮特效音效测试_2026-12-23-13-16-07.md`。预算：Meowa 实际 4/25 积分（2+2）；Updream 0/200。

**修订（2026-12-23，动画加速）：** 按反馈将 `AnChaoPresentation.BounceSeconds` 由 0.20 改为 **0.12**，`AnChaoOrbVfx` 的 `TrailLifeSeconds` 0.22→0.16、残影采样 0.030/0.065/0.100/0.140→0.020/0.045/0.070/0.095。复测多敌 `EXOSKELETONS_NORMAL`：约 1.2s 内完成 5 段弹射（HTTP 出牌返回约 1.98s，含攻击动作），拖尾与残影仍完整；玩家 70→68，敌人 28/30/29/27→25/27/26/21；`godot.log` 无异常。

**方案来源：** 卡图直接裁剪 + numpy/PIL 本地派生（`tools/vfx/make_an_chao.py`）；Meowa `audio sfx-generate`；`AttackCommand.ExecuteInternal` 中 `WithHitVfxNode` 在每段随机目标确定后调用、`BeforeDamage` 在伤害前调用的时序（同 `docs/开发经验/美术特效音效/多段随机攻击每颗流星-WithHitVfxNode捕获随机目标-不要改WithHitCount-global_position.md`）；实机抓帧与日志验证。

---

> 案例：幻蝶涟漪（2026-12-23）

**用户需求：** 参考卡图（希儿在深蓝星夜中放出金白色能量斩，右侧是巨大的半透明冰蓝蝶翼）与卡牌效果（造成 10 点伤害；叠加：抽 2 张牌），为「幻蝶涟漪」添加音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材（Updream 20 / Meowa 11）**：Updream `qwen-image-3.0-pro` 1:1 1K 生成纯黑底完整冰蓝半透明幻蝶（20 积分，`tools/vfx/source/huan_die_wing_raw.png`）；Meowa `image-2.5` detailed 1K 16:9 生成纯黑底金白色能量斩（5 积分，`huan_die_slash_raw.png`）；`tools/vfx/make_huan_die_lian_yi.py` 用亮度转 alpha + 同布局高斯模糊派生 `huan_die_wing.png` / `huan_die_wing_bloom.png` / `huan_die_slash.png` / `huan_die_slash_bloom.png`，并用 numpy 本地画 `huan_die_impact.png`（白热金芯 + 冰蓝外晕 + 放射尖刺）与 `huan_die_spark.png`（四角星屑）。音效 Meowa `audio sfx-generate` 各 1 秒：`huan_die_slash.mp3`（蝶翼扑动 + 金白斩击 whoosh）、`huan_die_impact.mp3`（水晶感金白爆闪）、`huan_die_ripple.mp3`（水滴涟漪铃音），共 6 积分。新贴图在 `.import` 中开 `mipmaps/generate=true` 后重新 import。
- **两阶段结构**：`HuanDieLianYiPresentation : Node` 挂 `CombatVfxContainer` 做导演；`HuanDieLianYiCastVfx`（起手 0.30s：小幻蝶 + 金白斩击沿微上拱的二次贝塞尔从希儿右手飞向目标，斩击领先 24px，幻蝶用 `scale.x` 扇翅 + 星屑拖尾）；目标身后的巨大蝶翼（固定宽 560px）挂在 `BackCombatVfxContainer` 的独立 `_backRoot` 上，在 0.07–0.30s 从 `scale.x=0.12` 用 `Back/EaseOut` 展开，命中帧后淡出；`HuanDieLianYiImpactVfx`（命中帧：双层金白/冰蓝径向闪光、淡出的金白斩击回响、三圈椭圆 `Line2D` 水涟漪、圆形光环、12 根金/蓝径向火花、26 个星屑粒子）；`HuanDieLianYiRippleVfx`（仅叠加触发：第二圈冰蓝/金白椭圆涟漪 + 两只 96px/80px 小幻蝶沿上下两条贝塞尔弧线飞回希儿手边，带拖尾和到达柔光）。
- **时序与自时钟**：`ImpactSeconds = 0.30f`、`AftermathSeconds = 0.36f`、`RippleSeconds = 0.42f`。卡牌 `OnPlay`：`WaitCastAsync()`（`Cmd.Wait(0.30)`）→ `DamageCmd.Attack(...).WithHitFx().BeforeDamage(() => presentation?.Impact())`（命中帧 `StopSfx` 施法音 + 播命中音 + 生成 ImpactVfx + 开始淡出蝶翼）→ 若存在量子叠加则 `RippleDraw()`（生成 RippleVfx + 播涟漪音）→ `CardPileCmd.Draw` / `SeleeHook.AfterDieJiaTrigger` → `WaitRippleAsync()`；否则 `WaitAftermathAsync()`；`finally { presentation?.Abort(); }`。`WaitAftermathAsync` / `WaitRippleAsync` 用导演 `_Process` 时钟的 `_aftermathEndsAt` / `_rippleEndsAt` + `TaskCompletionSource` 与 `Cmd.Wait(剩余 + 0.05)` 兜底（同 `ChunFengHuaYuPresentation`），因此抽牌动画本身的耗时会吃掉等待时间，不会在抽牌结束后再干等 0.42s；`Impact()` 在 `!IsInsideTree()`（Instant 模式）时直接 `Finish()`，不创建节点/不播音效。
- **音效**：`SeleeAudio.PlayHuanDieCast()`（-2.5dB，返回 `AudioStreamPlayer?` 供命中帧 `StopSfx`）、`PlayHuanDieImpact()`（-1dB）、`PlayHuanDieRipple()`（-2dB），均带轻微 `pitchVariation`。

**踩过的坑：**

1. Updream `qwen-image-3.0-pro` 长提示词（含 "wing root at the left edge / no left wing / no character..." 等）首次请求 `INTERNAL_ERROR`（不计费），改用短句 "A single translucent ice-blue butterfly wing, glowing white-blue outline, ethereal anime game VFX asset, pure black background, no text" 复用同一节点重试即成功，且生成的是完整对称双翼，可直接用作 `scale.x` 展开的整只幻蝶。
2. `sts2-agent` 的 HTTP `/action` 对指向性卡牌 `play_card` 必须同时带 `card_index` 与 `target_index`；只传 `card_index` 会返回 409，容易误判为出牌被阻塞。
3. 目标身后的巨大蝶翼若挂 `CombatVfxContainer` 会盖住目标并洗白；挂 `BackCombatVfxContainer` 后目标保持在蝶翼前方，斩击/爆闪在 `CombatVfxContainer` 中压在目标前面，层次与卡图一致。
4. 回程小幻蝶从目标飞向希儿，途中会被中央的出牌预览遮挡一部分；两只幻蝶走上下两条不同弧线（一上一下）并带星屑拖尾，仍能在预览两侧辨认，且 `RippleSeconds` 结束即导演可收尾。

**验证：** 实机存档 1：多敌 `EXOSKELETONS_NORMAL` 普通速度抓帧确认起手幻蝶 + 金白斩击飞行、目标身后蝶翼展开、命中帧金白爆闪/椭圆涟漪/金色斩击回响/火花、叠加时第二圈涟漪与两只回程小幻蝶；能量 6→5、量子叠加 3→2、手牌 6→7、目标 30→21（外骨骼虫难杀上限 9）。清空量子叠加后复测：不出现第二圈涟漪和回程小幻蝶，手牌 6→5（不抽牌）、目标 30→21。`solver speed instant` 约 200ms 完成，数值正确、无报错。单敌 `WATERFALL_GIANT_BOSS`：蝶翼固定 560px 不随 BOSS 放大，BOSS 250→240、量子叠加 3→2、手牌 6→7。`godot.log` 有 `Creating new player for Sfx`，无缺贴图/音频/异常；`dotnet publish -c Debug` 校验通过，PCK 900 个条目含全部新资源。测试报告：`docs/测试报告/幻蝶涟漪特效音效测试_2026-12-23-15-51-04.md`。预算：Updream 实际 20/200；Meowa 实际 11/25。

**方案来源：** 卡图元素拆解 + Updream/Meowa 生成主体素材 + PIL/numpy 本地派生（`tools/vfx/make_huan_die_lian_yi.py`）；导演/自时钟等待复用 `docs/开发经验/美术特效音效/卡牌演出式全屏动画-只压暗BgContainer-等音效播完-水晶碎片-Polygon2D-Line2D.md` 与 `ChunFengHuaYuPresentation` 的 `Task.WhenAny(_finished, Cmd.Wait(剩余))` 模式；`BackCombatVfxContainer` 分层同 `docs/开发经验/美术特效音效/屏幕中央展开光翼特效-AI单图+程序化分层-BackCombatVfxContainer-延迟施加能力-Cmd.Wait.md`；实机抓帧与日志验证。

---

> 案例：飞漾涤痕（2026-12-23）

**用户需求：** 参考卡图（希儿在深蓝星夜中挥出青白水波新月斩，画面有巨大弧光与飞散水滴）与卡牌效果（造成 7 点伤害 3 次；每发动一次共鸣攻击本场耗能减 1），为「飞漾涤痕」添加音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材（Updream 0 / Meowa 13）**：Meowa `image-2.5` detailed 1K 16:9 生成纯黑底「青白色水波新月斩」（5 积分，`tools/vfx/source/fei_yang_wave_raw.png`，弧形朝下、两端收尖，带水流丝带与水珠）。`tools/vfx/make_feiyang_dihen.py` 用亮度转 alpha + 同布局高斯模糊派生 `fei_yang_wave.png` / `fei_yang_wave_bloom.png`，并用 numpy 本地画 `fei_yang_impact.png`（白热核心 + 青蓝放射尖刺 + 斜向光条）、`fei_yang_drop.png`（水滴）、`fei_yang_spark.png`（四角菱形星屑）。音效 Meowa `audio sfx-generate`：`fei_yang_cast.mp3`（1s 手部水光蓄势 + 出刃，2 积分）、`fei_yang_hit.mp3`（1s 水刃斩击命中，2 积分）、`fei_yang_finish.mp3`（2s 涤荡巨浪终结，4 积分）。新贴图 `.import` 开 `mipmaps/generate=true` 后重新 import。
- **三段水波与卡牌多段攻击对齐**：卡牌保留 `WithHitCount(3)` 不变，`.WithHitFx()` 去掉原版斩击火花；`.WithHitVfxNode(target => { presentation?.BeginWave(target); return null; })` 每段开始时按命中序号配置水波（0 右下斜斩、1 右上反斜斩、2 及以上为更宽的终结巨浪），`.BeforeDamage(async () => { await presentation.WaitWaveAsync(); presentation.Impact(); })` 等 `Cmd.Wait(0.16f)` 后触发命中特效/音效并紧接结算伤害；`OnPlay` 开头先 `WaitCastAsync()`（`Cmd.Wait(0.14f)`）放手部涟漪，最后 `WaitAfterglowAsync()`（`Cmd.Wait(0.34f)`），`finally { presentation?.Complete(); }` 区分“已命中→淡出”与“中途打断→Abort”。
- **结构**：`FeiYangDiHenPresentation : Node` 挂 `CombatVfxContainer` 做导演，负责起手手部微光 + 两圈椭圆涟漪、施法音、三段水波、命中与收尾；`FeiYangDiHenWaveVfx : Node2D` 用二次贝塞尔弧线飞行（三层加色 `Line2D` 拖尾 + 水波核心/bloom，固定宽 600px，终结 820px），`Arrive(point)` 时把水波在目标处压扁拉长（`scale → (1.16, 0.42)`）做残影；`FeiYangDiHenImpactVfx : Node2D` 生成青白爆闪、水波残影、椭圆涟漪、径向光条、水滴与星屑粒子（普通 2 圈涟漪，终结 4 圈 + 圆形光环 + 第二道残影，尺寸全部固定，不读敌人 Hitbox）。
- **音效节奏**：`SeleeAudio.PlayFeiYangCast()` 返回 `AudioStreamPlayer?` 供打断时 `StopSfx`；`PlayFeiYangHit(hitIndex, finisher)` 每段命中播放一次 `fei_yang_hit.mp3`（前两段 `basePitch = 1 + 0.05 * hitIndex` 略升，终结段降为 0.96 并叠播 `fei_yang_finish.mp3`）。施法音不中途截断，让 1s 素材自然收在第一次命中附近。

**踩过的坑：**

1. 水波本体在纯黑底生成后直接亮度转 alpha + Additive；若贴图会旋转/缩放，`.import` 必须开 mipmaps，否则 1376px 原图缩到 600px 再旋转会出现锯齿。
2. 三段命中每段都调用 `WithHitVfxNode`，回调里只更新导演状态/启动新水波并返回 `null`，不要返回节点给目标 VFX 容器（`AddChildSafely(null)` 虽安全，但会把特效挂到错误层级）。
3. 抓帧时鼠标停在目标敌人上会弹出「预测」说明浮层挡住画面中央；这是测试 UI，不是特效越界或遮挡。

**验证：** 实机存档 1：多敌 `EXOSKELETONS_NORMAL` 普通速度抓帧约 10–14 FPS，可见手部涟漪 → 第一道右下斜斩命中（28→21）→ 第二道反斜斩命中（21→14）→ 第三道水平终结巨浪（双残影 + 四圈涟漪 + 光环 + 密集水滴星屑，14→7），能量 6→3，约 2.05s 后无残留。单敌 `WATERFALL_GIANT_BOSS`：水波/涟漪保持固定尺寸，不随 BOSS 放大，BOSS 250→229。`solver speed instant` 173ms 完成，BOSS 229→208，截图无残留。`godot.log` 有 `Creating new player for Sfx`，无缺贴图/音频/Tween/异常；`dotnet publish -c Debug` 校验通过，PCK 919 个条目含全部新资源。测试报告：`docs/测试报告/飞漾涤痕特效音效测试_2026-12-23-16-59-34.md`。预算：Updream 实际 0/200；Meowa 实际 13/25。

**方案来源：** 卡图元素拆解（青白水波新月 + 水滴/星屑）+ Meowa 生成水波主体与三段音效 + PIL/numpy 本地派生（`tools/vfx/make_feiyang_dihen.py`）；多段攻击 `WithHitVfxNode` / `BeforeDamage` 时序复用 `docs/开发经验/美术特效音效/多段随机攻击每颗流星-WithHitVfxNode捕获随机目标-不要改WithHitCount-global_position.md` 与 `AnChaoPresentation` 模式；`Arrive` 压扁残影 + 固定尺寸命中爆闪参照 `HuanDieLianYiImpactVfx`；实机抓帧与日志验证。

**修订（2026-12-23，改为目标位置直接出特效 + 间隔 75%）：** 按反馈删除 `FeiYangDiHenWaveVfx`（贝塞尔飞行/三层 `Line2D` 拖尾全部移除），新增 `FeiYangDiHenSlashVfx`：直接在目标 `VfxSpawnPosition` 生成水波新月，原地 0.72→1.06 倍放大并按各段角度扫入，无任何位移轨迹；`FeiYangDiHenPresentation` 改为 `BeginStrike/WaitStrikeAsync`。每段间隔由「攻击动作 0.12s + 飞行 0.16s = 0.28s」改为「攻击动作 0.12s + 原地斩击 0.09s = 0.21s」，即原来的 75%（`StrikeSeconds = 0.09f`）；抓帧命中间隔约 0.23s/0.29s（旧版约 0.39s/0.45s）。复测：多敌 28→7、能量 6→3；BOSS 250→229、固定尺寸；instant 133ms、229→208；`dotnet build` 0 警告 0 错误、`dotnet publish` 校验通过（919 条目）。

**修订（2026-12-23，修复音画不同步）：** 反馈音效间隔比视觉更长。用波形包络查出根因：AI 原始 `fei_yang_hit_raw.mp3` 前 0.35s 是渐强气声，响度峰值在 **0.36s**（终结音主峰也在 0.18s），命中帧播放时人耳听到的命中声晚约 0.35s，长尾又拖过短促的三段特效。修复：`tools/vfx/make_feiyang_dihen.py` 用 `miniaudio` 解码后本地裁到瞬态起点并输出 PCM WAV（0 积分）——`fei_yang_hit.wav` 0.21s（峰值在 0.00s）、`fei_yang_finish.wav` 0.85s（峰值在 0.04s）、`fei_yang_cast.wav` 0.34s；删除旧 MP3，`SeleeAudio` 改用 WAV 且 `.import` 设 `compress/mode=0`。复测三段命中音起点与命中帧对齐、间隔 0.23s/0.29s 与特效一致，终结音 0.85s 与第三段爆闪同步收尾；`dotnet publish` 校验通过（919 条目，PCK 仅含 WAV），实机 28→7、能量 6→3，日志无缺音频/异常。

---

> 案例：羽落映花（2026-12-23）

**用户需求：** 参考卡图（深蓝星夜中飘落的青蓝光羽、中央蓝色竖直光柱、地面光环与水晶花丛）与卡牌效果（对所有敌人造成 4 点伤害；未处于星环爆发时获得 1 层简并动能），为「羽落映花」添加音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材（Updream 0 / Meowa 15）**：Meowa `image-2.5` detailed 1K 1:1 生成纯黑底「单根青蓝发光光羽」（5 积分，`tools/vfx/source/yu_luo_feather_raw.png`）；`tools/vfx/make_yu_luo_ying_hua.py` 用亮度转 alpha + 同布局高斯模糊派生 `yu_luo_feather.png` / `yu_luo_feather_bloom.png`（mipmaps 开），并用 numpy 本地画 `yu_luo_impact.png`（白热核心 + 8 瓣长短交替花瓣状放射 + 斜向光条）、`yu_luo_spark.png`（六角星屑）。音效 Meowa `audio sfx-generate`：飘落蓄势 2s（4 积分）、水晶花绽放 1s（2 积分）、光柱赐福 2s（4 积分），脚本用 `miniaudio` 解码后本地叠加合成的下行/上行水晶铃分音并输出 16-bit 单声道 PCM WAV（`yu_luo_cast.wav` 0.72s、`yu_luo_bloom.wav` 0.62s 瞬态在 0.00s、`yu_luo_bless.wav` 1.35s 主峰 0.24–0.32s），`.import` 设 `compress/mode=0`。
- **结构**：`YuLuoYingHuaPresentation : Node` 挂 `CombatVfxContainer` 做导演（自时钟 `TaskCompletionSource` + `Cmd.Wait` 兜底，`finally { Abort(); }` 仅未命中时清场停音）；`YuLuoYingHuaCastVfx`（双椭圆地面光环 + 11 片小光羽绕身上升）；`YuLuoYingHuaFeatherVfx`（每敌一片 150px 大光羽，`_Process` 沿摇曳轨迹 0.46s 精准落到目标）；`YuLuoYingHuaBloomVfx`（命中帧水晶羽花：外 8 瓣 + 内 5 瓣 + 爆闪/柔光/涟漪/光环/火花/星屑/7 片飞散光羽粒子）；`YuLuoYingHuaBlessVfx`（后层 `BackCombatVfxContainer` 竖直光柱：两层柔光柱 + 蓝/青/白三线光束；前层地面光环、4 朵 `Scale=(1,0.52)` 贴地扁平光羽花、12 片上飘光羽）；`YuLuoYingHuaArt` 统一资源与 `AddPetal()`（按光羽贴图对角线方向 `FeatherAxisAngle=-0.845`、`FeatherDiagonalRatio=1.258` 换算旋转与偏移，`Position/Rotation/Scale` 用 Back/Out 从花心展开、到 `fadeStart` 淡出）。
- **光羽当花瓣**：AI 光羽本身是沿对角线（根在左下、尖在右上）的单根羽毛；把多份同一贴图按角度放射并让羽根汇聚花心，即成为「水晶羽花」，无需再生成花朵贴图。贴地小花用父 `Node2D.Scale=(1,0.52)` 压扁整朵花伪造地面透视。
- **时序**：`FallSeconds=0.46`（`WaitFallAsync` = `Cmd.Wait(0.46)`）→ `DamageCmd.Attack(...).TargetingAllOpponents(...).WithHitFx().BeforeDamage(() => { presentation?.Impact(); return Task.CompletedTask; })`：`Impact()` 停止施法音、在同一帧对所有 `HittableEnemies` 生成水晶花并播 `PlayYuLuoBloom()`，伤害与绽放同帧。若 `!Owner.Creature.HasPower<XingHuanBaoFaPower>()`（与求解器配方同判据）：`StartBlessing()` → `WaitBlessingAsync()`（0.42s 光柱峰值）→ `PowerCmd.Apply<JianBingDongNengPower>` → `WaitAfterBlessingAsync()`（0.28s）；否则 `WaitAftermathAsync()`（0.34s）。`StartBlessing` 在 `_finished`（Instant 模式已在入树前 `Finish()`）时直接返回，`_blessEndsAt=0` 使两个等待立即返回，数值即时结算。
- **亮度控制**：首版爆闪（360/600px、alpha 1.0/0.62）使水晶花中心糊成白团；抓到命中帧后下调为 300/520px、alpha 0.78/0.46、柔光 0.18、花瓣 tint 0.74/0.90，并把爆闪淡出提前到 `LifetimeSeconds-0.20`，水晶羽花层次清晰。光柱在较暗背景下偏淡，把白色核心线加宽到 4.5px、alpha 1.0。

**踩过的坑：**

1. `TargetingAllOpponents` 攻击的 `BeforeDamage` 只在全部目标伤害前调用**一次**，`Impact()` 里应遍历 `combatState.HittableEnemies` 的 `VfxSpawnPosition` 为每个敌人生成绽放（`Create` 时记下的落点仅用于飘落动画）。
2. 光柱放 `CombatVfxContainer` 会盖住并洗白希儿；放大后层 `BackCombatVfxContainer`（并在 `_ExitTree` 释放 `_backRoot`），地面光环/贴地花/上飘光羽留前层，层次与卡图一致。
3. 「简并动能」施加时原版会自带绿色光效与飘字，是正常叠层；无星环爆发时卡牌自身 `WaitBlessingAsync` 的 0.42s 使 HTTP 出牌约 1.4s，星环爆发时无赐福约 1.1s，可作为「是否触发赐福」的旁证。
4. 抓帧时鼠标悬停敌人会弹出游戏自带「预测/攻势」浮层遮挡画面；`play_card` 需等 `action_readiness.can_use_combat_actions=true`，否则 409。

**验证：** 实机存档 1，多敌 `EXOSKELETONS_NORMAL` 普通速度抓帧（约 20 FPS）：0.15s 地面光环，0.2–0.46s 小光羽绕身 + 大光羽飘落，命中帧 4 敌各绽放水晶羽花，约 0.88–1.0s 光柱/地面光环/4 朵贴地光羽花/上飘光羽，1.6s 后无残留；敌人 28/30/29/27→24/26/25/23，能量 3→2，获得简并动能 1。星环爆发 3 层 + 简并动能 6 层时：无光柱/无贴地花/无飘字，伤害翻倍 4×2=8（30/26/28/29→22/18/20/21），简并动能 6→5（仅攻击牌自身结算递减），能量 6→5。`solver speed instant` 147ms，敌人各 -4、获得简并动能 1、无残留。单敌 `WATERFALL_GIANT_BOSS`：固定尺寸，250→246、获得简并动能 1。`dotnet build` 0 警告 0 错误，`dotnet publish -c Debug` 校验通过（939 条目，PCK 含 4 张新贴图 + 3 个 WAV）；`godot.log` 有 `Creating new player for Sfx (Count: 3)`，无缺贴图/音频异常（日志中 2 条 `ObjectDisposedException: Godot.FontVariation` 来自第三方 `IntentGraph2` 切战斗重绘，与本卡无关）。测试报告：`docs/测试报告/羽落映花特效音效测试_2026-12-23-19-55-22.md`。预算：Updream 实际 0/200；Meowa 实际 15/25（余额 298→283）。

**方案来源：** 卡图元素拆解（光羽 + 中央光柱 + 地面光环/花丛）+ Meowa 生成光羽与三段音效 + PIL/numpy 本地派生（`tools/vfx/make_yu_luo_ying_hua.py`）；导演自时钟等待复用 `ChunFengHuaYuPresentation` / `HuanDieLianYiPresentation` 的 `Task.WhenAny(_finished, Cmd.Wait(剩余))` 模式，`BackCombatVfxContainer` 分层同光翼案例，单片花瓣放射思路同 `docs/开发经验/美术特效音效/血滴命中与白花包裹角色演出-导演自计时-花瓣去黑边反预乘-花瓣基点避开血条-mipmaps.md`；实机抓帧与日志验证。

**修订（2026-12-23，多敌改为单个共享爆发 + 天降光束）：** 按反馈「多敌不要分裂多个特效，采用同一个伤害特效（参考图：淡青横向飞溅爆发——中央高窄尖峰 + 左右锯齿水流条纹）；参考『溯回海语的摇篮』把泪滴改为快速从天而降的光束」重做伤害段：

- 删除 `YuLuoYingHuaFeatherVfx` / `YuLuoYingHuaBloomVfx` 与 `yu_luo_impact.png`；新增 `YuLuoYingHuaBeamVfx`（单束 0.36s 加速下坠的三层 `Line2D` 光束 + 头部柔光 + 羽尖朝下的光羽头 + 两片拖尾光羽）与 `YuLuoYingHuaBurstVfx`（整次出牌只生成一个共享爆发：`width=max(1100, 敌群跨度+760)` 均匀缩放，`BaseAnchor=0.88` 把贴图飞溅基线对齐敌群中心；`yu_luo_burst.png` 用 Meowa `image-2.5` detailed 1K 16:9 生成纯黑底中央尖峰 + 左右横向飞溅（5 积分），亮度转 alpha + 同布局 bloom；0.20s 展开 / 0.12s 停留 / 0.52s 淡出 + 柔光/短白闪/星屑/9 片飞散光羽）。`YuLuoYingHuaPresentation` 的 `_targets` 改存 `Creature`，起手/命中各测一次 `TryMeasureGroup` 得敌群中心与跨度；`FallSeconds=0.36`，卡牌 `.WithAttackerAnim(null, 0f)` 去掉挥砍使光束命中与伤害同帧。赐福光柱/地面光环/贴地花逻辑不变。
- 复测（全窗口 2562×1440 抓帧）：3 敌 `CONSTRUCT_MENAGERIE_NORMAL` 见光束自上方急速落下 → 命中帧单个淡青爆发横跨三名敌人（各 -4，60/70/70→56/66/66），希儿处光柱/贴地花并施加简并动能 1；4 敌 `EXOSKELETONS_NORMAL` 同样只有一个爆发（30/29/26/27→26/25/22/23，各 -4）；星环爆发态无光柱/无飘字、伤害翻倍为 8（60/70/70→52/62/62）、简并动能 6→5、能量 6→5；`solver speed instant` 181ms、数值正确无残留；BOSS 250→246、爆发固定 1100 宽；`dotnet publish -c Debug` 校验通过（941 条目，含 `yu_luo_burst(_bloom)`，无 `yu_luo_impact` / 旧 Vfx 脚本），`godot.log` 无任何 ERROR/Exception，有 `Creating new player for Sfx`。测试报告同文件（追加「六、修订记录」）。预算追加 Meowa 5，累计 **20/25**（余额 298→278）；Updream 0/200。
- **抓帧陷阱（重要）**：用 `win_control.py` 的 `_grab_printwindow` 自写抓帧脚本时，必须在 `find_window` / `window_info` **之前**调用 `wc._set_dpi_aware()`；否则窗口被当成 1708×960，只能截到游戏左上约 2/3，右侧敌人与光柱被裁掉，本次曾因此误判「光束不可见」。另外 `GetViewport().GetVisibleRect()` 返回 1920×1080、`GetFinalTransform()` 缩放 1.333，实际 canvas 坐标（`VfxSpawnPosition`）→ 2562×1440 全窗口物理像素 = ×1.333。

---

> 案例：永恒=一瞬（2026-12-23）

**用户需求：** 参考卡图（深蓝宇宙中希儿举手触碰白蓝超新星，长放射星芒 + 右侧蓝色能量弧）与卡牌效果（0 费：造成 10 点伤害，获得 2 层量子叠加，施加 2 层量子坍缩，固有、消耗），为「永恒=一瞬」添加音效和特效，效果自由发挥；预算 Updream 200 / Meowa 25。

**实现方案：**

- **概念**：「时间凝滞 → 一瞬斩击 → 量子反馈」。0–0.52s 在希儿上方展开后层白蓝超新星与双向旋转的刻度星盘，指针加速扫两圈、12 道星光流线向中心汇聚（施法音：上升凝滞涌动 + 加速钟表滴答 + 冻结点击）；0.52s 命中帧指针定格 12 点、星盘冻结并炸开，一道极细白蓝星光线从超新星直贯目标，目标处爆发 660px 固定尺寸超新星，星盘碎成 6 段弧环 + 14 片晶体碎片 + 12 根径向光箭 + 26 个高阻尼星屑（高速射出后几乎悬停），同帧播晶体斩击 + 低频轰鸣并结算伤害；随后希儿处叠加星光收束 + 四角星脉冲（上行水晶铃，同帧施加量子叠加），目标处靛紫光环/流线内坍缩 + 两枚反向菱形封印（下行坍缩音，同帧施加量子坍缩），尾段 0.42s 淡出。整段普通速度约 1.7–1.8s。
- **素材（Updream 20 / Meowa 12）**：Updream `qwen-image-3.0-pro` 1:1 1K 一次成功生成纯黑底白蓝超新星 + 右侧蓝色能量弧（20 积分，`tools/vfx/source/yong_heng_star_raw.png`，余额 690→670）；`tools/vfx/make_yong_heng_yi_shun.py` 以亮度转 alpha、裁边 1024、同布局高斯模糊派生 `yong_heng_star.png` / `yong_heng_star_bloom.png`，并用 numpy 本地画 `yong_heng_shard.png`（72×136 细长晶体）与 `yong_heng_glint.png`（96×96 四角星光）。Meowa `audio sfx-generate` 四段：2s 时间凝滞 4 积分、2s 晶体斩击命中 4 积分、1s 叠加铃音 2 积分、1s 坍缩音 2 积分；脚本用 miniaudio 解码后本地混音并输出 16-bit 单声道 PCM WAV（`yong_heng_cast.wav` 0.62s / `yong_heng_impact.wav` 0.95s / `yong_heng_bless.wav` 0.44s / `yong_heng_collapse.wav` 0.46s），`.import` 设 `compress/mode=0`。
- **结构**：`YongHengYiShunPresentation : Node` 挂 `CombatVfxContainer` 做导演（自时钟 TCS + `Cmd.Wait` 兜底 + `finally Abort()`）；`YongHengYiShunSkyVfx` 挂 `BackCombatVfxContainer`（超新星、双层星盘 `Line2D` 圆环 + 24 根长短刻度、双层指针、12 条汇聚流线；`_Process` 手动驱动星体缩放脉动、旋转与指针角度，`Burst()` 瞬间定格并闪白/外扩淡出，`UpdateMotion` 用 `burst` 标志把旋转速度从 0.42 降到 0.035 表现「时间停止」）；`YongHengYiShunInstantVfx` 生成于目标世界坐标，三层 `Line2D` 星光线以 `_beamStart = starPoint - targetPoint` 直接跨屏，加三层渐变 `CutLine` 刀光、目标超新星/柔光/短白闪、三层 `Line2D` 冲击环、6 段刚性星盘碎弧（`ArcPoints(98, -0.4, 0.8)` 飞出悬停）、14 片晶体碎片、12 根径向光箭、`CpuParticles2D` 高阻尼星屑；`YongHengYiShunBlessVfx` / `YongHengYiShunCollapseVfx` 为前层小特效；`YongHengYiShunArt` 统一资源与 `CirclePoints` / `ArcPoints`。
- **时序**：`OnPlay` → `WaitWindupAsync()`（`Cmd.Wait(0.52)`）→ `DamageCmd.Attack(...).WithAttackerAnim(null, 0f).WithHitFx().BeforeDamage(() => presentation?.Impact())` → `StartBlessing()` → `WaitBlessingAsync()`（0.20s 导演时钟）→ `PowerCmd.Apply<LiangZiDieJiaPower>` → `StartCollapse()` → `WaitCollapseAsync()`（0.18s）→ `PowerCmd.Apply<LiangZiTanSuoPower>` → `WaitTailAsync()`（0.42s）；`Abort()` 在 `_tailDone.Task.IsCompleted` 时为空操作，否则立即停全部音效并释放前后层节点。Instant 模式下 `WaitWindupAsync` 0ms 返回、`Impact()` 发现 `!IsInsideTree()` 直接 `Finish()`，后续等待立即返回，实机 160ms 完成。
- **音效节奏**：命中素材原始峰值在 0.35s，脚本从 0.332s 裁切使峰值落在 0–0.02s，命中帧听感与视觉同帧；施法音在命中帧 `StopSfx` 截断。`SeleeAudio.PlayYongHengCast/PlayYongHengBless/PlayYongHengCollapse` 返回 `AudioStreamPlayer?`，`PlayYongHengImpact` 在伤害帧播放。
- **调参**：后层超新星 820px / 峰值 alpha 0.94 / bloom 0.44 / 柔光 0.28；目标命中超新星 660px / bloom 740px / 短白闪 600px（0.86 alpha 仅 0.18s）。抓帧确认角色与敌人层次清晰、未整屏洗白。四张新贴图 `.import` 开 `mipmaps/generate=true`（缩放/旋转防锯齿）。

**踩过的坑：**

1. 新导入的 WAV 默认 `compress/mode=2`，与已有 WAV 的 PCM 配置不一致；需改为 `compress/mode=0` 后重新 `godot --headless --import`，同时给会缩放/旋转的新 PNG 开 `mipmaps/generate=true`。
2. `readonly` 字段不能在类内方法（包括 `Create` 的对象初始化器）里赋值，导演持有的 `_caster` / `_target` 改为普通字段。
3. `PrintWindow` 抓帧单帧耗时波动大（本次 0.15–0.5s/帧），需通过后台 POST 的 `lead` 延迟让关键帧落在蓄势、命中与反馈段；首帧抓到的可能是出牌前的旧画面，不要据此判断特效没出现。
4. 日志里的 `ObjectDisposedException: Godot.FontVariation` 均来自第三方 `IntentGraph2.Scenes.NIntentGraphCanvas.DrawIcon`，与本卡 VFX 无关；按 `Selee.SeeleCode.Vfx` / `YongHengYiShun` 过滤确认无本卡异常。

**验证：** 实机存档 1：多敌 `EXOSKELETONS_NORMAL` 普通速度抓帧可见超新星 + 刻度星盘 + 指针蓄势 → 星光线贯穿 + 目标超新星/星盘碎弧/晶体碎片/冲击环 → 希儿叠加星光与收束环、目标靛紫坍缩封印；能量 6→6、量子叠加 3→5、目标 0 号 29→20（「难杀 9」上限）、量子坍缩 2 层、卡牌消耗，约 1.7s 后无残留。单敌 `WATERFALL_GIANT_BOSS`：超新星/星盘/爆发/封印固定尺寸不随 BOSS 放大，BOSS 250→240、量子叠加 3→5、量子坍缩 2 层、能量 3→3。`solver speed instant` 160ms 完成，30→21、叠加 3→5、坍缩 2 层、能量 3→3、无残留。`dotnet build` 0 警告 0 错误；`dotnet publish -c Debug` 校验通过，PCK 963 条目含新贴图/WAV/VFX 脚本；`godot.log` 有 `Creating new player for Sfx (Count: 4)`，无本卡缺资源/Tween/异常。测试报告：`docs/测试报告/永恒一瞬特效音效测试_2026-12-23-23-16-34.md`。预算：Updream 实际 20/200；Meowa 实际 12/25。

**方案来源：** 卡图元素拆解（超新星 + 右侧蓝色能量弧 + 「永恒=一瞬」时间凝滞主题）+ Updream 生成超新星主体 + Meowa 生成四段音效 + numpy/PIL 本地派生/合成（`tools/vfx/make_yong_heng_yi_shun.py`）；导演自时钟等待、`BackCombatVfxContainer` 分层、`WithAttackerAnim(null, 0f)` 与 `Abort` 清理复用本文「春风化雨 / 羽落映花」案例与 `docs/开发经验/美术特效音效/屏幕中央展开光翼特效-AI单图+程序化分层-BackCombatVfxContainer-延迟施加能力-Cmd.Wait.md`；实机抓帧与日志验证。

---

> 案例：初醒新芽（2026-12-24）

**用户需求：** 参考卡图（蓝白发光莲花、蓝紫光柱、蓝色小花地、斜向放射蓝光）和卡牌效果（0 费能力牌：获得量子叠加/能量/愈合/星环能级，并附加每回合失血能力），添加音效和特效；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材分工**：Updream `qwen-image-3.0-pro`（3:4 1K，纯黑底）一次生成「蓝紫丝带 + 暖金核心」光柱本体（20 积分，`tools/vfx/source/chu_xing_xin_ya_ribbon_raw.png`），不生成整朵花。`tools/vfx/make_chu_xing_xin_ya.py` 本地派生：alpha = luma^0.90，裁边时在**本体与辉光都保留 64px 透明边**；辉光在原尺寸上直接高斯模糊 alpha(20)/RGB(26) 并加增益，因此 `chu_xing_xin_ya_ribbon.png` 与 `_bloom.png` 画布、内容位置完全一致，可共用同一 `Position/Scale`。地景五瓣蓝花 `chu_xing_xin_ya_blossom.png` 用 numpy/PIL 本地画（0 积分）。莲花复用「凋零，只为盛开」的宽/细花瓣与辉光贴图（`diao_ling_petal_a/c`），外瓣染冷蓝、内瓣染暖金，省去重复生成。
- **结构**：`ChuXingXinYaPresentation : Node2D` 导演（TCS + `Cmd.Wait` + `finally Abort()`），`ChuXingXinYaVfx : Node2D` 统一时间轴。后层挂 `BackCombatVfxContainer`：丝带光柱（bloom + body）、柔光晕；前层挂导演（`CombatVfxContainer`）：花心暖光、7 条斜向柔光束（soft_glow 拉伸 + 旋转枢轴）、3 个椭圆地环、9 片宽外瓣 + 8 片细内瓣、12 朵地景蓝花、4 颗紫/金/薄荷/青恩惠光球（对应量子叠加/能量/愈合/星环能级）、`CpuParticles2D` 星尘/花瓣飘散和 16 个环境星 + 13 个径向爆发星。
- **花瓣布局**：外瓣角度 `0/±25/±50/±72/±88°`、长度 190–214；内瓣 `±12/±38/±62/±84°`、长度 116–136；`Start = 0.02 + 0.22*(1-|angle|/90) + extraDelay`（内瓣 +0.04），`OpenSpan=0.64`，0.92s 前完全展开。花瓣锚点、去黑边、mipmaps 与 `DiaoLingFlowerVfx` 相同；花心基点设为脚底上方 12，避开血条。
- **时序**：`BloomSeconds=0.92`、`TotalSeconds=2.35`、`FadeStart=1.74`。`WaitBloomAsync()`（`Cmd.Wait(0.92)`）→ `Impact()`：同帧播放祝福音效、记录 `_blessAt` 并在 Vfx 中触发闪光/金色+蓝色脉冲环/射线增强与延长/径向星爆/4 颗恩惠光球 → 依次 `PowerCmd.Apply`/`PlayerCmd.GainEnergy` → `WaitFinishAsync()` → `finally Abort()`。导演多留 `TailSeconds=0.55` 让 2s 祝福钟音播完。
- **音效**：Meowa `audio sfx-generate` 生成 2s「绽放」（风 + 微光）与 2s「水晶竖琴 + 暖钟祝福」，共 8 积分；存 `Selee/audio/chu_xing_xin_ya_{cast,bless}.mp3`，`SeleeAudio.PlayChuXingXinYaCast()` 返回播放器、`PlayChuXingXinYaBless()` 也返回播放器，`Abort` 时一起 `StopSfx`。

**踩过的坑：**

1. **`Sprite2D.Centered=false` 时 `Position` 不随自身 `Scale` 缩放**：首版丝带用 `Position=(-w/2, -h + sink/scale)` 且 `Scale=ribbonScale`，结果 1K 贴图被摆到 `y=-1432…-692` 的屏幕外，抓帧只剩代码画的白色 `Line2D` 光柱。改为 `Centered=true`、`Position=(0, -h*scale*0.5 + sink)`、`Scale=ribbonScale`（或把像素偏移写进会乘 `Scale` 的 `Offset`）。
2. **代码硬白线会变成“针”**：`Line2D` 白色 5px 竖线叠在 AI 光柱上会直穿角色和增益飘字；AI 光柱自带暖金核心后直接删掉代码光柱，只保留花心柔光与素材本体。
3. **Power 卡的角色 `powerup` 动画会短暂遮住花心**：角色动画的粉色大蝴蝶/光团在祝福帧附近出现，抓帧时不要误判为本卡特效颜色错误；本卡只对齐花心与祝福音效。
4. **高 DPI 抓帧**：`wc.find_window/window_info` 之前先 `wc._set_dpi_aware()`；`PrintWindow` 在本机只返回 1708×960 内容却被当作 2562×1440（下方黑边、0.5–1 fps）。改用 `ImageGrab` + `AttachThreadInput/SetForegroundWindow` 约 13 fps，可完整覆盖 2.35s 演出。

**验证：** 实机存档1 海洋混混战斗：正常速度 13 FPS 抓帧覆盖完整演出（花苞 → 盛开 → 祝福帧 → 淡出），5 项增益正确到账（能量 3→5、量子叠加 3→6、愈合 0→10、星环能级 0→30、初醒新芽 0→2）；导演日志 Impact=0.925s / Completed=2.352s / Finish=2.905s；`solver speed instant` 446ms 完成、增益 5→7/6→9/10→20/30→60/2→4、Abort=0.000s、截图无残留；`godot.log` 无缺贴图/音频/Tween 报错，`Creating new player for Sfx` 3 次；`dotnet publish -c Debug` 校验通过。测试报告：`docs/测试报告/初醒新芽特效音效测试_2026-12-24-10-04-36.md`。预算：Updream 实际 20/200，Meowa 实际 8/25。

**方案来源：** 卡图与卡牌效果；Updream `qwen-image-3.0-pro` 光柱素材；Meowa `audio sfx-generate` 两条音效；复用 `DiaoLingFlowerVfx` 花瓣扇形与 `RuWanXinWingsVfx` 的 bloom 派生法；`docs/开发经验/美术特效音效/血滴命中与白花包裹角色演出-导演自计时-花瓣去黑边反预乘-花瓣基点避开血条-mipmaps.md`、`屏幕中央展开光翼特效-AI单图+程序化分层-BackCombatVfxContainer-延迟施加能力-Cmd.Wait.md`。

---

> 案例：暗影洪流（2026-12-24）

**用户需求：** 参考卡图（Q 版希儿手持紫白镰刀，被绯红白热圆形刀环、红色爱心与星屑环绕）和卡牌效果（2 费稀有攻击：对所有敌人造成 12 点伤害 2 次；共鸣：获得 2 层简并动能），添加音效和特效；预算 Updream 200 / Meowa 25。

**实现方案：**

- **概念**：「聚潮 → 绯影潮 → 紫电潮 → 共鸣爆发」。0–0.34s 聚潮环展开；两段潮汐新月波分别自左向右（绯红）与自右向左（紫色变体）横扫整排敌人；若持有简并动能，环先内缩再炸开，出现紫白脉冲环、反向旋转的量子菱形、绯红爆闪、爱心与星屑，同时施加减并动能。
- **素材（Updream 40 / Meowa 12）**：Updream `qwen-image-3.0-pro` 生成两张纯黑底图：16:9 1K「绯红白热新月潮汐波」（20 积分）与 1:1 1K「镂空绯红白热镰刀环 + 爱心/星屑」（20 积分；长提示词首次 `INTERNAL_ERROR` 不计费，复用同一 `node_id` 改短提示词后成功）。Meowa `audio sfx-generate` 四段：聚潮 2s（4）、斩击 1s（2）、重击 1s（2）、共鸣 2s（4）。`tools/vfx/make_an_ying_hong_liu.py` 用亮度转 alpha + 同画布高斯 bloom 派生 `wave`/`wave_bloom` 与 `ring`/`ring_bloom`；`violet_variant()` 在保持白热核心（`min(rgb)` 高时保留原色）的同时把绯红体染成紫色，得到 `wave_violet`/`wave_violet_bloom`，无需再生成第二张波；`flash`/`heart`/`spark` 用 numpy/PIL 本地画（0 积分）。四条音效按包络裁掉静音尾，输出 16-bit 单声道 PCM WAV（瞬态在 0–0.08s）。
- **结构**：`AnYingHongLiuPresentation : Node2D` 导演挂 `CombatVfxContainer`，持有 `AnYingHongLiuVfx`（聚潮环/后层柔光/环绕爱心/共鸣爆发）与 `AnYingHongLiuWaveVfx`（每段波一个节点）。后层柔光挂 `BackCombatVfxContainer`，由 Vfx 的 `_ExitTree` 释放；环、菱形、脉冲环、爆闪、切线、爱心与星屑都在前层。波节点 `GlobalPosition = 敌群中心`，`FlipH = rightward` 让白热刀尖始终朝行进方向。
- **多敌对齐**：`WithHitVfxNode(target => { presentation?.BeginWave(target); return null; })` 在 AoE 下会对**每个敌人**各调用一次，用 `_waveArmed` 保证一段只创建一条波；`BeforeDamage(async () => { await presentation.WaitWaveAsync(); presentation.Impact(); })` 等 `Cmd.Wait(0.18)` 后命中，`Impact()` 推进 `_waveCount` 并触发波爆闪/切线/火花与第一或第二段音效，伤害紧随其后同帧结算。宽度 `max(1100, 敌群跨度 + 760)`，高度按纹理比例；环固定 640px、爆闪固定 440/520px，不读敌人 Hitbox。
- **共鸣**：`HasGongMing` 仍保留在攻击之后判断（与求解器 `GongMingActive` 在伤害后判断一致）。为真时 `StartResonance()`（音效 + 环内缩再外爆）→ `WaitResonanceAsync()`（`Cmd.Wait(0.34)`）→ `PowerCmd.Apply<JianBingDongNengPower>` → `WaitFinishAsync()`（导演时钟 TCS + `Cmd.Wait(剩余+0.08)` 兜底）；无共鸣直接 `WaitFinishAsync()`。`finally { presentation?.Abort(); }`：`_completed` 后为空操作，未完成则停两条音效并整棵导演子树释放。
- **时长**：聚潮 0.34s + 两次（攻击动作 0.12s + 波扫 0.18s）→ 第二次命中约 0.94s；无共鸣 1.52s、有共鸣 1.78s 结束，多留 0.36s 尾音。

**踩过的坑：**

1. 潮汐波素材的亮尖在左侧：若波要自左向右行进，必须 `FlipH=true`，否则亮尖朝后像尾巴；第二段自右向左用未翻转的紫色变体，视觉上才是两股对撞的潮汐。
2. 导演字段 `_finished` 若是 `TaskCompletionSource`，不能写 `if (_finished)`；用独立的 `_completed` 布尔做守卫，TCS 只用于 `Task.WhenAny`。
3. `WithHitVfxNode` 在 AoE 下每个目标调用一次，直接 `BeginWave` 会生成 N 条重叠波；用 `_waveArmed` 去重，`Impact()` 时清掉并在 `_waveCount` 计段。
4. 抓帧时 `godmode` 会附带 `STRENGTH_POWER 999999999`，攻击牌伤害被严重放大；验证卡牌数值时不要开 `godmode`（本卡测试中曾误开，立即关闭后重测）。
5. 与「初醒新芽」相同：2562×1440 下 `PrintWindow` 约 3–4 FPS，1.8–2.1s 演出只能抓 10–13 帧，靠后台线程 POST 出牌 + 多轮重抓覆盖各阶段；抓帧脚本在 `find_window` 前先 `wc._set_dpi_aware()`。

**验证：** 实机存档1 `CONSTRUCT_MENAGERIE_NORMAL`：无共鸣正常速度 1.75s，敌人 60/70/70→36/46/46，能量 12→10，无简并动能；带 2 层简并动能正常速度 2.08s，敌人→12/22/22（24×2），简并动能 2→3，能量 3→1，抓帧可见聚潮环 → 绯红波 → 紫色反扫波 → 共鸣菱形/脉冲环/爱心/星屑 → 「简并动能」飘字；`solver speed instant` 555ms，数值正确、截图无残留；`WATERFALL_GIANT_BOSS` 250→202，波宽/环保持固定尺寸；`dotnet build` 0 警告 0 错误，`dotnet publish -c Debug` 校验通过（PCK 1005 条目含全部新资源）；`godot.log` 有 `Creating new player for Sfx` 7 次，无本卡缺贴图/音频/Tween/异常。测试报告：`docs/测试报告/暗影洪流特效音效测试_2026-12-24-12-22-30.md`。预算：Updream 实际 40/200；Meowa 实际 12/25。

**方案来源：** 卡图元素拆解（镂空绯红白热镰刀环 + 爱心 + 白热新月波）与「洪流」两段反扫概念；Updream 生成波/环主体，Meowa 生成四段音效，本地派生紫色变体与 flash/heart/spark；多敌共享波/切线与 `WithHitVfxNode`/`BeforeDamage` 时序复用「羽落映花」「暗潮」经验；导演 TCS + `Cmd.Wait` 兜底与 `BackCombatVfxContainer` 分层复用「初醒新芽」「永恒=一瞬」；实机抓帧与日志验证。

---

> 案例：白花领域（2026-12-24）

**用户需求：** 参考卡图（白花田里 Q 版希儿抬起手，紫青色量子球悬在左上方、青白色放射光线铺满天空）和卡牌效果（1 费能力：回合开始时失去 1 点生命并获得 1 点能量，直接增加最大能量），添加音效和特效；预算 Updream 200 / Meowa 25。

**实现方案：**

- **概念**：「白花田绽放 → 量子球升空 → 领域与能量共鸣」。与「初醒新芽」（脚下一朵蓝白莲花 + 后层丝带光柱）和「凋零，只为盛开」（白花包裹角色）区分：本卡是**铺满地面的白色五瓣花田**（真实花瓣质感 + 金色花心）+ **悬在左上方的紫青玻璃质感量子球** + **扇形放射光线** + 星点领域边界，没有单朵大花与光柱。
- **素材（Updream 40 / Meowa 8）**：Updream `qwen-image-3.0-pro` 1:1 1K 生成两张纯黑底图：「紫青发光量子球」（20，一次成功，`bai_hua_ling_yu_orb_raw.png`）与「白色五瓣花 + 金心、俯视、无茎叶」（20；首次长提示词 `INTERNAL_ERROR` 未计费，复用节点改短后成功，`bai_hua_ling_yu_flower_raw.png`）。Meowa `audio sfx-generate` 2s 绽放音（4）与 2s 水晶钟 + 暖色能量脉冲（4）。`tools/vfx/make_bai_hua_ling_yu.py` 本地派生（0 积分）：球体亮度转 alpha（阈值下限取 0.075 去掉深蓝底雾）+ 同画布 bloom；白花亮度转 alpha + 反预乘保留白色与金色，得 straight-alpha 本体与同画布冰蓝辉光；从原图裁出单片花瓣时用**多边形遮罩**切掉花心黄点与相邻花瓣；本地 numpy 画 256×64 锥形青白光线；音频用 `miniaudio` 解码输出 PCM WAV——`cast` 取 0–0.88s（峰值 0.479s 正好蓄势到 0.82s 命中），`bless` 从 0.36s 起裁掉慢起音并在 t=0 叠加本地合成的 E6/B6/E7/G#7 水晶钟、水滴泛音与 98→220Hz 上升脉冲（峰值 0.009s），命中帧才立刻响。
- **结构**：`BaiHuaLingYuPresentation : Node2D` 导演挂 `CombatVfxContainer`（TCS + `Cmd.Wait` + `finally Abort()` + 20s 自毁兜底）；`BaiHuaLingYuVfx : Node2D` 统一时间轴。后层 `BackCombatVfxContainer`：大柔光晕、地面冷光、14 朵偏冷远景白花、10 条长放射光线；前层：地面青色柔光、4 条椭圆 `Line2D` 领域环（开场青白环、命中时暖金能量环 + 青色外扩波 + 淡紫内环）、20 个继承领域环位置的旋转星点、14 朵前景白花、12 条短光线、量子球（body + 同布局 bloom + soft_glow 柔光 + 命中白闪）、14 颗从球体炸开的星屑、12 颗金/青/紫能量光球、18 片白花瓣、18 个环境闪烁星。
- **花田布局**：花朵参数用固定坐标表（不用随机），0.04–0.70s 全部开完；`scale` 0.08→1 + 旋转归位模拟开放，Y 轴压扁 0.84 做地面透视；后层色偏冷、alpha 0.86，前层更亮、alpha 1.0。**前景花丛避开脚底正下方 x∈[-110,110] 且 y>0 的区域**，不遮挡血条（前层中央两朵放在 x=±116、y=14）。
- **量子球与光线**：`OrbOffset=(-136,-308)`（相对脚底），从手边 `HandOffset=(-64,-152)` 经 `EaseOutCubic(t/0.72)` 升到悬停位并上下呼吸；光线用 `Centered=false` 的 `Ray` 精灵以球心为原点旋转，`_Process` 里把位置同步到球当前坐标（升空过程中光线跟着球走），成长/命中 surge/后续回落分别驱动 `Scale.x` 与 alpha。量子球贴图 872×717 中球体只占约 56%，所以 `OrbWidth=300` 对应可见球径约 170px。
- **时序**：`BloomSeconds=0.82`、`TotalSeconds=2.30`、`FadeStart=1.70`、`FadeSeconds=0.56`、导演 `TailSeconds=0.38`。卡牌 `OnPlay`：`WaitBloomAsync()` → `Impact()`（播祝福音 + 球爆闪/三环/星屑/能量光球）→ `PowerCmd.Apply<BaiHuaLingYuPower>` → `WaitFinishAsync()`；`finally { Abort(); }`。
- **调参**：首版命中帧球体变成纯白团且之后仍偏白，把命中缩放 0.26→0.18、bloom alpha 0.74+0.26→0.66+0.20、柔光 0.30+0.38→0.28+0.30、白闪 540px×0.88→1.08 倍×0.72，并把球略向左上移 18/12px 避开角色头部与绿色飘字；复测命中帧仍亮但保留紫色球心。

**踩过的坑：**

1. 白花原图裁单片花瓣时，矩形裁切会把金色花心和邻瓣一起带进来（花瓣底部出现黄点）；改用 PIL 多边形遮罩沿目标花瓣轮廓切出，再乘到 alpha 上。
2. 量子球原图背景是深蓝而非纯黑，`smoothstep(0.035,…)` 会保留一圈可见的梯形底雾；阈值下限提到 0.075 后干净。
3. 能力牌飘字/悬停提示会挡画面：POST 出牌前用 `SetCursorPos` 把鼠标移到窗口右下角，抓到的帧里不再有半透明能力提示框；测试环境中 `solver panel hide` 后右上角仍有一个第三方「结算伤害」小窗，与本卡 VFX 无关。
4. 出牌 POST 的 t=0 含卡牌飞行（约 0.55–0.6s），所以抓帧里的命中约在 POST+1.6–1.75s，而演出内时钟仍是 0.82s；验证回合开始效果用 `act end_turn` 后读第 2 回合状态：HP 56→55、能量 4/4。
5. 日志中 `ObjectDisposedException: Godot.FontVariation` 仍来自第三方 `IntentGraph2` 切战斗重绘；另外 Agent 读取能力 `description` 时报 `Localization formatting error ... "Amount"`（能力 `smartDescription` 正常显示，游戏内 tooltip 正常），与本卡 VFX/音效无关。

**验证：** 实机存档1 `CONSTRUCT_MENAGERIE_NORMAL`：正常速度最终版抓帧 17 帧（约 5 FPS，2562×1440），覆盖卡牌飞行 → 球升空 + 白花初开 → 花田全开 + 光线 → 命中帧白闪/青金紫三重环/绿字「白花领域」 → 紫青球保持 → 淡出 → 2.95s 无残留；HTTP 2.85s，能量 3→2、能量上限 3→4、获得 1 层白花领域；第 2 回合 HP 56→55、能量 4/4。`solver speed instant` 572ms 完成，能量 12→11、能力到账、截图无残留。`dotnet build` 0 警告 0 错误，`dotnet publish -c Debug` 校验通过，PCK 1024 条目含 6 张新 PNG、2 条 PCM WAV 与 3 个新 VFX 脚本；`godot.log` 有 `Creating new player for Sfx (Count: 2)`，无本卡缺贴图/音频/Tween/异常。测试报告：`docs/测试报告/白花领域特效音效测试_2026-12-24-22-32-13.md`。预算：Updream 实际 40/200（610→570）；Meowa 实际 8/25（256→248）。

**方案来源：** 卡图元素拆解（白花田 + 紫青量子球 + 青白放射光线）；Updream 生成球与白花主体、Meowa 生成两段音效、脚本本地派生与合成；导演自时钟/`BackCombatVfxContainer` 分层/`Cmd.Wait` + `Abort` 复用「初醒新芽」「暗影洪流」经验；实机抓帧与日志验证。

**修订（2026-12-24，音效柔和化）：** 首版直接裁切 Meowa 原始素材，实测 `cast` 频谱质心 8208 Hz、>6 kHz 能量 96.6%，`bless` 为 6179 Hz / 54.0%，听感噪声过大。改为在 `make_bai_hua_ling_yu.py` 内**纯本地合成**（0 积分，不再使用原始 MP3）：`soft_pad` 双声部失谐 0.12% 正弦铺底、`soft_bell` 平滑起音 + 极弱快速衰减二/三次泛音的柔和钟琴、`soft_air` 经 FFT 在截止频率以上三阶滚降的极轻气息层（140 Hz 以下去隆隆）；cast 为 E3/E4/B4 铺底 + E5→G#5→B5→E6 上行琶音（1.08s，峰值 0.62），bless 为 110→156 Hz 能量 Bloom + E4/B4 铺底 + 错开 0–36ms 的 E5/B5/E6/G#6 钟琴和弦 + 3 颗轻闪光音（1.28s，峰值 0.60）。同时把 `SeleeAudio` 音量再降 2 dB / 1.5 dB。新指标：cast 质心 979 Hz、>6 kHz 0.01%；bless 质心 751 Hz、>6 kHz 0.00%。经验：AI SFX 若质心在 6–8 kHz 且 >6 kHz 能量过半，靠叠加正弦只会更刺耳，应直接改用“暖色正弦铺底 + 平滑起音钟琴 + 极轻低通气息”的本地合成并降低峰值/播放音量。复测：`dotnet publish -c Debug` 通过、实机正常速度出牌 3.11s、能量 3→2 并正确施加能力，日志 `Creating new player for Sfx (Count: 1/2)`、无本卡异常；报告 `docs/测试报告/白花领域特效音效测试_2026-12-24-22-32-13.md` 第五节。追加预算 Updream 0 / Meowa 0。

---

> 海涌生息（2026-12-25）

**用户需求：** 参考卡图（希儿站在发光浅海的涟漪中、抬手引出一股青色水流汇入右上方青色圆形星环印记）与卡牌效果（获得 20/25 层星环能级、抽 2/3 张牌）为「海涌生息」添加音效和特效；Updream 预算 200、Meowa 预算 25。

**实现方案：**

- **概念：** 潮起 → 引潮入环 → 星环共鸣 → 潮光回流。`BloomSeconds=0.86`、`TotalSeconds=2.36`、`FadeStart=1.84`、`Tail=0.46`。0–0.86s：脚下椭圆潮池涟漪扩散 + 左后方新月浪涌起 + 手边水流沿 S 形曲线汇入右上星环并托起星环 + 气泡/星屑；0.86s `Impact()`：星环爆闪、双脉冲环、14 条放射光线、水泡/星屑爆散、地面大涟漪、5 颗星环能级光球螺旋汇入胸口，同帧 `PowerCmd.Apply`；随后 `StartDraw(抽牌数)`：播放水滴铃音效并按 `DynamicVars.Cards.BaseValue` 发 2/3 颗潮光，从星环越过头顶落回手边，同帧 `CardPileCmd.Draw`；`finally Abort()` + 20s 自毁兜底。
- **素材：** Updream 实际 65/200：`qwen-image-3.0-pro` 1:1 1K **上传卡图作参考图**生成青色星环 + 白银星徽（25 积分，带参考图比纯文生图多 5 积分）、16:9 1K 新月浪（20）、16:9 1K 水流（20）；Meowa 实际 12/25：三条 2s `audio sfx-generate`（cast/impact/draw 各 4）。`tools/vfx/make_hai_yong_sheng_xi.py` 本地派生 6 张加色 body/bloom（亮度转 alpha、同画布高斯）、本地 numpy/PIL 光线与水泡、音频低通原始层 + 本地合成柔和铺底/钟琴/水泡/带限水花（输出 16-bit 单声道 PCM；质心 1.2–2.0kHz，>6kHz≈0%）。
- **水流贴图几何解算：** 贴图 988×584 的水流两端点 `(StartU,StartV)/(EndU,EndV)` 由 make 脚本量出并在 C# 常量化。`streamRoot` 放在 `handLocal`，`Rotation = dstSpan.Angle() - srcSpan.Angle()`，`Scale = dstSpan.Length()/srcSpan.Length()`，子 Sprite `Centered=false, Position=-(Start*tex)*scale`，于是贴图对角线首尾正好落在抬手与星环中心；`RegionEnabled=true` + 每帧改 `RegionRect.Width = texW * Lerp(StartU,1,grow)` 实现从手边「长」到星环；前导水珠与两对流光沿脚本打印的中心线（`StreamYAt(x)` 分段线性）移动。星环本体同样先沿手→环插值 + 旋转升起，再在右上方悬停旋转呼吸。
- **抽牌数量：** `HaiYongShengXi.cs` 的 `OnPlay` 先 `WaitBloomAsync` → `Impact` → `PowerCmd.Apply` → `StartDraw((int)DynamicVars.Cards.BaseValue)` → `CardPileCmd.Draw` → `WaitFinishAsync`；`StartDraw` 幂等，pre-build 3 颗潮光按 `_drawCount` 显隐，普通 2 颗 / 升级 3 颗；导演也记录 `_impacted/_drawStarted`，若 Instant 在 `_Ready` 前结算则 `_Ready` 补触发。未改数值和 `SolverCompat` 配方。
- **音效：** `SeleeAudio.PlayHaiYongShengXiCast/Impact/Draw` 返回 `AudioStreamPlayer?`（不是 `void`），`Abort/Finish` 时逐个 `StopSfx`；音量 -4.5/-1.5/-4.0 dB，pitchVariation 0.025。

**踩过的坑：**

1. **加色亮背景会吞掉加色焦点。** 初版新月浪宽 720px、`EaseOutCubic` 0.72s 就冲满、本体 alpha 0.74，0.5s 后 Additive 叠在深色场景直接饱和成白青色，把同样 Additive 的星环/水流完全「洗白」看不见。改为宽 460px、中心左移 76px、`SmoothStep` 0.74s 缓涨、本体 alpha `0.46+0.24·impactPulse`，星环外移 `RingOffset=(280,-366)` 并放大到 290px；规律：Additive 焦点周围必须保留深色底，背景加色层不能在同一区域过曝。
2. **回流潮光不要和去程水流同路。** 初版潮光沿手→环对角线返回，与水流自身两对循环流光叠在一起，看起来只是水流变亮。改为从星环向上飞出、越过希儿头顶的大弧线再落到手边，配色换成淡青/暖金/海沫绿并加大光晕、水珠核心与拖尾星屑。
3. **`PrintWindow` 抓帧比 `ImageGrab` 稳：** 本机全屏 `ImageGrab` 在窗口未真正置前时抓到的是浏览器（即使调用了 `win_control.activate`）；`PrintWindow(PW_RENDERFULLCONTENT)` + 光标移到右下角无提示区，2562×1440 约 5 FPS，足够看清 2.4s 演出。
4. Instant 下 `Cmd.Wait` 全部 0ms 返回，`WaitFinishAsync` 的 `Task.WhenAny(_finished, Cmd.Wait(剩余+0.08))` 立即结束，`finally Abort` 停三条音效并释放前后层；实测 367ms 完成、截图无残留。

**验证：** 存档1 `CONSTRUCT_MENAGERIE_NORMAL` 正常速度 `PrintWindow` 抓帧 16 帧：见星环升起/水流汇入 → 共鸣帧爆闪/双环/飘字/大涟漪 → 潮光回飞 → 淡出无残留；未升级能量 3→2、星环能级 0→20、手牌 6→7、敌人不变，HTTP 2.545s；升级版能量 3→2、星环能级 0→25、手牌 6→8，HTTP 2.584s；`solver speed instant` 367ms，能量 12→11、+20 星环能级、抽 2，+0.77s 截图仅原版施法与飘字；`dotnet build` 0 警告 0 错误，`dotnet publish -c Debug` 退出 0、校验通过、PCK 1049 条目含全部新素材与脚本；`godot.log` `Creating new player for Sfx (Count: 1/2/3)`，无本卡缺贴图/音频/Tween/异常。测试报告见 `docs/测试报告/海涌生息特效音效测试_2026-12-25-10-10-21.md`。预算：Updream 实际 65/200（570→505）；Meowa 实际 12/25（258→246）。

**方案来源：** 卡图与卡牌效果（用户提示）；Updream `qwen-image-3.0-pro` 生成焦点素材，Meowa `audio sfx-generate` 提供底层水声，本地 numpy/PIL 派生与合成；沿用「白花领域 / 初醒新芽 / 安影洪流」的导演 TCS + `Cmd.Wait` + `Abort`、`BackCombatVfxContainer` 分层、`RegionRect` 生长（参考「化虚为实」光束）以及实机抓帧/日志验证流程。

**修订（2026-12-25，打出即生效 + 特效 1.5s）：** 用户要求把卡牌效果改为打出时立即生效、特效缩短到 1.5s。① `OnPlay` 不再等待 bloom / finish，也不再 `finally Abort`：先 `Task waitProbe = Cmd.Wait(0.01f)`，若 `!waitProbe.IsCompleted` 则立即创建 `HaiYongShengXiPresentation.Create(owner.Creature, drawCount)` 并 `await waitProbe`（约 10ms），随后立刻 `PowerCmd.Apply` + `CardPileCmd.Draw`；② 导演改成自主时间轴（t=0 播 cast；0.58s 同帧触发 `Vfx.Impact()`+`Vfx.StartDraw` 与 impact/draw 音效；1.50s 视觉淡完，静默尾 0.66s 后自毁；`_ExitTree` 停全部音效）；③ VFX 压缩：`Bloom 0.86→0.58`、`Total 2.36→1.50`、`FadeStart 1.84→1.08`、`Fade 0.52→0.42`，水流/星环/新月浪生长 0.48/0.42/0.50s，潮光 0.50s、间隔 0.07s、拖尾 0.10/0.20。**踩坑：** 在模组程序集里直接读 `SaveManager.Instance.PrefsSave.FastMode == FastModeType.Instant` 在 `solver speed instant` 下不生效——CombatSolver 的 `CombatInstantModePatch` 只改游戏本体计时类型里对 getter 的调用，不会改模组调用点；改用上面的 `Cmd.Wait(0.01f)` 返回 Task 是否同步完成来探测瞬间模式（游戏内 `Cmd.Wait` 走已改写 getter），瞬间模式不建导演，正常/快速模式只多等约 10ms，也顺带覆盖非交互测试和战斗即将结束。**复测：** 未升级 POST 0.579s 返回（原 2.545s）且状态已是能量 3→2、星环能级 0→20、手牌 6→7，抓帧见演出从约 +0.3s 持续到 +1.8s（1.5s）→ +2.12s 无残留；升级版 act 589ms 返回、+25、手牌 6→8；Instant 350ms、无任何新 VFX，+0.64s 截图仅原版施法与飘字；`dotnet build` 0 警告 0 错误、publish 退出 0、PCK 1049 条目；日志 `Creating new player for Sfx (1/2/3)`，无本卡异常。测试报告同文件追加「六、修订」段。预算追加 0 / 0。

---

> 叠加打击（2026-12-25，Meowa 音效平滑化）

**用户需求：** 初版「叠加打击」使用 Meowa 挥砍/命中素材后噪音感过重，需要更流畅，且不改变特效与结算时序。

**实现方案：** 在 `tools/vfx/make_die_jia_da_ji.py` 中保留 raw 素材并本地重做混音（0 积分）：`smooth_band` 用 FFT 四次方响应做柔和高通/低通，挥砍采用滤波原始层 + 连续音高滑音，命中采用滤波原始层 + 正弦低频主体 + D 大调晶体和弦，叠层铃音降低音高并延长交叠。起音 6–12ms、尾部 80–220ms 淡出，轻微 `tanh` 软削波，母带峰值分别降至 0.72/0.74/0.58；不再把滤波后的原始层单独归一化到旧峰值。挥砍峰值对齐到 0.185s（命中帧 0.18s），三段输出 16-bit 单声道 PCM，6kHz 以上能量接近 0%。通用排查与“轻中度滤波混音 / 重度本地合成”规则已写入 `.opencode/skills/mei-shu-te-xiao-yin-xiao/SKILL.md` §8.2。

**验证：** 重新 Godot import 与 `dotnet publish -c Debug` 成功，PCK 1067 条目；实机普通速度出牌约 1.07s，敌人 23→14、量子叠加 3→5，BaseLib 正常创建 SFX 播放器，无本卡音频/Tween/演出异常。报告：`docs/测试报告/叠加打击特效音效测试_2026-12-25-11-32-51.md` 第四节。

**方案来源：** 用户反馈、raw/final WAV 的峰值与 FFT 频段对比，以及本文「白花领域（音效柔和化）」的本地合成经验。

---

> 点水惊涟（2026-12-25）

**用户需求：** 参考卡图（希儿浮在青蓝水面、透明气泡与蓝色蝴蝶）和效果（获得 2 层量子叠加、抽 2/3 张牌、消耗），添加音效和特效；预算 Updream 200 / Meowa 25。

**实现方案：**

- **素材（Updream 20 / Meowa 6）**：Updream `qwen-image-3.0-pro` 1:1 1K 生成纯黑底青紫水花冠 + 椭圆涟漪（20 积分）；`tools/vfx/make_dian_shui_jing_lian.py` 亮度转 alpha、裁边并派生同布局 bloom，本地 numpy/PIL 画尖顶水滴与透明气泡。Meowa 生成 1s 水滴（2）与 2s 涟漪铃音（4），本地低通原始层、延迟水滴瞬态到 0.256s 对齐 0.28s 落水帧，并叠加水泡、暖色铺底与三枚回游水铃，输出 0.55s/1.36s PCM WAV。
- **演出结构**：`DianShuiJingLianPresentation : Node2D` 是自主导演；`DianShuiJingLianVfx` 在 `_Process` 中驱动统一时间轴。0–0.28s 单滴从右手加速落水；0.28s AI 水花冠展开，青/紫双色椭圆涟漪、前景下半弧、气泡和两只惊起蝴蝶同时出现，两枚青/紫量子光点沿曲线回到胸口；0.60s 按抽牌数发射 2/3 枚带渐变拖尾的水光，分别沿左/右/中三条贝塞尔曲线回到手边；1.08–1.42s 整体淡出。水花、地面光与完整涟漪挂 `BackCombatVfxContainer`，水滴、蝴蝶、量子点、回游光和前景半弧挂前层；尺寸固定，Hitbox 只用于脚底锚点。
- **结算不等待演出**：复用「海涌生息」修订版的 `Cmd.Wait(0.01f)` 同步完成探测。普通/快速模式只等待约 10ms 后立刻 `PowerCmd.Apply` + `CardPileCmd.Draw`，导演自行在 0.28s 播涟漪音、0.60s 启动回游并在 1.42s+0.42s 尾音后自毁；Instant（含求解器 Instant 部署）不创建导演。房间消失时 `_ExitTree` 停两段音效并释放后层。
- **抓帧环境坑**：本机 `PrintWindow` 首次只得到基准帧后，Windows 进入锁屏；`ImageGrab` 虽以约 9 FPS 连续输出，但内容全是锁屏，不能据此判定 VFX 缺失或通过。测试报告必须把这种环境限制与游戏内异常分开，不用状态数值正确替代视觉验收。

**验证：** 普通版两次量子叠加 3→5→7，第二次手牌 8→9；升级版量子叠加 3→5、手牌 6→8；Instant 约 560ms，量子叠加 5→7、手牌 9→10。`dotnet build` 0 警告 0 错误，`dotnet publish -c Debug` 校验通过，PCK 1081 条目含 4 张新贴图、2 个 WAV 与新脚本；`godot.log` 有两个 `Creating new player for Sfx`，无本卡缺资源/Tween/异常；编码检查 361 文件通过。视觉抓帧因 Windows 锁屏未完整验收，详见 `docs/测试报告/点水惊涟特效音效测试_2026-12-25-12-35-16.md`。预算：Updream 20/200（485→465）；Meowa 6/25（240→234）。

**方案来源：** 卡图元素拆解；Updream/Meowa 焦点素材 + 本地派生/混音；「海涌生息」的即时结算探测与自主导演、`BackCombatVfxContainer` 分层、「幻蝶涟漪」蝴蝶与回游曲线、既有实机状态/日志验证流程。

---

> 开启门扉（2026-12-25）

**用户需求：** 参考卡图（青蓝分段星环门扉、黑暗门内星涡、紫黑缠流）与效果（全体虚弱；叠加改为全体易伤 + 虚弱）添加音效和特效，尽量避免与其他卡牌雷同；Updream 200 / Meowa 25。

**实现方案：**

- **独立视觉语言：** 采用「纵向细缝开门 → 敌群后方金属椭圆门框展开 → 紫黑缠流锁定各目标 → 青色坐标括号和菱形缝印记」，叠加版增加延迟 0.13s 的紫色回波括号与第二道门扉椭圆脉冲。不是通用光环、地面法阵、刀光、水波或光束。门扉固定高 470px，敌人 Hitbox 不参与尺寸计算。
- **不透明门内空间：** AI 黑底图若只做 luma→alpha 并把整张图 Additive，会把门框金属和黑色门内空间一起抹掉，退化成普通发光环。`make_kai_qi_men_fei.py` 分别生成：普通混合 body（luma alpha 保留侧锁/缠流，另用拟合外椭圆 mask 将门内填为不透明黑）与只含发光结构的同布局 bloom。运行时顺序为后层柔光 → Additive bloom → 普通混合门框 → 门内三条旋转星涡；前层只放缠流、锁框与星屑。
- **多目标路径：** `KaiQiMenFeiVfx` 预建每个目标两条贝塞尔缠流（宽紫外缘 + 近黑本体 + 细青/紫边），命中后 0.19s 沿路径生长并持续小幅摆动；目标锁框由四个独立直角 `Line2D`、闭合菱形和竖缝构成，避免一个 `Line2D` 连接不相交角点。所有节点由同一导演销毁，没有逐目标 one-shot 孤儿节点。
- **结算与清理：** `KaiQiMenFeiPresentation` 使用 `OpenSeconds=0.56`、`TotalSeconds=1.56`，卡牌 `WaitOpenAsync()`（`Cmd.Wait`）→ `Impact()`（锁印音 + 缠流/括号/脉冲）→ `PowerCmd.Apply` → `WaitFinishAsync()`（导演 TCS + `Cmd.Wait` 兜底）→ `finally Abort()`。叠加版在 `PlayKaiQiMenFeiSeal(true)` 中额外叠一条 -8dB、0.78 basePitch 的低回声。Instant 下等待同步完成并在 deferred `_Ready` 前 Abort，不留下音效或后层。
- **音效：** Meowa 2s 机械门闩/空间吸附（4）与 1s 下行锁印（2）。脚本用 `smooth_band` 保留低噪原始层，叠加三段机械解锁铃、420→92Hz 吸附滑音与 880→587→392Hz 下行锁印，输出 1.35s/0.78s 16-bit 单声道 PCM；>6kHz 能量约 0.02%/0.00%。新 WAV 的 `.import` 改 `compress/mode=0`，两张缩放门扉 PNG 开 mipmaps。

**踩过的坑：**

1. **锁屏会让外部抓帧全部失效，但游戏仍可通过 HTTP 结算。** `ImageGrab` 连续输出锁屏画面，`PrintWindow` 在锁屏状态下单帧需数秒；不要据此误判特效缺失，也不要仅凭 state 正确宣布视觉通过。
2. **Agent `/action` 同时只允许一个动作在飞。** 出牌请求与 `run_console_command screenshot` 并发会得到 `action_in_flight`，不能用两个 HTTP 线程绕过。
3. **可靠的短期视觉验收法：** 临时在 VFX `_Process` 的自时钟阈值调用 `GetViewport().GetTexture().GetImage().SavePng("user://...")`，可直接抓游戏视口且不受 Windows 锁屏影响；按时间轴保存 7 帧后，必须删除临时代码、重新 publish 并 grep 确认无 `SavePng`/debug 残留。正式实现不应保留逐帧磁盘写入。

**验证：** 存档1普通版双敌仅 1 层虚弱；叠加版双敌 2 层易伤 + 2 层虚弱、叠加 3→2；三构装体各出现独立锁印，神器按原版规则抵消易伤而虚弱正常；7 帧视口图确认开门/缠流/双色锁印/淡出完整；Instant 约 63ms，数值正确无残留。`dotnet build` 0 警告 0 错误，最终 `dotnet publish -c Debug` 校验通过（PCK 1107 条目），`git diff --check` 与 386 文件编码检查通过。测试报告：`docs/测试报告/开启门扉特效音效测试_2026-12-25-21-18-45.md`。预算：Updream 实际 25/200（445→420）；Meowa 实际 6/25（230→224）。

**方案来源：** 卡图与卡牌效果；Updream `qwen-image-3.0-pro` 卡图参考生成独立门框，Meowa 两段 SFX；普通/加色分层与导演模式复用本文既有案例，锁屏内部视口抓帧为本次构建验证中形成的临时测试方案。
