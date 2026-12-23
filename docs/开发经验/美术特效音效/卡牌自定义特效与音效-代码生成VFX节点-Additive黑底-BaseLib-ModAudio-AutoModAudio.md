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
