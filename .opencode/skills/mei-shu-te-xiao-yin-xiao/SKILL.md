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
15. [本次案例：如朝露，消散于晨曦](#15-本次案例如朝露消散于晨曦)
16. [本次案例：如晚星，谧引归途](#16-本次案例如晚星谧引归途)
17. [本次案例：化虚为实](#17-本次案例化虚为实)
18. [本次案例：溯回海语的摇篮](#18-本次案例溯回海语的摇篮)
19. [本次案例：凋零，只为盛开](#19-本次案例凋零只为盛开)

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
| 开发经验 | `docs/开发经验/美术特效音效/`（按文件名关键词检索，含角色动画、特效音效、演出导演等） |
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
- **特效大小固定**：特效的尺寸（缩放、半径、大小等）应使用固定值，**不随敌人大小变化**（不要按 `Hitbox.Size.Y`、`Bounds`、目标高度等动态计算）。仅当用户明确要求时才随目标大小缩放。敌人位置只用于计算特效的覆盖范围/锚点（最左/最右、群中心等）。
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
- **注意**：演出类计时就用 `Cmd.Wait`，不要用 `GetTree().CreateTimer` 绕过。Instant（含 CombatSolver 的 Instant 部署）是游戏机制，用来快速跳过动画；绕过它会让快速测试/自动部署被迫等满演出。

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

### 8.2 Meowa 音效噪音检查与平滑化

Meowa `audio sfx-generate` 的结果可能带有明显的高频嘶声、刺耳瞬态或噪声长尾；提示词写了 `no noise` 也不能保证没有。**不要一不满意就重复付费生成**，先保留 raw 素材，用本地 numpy/miniaudio 检查并混音（0 积分）。

- 生成提示词可写 `smooth, warm, clean tonal body, soft transient, minimal high-frequency hiss`，但仍须检查成品。
- 除听感外，至少检查：时长、峰值及峰值时间、开头/结尾静音、频谱质心、`>6kHz` 能量占比。若质心在 **6–8kHz** 或 `>6kHz` 能量过半，通常已经很刺耳；指标只用于定位，最终以游戏内听感为准。
- **轻/中度噪音：滤波原始层 + 平滑音调层。** 用 FFT 柔和高通（约 80–140Hz，去隆隆声）与低通（约 3.2–3.8kHz，去嘶声），原始层只保留约 40–60%，再加入连续音高滑音、正弦低频主体或柔和晶体和弦。不要做硬截频，也不要在滤波后单独把原始层重新归一化到旧峰值，否则噪音会再次变大。
- **重度噪音：不要继续叠正弦遮盖，直接改为本地柔和合成。** 推荐“暖色正弦铺底 + 平滑起音钟琴 + 极轻低通气息”，原始 MP3 仅作节奏参考或完全弃用。
- 起音做 6–12ms 淡入、尾部做 80–220ms 淡出，可用轻微 `tanh` 软削波；最终母带峰值与 `PlaySfx` 音量都要适当降低。命中音的瞬态应靠近 0s，挥砍音的主要峰值应靠近 `BeforeDamage` 命中帧，不能为追求柔和把节奏拖晚。
- 输出 16-bit 单声道 PCM WAV，`.import` 设 `compress/mode=0`，重新 import/publish 后实机确认音画同步、无削波、无噪声残留与音频报错。

FFT 柔和滤波示例（完整实现见 `tools/vfx/make_die_jia_da_ji.py` 的 `smooth_band`）：

```python
spectrum = np.fft.rfft(samples)
frequency = np.fft.rfftfreq(len(samples), 1.0 / SAMPLE_RATE)
response = (1.0 - np.exp(-((frequency / high_pass) ** 4))) * np.exp(-((frequency / low_pass) ** 4))
filtered = np.fft.irfft(spectrum * response, n=len(samples)).astype(np.float32)
```

参考案例：

- `tools/vfx/make_die_jia_da_ji.py`：滤波原始层 + 音高滑音/低频主体/晶体和弦，解决「叠加打击」噪音感过重。
- `tools/vfx/make_bai_hua_ling_yu.py`：重度高频噪音时完全改成本地 `soft_pad` / `soft_bell` / `soft_air` 合成。
- `tools/vfx/make_hai_yong_sheng_xi.py`：低通原始水声 + 本地柔和铺底、钟琴、水泡与带限水花。

### 8.3 播放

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

- 不要提交 API Key、`.env` 等凭据文件。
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
| Meowa 音效嘶声/噪音感过重 | 原始素材高频能量与刺耳瞬态过强，或滤波后又归一化放大 | 按 §8.2 检查频谱；轻中度用柔和滤波 + 音调层，重度直接本地柔和合成，降低母带峰值 |
| 固定时长演出被压成一帧 | Instant 快速模式（CombatSolver `CombatInstantModePatch` 会把 Combat/Commands 内的 `PrefsSave.FastMode` 读成 `Instant`） | 正常现象，不要用场景树计时器绕过；要看演出就把部署速度切回跟随游戏 |
| 测试模式/求解器报错 | VFX 在无战斗场景创建节点 | 入口判 `TestMode.IsOn` + `NCombatRoom.Instance == null` |
| 特效和伤害不同步 | 在 `OnPlay` 开头播放 | 用 `BeforeDamage` + `Cmd.Wait` 对齐命中帧 |
| 特效随敌人忽大忽小 | 按目标 `Hitbox.Size.Y` / `Bounds` 动态算尺寸 | 尺寸用固定值（用户要求时才随目标缩放）；敌人位置只用于覆盖范围/锚点 |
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

## 15. 本次案例：如朝露，消散于晨曦

需求：打出时播放语音；**只把背景**在 0.75s 内压暗到 70% 黑（角色/敌人/UI 不变）；语音尾部停顿时播放水晶碎裂音效 + 从敌群中间向外发散的深蓝水晶碎片与淡蓝光效，0.25s 扩散完成并结算伤害；之后 0.5s 还原背景；被打断不能残留。

实现要点：

- 背景：`SeleeCode/Vfx/RuZhaoLuChenXiScreenFx.cs` 是挂在房间上的普通 `Node` 导演，把 `%BgContainer.Modulate` 从 1 乘到 0.3（`_Process` 里 `Mathf.MoveToward` 推 `_level`，0.75s 变暗 / 0.5s 还原）——这是“只压暗背景”的正确做法；随房间释放；20s 自毁兜底；`finally` 一定 `FadeOut()`。
- 提前碎裂：`PlaySfx` 返回的 `AudioStreamPlayer.Stream.GetLength()` 拿真实时长，等待 `max(length - 1.2s, fallback)`，再用 `Task.WhenAny(finished, Cmd.Wait(wait))` 兜底（战斗结束 / `FastMode.Instant` / 播放器被回收）。**不要写死时长**。
- 水晶碎裂：`SeleeCode/Vfx/RuZhaoLuCrystalBurstVfx.cs`（`Node2D`）在 `_Ready` 里按角度生成 30 片矛头状 `Polygon2D`（深蓝本体 + 单侧淡蓝高光面 + `Line2D` 亮白描边）与 12 条淡蓝光条，加一张 `liang_zi_aura.png` 加色辉光做爆心；每片 Tween 从 0.16 缩放到 1 形成由中心向外发散，0.25s 展开 / 0.08s 停留 / 0.28s 淡出后自毁。**不要套蝴蝶剪影蒙版**（用户明确不要边框）；爆点按视口轻量钳制，避免敌人贴边时特效全在屏幕外；挂在 `CombatVfxContainer`（角色之上、UI 之下）。
- 时序：`BeforeDamage(async () => { screen.Break(state); await Cmd.Wait(0.25f); })`，再结算伤害；`finally` 里 `FadeOut()`。
- 音效：`Selee/audio/ru_zhao_lu_chen_xi.mp3`（用户提供）、`ru_zhao_lu_glass_break.mp3`（Meowa `audio sfx-generate`，2s）。
- 测试注意：抓帧时窗口失焦会 `MuteInBackground`（限 30FPS + 静音），短时淡出别用这种帧判定；看水晶形状可临时把 `SpreadSeconds/HoldSeconds` 调大（1.6s/1.2s）发布 debug 包，看完立刻改回 0.25s/0.08s 再发布。
- 详细记录：`docs/开发经验/美术特效音效/卡牌演出式全屏动画-只压暗BgContainer-等音效播完-水晶碎片-Polygon2D-Line2D.md`；测试报告 `docs/测试报告/如朝露消散于晨曦特效音效测试_2026-12-10-18-48-13.md`。
- 预算：Meowa 实际 9/50 积分（水晶音效 4 + 早期蝴蝶剪影 5，剪影方案最终弃用）；Updream 未使用。

## 16. 本次案例：如晚星，谧引归途

需求：打出时播放指定音效（0.89s），**音效开始播放 0.2s 后**施加「星环爆发」；同时在屏幕中间展开光翼特效（参考卡图：白青发光羽翼 + 光环 + 中心光爆）。

实现要点：

- 素材：**只让 AI 画翅膀本体**。Updream `qwen-image-3.0-pro`（16:9 1K，上传卡图作参考图）出纯黑底光翼，一次成功 25 积分；辉光/中心闪光/星尘全部代码生成，比多生成几张图更可控也更省积分。
  - `origin` 会员用不了 `gpt-image-2-6-*`/`seedream-5.0-pro`（403 `MODEL_LEVEL_INSUFFICIENT`）；失败时复用已建节点：`generate image --node <id> --model ...`。
- 本地派生（`tools/vfx/make_wanxing_wings.py`）：主图 alpha = `luma^0.88` + 裁边；辉光图 = 对 alpha/RGB 分别高斯模糊并加边距，几何与翅膀完全对齐。
- VFX：`SeleeCode/Vfx/RuWanXinWingsVfx.cs`（`Node2D`）——bloom（加色，1.12 倍）+ wings（加色，`scale.x` 0.18→1 Expo/Out 0.4s 做“展开”）+ `liang_zi_aura` 中心闪光 + `CpuParticles2D` 星尘；根节点一条 Tween：`Open+Hold` → 0.5s 淡出 → 自毁。
- 挂载：`room.BackCombatVfxContainer`（角色之后、背景之前）——挂 `CombatVfxContainer` 会把角色和敌人一起洗白；`GlobalPosition` 赋值已自动换算 `SceneContainer` 的镜头缩放/偏移，实测光柱正落在屏幕水平中心。
- 时序：`OnPlay` 里 `RuWanXinMiYinGuiTuFx.Play()` → `await Cmd.Wait(0.2f)` → `PowerCmd.Apply<XingHuanBaoFaPower>`；VFX/音效只在 `LocalContext.IsMe(base.Owner)` 时播（卡牌 `Owner` 本身是 `Player`）。
- 音效：`Selee/audio/ru_wan_xin_mi_yin_gui_tu.wav`（用户提供，`compress/mode=0` 走 PCM 保真）。
- 测试注意：`win_control.py` 一帧 0.65–0.87s，1.5s 演出可能抓不到；**临时把 Open/Hold/Fade 放大到 0.9/2.4/1.2 发布一版**看清开合，再改回 0.4/0.6/0.5。判帧用区域亮度均值。CombatSolver 面板是半透明遮罩，会把左半光环压暗成灰棕色，别当成特效 bug。
- 详细记录：`docs/开发经验/美术特效音效/屏幕中央展开光翼特效-AI单图+程序化分层-BackCombatVfxContainer-延迟施加能力-Cmd.Wait.md`。
- 预算：Updream 实际 25/100 积分；Meowa 未使用（辉光用 PIL 本地派生）。

## 17. 本次案例：化虚为实

需求：打出时播放音效 1；从角色右侧中部射出白色柔光激光，0.6s 后命中目标模型中心；命中瞬间停音效 1、播音效 2、在目标中心生成球形爆炸并同时结算伤害；伤害后 0.6s 内淡出；打断不得残留。

实现要点：

- 素材：只生成**爆炸球**一张（Meowa `image-2.5` detailed 1K 1:1 纯黑底，5 积分，一次成功）；`tools/vfx/make_hua_xu_wei_shi.py` 本地派生 alpha/bloom，并**用 PIL 画**横向高斯光束条（沿 X 均匀），不花积分。
- 光束（`HuaXuWeiShiBeamVfx`）：`Sprite2D` 开 `RegionEnabled`，`RegionRect` 宽度随进度生长 = 光束长度生长（左端锚在枪口）；两层同纹理（宽柔光 + 窄亮芯）+ 移动的弹头光斑。
- 爆炸（`HuaXuWeiShiBurstVfx`）：orb + blur bloom + 短白闪，0.10 展开 / 0.05 停留 / 0.45 淡出 = 0.60s；白闪必须短（0.12s），否则命中帧糊成白色。
- 时序：`OnPlay` 建 presentation（音效 1 + 光束）→ `Cmd.Wait(0.6s)` → `DamageCmd...BeforeDamage(() => presentation.Impact())`（音效 1 `Stop()`、音效 2、爆炸、伤害同帧）→ 等 0.6s。`WithAttackerAnim(null,0f)` + `WithHitFx(null)` 去掉默认挥砍与斩击火花。
- **计时**：演出就用 `Cmd.Wait`。Instant 模式（含 CombatSolver 的 Instant 部署）下 `Cmd.Wait` 会返回 0ms、动画被跳过，这是**预期行为**；不要用 `GetTree().CreateTimer` 绕过它。
- 打断：挂 `CombatVfxContainer`，`finally` 里 `Abort()`，节点 20s 自毁兜底；实测飞行中 `kill all` 无残留。
- 测试：抓帧脚本改成屏幕 `BitBlt` + JPEG（约 30–60FPS），比 `win_control.py screenshot`（~0.9s/帧）快得多；窗口需用 `AttachThreadInput + SetForegroundWindow` 强制前台，否则抓到的是浏览器。
- 详细记录：`docs/开发经验/美术特效音效/飞行激光与球形爆炸演出-Region裁剪光束-加色球体-战斗计时Instant坑-CombatInstantModePatch.md`；测试报告 `docs/测试报告/化虚为实特效音效测试_2026-12-11-17-48-45.md`。
- 预算：Meowa 实际 5/25 积分；Updream 未使用。

## 18. 本次案例：溯回海语的摇篮

需求：打出时播放语音；背景在 0.9s 内变黑、**角色模型渐隐**；**一颗**淡蓝窄泪滴从敌群中间上方缓缓下落，开始播放 2.8s 后命中，向左右炸开淡蓝水爆覆盖全部敌人、同时播放爆炸音效并**在同一帧结算伤害**；爆炸后 1s 内消散、背景恢复、角色重现；打断不残留、立即还原。

实现要点：

- 素材：Meowa `image-2.5` 生成泪滴（1:1）与横向冲击波（16:9）各一张（实际 10/30 积分），`tools/vfx/make_su_hui_hai_yu.py` 本地派生 alpha/bloom；**泪滴变浅要在贴图侧把 RGB 向淡蓝混合 55%**（运行时 modulate 只能变暗），**变窄用精灵 `scale.x = 0.68`**。
- 音效：`sfx-generate` 连续失败时改用**免费离线合成库**（`audio sfx-download --id pf_explosionBig/pf_explosion/pf_splash/pf_diveSplash`，0 积分），本地做 水花+巨型爆炸+低通层+入水尾，再叠三层 slap echo 和「指数衰减噪声 IR」卷积混响 → 2.4s 长尾；「短促」反馈就靠混响 + 长淡出解决。
- 背景只压 `%BgContainer.Modulate`；角色只改 `creatureNode.Visuals.Modulate` 的 alpha（血条/能力图标保留）。
- 单泪滴：`TryMeasureGroup()` 取所有可命中敌人的 `VfxSpawnPosition` 求群中心/跨度/最大高度；冲击波只生成一个，宽度 `max(1100, 跨度+760)`，`SuHuiHaiYuBurstVfx` 用 `width/1536` 换算 `scale.x`。
- 时序：`await presentation.WaitFallAsync()`（`Cmd.Wait(2.8)`）→ `DamageCmd...BeforeDamage(() => { presentation.Impact(); ... })`，伤害与爆炸同帧；`.WithAttackerAnim(null,0f)` + `.WithHitFx()` 去默认挥砍与火花。
- 打断：`finally { presentation?.Abort(); }` 硬复位（先 `IsInstanceValid` 保护），节点挂 `CombatVfxContainer`，20s 自毁兜底。
- 测试：CombatSolver `deploymentFastMode=Instant` 会让 `Cmd.Wait` 0ms 返回、整段演出被跳过 —— 必须改成「跟随游戏」才看得到；抓帧用 PIL `ImageGrab` + `AttachThreadInput` 强制前台（约 20 FPS）；`kill all` / `save_and_quit` 会排在出牌之后，无法用来打断演出。
- 详细记录：`docs/开发经验/美术特效音效/单颗泪滴下落与横向水爆演出-只压暗背景只隐藏角色模型-伤害落在爆炸帧-导演复用Restart.md`；测试报告 `docs/测试报告/溯回海语的摇篮特效音效测试_2026-12-14-22-30-04.md`。
- 预算：Meowa 实际 10/30 积分（泪滴 5 + 冲击波 5，音效走免费离线库）；Updream 未使用。

---

## 19. 本次案例：凋零，只为盛开

需求：打出时播放指定音效；一个小型血滴从角色上方落下，0.7s 后命中角色并同帧触发失去生命值；随后一朵白花包裹角色、逐渐盛开，特效播完后才获得能力；整段动画 3s（做成变量）。Updream 200 / Meowa 30。后续调整为血滴 0.5s / 总时长 2.8s（只改 `DropSeconds` 与 `TotalSeconds`，白花时长不变）。

实现要点：

- 素材：**只让 AI 画「单片花瓣」**（Updream `qwen-image-3.0-pro`，3:4 1K 纯黑底、无参考图，宽瓣 + 细长弯尖瓣各一张，20 积分/张）。整朵花由代码把同一片花瓣按角度扇形排开，每片独立转动 —— 真正的「逐渐盛开」。`tools/vfx/make_diao_ling.py` 本地派生：alpha = 亮度、**颜色反预乘**（普通混合不出现黑边）、花瓣基部中心移到贴图水平中心（精灵以底边中点为轴旋转）、同布局辉光。血滴 / 溅血小滴 / 闪光 / 柔光全部 PIL 画。
- 结构：`DiaoLingZhiWeiShengKaiPresentation`（导演）+ `DiaoLingBloodDropVfx` + `DiaoLingFlowerVfx`（后层挂 `BackCombatVfxContainer`，前层挂导演下面盖住腿）。
- **总时长由导演自己的时钟保证**：血滴和两层花都由导演 `_Process` 的累计时间定位，卡牌用 `Task.WhenAny(导演完成, Cmd.Wait(剩余))` 等待，所以总时长恒为 `TotalSeconds`，不受 `CreatureCmd.Damage` 自身耗时影响；Instant 模式仍立即结算。导演在到点后多活 0.6s 让粒子自然消失。
- 时序：`WaitDropAsync()` → `Impact()` + `CreatureCmd.Damage`（同帧）→ `WaitBloomAsync()` → `PowerCmd.Apply` ×2；`finally { presentation?.Abort(); }`（未命中才截断音效）。
- 踩过的坑：① **前层花瓣盖住血条**（血条就在脚底下方 16–27 单位）→ 花瓣基点抬到脚底上方 6 单位；② 花瓣按 `Hitbox.Size.Y` 算会偏大（Bounds 352 > 可见模型约 262）；③ 三次方 ease-out 让花「提前开完」→ 改二次 ease-out 并拉长展开区间；④ 缩到 1/3 又旋转的花瓣要开 mipmaps（改 `.import` 的 `mipmaps/generate` 后重新 import）。
- 测试：`sts2-agent` 的 HTTP `/action` 只认 `card_index`（不认 `card_cid`）；`win_control.py click` 没有 `--client`；求解器面板要收起才能看清花。
- 详细记录：`docs/开发经验/美术特效音效/血滴命中与白花包裹角色演出-导演自计时-花瓣去黑边反预乘-花瓣基点避开血条-mipmaps.md`；测试报告 `docs/测试报告/凋零只为盛开特效音效测试_2026-12-15-11-40-53.md`。
- 预算：Updream 实际 40/200 积分（两次带参考图的请求 `INTERNAL_ERROR` 失败、不计费）；Meowa 未使用。

---

## 20. 本次案例：跨过黑夜的晨曦

需求：打出时生成蓝色镰刀虚影，抡出一道半圆刀光从上往下斩击目标，命中时造成伤害；斩击过程播放明亮金属挥砍音效，命中时播放沉重砸击命中音效。效果参考卡图（角度调整为从左往右）。预算 Updream 200 / Meowa 30。

实现要点：

- 素材：Updream `qwen-image-3.0-pro` 1:1 1K 生成 **蓝色能量镰刀虚影**（纯黑底，20 积分；带参考图请求 `INTERNAL_ERROR` 未计费）；Meowa `image-2.5` detailed 1K 16:9 生成 **半圆月牙刀光**（白蓝核心，5 积分）；Meowa `audio sfx-generate` 生成 `kua_guo_hei_ye_slash.mp3`（金属斩击）与 `kua_guo_hei_ye_impact.mp3`（沉重砸击）各 4 积分。命中爆闪 `kua_guo_hei_ye_impact.png` 由 `tools/vfx/make_kua_guo_hei_ye.py` 用 numpy 本地绘制（放射星芒 + 光核，0 积分）。
- 派生：黑底图 alpha = 亮度（带 gamma 保留辉光）+ 裁边，另存一张同布局高斯模糊 bloom；缩放过且会旋转的贴图在 `.import` 里开 `mipmaps/generate=true` 并重新 import（否则 `Reduce` 缩放后锯齿明显）。
- **挥砍的几何解算（关键）**：镰刀绕握柄末端旋转（`Node2D` 枢轴，贴图平移到握柄在原点），并把握柄放在 `hitPoint - Rotate(bladeVector, EndRotation)`，使末帧刀刃末端正好落在目标中心；刀光起点 = `hitPoint + Rotate(bladeVector, WindupRotation) - Rotate(bladeVector, EndRotation)`，即**从镰刀起始帧的刀刃位置出发**，让「挥砍的武器」与「月牙刀光」读成一个连贯动作，而不是两团各自播放的特效。角度：起手 -0.45 rad（刀举在左上方），落点 +1.45 rad（顺时针抡到目标）。
- 结构：`KuaGuoHeiYeSlashVfx`（镰刀 + 刀光 + 一条 Tween 时间轴，`ImpactSeconds=0.42f`）、`KuaGuoHeiYeImpactVfx`（命中爆闪 + `Line2D` 火花）、`KuaGuoHeiYeDeChenXiPresentation`（导演：挂 `CombatVfxContainer`、挥砍音效、`WaitSwingAsync`/`Impact`/`WaitDissolveAsync`/`Abort`、20s 自毁兜底）。
- 时序：`OnPlay` 建导演（仅 `LocalContext.IsMe(Owner)`）→ `await WaitSwingAsync()`（`Cmd.Wait(0.42f)`）→ `DamageCmd.Attack(...).WithHitFx().BeforeDamage(() => presentation?.Impact())`：命中帧爆闪 + 砸击音效 + 伤害同帧；随后 `await WaitDissolveAsync()`；`finally { presentation?.Abort(); }`（未命中才截断挥砍音效并 `Dissolve()`）。`WithHitFx()` 无参即去掉原版命中火花，保留默认攻击动作。
- 测试：`sts2-agent` 的 HTTP `/action` 出牌必须用 `card_index`（不是 `card_cid`）。抓帧：`ImageGrab` 只有 ~5 FPS，BitBlt/StretchBlt 对 Godot 交换链窗口返回全黑；**改用 `PrintWindow(hwnd, hdc, 2)`（PW_RENDERFULLCONTENT）** 约 14–18 FPS，足够看清 0.7s 的演出。把出牌动作直接写进抓帧脚本（线程录制 + 主线程定时 POST `/action`），避免工具往返延迟错过特效。
- 详细记录：`docs/开发经验/美术特效音效/镰刀虚影与半圆月牙刀光-握柄解算末帧落点-Sprite2D中心偏移-刀光Line2D环带.md`；测试报告 `docs/测试报告/跨过黑夜的晨曦特效音效测试_2026-12-16-16-28-44.md`。
- 预算：Updream 实际 20/200 积分；Meowa 实际 13/30 积分（5 + 4 + 4）。

**修订（同日，按反馈重做，详见 `docs/开发经验/美术特效音效/镰刀虚影与半圆月牙刀光-握柄解算末帧落点-Sprite2D中心偏移-刀光Line2D环带.md` 修订段）：** ① `Sprite2D` 以中心为原点，锚点像素落在节点原点的偏移是 `(centerPx - anchorPx) * scale`，不是 `-anchorPx * scale`（旧版旋转中心偏掉导致劈到目标右边、朝向反）；② 刀光改为以枢轴为圆心的 4 层加色 `Line2D` 半圆环带（外晕/柔光/亮体/白芯），`_Process` 每帧按摆角重建 `θ_start → θ` 点列、宽度曲线尾细、渐变尾透明，弧头 = 刀刃切点；③ 不再使用 `kua_guo_hei_ye_arc*.png`（已删除）。复测报告 `docs/测试报告/跨过黑夜的晨曦特效修复测试_2026-12-16-17-18-57.md`。

**再修订（第二轮反馈）：** ① 镰刀贴图反了（刃尖向后勾）→ `Sprite2D.FlipH = true` 水平镜像，锚点 U 同步改成 `1-U`；② 圆弧半径 +60%：`SizeScale = 1.6f`，`_radius = clamp(0.93·目标高度, 230, 330) * 1.6`。报告：`docs/测试报告/跨过黑夜的晨曦特效调整测试_2026-12-16-17-34-14.md`。

**再修订（第三轮反馈）：** 特效大小固定，不再随目标 Hitbox 高低变化——固定为墨影幻灵（Vantom）对应大小（`FixedTargetSize = 120f`，其 Bounds 441 × Visuals.Scale 0.25 ≈ 110 → 旧规则下限 120 → 半径 368）。报告：`docs/测试报告/跨过黑夜的晨曦特效固定大小测试_2026-12-17-11-53-27.md`。

---

## 21. 本次案例：初醒新芽

需求：参考卡图（蓝白发光莲花 + 蓝紫光柱 + 蓝色花田 + 斜向放射蓝光）和效果（量子叠加、能量、愈合、星环能级、每回合失血能力），添加音效和特效。Updream 200 / Meowa 25。

实现要点：

- 素材：Updream `qwen-image-3.0-pro` 3:4 1K 纯黑底生成**蓝紫丝带 + 暖金核心光柱**（20 积分，一次成功）；`tools/vfx/make_chu_xing_xin_ya.py` 派生同画布同布局的 `chu_xing_xin_ya_ribbon.png` / `_bloom.png`（均留 64px 透明边、原地高斯模糊）与 numpy 本地绘制的五瓣蓝花 `chu_xing_xin_ya_blossom.png`。莲花复用 `diao_ling_petal_a/c` 及 glow，外瓣冷蓝、内瓣暖金。
- 结构：`ChuXingXinYaPresentation : Node2D`（导演，TCS + `Cmd.Wait` + `finally Abort()`）+ `ChuXingXinYaVfx : Node2D`（统一时间轴）。后层 `BackCombatVfxContainer`：丝带光柱 + 柔光晕；前层：花心暖光、7 条斜向柔光束、3 个椭圆地环、9 外瓣 + 8 内瓣、12 朵地景蓝花、4 颗紫/金/薄荷/青恩惠光球、CpuParticles 星尘/花瓣、环境星 + 径向爆发星。
- 尺寸：外瓣 0/±25/±50/±72/±88° 长 190–214；内瓣 ±12/±38/±62/±84° 长 116–136；0.92s 开完；花心基点脚底上方 12 避开血条。
- 时序：`BloomSeconds=0.92`、`TotalSeconds=2.35`、`FadeStart=1.74`、`TailSeconds=0.55`。`WaitBloomAsync` → `Impact()` 同帧触发祝福音效、金/蓝脉冲环、闪光、射线增强、径向星爆、4 颗恩惠光球 → 依次 `PowerCmd.Apply`/`GainEnergy` → `WaitFinishAsync` → `Abort`。
- 音效：Meowa `audio sfx-generate` 2s 绽放 + 2s 水晶竖琴祝福（4+4=8 积分）；`SeleeAudio.PlayChuXingXinYaCast/Bless` 返回 `AudioStreamPlayer?`，`Abort` 时一起 `StopSfx`。
- 踩坑：① `Sprite2D` 的 `Centered=false` 时 `Position` 不乘自身 `Scale`（丝带被摆到屏幕外）→ 改 `Centered=true`、`Position=(0, -h*scale/2+sink)`；② AI 光柱自带核心后删掉硬白 `Line2D`，否则会“穿过”角色与飘字；③ Power 卡角色 `powerup` 动画的大蝴蝶会短暂遮住花心，不要误判为 VFX 颜色错；④ 高 DPI 抓帧用 `ImageGrab` + 强制前台约 13 fps，`PrintWindow` 只返回 1708×960 内容。
- 验证：实机存档1 海洋混混战斗，正常速度抓帧覆盖全演出，能量 3→5、量子叠加 3→6、愈合 0→10、星环能级 0→30、初醒新芽 0→2；日志 Impact=0.925s / Completed=2.352s / Finish=2.905s；`solver speed instant` 446ms 完成、Abort=0.000s、无残留；`Creating new player for Sfx` 3 次，无缺贴图/音频/Tween 报错。详细记录见 `docs/开发经验/美术特效音效/卡牌自定义特效与音效-代码生成VFX节点-Additive黑底-BaseLib-ModAudio-AutoModAudio.md`，测试报告 `docs/测试报告/初醒新芽特效音效测试_2026-12-24-10-04-36.md`。
- 预算：Updream 实际 20/200；Meowa 实际 8/25。

---

## 22. 本次案例：暗影洪流

需求：参考卡图（绯红白热镂空镰刀环 + 爱心/星屑 + 紫白镰刀）和效果（对所有敌人造成 12 点伤害 2 次；共鸣：获得 2 层简并动能），添加音效和特效。Updream 200 / Meowa 25。

实现要点：

- 概念：**聚潮 → 绯影潮 → 紫电潮 → 共鸣爆发**。0–0.34s 聚潮环（640px 固定）展开，后层绯红柔光 + 10 颗环绕爱心；两段潮汐新月波分别自左向右（绯红，`FlipH=true` 让白热刀尖朝前）与自右向左（紫色变体，未翻转）横扫整排敌人；持有简并动能时环内缩再外爆，出现紫白脉冲环、反向量子菱形、绯红爆闪、9 颗爱心与星屑，0.34s 后施加 2 层简并动能。
- 素材：Updream `qwen-image-3.0-pro` 16:9 1K 潮汐波（20）+ 1:1 1K 镰刀环（20；长提示词首次 `INTERNAL_ERROR` 不计费，复用 `node_id` 改短句成功）；Meowa `audio sfx-generate` 聚潮 2s(4) + 斩击 1s(2) + 重击 1s(2) + 共鸣 2s(4) = 12。`tools/vfx/make_an_ying_hong_liu.py` 派生同画布 bloom、**保留白热核心的紫色变体**（`min(rgb)` 高时保留原色）以及本地 numpy 的 flash/heart/spark；四条音效裁静音尾输出 PCM WAV。
- 结构：`AnYingHongLiuPresentation : Node2D` 导演挂 `CombatVfxContainer`，持有 `AnYingHongLiuVfx`（环/后层柔光/爱心/共鸣）与每段一个 `AnYingHongLiuWaveVfx`；后层柔光挂 `BackCombatVfxContainer`，`_ExitTree` 释放。
- 多敌对齐：AoE 下 `WithHitVfxNode` 对**每个敌人**各调用一次，用 `_waveArmed` 去重保证一段只建一条波；`BeforeDamage` 里 `await WaitWaveAsync()`（`Cmd.Wait(0.18)`）→ `Impact()` 推进 `_waveCount`，波爆闪/四层切线/火花/爱心/音效与伤害同帧。波宽 `max(1100, 敌群跨度+760)`，环/爆闪固定尺寸不读 Hitbox。
- 时序：`HasGongMing` 保持在攻击后判断（与求解器一致）；无共鸣 `NoResonanceTotalSeconds=1.52`、有共鸣 `ResonanceTotalSeconds=1.78`，多留 0.36s 尾音；`finally Abort()` 未完成时停聚潮/共鸣音效并整棵子树释放。
- 踩坑：① 波素材亮尖在左，自左向右必须 `FlipH=true`；② 导演 TCS 若叫 `_finished`，守卫要用独立的 `_completed` 布尔，不能 `if (_finished)`；③ `godmode` 附带 999999999 力量会污染伤害数值，验证卡牌数值时不要开；④ 2562×1440 下 `PrintWindow` 约 3–4 FPS，1.8–2.1s 演出抓 10–13 帧。
- 验证：存档1 `CONSTRUCT_MENAGERIE_NORMAL`：无共鸣 1.75s，敌人 60/70/70→36/46/46，能量 12→10；带 2 层简并动能 2.08s，敌人→12/22/22（24×2），简并动能 2→3，能量 3→1，抓帧见聚潮环→绯红波→紫色反扫→共鸣菱形/脉冲环/爱心/星屑→「简并动能」飘字；`solver speed instant` 555ms、数值正确无残留；`WATERFALL_GIANT_BOSS` 250→202、固定尺寸；`dotnet publish -c Debug` 校验通过（PCK 1005 条目），`Creating new player for Sfx` 7 次，无本卡缺贴图/音频/Tween/异常。详细记录见 `docs/开发经验/美术特效音效/卡牌自定义特效与音效-代码生成VFX节点-Additive黑底-BaseLib-ModAudio-AutoModAudio.md`，测试报告 `docs/测试报告/暗影洪流特效音效测试_2026-12-24-12-22-30.md`。
- 预算：Updream 实际 40/200（650→610）；Meowa 实际 12/25（268→256）。
