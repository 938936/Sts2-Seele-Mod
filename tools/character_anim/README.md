# Character battle visual pipeline

生成/更新希儿在战斗中的动态形象（`Selee/images/scenes/selee_creature_anim.tscn`）。

## 素材来源

`source/*.png` 是 Updream（Seedream 5.0 Flash）生成的**纯绿底（#00FF00）**全身立绘：

| 文件 | 用途 |
| --- | --- |
| `idle.png` | 常态待机（呼吸、环绕量子蝴蝶） |
| `windup.png` | 攻击蓄力 |
| `attack.png` | 攻击挥砍 |
| `cast_start.png` | 施法起手（站姿，抬手持小光球） |
| `cast_raise.png` | 施法抬臂（武器转到身后，光球变大） |
| `cast_lift.png` | 施法上浮（脚尖离地，光球与光环） |
| `cast.png` | 施法峰值（悬浮，量子球） |
| `hurt.png` | 受击 |
| `die.png` | 倒地 |
| `butterfly.png` | 粒子贴图（量子蝴蝶） |

> 当前账号可用的图片模型都不支持透明背景，因此统一用绿底生成再本地抠图。
> 生成时请保持“Q版三头身、深紫黑短发、蓝白蝴蝶发饰、白蓝连衣裙、白紫镰刀”的设定，
> 并以 `Selee/images/scenes/星希模型.png` 作为参考图。

## 处理流程

```powershell
# 1. 绿幕抠图 + 对齐（960x1024，脸部居中、脚底 y=1010）
python tools/character_anim/process_sprites.py

# 2. 生成 Godot 场景（AnimationPlayer 剪辑 + 粒子）
python tools/character_anim/build_scene.py

# 3. 让 Godot 导入新贴图（必须，否则 PCK 里仍是旧图）
godot --headless --import --path .

# 4. 构建 / 导出 PCK（需要 GodotPath 指向 Godot 4.5.1 mono）
dotnet build
dotnet publish -c Debug
```

## 场景约定

- 根节点是普通 `Node2D`；BaseLib 会把它自动转成 `NCreatureVisuals`。
- 必须有唯一名节点 `Visuals`、`Bounds`、`CenterPos`、`IntentPos`。
- `AnimationPlayer` 放在 `Visuals` 下，剪辑名：`idle`（循环）、`attack`、`cast`、`hurt`、`die`、
  `revive`、`powerup`、`relaxed`。
- 非循环剪辑末尾用 method 轨道调用 `Anim.play("idle")` 回到待机。

## 验证

```powershell
godot --headless --path . --script res://tools/character_anim/validate_scene.gd
```

输出应包含 9 个动画、`autoplay current=idle`，以及 `after attack -> idle` / `after cast -> idle`。

游戏内快速抽帧（需要游戏已启动）：

```powershell
python tools/character_anim/fast_capture.py castseq 0 1.8   # 打出0号手牌并录1.8s
python tools/character_anim/fast_capture.py idlecheck -1 4  # 只录4s待机
```

## 动画调优记录

- **待机**：不再整体上下位移（取消 `Body:position` 的 5px bob），只保留绕脚底的极小呼吸缩放与重心偏移，避免角色“飘”。
- **施法**：用 `cast_start → cast_raise → cast_lift → cast` 四张过渡姿势，每段约 0.07–0.09s 交叉淡化，
  总长 0.85s（0.44s 到达施法峰值）；能力牌 `powerup` 同结构，总长 0.95s。
- **攻击**：总长 0.72s，0.13s 命中；`Selee.AttackAnimDelay = 0.12f` 让伤害结算与刀光命中帧对齐。
- **卡牌效果同步**：`Cast` 触发器在 `CardModel.OnPlayWrapper` 前缀发出（不等待），卡牌效果与角色动作同时开始。
