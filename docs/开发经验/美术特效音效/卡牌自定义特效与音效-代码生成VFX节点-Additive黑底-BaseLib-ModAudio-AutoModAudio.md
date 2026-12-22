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
