# 血滴命中 + 白花包裹角色的 3 秒演出：导演自计时、花瓣贴图去黑边、花瓣基点避开血条

**用户需求：** 「凋零，只为盛开」打出时播放指定音效；一个小型血滴从角色上方落下，0.7s 后命中角色并同时触发失去生命值；随后一朵白花包裹角色、逐渐盛开，特效播完后才获得能力；整段动画 3s（做成变量，可能要调）。白花参考卡图；Updream 预算 200、Meowa 预算 30。**后续调整：** 血滴命中改为 0.5s、总时长改为 2.8s（只改两个常量，白花时长 2.8 − 0.5 = 2.3s 不变）。

**实现方案：**

1. **素材：只让 AI 画「单片花瓣」**（Updream `qwen-image-3.0-pro`，3:4 1K，纯黑底、不带参考图，宽瓣 + 细长弯尖瓣各一张，20 积分/张，共 40）。整朵花由代码把同一片花瓣按角度扇形排开，这样每片花瓣都能独立转动，是真正的「逐渐盛开」，比让 AI 画整朵花再整体放大更像开花。
   - 带卡图参考图的两次请求直接 `INTERNAL_ERROR` 失败（`origin` 账号并发 3 个任务时只有无参考图的那个成功），失败不计费；不需要参考图也能出合格的花瓣。
   - `tools/vfx/make_diao_ling.py` 本地派生：alpha = 亮度 `smoothstep(0.05, 0.84, max(R,G,B))`；**颜色要反预乘**（`rgb / alpha`）——花瓣用普通混合而不是加色混合，否则黑底会变成一圈黑边；把花瓣**基部中心平移到贴图水平中心**，精灵用 `Centered=false` + `Offset=(-w/2, -(h-6))` 以底边中点为轴旋转；同布局高斯模糊派生辉光层（加色）。
   - 血滴、溅血小滴、四角星闪光、柔光圆斑全部 PIL 画（0 积分）。血滴轮廓 = 圆 + 尖端，两侧用二次贝塞尔略微内凹；**圆弧要画「经过底部」的那一段**（角度从 `phi` 到 `2π-phi`），画反了会得到一个缺口的怪形状。

2. **结构**：`DiaoLingZhiWeiShengKaiPresentation`（导演，`Node`）+ `DiaoLingBloodDropVfx`（血滴）+ `DiaoLingFlowerVfx`（花的一层，实例化两份：后层挂 `BackCombatVfxContainer` 在角色身后，前层挂在导演下面盖住腿）。音效在 `Create()` 里同步播放（不放在 `_Ready`），这样无论快速模式如何，打出即响。

3. **总时长由导演自己的时钟保证**（初版 `TotalSeconds = 3.0f`、`DropSeconds = 0.7f`，现为 2.8 / 0.5）：血滴和两层花都由导演 `_Process` 累计的 `_elapsed` 定位（`SetFallProgress` / `SetProgress(0..1)`），卡牌只用 `Task.WhenAny(_finished.Task, Cmd.Wait(剩余 + 余量))` 等待（血滴的余量为 0，命中严格落在 `DropSeconds`；白花留 0.05s 让导演自己的时钟先到）。这样总时长恒为 `TotalSeconds`，不受 `CreatureCmd.Damage` 自身耗时（0.2s 动画等待 + 各种 Hook）影响；Instant 模式 / 战斗结束时 `Cmd.Wait` 立即返回，演出被跳过（既定机制）。导演在 `_elapsed >= TotalSeconds` 时把 `_finished` 置位，再多活 `TailSeconds = 0.6f` 让最后一批粒子自然消失；`_ExitTree` 也会置位，房间被释放时卡牌不会卡住。

4. **「包裹角色」靠前后两层**：后层 7 片宽瓣（0/±30/±60/±88°）+ 6 片细长瓣（±15/±45/±74°），长度按 `Hitbox.Size.Y` 的 0.98–1.38 倍；前层 6 片短瓣（±14/±42/±68°），长度 0.44–0.56 倍、alpha 0.92。花苞状态所有花瓣接近竖直（角度 ×0.14、长度 ×0.3），外瓣先开、内瓣后开（`Start = 0.05 + 0.24 × (1 - |角度|/90)`），用 ease-out quad + `SmoothStep` 放缩，视觉上约 1.1s 开完。

**踩过的坑：**

- **前层花瓣会盖住血条**：血条就在角色脚底下方约 16–27 单位处，花瓣基点原本放在脚底下方 18 单位，盛开时「61/81」完全被白花瓣挡住（而这张牌正好在掉血）。把基点抬到脚底**上方** 6 单位（`BaseBelowFeet = -6f`）并缩小/上移两层的柔光后，血条全程可读。
- **花瓣尺寸按 `Hitbox.Size.Y` 算会偏大**：自定义角色的 Bounds（352）比可见模型（约 262）高，按 Bounds 算出来的花比预览大两成左右；确认比例后没有再改，但要知道这个偏差。
- **ease-out 会让「开完」看起来提前**：三次方 ease-out 在区间 50% 时已经转到 87%，实测白花面积在命中后 1.0s 就到峰值。改成二次 ease-out 并把展开区间拉长（`OpenSpan` 0.36 → 0.40）后，展开约 1.1s、盛开保持约 0.6s、淡出约 0.4s。
- **mipmaps**：花瓣贴图会缩到 1/3 并旋转，只用线性过滤会闪。首次 `godot --headless --import` 后把 `.import` 里的 `mipmaps/generate` 改成 `true` 再 import 一次，代码里用 `LinearWithMipmaps`。
- **抓帧验证**：`ImageGrab` + 强制前台（`AttachThreadInput` + `SetForegroundWindow`），约 15 FPS；用「触发文件」让抓帧与 `play_card` 对齐。`sts2-agent` 的 HTTP `/action` 只认 `card_index`，不认 `card_cid`（`play_card requires card_index`）。`win_control.py click` 没有 `--client` 参数（坐标默认就是客户区相对）。求解器面板是半透明遮罩，会把花的左上部分压暗，截图前先点「收起」。
- **不要凭旧印象「恢复」用户的模组设置**：复测时求解器已经是关闭状态、面板在屏幕右侧（位置和开关都被改过），我一度以为是测试点偏造成的，把 `combat_solver_settings.json` 改回了旧值，之后才改回原样。测试脚本只应读取设置；要点面板按钮前先截图确认它当前在哪。

**方案来源：** `SeleeCode/Vfx/DiaoLingZhiWeiShengKaiPresentation.cs`、`DiaoLingBloodDropVfx.cs`、`DiaoLingFlowerVfx.cs`、`tools/vfx/make_diao_ling.py`；参考 `SuHuiHaiYuDeYaoLanPresentation`（导演/打断）、`RuWanXinWingsVfx`（AI 单图 + 程序化分层）、`docs/开发经验/美术特效音效/卡牌自定义特效与音效-代码生成VFX节点-Additive黑底-BaseLib-ModAudio-AutoModAudio.md` / `docs/开发经验/美术特效音效/屏幕中央展开光翼特效-AI单图+程序化分层-BackCombatVfxContainer-延迟施加能力-Cmd.Wait.md` / `docs/开发经验/美术特效音效/单颗泪滴下落与横向水爆演出-只压暗背景只隐藏角色模型-伤害落在爆炸帧-导演复用Restart.md`；`sts2_src` 的 `Cmd.Wait`、`CreatureCmd.Damage`、`PlayCardAction`、`NCreature.UpdateBounds`（`Hitbox.Size` 已含视觉缩放）。测试报告：`docs/测试报告/凋零只为盛开特效音效测试_2026-12-15-11-40-53.md`。
