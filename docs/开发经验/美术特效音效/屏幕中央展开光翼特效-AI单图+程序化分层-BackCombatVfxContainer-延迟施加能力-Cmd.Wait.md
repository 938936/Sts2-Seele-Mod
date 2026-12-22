# 屏幕中央展开的光翼特效（AI 单图 + 程序化分层 + 延迟施加能力）

**用户需求：** 「如晚星，谧引归途」打出时播放指定音效（`如晚星谧引归途.wav`，0.89s），**音效开始播放 0.2s 后**再施加「星环爆发」；同时在屏幕中间展开光翼特效，参考图是卡图（巨大的白青发光羽翼 + 光环 + 中心光爆）。

**实现方案：**

1. **只让 AI 生成“翅膀本体”，其余全程序化**：光翼最需要美术的部分是羽翼形态，其它（辉光、中心闪光、星尘）用代码/Tween 做更可控。
   - Updream（`qwen-image-3.0-pro`，16:9 1K，参考图上传卡图）生成纯黑底光翼，一次成功，25 积分。
   - **注意会员等级**：`gpt-image-2-6-*`（画境）与 `seedream-5.0-pro` 需要 `pro` 会员，`origin` 账号直接返回 `MODEL_LEVEL_INSUFFICIENT`（403）。`origin` 可用且支持参考图的是 `qwen-image-3.0-pro`、`flux2.0pro`、`minimax-h3-image`、`seedream-5.0-flash`。失败时 `--new-node` 已建好的节点可以复用：`generate image --node <id> --model ...`。
   - 纯黑底 + 加色混合是本项目最稳的 VFX 做法（黑底不发光等于透明），不需要透明通道。
2. **本地派生贴图（PIL，免费）**：`tools/vfx/make_wanxing_wings.py`
   - `ru_wan_xin_wings.png`：alpha = 亮度（`luma^0.88`），按 `alpha>0.02` 裁边 + 24px 边距；
   - `ru_wan_xin_wings_bloom.png`：对 alpha 与 RGB 分别高斯模糊（28 / 34）并加透明边距，作为柔光辉光层，**与翅膀几何完全对齐**，比再生成一张“辉光图”更准。
3. **节点结构（`RuWanXinWingsVfx : Node2D`）**：一层 `bloom`（加色，放大 1.12 倍）+ 一层 `wings`（加色）+ `liang_zi_aura.png` 做的中心闪光 + `CpuParticles2D` 星尘。
   - **“展开”用 scale.x 从 0.18 → 1**（Expo/Out，0.4s），同时 scale.y 0.66 → 1，比纯淡入更像羽翼张开；bloom 稍晚、更慢地铺开。
   - 根节点统一用一条 Tween：`TweenInterval(Open+Hold)` → `modulate:a → 0`（0.5s）→ `QueueFreeSafely()`，**动画打断也只会自己消失**，不会残留。
4. **挂载位置用 `BackCombatVfxContainer`（在角色之后、背景之前）**：卡图里角色是被光翼衬托的剪影；挂 `CombatVfxContainer`（在角色之上）加色白光会把角色和敌人整体洗白。挂在背层后，角色/敌人压在光翼前面，观感与卡图一致。
   - `SceneContainer` 会被 `encounter.GetCameraScaling()/GetCameraOffset()` 缩放平移，但**用 `GlobalPosition` 赋值就已经自动换算**（实测竖直光柱落在屏幕水平正中 X=1281/2562），不需要自己算父节点矩阵；只是光翼尺寸会随战斗镜头缩放轻微变化，按 `viewport.X * 1.08` 定尺寸足够稳。
5. **时序（延迟施加能力）**：`OnPlay` 里先 `RuWanXinMiYinGuiTuFx.Play()`（翅膀 + 音效），再 `await Cmd.Wait(0.2f)`，最后 `PowerCmd.Apply`。
   - **`Cmd.Wait` 而不是 `Task.Delay`**：`FastMode.Instant` / 战斗结束会短路，不会卡住结算。
   - 音效和 VFX 只在 `LocalContext.IsMe(base.Owner)` 时播（卡牌 `Owner` 本身就是 `Player`，`base.Owner.Player` 会编译报错）；`PowerCmd.Apply` 走网络，不受该判断影响。
6. **会与状态入场语音叠加**：`XingHuanBaoFaPower.AfterPowerAmountChanged` 在“首次进入”时本来就会播 `xing_huan_bao_fa_voice.mp3`，所以这张牌打出时会有两条语音（相差 0.2s）。这是按需求保留的行为，若要只留卡牌语音，需要在该能力上加一次性抑制开关。

**踩过的坑：**

- **截图验证的节奏**：`win_control.py screenshot` 一帧约 0.65–0.87s（2562×1440 PNG 编码），1.5s 的演出可能只抓到 1 帧，甚至完全抓不到（`act play_card` 的耗时波动会让出牌落在采集窗口之外）。**先把 `Open/Hold/Fade` 临时放大到 0.9/2.4/1.2 发布一版**看清开合与淡出，再改回正式时长重新发布；判帧用截图里一块区域的亮度均值（`numpy` 取 `[160:700,1500:2400].mean()`）比肉眼找图可靠。
- **别把 UI 遮罩当成特效 bug**：CombatSolver 面板是半透明深色遮罩，画在特效之上，会把左半边的光环压成灰棕色，看起来像“特效变成了负片”。先确认左右亮暗边界是否正好落在面板边缘。
- **`--method bitblt` 会截到全黑**（GPU 窗口），本项目只能靠 `print`（`--method auto` 同效）。

**验证：** 实机（存档1，旧日雕像战斗）控制台 `card SELEE-RU_WAN_XIN_MI_YIN_GUI_TU` 后 `play_card`：屏幕中央展开白青光翼（竖直光柱落在水平正中），翅膀在角色身后；0.2s 后出现「简并动能 6」飘字与「星环爆发 3」「简并动能 6」状态；约 1.5s 后自动淡出无残留；`godot.log` 无缺贴图/音效流/Tween 报错，`BaseLib` 出现两次 `Creating new player for Sfx`（卡牌语音 + 星环爆发语音）。

**方案来源：** `SeleeCode/Vfx/DanShengSweepVfx.cs`（加色 + Tween + 自销毁）、`SeleeCode/Vfx/RuZhaoLuCrystalBurstVfx.cs`（程序化辉光与粒子）、`SeleeCode/Vfx/XingHuanBaoFaScreenVfx.cs`（挂载层级取舍）、`sts2_src/src/Core/Nodes/Rooms/NCombatRoom.cs`（`SceneContainer.Scale/Position` 与各 VFX 容器顺序）、`sts2_src/src/Core/Entities/Creatures/Creature.cs`（`VfxSpawnPosition` / `BackVfxSpawnPosition`）、BaseLib `Audio/ModAudio.cs`；Updream `qwen-image-3.0-pro` 生成光翼；PIL 派生辉光层。
