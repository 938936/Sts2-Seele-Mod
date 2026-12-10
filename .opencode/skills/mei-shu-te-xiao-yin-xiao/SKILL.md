---
name: mei-shu-te-xiao-yin-xiao
description: 为 Selee mod 开发/修改美术素材、战斗动画、卡牌特效（VFX）与音效（SFX），包括使用 Updream、Meowa/game-assets 生成素材、Godot 导入与 PCK 打包、BaseLib ModAudio 播放、动画场景与 fx_reset 防残留。Use when the user asks for 美术、立绘、动画、特效、刀光、VFX、音效、SFX、素材、Updream、Meowa、生成图片/音频. Triggers on keywords: 美术, 动画, 特效, 刀光, 音效, VFX, SFX, 素材, updream, meowa, 立绘.
---

# 美术、特效与音效开发

本 skill 总结 Selee 角色 mod 的美术资产、战斗动画、卡牌 VFX 和 SFX 的完整开发流程。

## 目录

1. [何时使用](#1-何时使用)
2. [预算规则](#2-预算规则)
3. [外部 AI 工具引用](#3-外部-ai-工具引用)
4. [关键路径与约定](#4-关键路径与约定)
5. [美术素材：角色立绘与战斗姿势](#5-美术素材角色立绘与战斗姿势)
6. [卡牌 VFX 素材](#6-卡牌-vfx-素材)
7. [VFX 代码实现](#7-vfx-代码实现)
8. [音效素材与播放](#8-音效素材与播放)
9. [战斗动画场景](#9-战斗动画场景)
10. [动画 FX 残留修复](#10-动画-fx-残留修复)
11. [导入、构建与测试](#11-导入构建与测试)
12. [提交前检查](#12-提交前检查)
13. [常见问题](#13-常见问题)
14. [本次案例：诞生=终末](#14-本次案例诞生终末)

---

## 1. 何时使用

- 用户要求给卡牌、能力、遗物加特效或音效。
- 用户要求制作/调整希儿的战斗动画、立绘、施法动作。
- 需要生成刀光、爆炸、法阵等 VFX 贴图，或斩击、出血、施法等 SFX。
- 需要把新 PNG/MP3 导入 Godot 并打进 PCK。
- 需要排查特效越界、方向不对、动画打断后特效残留等问题。

## 2. 预算规则

**用户未说明外部工具预算时，默认：**

- Updream：**100 积分**
- Meowa（game-assets）：**25 积分**

**用户明确说明预算时，以用户预算为准。**

执行要求：

- 生成前先查余额/报价：Meowa 用 `account credits`、`pricing`，单次任务用 `--quote`。
- 提交时用 `--max-credits N` 限制单次消耗，避免误超预算。
- 一个任务内的多张图、多个音效合计不能超过预算；记录实际消耗并汇报。
- 优先本地处理（裁剪、旋转、翻转、调色、合成、复用），不要为了微调反复重新生成。
- 免费方案优先：Meowa 的本地 SFX 合成、VFX Workshop、PIL 处理都不消耗积分。

## 3. 外部 AI 工具引用

### 3.1 Updream CLI

优先加载全局 skill `updream-cli`（目录 `C:\Users\joyce\.config\opencode\skills\updream-cli`），按其文档操作。

典型流程：

```bash
updream auth status
updream project list --search 希儿
updream project use <project_id>
updream canvas inspect
updream asset upload ./ref.png
updream model list --type image
updream generate image --new-node --prompt "..." --model <model> \
  --param ratio=16:9 --param image_resolution=1K --wait
updream task get <task_id>
```

用途：

- 生成希儿 Q 版战斗立绘（常态、攻击、施法多姿势）。
- 生成需要统一角色设定的连续姿势，可上传参考图。
- 预算以 Updream 积分计，默认 100。

注意：

- API Key 保存在 `~/.updream/cli.json`，不要写入仓库、脚本或聊天。
- 生成角色姿势时要求纯绿底（`#00FF00`），方便本地抠图；当前可用的图片模型不一定支持透明背景。
- 生成后先检查构图、姿势、武器完整性，再进入 `tools/character_anim/` 处理。

### 3.2 Meowa / game-assets

优先加载全局 skill `game-assets`（目录 `C:\Users\joyce\.agents\skills\game-assets`），使用其中的 `meowa.py`。

```powershell
cd C:\Users\joyce\.agents\skills\game-assets
python meowa.py --version
python meowa.py account credits
python meowa.py pricing
```

图片：

```powershell
python meowa.py image generate `
  --prompt "Game VFX asset: ... isolated on pure black background, no character, no text" `
  --model image-2.5 --quality detailed --resolution 1K --aspect-ratio 16:9 `
  --remove-bg standard `
  --output-dir "$env:TEMP\selee_vfx" `
  --max-credits 12 --json
```

音效：

```powershell
python meowa.py audio sfx-generate `
  --prompt "Ultra-fast crisp anime sword slash, sharp metallic whoosh, no music, no voice" `
  --duration 1 `
  --output-dir "$env:TEMP\selee_sfx" `
  --max-credits 6 --json
```

参考价格：`image-2.5` detailed 1K 约 5 积分/张；SFX 约 2 积分/秒。实际以 `pricing` 为准。

用途：

- 卡牌 VFX 贴图：刀光、爆炸、法阵、斩击轨迹。
- SFX：斩击、出血、施法、命中、Buff/Debuff。
- 背景移除、图片裁剪、局部编辑。

### 3.3 其它可用工具

- `ModelScope-Image-Generation-MCP`：如果当前会话暴露了 `text_to_image` / `text_image_to_image`，可作为备用图片生成通道。
- `game-assets` 的 `vfx` 本地工坊：刀光拖尾、残影、飞剑等可直接本地渲染，免费。
- PIL/Pillow：裁透明边、旋转、翻转、合成、调色，优先用于素材后处理。

## 4. 关键路径与约定

| 内容 | 路径 |
|------|------|
| 角色动画源图 | `tools/character_anim/source/*.png`（绿幕，`.gdignore` 防止 Godot 导入） |
| 角色动画处理 | `tools/character_anim/process_sprites.py` |
| 动画场景生成 | `tools/character_anim/build_scene.py` |
| 动画场景 | `Selee/images/scenes/selee_creature_anim.tscn` |
| 动画帧与 FX | `Selee/images/scenes/anim/` |
| 卡牌 VFX 贴图 | `Selee/images/scenes/vfx/` |
| VFX 代码 | `SeleeCode/Vfx/` |
| SFX 文件 | `Selee/audio/` |
| SFX 播放封装 | `SeleeCode/Audio/SeleeAudio.cs` |
| 施法动画补丁 | `SeleeCode/Patch/SeleeCardCastAnimationPatch.cs` |
| 角色视觉配置 | `SeleeCode/Character/Selee.cs` |
| 开发经验 | `docs/开发经验.md`（#28 动画、#29 特效音效） |
| 测试报告 | `docs/测试报告/` |

## 5. 美术素材：角色立绘与战斗姿势

### 5.1 生成要求

- Q 版三头身、深紫黑短发、蓝白蝴蝶发饰、白蓝连衣裙、白紫镰刀。
- 参考 `Selee/images/scenes/星希模型.png`。
- 纯绿底（`#00FF00`），角色完整入镜，武器不要被裁切。
- 姿势：`idle`、`windup`、`attack`、`cast_start`、`cast_raise`、`cast_lift`、`cast`、`hurt`、`die`。
- 同一批图保持角色脸型、发型、服装、武器比例一致；必要时上传参考图。

### 5.2 处理流程

```powershell
python tools/character_anim/process_sprites.py
python tools/character_anim/build_scene.py
godot --headless --import --path .
dotnet publish -c Debug
```

`process_sprites.py` 负责：

- 按 `G - max(R,B)` 做绿幕抠图 + despill。
- 统一 960×1024 画布。
- 按脸部中心对齐（不要按 bbox 中心，镰刀会把中心带偏）。
- 脚底对齐 `y=1010`。

### 5.3 动画场景约定

- 根节点是普通 `Node2D`，BaseLib 会自动转成 `NCreatureVisuals`。
- 必须有唯一名节点：`Visuals`、`Bounds`、`CenterPos`、`IntentPos`。
- `AnimationPlayer` 放在 `Visuals` 下。
- 剪辑名：`idle`（循环）、`attack`、`cast`、`hurt`、`die`、`revive`、`powerup`、`relaxed`。
- 非循环剪辑末尾用 method 轨道调用 `Anim.play("idle")`。
- `Selee.cs` 配置：
  - `AttackAnimDelay = 0.12f`
  - `CastAnimDelay = 0.12f`
  - `DeathAnimTime = 1.5f`

## 6. 卡牌 VFX 素材

### 6.1 生成与后处理

- 刀光类：要求“水平、主体笔直、尾部轻微上勾”，避免整条大幅下弯。
- 纯黑底 + 淡蓝色发光，运行时用 Additive 混合，黑底自然透明。
- 也可让 Meowa `--remove-bg standard` 直接生成透明 PNG。
- 生成后检查：主体是否水平、尾部方向是否正确、是否有多余角色/文字/水印。
- 用 PIL 按 alpha 阈值（如 `>8`）裁掉透明边，四周留 16px 边距：

```python
from PIL import Image
im = Image.open(src).convert("RGBA")
box = im.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox()
im.crop(box).save(dst, optimize=True)
```

- 如果尾部方向反了，直接 180° 旋转素材，比重新生成更稳：

```python
im = im.transpose(Image.Transpose.ROTATE_180)
```

### 6.2 命名与目录

- 放在 `Selee/images/scenes/vfx/`。
- 使用蛇形小写：`dan_sheng_sweep.png`、`dan_sheng_cross_slash.png`。
- 新增 PNG 后必须运行 `godot --headless --import --path .` 生成 `.import`，否则 PCK 里还是旧图。

## 7. VFX 代码实现

### 7.1 基本模式

- 继承 `Node2D`，在 `_Ready()` 里动态创建 `Sprite2D`。
- 使用 Additive 材质：

```csharp
var material = new CanvasItemMaterial
{
    BlendMode = CanvasItemMaterial.BlendModeEnum.Add,
};
```

- 用 `CreateTween()` 做位移、缩放、透明度动画；结束后 `QueueFreeSafely()` 自销毁。
- 纹理加载：

```csharp
var texture = ResourceLoader.Load<Texture2D>(path, null, ResourceLoader.CacheMode.Reuse);
```

### 7.2 挂载与边界

- 挂到 `NCombatRoom.Instance.CombatVfxContainer`，它是战斗 VFX 容器，位于战斗场景之上。
- 单敌特效用 `enemy.GetCreatureNode().VfxSpawnPosition`。
- 横扫类特效必须按敌人包围范围计算，不能写死屏幕宽度：

```csharp
float bladeWidth = Mathf.Max(1100f, (maxX - minX) + 620f);
float endRight = Mathf.Min(maxX + 90f, Mathf.Max(maxX + 20f, viewportRight - 80f));
float startRight = minX - 120f;
float startOffset = startRight - endRight;
float nodeX = endRight - bladeWidth * 0.5f;
```

- 节点最终中心 = `endRight - bladeWidth / 2`，动画从 `startOffset` 移动到 `0`。
- 这样刀光会在最右侧敌人处收尾，不会越出屏幕。

### 7.3 时序

- 伤害类特效用 `AttackCommand.BeforeDamage` 触发，保证刀光和伤害数字同时出现：

```csharp
.BeforeDamage(async () =>
{
    DanShengZhongMoFx.PlaySweep(CombatState!);
    await Cmd.Wait(0.14f);
})
```

- 二段效果：主伤害后 `await Cmd.Wait(0.26f)`，再生成 X 刀光、播放出血音效、`await Cmd.Wait(0.08f)` 后结算真实生命损失。
- 如果主伤害已击杀所有二段目标，直接 `return`，不要空放音效。

### 7.4 安全兜底

所有 VFX 入口先判断：

```csharp
if (TestMode.IsOn) return;
var room = NCombatRoom.Instance;
if (room == null) return;
```

避免测试模式、求解器模拟、无战斗场景时报错或刷特效。

### 7.5 参考实现

- `SeleeCode/Vfx/DanShengSweepVfx.cs`：横扫刀光、Additive、Tween、边界收尾。
- `SeleeCode/Vfx/DanShengCrossSlashVfx.cs`：X 刀光、红色残光、血滴 Polygon2D。
- `SeleeCode/Vfx/DanShengZhongMoFx.cs`：按敌人位置计算范围、挂载、音效入口。

## 8. 音效素材与播放

### 8.1 生成

- 用 Meowa `audio sfx-generate`。
- 战斗 SFX 控制在 1–2 秒；不要带音乐、人声、长尾混响。
- 斩击：干脆、金属感、空气切割感。
- 出血：湿、闷、带喷溅/滴落感。
- 生成后检查：开头静音、削波、突兀结尾。

### 8.2 播放

使用 BaseLib `AutoModAudio`：

```csharp
private static readonly AutoModAudio Audio = new(MainFile.ResPath + "/audio");

public static void PlaySweep()
{
    if (TestMode.IsOn) return;
    Audio.PlaySfx("dan_sheng_sweep.mp3", volume: -2f, pitchVariation: 0.035f);
}
```

- 文件放 `Selee/audio/`，保留 `.import`。
- 可调 `volume`（dB）、`pitchVariation`（避免每次完全一样）。
- 播放前判断 `TestMode.IsOn`；不要在求解器/测试模式里播放。

## 9. 战斗动画场景

- 场景由 `tools/character_anim/build_scene.py` 生成，不要手改 `.tscn` 后忘记同步生成脚本。
- 动画触发器由 BaseLib 的 `CustomAnimation` 转发；非循环动画末尾用 method 轨道回 `idle`。
- 技能/能力牌的施法动画由 `SeleeCardCastAnimationPatch` 统一补上：
  - `CardType.Skill -> "Cast"`
  - `CardType.Power -> "PowerUp"`
  - 不 `await` 动画，避免阻塞卡牌结算。
- 攻击动画由 `AttackCommand` 自动触发，不需要额外补丁。

## 10. 动画 FX 残留修复

**关键经验：Godot `AnimationPlayer` 切换动画时，只会写入新动画有轨道的属性。**

如果 `cast` / `powerup` 的 `Fx/Ring` 在 0.48–0.7s 被 `attack` / `hurt` 打断，而 `attack` 没有 `Fx/Ring` 轨道，环的 alpha 会停在打断瞬间，永久留在角色身上。

修复方式（`build_scene.py` 的 `fx_reset()`）：

- 所有动画起始帧显式写入：
  - `Fx/Ring:modulate` alpha = 0
  - `Fx/Ring:scale` = 默认值
  - `Fx/Flash:modulate` alpha = 0
  - `Fx/Flash:scale` = 默认值
- 对自身会动画这些属性的片段做跳过，避免同一属性重复轨道：
  - `attack` / `hurt` 不重复写 `Fx/Flash`
  - `cast` / `powerup` 不重复写 `Fx/Ring`
- 修改后重新运行 `build_scene.py`、`godot --headless --import`、`dotnet publish -c Debug`。

验证用例：

1. 打出一张带施法动作的技能牌（如「量子化」）。
2. 约 0.5s 后（光圈接近峰值）立刻打出攻击牌（如「诞生=终末」）。
3. 等待 1.6s 截图，确认角色身上没有残留光圈。

## 11. 导入、构建与测试

### 11.1 导入与打包

```powershell
godot --headless --import --path .
dotnet build
dotnet publish -c Debug
```

- 新增/修改 PNG、MP3、`.tscn` 后必须重新 import。
- `.pck` 只由 `dotnet publish` 生成；`dotnet build` 只复制 DLL/JSON。
- 发布前确认 PCK 中包含新资源；日志里能看到对应 `.ctex`/`.mp3str`。

### 11.2 游戏内测试

使用 `zi-dong-hua-ce-shi` skill：

- 启用调试控制台（`STS2_ENABLE_DEBUG_ACTIONS=1`）。
- 用 `sts2-agent` 的 `decide` / `act` / `get_game_state` 驱动。
- 控制台跳到目标战斗、塞牌、施加能力、改能量。
- 用帧抓取确认刀光形状、方向、收尾位置、X 刀光、血滴。
- 检查 `%APPDATA%\SlayTheSpire2\logs\godot.log`：
  - 无 missing texture / audio / Tween / Animation 报错。
  - BaseLib 出现 `Creating new player for Sfx`。

## 12. 提交前检查

- 不要提交 API Key、`.env`、`~/.updream/cli.json`。
- 扫描暂存区：

```powershell
git grep --cached -n -I -E 'sk-[A-Za-z0-9]|api[_-]?key|Bearer[[:space:]]+[A-Za-z0-9]|MEOWA_API_KEY|password|secret'
```

- `.gitignore` 至少包含 `__pycache__/`、`*.pyc`。
- 工具脚本使用 `tempfile.gettempdir()`，不要写死个人绝对路径。
- 素材、`.import`、动画场景、工具脚本、开发/测试文档一起提交；本地 IDE/OpenCode 配置不要提交。

## 13. 常见问题

| 问题 | 原因 | 修复 |
|------|------|------|
| 刀光越出屏幕 | 使用固定宽度/固定终点 | 按 `NCreature.VfxSpawnPosition` 算最左/最右，终点钳制到最右敌人和视口 |
| 刀光方向/弯曲不对 | 素材本身方向错 | 用 PIL 旋转/翻转素材，优先于重新生成 |
| 施法后蓝色光圈残留 | 打断动画没有重置 `Fx/Ring` | 用 `fx_reset()` 在所有动画起始帧归零 |
| 新贴图不生效 | 没跑 Godot import，或 PCK 没重打 | `godot --headless --import` + `dotnet publish -c Debug` |
| 音效不响 | 路径错/未 import/TestMode | 检查 `ResPath/audio`、`.import`、`TestMode`、`godot.log` |
| 测试模式/求解器报错 | VFX 在无战斗场景创建节点 | 入口判 `TestMode.IsOn` + `NCombatRoom.Instance == null` |
| 特效和伤害不同步 | 在 `OnPlay` 开头播放 | 用 `BeforeDamage` + `Cmd.Wait` 对齐命中帧 |
| 动画切换后姿势残留 | 新动画缺少旧属性轨道 | 起始帧显式归零；避免同一属性重复轨道 |

## 14. 本次案例：诞生=终末

需求：横扫刀光 + 量子坍缩 X 刀光 + 两段斩击音效。

实现要点：

- 素材：Meowa `image-2.5` 生成横扫和 X 刀光；`audio sfx-generate` 生成干脆斩击与出血斩击。刀光要求水平、尾部上勾；生成后按 alpha 裁剪、必要时 180° 旋转。
- VFX：`DanShengSweepVfx` + `DanShengCrossSlashVfx`，Additive 混合，Tween 位移/缩放/淡出，`QueueFreeSafely()` 自销毁。
- 范围：按所有可命中敌人的 `VfxSpawnPosition` 计算最左/最右；`endRight` 钳制到最右敌人和视口，刀光在最右敌人处收尾。
- 时序：`BeforeDamage` 播放横扫 + `Cmd.Wait(0.14f)`；主伤害后 `Cmd.Wait(0.26f)`，生成 X 刀光、播放出血音效、`Cmd.Wait(0.08f)` 后结算真实生命损失。
- 音效：`SeleeAudio` 使用 `AutoModAudio`，文件放 `Selee/audio/`。
- 动画：新增 `selee_creature_anim.tscn` 与 `SeleeCardCastAnimationPatch`；用 `fx_reset()` 修复施法动画被攻击打断后的蓝色光圈残留。
- 测试：存档1 实机验证伤害、刀光范围、X 刀光、音效与动画打断；测试报告在 `docs/测试报告/`。
- 预算：本案例 Meowa 实际消耗 21/50 积分；Updream 未使用。
