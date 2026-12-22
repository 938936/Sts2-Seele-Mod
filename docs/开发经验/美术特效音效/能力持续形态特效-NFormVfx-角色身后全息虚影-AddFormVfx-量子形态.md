# 角色战斗形态大特效（NFormVfx + 角色立绘全息残影）

**用户需求：** 持有「量子形态」时，角色身后出现一个模糊虚影，并持续发出光芒；参考卡图（角色背后有一个巨大的半透明蓝色全息头像），持续特效的制作参考原版「恶魔形态」「群蛇形态」。

**实现方案：**

1. **挂点直接用原版形态通道**：原版的能力形态特效继承 `NFormVfx`，通过 `creatureNode.Visuals.AddFormVfx(vfx)` 挂到 `%FormVfx`。BaseLib 的 `NCreatureVisualsFactory` 会自动给自定义角色场景补一个 `%FormVfx` Control（`Size=0`，`MoveChild(..., 0)`，位于角色 Sprite 之前），所以自定义角色下 `FormVfxHolder` 一定存在，不需要自己找挂点或改 `.tscn`。
   - `FormVfxHolder` 位于角色视觉的最底层，子节点天然画在角色身后（含影子之前）。
   - `AddFormVfx` 会先 `FreeChildren()`，一个角色同时只保留一个形态特效，重复施加能力只会重建。因此不要依赖旧实例，字段里保存最新引用即可。
2. **虚影素材从待机立绘派生（本地 PIL，免费且外形 100% 一致）**：`tools/vfx/make_liangzi_xing_tai_ghost.py` 读 `images/scenes/anim/idle.png`，输出三张同画布 960×1024 的纹理：
   - `liang_zi_xing_tai_ghost.png`：保留原图明暗结构做青色/紫色渐变 + 扫描线（全息感），普通混合；
   - `..._ghost_rim.png`：`blur(alpha,17)-blur(alpha,4)` + 轮廓内侧高光，加色混合，负责轮廓发光；
   - `..._ghost_bloom.png`：大半径模糊剪影，加色混合，负责整体“持续发光”的辉光。
   - 复用角色 Sprite 的绘制参数：`Centered=false`、`Offset=(-480,-1024)`、`Scale=0.33*倍率`。缩放倍率 >1 时脚底仍然锚在 `y=0`（offset 与贴图同步缩放），再给整体 `Position.y` 一点负值即可做出“悬浮”。
3. **绘制顺序决定观感**：加色层（aura 背景光 → bloom 辉光）在最下，`ghost` 普通混合在中，`rim` 加色在上，最后是柔光 `glow`。若把背景光放在 ghost 之后，加色会把虚影洗白；顺序反了会让虚影几乎看不见。
   - **背景光不要用竖直光柱**：初版用 Updream 生成“竖直量子光柱”，光柱的亮带正好穿过虚影面部，观感像脸被刮花。改成程序化径向发散光（多层高斯衰减 + 低频噪声 + 极缓慢自转）后，只提供无方向的背景辉光，不再切割虚影轮廓。
4. **持续呼吸 + 触发爆发**：
   - `_Process` 里用 `sin` 驱动 alpha/scale 呼吸，`Mathf.SmoothStep` 式的 `_fade` 负责入场 0.4s、退场 0.3s；
   - `OnEffectTriggered()` 让 `_pulse=1` 并 `Restart()` 一个 `OneShot` 的 `CpuParticles2D`，能力真正生效（回合开始获得量子叠加、首次触发叠加抽牌）时给一次更亮的光爆。
   - 粒子纹理用 Meowa 生成的“量子立方碎片”，`ColorRamp` 头尾 alpha=0 做淡入淡出，加色混合。
5. **生命周期**：`PowerModel.AfterApplied` 创建、`AfterRemoved` 调 `SetActive(false)` 淡出后 `QueueFreeSafely()`；所有外部引用判断 `GodotObject.IsInstanceValid`，因为角色视觉销毁或重复施加会让旧节点失效。入口照例先判 `TestMode.IsOn`、`NCombatRoom.Instance == null`。
6. **C# 类型名是 `CpuParticles2D`**：Godot 的 C# 绑定把 `CPUParticles2D` 写成 `CpuParticles2D`（同理 `GpuParticles2D`），写成 `CPUParticles2D` 会直接 `CS0246`。
7. **AI 素材分工**：外形一致的部分（虚影）走本地派生，AI 只生成“看不出角色”的发光素材，避免风格/发型不匹配：
   - 背景光最终改为本地程序化生成（径向渐变 + 低频噪声），不依赖 AI；Updream 曾生成一版竖直光柱（`qwen-image-3.0-pro`，20 积分），因穿过虚影面部而弃用，源图已删除；
   - Meowa（`image-2.5` detailed 1K，5 积分）：单个量子立方粒子，纯黑底，直接做粒子纹理。
   - 原始图放 `tools/vfx/source/`（带 `.gdignore`，且 `tools/*` 已被 `exclude_filter` 排除，不会进 PCK），`tools/vfx/make_liangzi_xing_tai_vfx.py` 负责按亮度生成 alpha、裁切、缩放，并生成径向背景光。

**踩过的坑：**

- 忘了给 `tools/vfx/source` 加 `.gdignore`，Godot 会给原始大图也生成 `.import`，白白污染仓库。
- 直接在场景里挂自定义 `Node2D` 做形态特效会绕过 `AddFormVfx` 的“清旧逻辑”，重复施加能力会叠出多层虚影；必须继承 `NFormVfx` 并走 `AddFormVfx`。
- 虚影贴图放大后如果按“中心对齐”摆放，脚会陷到地面以下；保持 `Centered=false+Offset` 的脚底锚点即可。
- 方向性光效（光柱、光束、扫描线）叠在虚影上会切割轮廓，尤其是穿过面部时很像“画面被刮花”；持续形态特效的背景层应当是无方向的发散光。

**验证：** 实机（存档1，第 8 层三只墨宝）控制台 `power SELEE-LIANG_ZI_XING_TAI_POWER 2 0`：角色身后出现比本体略大、上浮的蓝色全息虚影（可辨认发型/面部/镰刀轮廓），背后是柔和的径向量子辉光与缓慢上升的量子碎片，待机时呼吸式闪烁；回合开始/首次触发叠加时出现一次更亮的爆发；战斗结束/能力移除后虚影淡出，`godot.log` 无缺贴图/节点/Tween 报错。

**方案来源：** 阅读 `sts2_src/src/Core/Nodes/Vfx/Forms/NFormVfx.cs`、`NDemonFormVfx.cs`、`NSerpentFormVfx.cs`、`Models/Powers/DemonFormPower.cs`、`scenes/vfx/forms/demon/vfx_demon_form_idle_vfx.tscn`，以及 BaseLib `Utils/NodeFactories/NCreatureVisualsFactory.cs`（`%FormVfx` 自动生成）；Updream/Meowa 生成光效素材，PIL 派生全息虚影；实机截图验证。
