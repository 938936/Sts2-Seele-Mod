# 卡牌演出式全屏动画（背景压暗 → 等音效播完 → 水晶碎片发散 → 还原）

**用户需求：** 「如朝露，消散于晨曦」打出时播放指定语音；背景在 0.75s 内渐变为黑色（70% 不透明度，**只压暗背景，不压暗角色和敌人**）；语音播完前一瞬间播放水晶碎裂音效，同时从所有敌人中间向外发散深蓝色水晶碎片 + 淡蓝色光效，0.25s 内发散完成并结算伤害；之后 0.5s 内还原背景；动画可能被打断，不能留下残留。后续又追加：因为原语音尾部有约 1.2s 停顿，碎裂与伤害提前 1.2s；碎裂特效不要蝴蝶剪影/边框，只要从中心发散的水晶碎片和光效（参考卡图）。

**实现方案：**

1. **只压暗背景：改 `%BgContainer` 的 `Modulate`**：战斗房间结构是 `CombatRoom > CombatSceneContainer(ZIndex=-10) > {BgContainer, BackCombatVfxContainer, AllyContainer, EnemyContainer}`。`BgContainer` 在角色/敌人之前绘制，所以把它的 `Modulate` 从 1 乘到 0.3（= 70% 黑），就只有背景变暗，角色、敌人、战斗 UI 全部保持原亮度。用 `_Process` 每帧 `Mathf.MoveToward` 推进一个 `_level`（0.75s 变暗 / 0.5s 还原）再套用，比 tween 更稳（目标节点被释放也不会留下悬空 tween）。
2. **提前 1.2s 触发碎裂**：`PlaySfx` 返回的 `AudioStreamPlayer.Stream.GetLength()` 拿到真实时长，等待 `max(length - 1.2s, fallback)`；同时仍用 `Task.WhenAny(finished, Cmd.Wait(wait))` 兜底（战斗结束、`FastMode.Instant`、播放器被池回收都不会卡死结算）。这样不写死时长，换素材仍自适应。
3. **水晶碎裂：`Polygon2D` + `Line2D` 程序化碎片，不用贴图、不做剪影**：`SeleeCode/Vfx/RuZhaoLuCrystalBurstVfx.cs` 继承 `Node2D`，在 `_Ready` 里按角度均分 + 抖动生成 30 片"矛头"碎片（尖端朝外，`Rotation` 指向外侧），深蓝本体 `Polygon2D` + 亮白描边 `Line2D`（`Antialiased`）+ 单侧淡蓝高光面 `Polygon2D`（加色），另有 12 条细长淡蓝光条与一张 `liang_zi_aura.png` 的加色辉光做爆心；每片用 Tween 从 0.16 倍缩放到 1（Expo/Out，0~0.05s 随机延迟）形成"由中心向外发散"，整体 0.25s 展开、0.08s 停留、0.28s 淡出后 `QueueFreeSafely()`。
   - **不要再套蝴蝶剪影蒙版**：用户明确要求"不要蝴蝶边框"，只是从中心发散的水晶碎片 + 光效；贴图剪影会带出边界线，观感与参考图差很远。
   - 爆点取敌人包围盒中心，但按 `viewport` 做一次轻量钳制（`radius*0.55` / `radius*0.45`），否则敌人贴右边缘时半屏特效都在屏幕外。
   - 碎片用 `Polygon2D` 画，边缘是硬边；靠 `Line2D` 描边 + 加色高光来"抛光"，比纯多边形干净得多。

4. **时序与伤害对齐**：`AttackCommand.BeforeDamage(async () => { screen.Break(state); await Cmd.Wait(0.25f); })` —— 碎裂开始的同时播音效，`Cmd.Wait(0.25f)` 结束正好是扩散完成帧，随后才真正结算伤害。整体 `try/finally` 包住，`finally { screen?.FadeOut(); }` 保证异常/中断也会还原背景。
5. **打断与残留加固**：
   - 导演节点挂在房间上：战斗结束/切房间时随房间释放，**不可能**残留到奖励或地图界面。
   - `_Process` 里加 20s 自毁兜底：万一卡牌流程没走到 `FadeOut`，背景也会自己还原。
   - 静态持有者只在"实例有效且仍在树内"时复用，否则重建；击杀后 `AutoPlay` 重放复用同一个导演节点。
   - 水晶节点用一条根 Tween 统一淡出并自销毁（`TweenCallback` → `QueueFreeSafely`），碎片本身不依赖外部回调。
6. **敌人数量为 0 时**：`RuZhaoLuCrystalBurstVfx.Create` 返回 null，只有背景与音效，不建空节点。

**踩过的坑：**

- **全屏黑幕会连角色/手牌一起压暗**：本次改为直接乘 `%BgContainer` 的 `Modulate`（见第 1 点），才是“只修改背景”。
- **不要用 `Task.Delay` 等音效**：不走 `Cmd.Wait` 就不会被 `FastMode.Instant` / 战斗结束短路，播放器被池回收时还可能永远等下去。
- **不要给碎裂特效套剪影蒙版**：用户明确要“从中心发散的水晶碎片 + 淡蓝光效”，加蝴蝶蒙版会带出边界线，和参考图差距很大。
- **`Stream.GetLength()` 返回 double**，C# 里要显式转 `float`。
- 截图验证时游戏窗口失焦会触发 `MuteInBackground`（静音 + 限 30FPS），`PrintWindow` 抓到的帧可能滞后，**不要用这种帧判断 0.5s 这种短时淡出**；判时长用 `act` 调用耗时 + 日志，观感另找“加长 Spread/Hold”的临时构建看（看完立刻改回）。

**验证：** 实机（存档1）控制台 `fight NIBBITS_NORMAL` / `CULTISTS_NORMAL` + `card SELEE-RU_ZHAO_LU_XIAO_SAN_YU_CHEN_XI` 实测：背景 0.75s 内压暗、角色/敌人/手牌亮度不变；语音尾部前 1.2s 从敌群中心发散深蓝水晶碎片与淡蓝光条，扩散完成帧结算伤害（敌人格挡 120 → 92）；`act` 单次耗时约 3.1s（改前 4.5s）；0.5s 后背景还原、无残留；击杀后 `AutoPlay` 重放复用同一导演节点；`godot.log` 无 shader/缺贴图/音效流错误。

**方案来源：** `SeleeCode/Vfx/DanShengZhongMoFx.cs`（`BeforeDamage` 时序）、`sts2_src/scenes/rooms/combat_room.tscn` + `src/Core/Nodes/Rooms/NCombatRoom.cs`（`CombatSceneContainer/ZIndex` 与 `%BgContainer` 子节点顺序）、BaseLib `Audio/ModAudio.cs`（`PlaySfx` 返回 `AudioStreamPlayer`）、`sts2_src/src/Core/Commands/Cmd.cs`（`Wait` 的 FastMode/战斗结束短路）、`AttackCommand.BeforeDamage`（每次命中前回调）。
