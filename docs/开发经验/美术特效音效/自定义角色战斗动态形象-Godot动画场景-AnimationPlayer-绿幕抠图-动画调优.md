# 自定义角色的战斗动态形象（Godot动画场景）

**用户需求：** 给希儿做战斗中的动态形象（常态待机、攻击、施法），并打包进 Godot 项目构建。

**实现方案：** 不写 Spine，直接用 Godot 的 `AnimationPlayer` + 多张立绘做关键帧式的“换姿势 + 位移/缩放/特效”动画，由 BaseLib 自动接管：

1. **BaseLib 的 Godot 动画通道**：`BaseLib/Patches/UI/CustomAnimationPatch.cs` 在 `NCreature.SetAnimationTrigger` 上加了前缀——只要 `NCreature.HasSpineAnimation == false`，就把触发器转给场景里的 `AnimationTree / AnimationPlayer / AnimatedSprite2D`（`BaseLib.Utils.CustomAnimation` 按名字查找）。触发器与动画名对应关系：
   - `Idle` → `Idle`/`idle`；`Attack` → `Attack`/`attack`；`Cast` → `Cast`/`cast`；`PowerUp` → `PowerUp`/`powerup`
   - `Hit` → `Hit`/`Hurt`/`hit`/`hurt`；`Dead` → `Dead`/`Die`/`dead`/`die`；`Revive` → `revive`/`Revive`
   - `AnimationPlayer` 可以嵌在 `%Visuals` 下面，BaseLib 会递归找到。
2. **场景结构**：`CustomVisualPath` 指向的 `.tscn` 仍是普通 `Node2D` 根节点，BaseLib 的 `NCreatureVisualsFactory` 会把它转成 `NCreatureVisuals`（日志 `Auto-converted ... from Node2D to NCreatureVisuals`）。场景里必须有唯一名节点：`Visuals`（Node2D，放 Sprite 与 AnimationPlayer）、`Bounds`（Control）、`CenterPos`、`IntentPos`。`Bounds` 决定血条/hitbox，脚底在 `y=0`。
3. **动画必须自己回到 idle**：`AnimationPlayer` 播完非循环片段不会自动回 idle（Spine 的 `CreatureAnimator` 才有 NextState）。在每个非循环片段末尾加一条 **method 轨道**：`path=Anim`、`method=play`、`args=[&"idle"]`，即可循环衔接。
4. **施法动画需要额外补丁**：原版卡牌是在自己的 `OnPlay` 里 `await CreatureCmd.TriggerAnim(owner, "Cast", CastAnimDelay)` 的。本模组卡牌没有逐张调用，所以用一个 Harmony 前缀补上：`CardModel.OnPlayWrapper` 前缀里判断 `Owner.Character is Selee`，`CardType.Skill → "Cast"`、`CardType.Power → "PowerUp"`，用 `TaskHelper.RunSafely(CreatureCmd.TriggerAnim(creature, trigger, 0f))` 不阻塞结算。攻击牌不用管——`AttackCommand` 会自己触发 `Attack`。
5. **素材流水线**（`tools/character_anim/`）：
   - `process_sprites.py`：Updream 生成的纯绿底立绘 → 绿幕抠图（按 `G - max(R,B)` 做柔和 alpha + despill）→ 统一 960×1024 画布，**按脸部中心对齐**（bbox 中心会被镰刀带偏），脚底对齐 `y=1010`。
   - `build_scene.py`：用脚本生成 `.tscn`（Animation 资源、粒子、方法轨道），改参数后重新生成即可。
   - `validate_scene.gd`：`godot --headless --path . --script ...` 验证场景能加载、动画名齐全、method 轨道能把 `attack/cast` 带回 `idle`。
6. **动画调优**：待机不要给 `Body:position` 做上下位移（整张立绘平移看起来像跳/飘），只做绕脚底的极小缩放（±0.4%）和重心偏移；施法、变身这类姿势差异大的动作，拆成 4 张过渡姿势（如 `cast_start → cast_raise → cast_lift → cast`）再以 0.07–0.09s 交叉淡化，比单次 0.16s 硬切自然得多。攻击/施法的“延迟”由 `Selee.AttackAnimDelay`/`CastAnimDelay` 和关键帧时间共同决定：把命中帧放在 0.13s、`AttackAnimDelay=0.12f`，伤害数字和刀光就会同时出现；施法峰值放在 0.44s、总长 0.85s，避免动画拖在效果之后。
7. **构建**：新增 PNG 后必须先 `godot --headless --import --path .` 让 Godot 生成 `.import`/`.ctex`，再 `dotnet publish -c Debug` 导出 PCK；否则 PCK 里还是旧贴图。导出时可用 `exclude_filter` 排除 `tools/*`（原始大图不需要进包）。

**踩过的坑：**
- 当前账号可用（origin 档）的图片模型都不支持透明通道，`seedream-5.5` 直接 403 `MODEL_LEVEL_INSUFFICIENT`；只能用“纯绿底生成 + 本地抠图”。
- 不同姿势里 AI 会为了把大镰刀塞进画面而把角色整体缩小，统一按原图缩放会导致换姿势时头部跳大小；用脸部宽度/高度做少量比例校正（±5%）即可。
- `dotnet publish` 默认 Release 配置会报 `MSB4126`（解决方案没有 Release|Any CPU），要用 `-c Debug`。
- 游戏运行时 `Selee.dll` 被进程锁住，`dotnet build` 复制会失败；先 `save_and_quit` 再结束进程。
- **AnimationPlayer 切换动画时只写入新动画有轨道的属性**：`cast` / `powerup` 的 `Fx/Ring` 若被 `attack` / `hurt` 提前打断，环的 alpha 会停在打断瞬间并永久留在角色身上。修复方式是在所有非施法动画的起始帧显式写入 `Fx/Ring:modulate` 的 `a=0` 和默认 scale，`cast` / `powerup` 再补写自己没用的 `Fx/Flash` 归零；同一个属性不要在同一动画里写两条轨道。`tools/character_anim/build_scene.py` 的 `fx_reset()` 统一处理。

**验证：** 实机（存档1）`godot.log` 出现 `Registered scene ... selee_creature_anim.tscn` 与 `Auto-converted ... to NCreatureVisuals`；待机呼吸/环绕量子蝴蝶正常；打出攻击牌时角色前冲挥镰并爆出蝴蝶；打出技能牌时切到悬浮施法姿势并出现量子球环。日志无报错。

**方案来源：** 阅读 `sts2_src/src/Core/Nodes/Combat/NCreatureVisuals.cs`、`CreatureAnimator.cs`、`Commands/Builders/AttackCommand.cs` 与 BaseLib `Patches/UI/CustomAnimationPatch.cs`、`Utils/CustomAnimation.cs`、`Utils/NodeFactories/NCreatureVisualsFactory.cs`；实机截图验证。
