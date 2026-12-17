---
name: zi-dong-hua-ce-shi
description: 使用 sts2-agent MCP 工具在游戏内对杀戮尖塔2模组进行自动化测试，并用游戏控制台高效搭建/跳过无关战斗与流程。当用户要求测试或验证某卡牌、遗物、能力、事件、BOSS 战效果，或需要回归验证模组功能并产出测试报告时触发。Triggers on keywords: 测试, 自动化测试, 验证效果, 实战测试, 回归测试, 测试报告.
---

# 游戏内自动化测试

本 skill 描述如何用 `sts2-agent` 工具驱动游戏、用开发控制台搭建测试场景，并在 `docs/测试报告/` 产出结论。

## 目录

1. [核心原则](#核心原则)
2. [前置检查](#前置检查)
3. [启用游戏控制台](#启用游戏控制台)
4. [常用控制台命令](#常用控制台命令)
5. [求解器（CombatSolver）控制指令](#求解器combatsolver控制指令)
6. [测试流程（状态优先）](#测试流程状态优先)
7. [判定与常见坑](#判定与常见坑)
8. [窗口控制脚本（截图/点击/输入）](#窗口控制脚本截图点击输入)
9. [生成测试报告](#生成测试报告)
10. [完整示例：卡牌 BOSS 战测试](#完整示例卡牌-boss-战测试)

## 核心原则

- **测试动作一律使用 `sts2-agent` 工具**：`health_check`、`decide`、`get_game_state`、`get_available_actions`、`act`、`wait_until_actionable`、`get_game_data_item(s)`、`get_scene_guidance` 等。
- **`sts2-modding` 工具仅作开发与启动辅助**：只有启动游戏（`launch_game`）、构建/热重载（`build_mod` / `hot_reload_project`）、查源码（`get_entity_source` / `list_entities` / `search_game_code`）时才用。
- **不要使用 `sts2-modding_bridge_*` 工具**：它们依赖 `MCPTest` 桥接模组，通常未安装或未连接（`bridge_ping` 会报错）。运行时交互全部走 `sts2-agent`。
- **高效优先**：用控制台直接跳到目标战斗、往手里塞牌、施加所需能力/能量，跳过无关的战斗、商店、事件和地图推进；只在需要观察效果的那一刻手动出牌。
- **索引以最新 state 为准**：每次出牌或控制台操作后都要重新读 state，绝不复用旧的手牌索引。

## 前置检查

1. 调用 `health_check`。确认：
   - `status: ready`，记录 `api_port`（默认 `8080`）。
   - `play_running`：若为 `true`，说明游戏内自动 AI 正在操控，需先暂停/停止它，避免与测试操作抢控制权。
2. 若游戏未启动，用 `sts2-modding_launch_game` 启动，然后等待 `health_check` 就绪（可能需要数十秒）。
3. **存档必须是存档1**：
   - 读取 `get_game_state` 的 `native_profile_id`（或 raw state 同名字段），它即当前存档槽位（1..3）。
   - 若 `native_profile_id != 1`，在 `MAIN_MENU` 执行 `act` `switch_profile` 并传 `option_index=1`（`option_index` 就是原生存档 id）。切档只在主菜单可用，先回到主菜单再切。

## 启用游戏控制台

`run_console_command` 不在 guided 工具集内，且受环境变量门控。按两步启用：

1. **设置用户级环境变量**。运行中的模组每次执行命令都会回退读取「用户 / 机器」注册表环境变量，因此**无需重启游戏**：

   ```powershell
   [Environment]::SetEnvironmentVariable('STS2_ENABLE_DEBUG_ACTIONS','1','User')
   ```

2. **直接调用模组 HTTP 动作**（绕过工具集门控）。端点为 `http://127.0.0.1:{api_port}/action`，请求体：

   ```json
   { "action": "run_console_command", "command": "help" }
   ```

   推荐用下面的 PowerShell 封装，**只打印状态与消息**，避免把整份 state（很大且中文易乱码）刷进上下文：

   ```powershell
   function Invoke-Cmd($cmd, $port = 8080) {
     $body = @{ action='run_console_command'; command=$cmd } | ConvertTo-Json
     try {
       $r = Invoke-RestMethod -Uri "http://127.0.0.1:$port/action" -Method Post `
             -Body $body -ContentType 'application/json' -TimeoutSec 30
       $d = $r.data
       "CMD [$cmd] -> STATUS=$($d.status) STABLE=$($d.stable) SCREEN=$($d.state.screen) MSG=$($d.message)"
     } catch {
       $resp = $_.Exception.Response
       if ($resp) {
         $sr = New-Object System.IO.StreamReader($resp.GetResponseStream())
         "CMD [$cmd] STATUS: $([int]$resp.StatusCode)"; $sr.ReadToEnd()
       } else { "CMD [$cmd] ERR: $($_.Exception.Message)" }
     }
   }
   ```

   常见返回：`STATUS=completed` 表示成功；`409` 且消息含 `disabled` 说明环境变量没生效（重新设置或确认写到了 User 作用域）。

> 测试结束后如无持续调试需要，建议恢复默认：`[Environment]::SetEnvironmentVariable('STS2_ENABLE_DEBUG_ACTIONS',$null,'User')`。

## 常用控制台命令

命令参数使用**游戏 Model ID**（大写下划线）。模组实体统一带 `SELEE-` 前缀，ID 由类名转大写下划线得到（如类 `DanShengZhongMo` → `SELEE-DAN_SHENG_ZHONG_MO`，类 `LiangZiTanSuoPower` → `SELEE-LIANG_ZI_TAN_SUO_POWER`）。可从 `Selee/localization/zhs/*.json` 的 key 或实体源码确认。

| 命令 | 说明 |
| --- | --- |
| `card <ID> [pile]` | 向指定牌堆生成卡牌（默认手牌） |
| `power <POWER_ID> <amount> <target>` | 施加能力；`target` 0=玩家，1=第一个敌人，依次递增 |
| `fight <ENCOUNTER_ID>` | 跳到指定战斗（含 BOSS，如 `WATERFALL_GIANT_BOSS`） |
| `room <RoomName>` | 跳到房间（注意内部名与界面名不同，如休息处是 `RestSite`、宝箱是 `Treasure`） |
| `heal <n>` / `gold <n>` / `energy <n>` / `block <n> <target>` / `damage <n> <target>` | 调整数值 |
| `godmode` | 切换无敌，适合反复验证而不用担心被打死 |
| `draw <n>` / `upgrade <idx>` / `remove_card <ID>` | 抽牌 / 升级手牌 / 移除卡 |
| `event <EVENT_ID>` / `ancient <ID>` | 跳到事件 / 先古事件 |
| `kill [all\|<idx>]` / `win` | 击杀目标 / 直接结算战斗或整局 |
| `unlock all` | 解锁全部内容 |

BOSS 与遭遇 ID 可从 `get_game_state` 的 `run.boss_id`、`get_run_summary` 或 `list_entities` 获取。

## 求解器（CombatSolver）控制指令

启用 `Selee.SolverCompat` 兼容包后，游戏控制台提供 `solver` 指令，用于在自动化测试中直接控制战斗路线求解器。**控制求解器一律使用本节的 `solver` 指令，不要再用 `win_control.py` 点击求解器面板/按钮**（面板遮挡、DPI 坐标换算、点击时序都容易出错，而且隐藏面板后也无法点击）。

| 指令 | 说明 |
| --- | --- |
| `solver on` / `solver off` / `solver toggle` | 开启/关闭/切换求解器（等同面板标题栏「求解器：开/关」；持久化到求解器设置文件） |
| `solver panel show` / `solver panel hide` / `solver panel toggle` | 显示/隐藏/切换求解器悬浮面板（等同 `Ctrl+F9`；隐藏意图跨战斗保持，重启游戏后恢复显示） |
| `solver auto on` / `solver auto off` / `solver auto toggle` | 开启/停止当前战斗的「全自动」执行（仅战斗中可用；开启前须 `solver on`） |
| `solver speed follow` / `normal` / `fast` / `instant` | 设置自动出牌速度：跟随游戏（默认）/ 正常 / 快速 / 瞬间；持久化保存，**下次执行部署生效** |
| `solver status` | 打印当前状态：`solver=... panel=... full_auto=... speed=... combat=...` |

说明与别名：

- `solver speed system` / `followgame` / `follow_game` 等价于 `follow`；也支持中文值 `跟随系统` / `正常` / `快速` / `瞬间`。`solver speed` 不带参数时打印当前速度。
- `solver panel` 也接受 `on` / `off` 作为 `show` / `hide`；`solver on/off` 也接受 `enable/disable`。
- `solver auto on` 仅在战斗进行中、玩家可出牌阶段且求解器已开启时成功；其他情况返回失败并说明原因，不会自动开始战斗。
- `solver speed instant` 会启用求解器的 `CombatInstantModePatch`：战斗内 `PrefsSave.FastMode` 被读成 `Instant`，`Cmd.Wait` 等演出等待会直接 0ms 返回、动画被跳过；要观察美术特效/动画时必须设为 `normal`（或按需 `follow`/`fast`）。
- `solver panel hide` 只隐藏悬浮面板，**不会停止**求解器计算或全自动执行；需要观察路线时用 `solver panel show` 恢复（也可按 `Ctrl+F9`）。
- `solver on/off` 与 `solver speed ...` 会写入求解器设置（`user://combat_solver_settings.json`）；测试结束按需恢复（速度通常恢复 `follow`，求解器恢复测试前状态）。

典型场景（验证美术/特效开发结果，避免动画被瞬间跳过、面板遮挡特效）：

```powershell
Invoke-Cmd 'solver on'            # 需要求解器自动出牌时先开启
Invoke-Cmd 'solver speed normal'  # 强制正常速度，避免 Instant 把演出跳过
Invoke-Cmd 'solver panel hide'    # 隐藏半透明面板，避免遮挡特效/抓帧
Invoke-Cmd 'solver auto on'       # 进入战斗后开启全自动（让求解器自动出牌）
# ... 观察 / 抓帧 / 判定 ...
Invoke-Cmd 'solver auto off'      # 收尾：停止全自动
Invoke-Cmd 'solver panel show'    # 恢复面板
Invoke-Cmd 'solver speed follow'  # 恢复默认速度（或恢复用户原设置）
```

## 测试流程（状态优先）

1. **进入对局**：
   - 主菜单有存档时用 `act` `continue_run`；确认 `run.character` 与测试所需角色一致（如 `希儿`）。角色不符则重开或放弃。
   - 无存档时用 `act` `open_character_select` 并传 `mode=standard`（注意：若已存在存档，`open_character_select` 可能不可用，需先 `abandon_run`）。
2. **读最新 state**：用 `decide` 或 `get_game_state` 拿到 `screen`、`combat`、手牌等。
3. **用控制台搭场景**：跳战斗、塞牌、施加能力/能量/血量；每次控制台操作后重新读 state。
4. **记录操作前**关键数值：敌人 HP、玩家 HP、能量、格挡、牌数等。
5. **通过 `act` 执行被测操作**：出牌优先用 `card_cid`（避免索引漂移），`play_card` 配 `card_index` 或 `card_cid`；可用 `then` 串联已知步骤，但遇到未知抽牌/选择前停止。
6. **读操作后 state**，计算差值，对照设计预期判定。
7. **覆盖正反用例**：条件触发 vs 不触发、有增益/易伤 vs 无、单目标 vs 群体等。
8. **收尾**：可用控制台 `win`/`kill` 结束战斗；按需恢复调试开关；使用求解器时用 `solver` 指令恢复面板/速度/开关状态（见「求解器（CombatSolver）控制指令」）。

## 判定与常见坑

- **索引漂移**：出牌、抽牌、弃牌都会改变手牌下标；永远用最新 state 的 `cid`/索引。索引错误时按错误里 `error.details.valid_indices` 修正，不要原样重发。
- **`outcome_unknown`**：动作可能已执行但响应丢失，**绝不自动重放**；重新读 state 后再决定。
- **`action_readiness` 非 ready**（如 `snapshot_stabilizing` / `action_queue_unsettled`）时用 `wait_until_actionable` 等待，不要连点同一动作。
- **控制台 raw state 输出很大且中文可能乱码**：优先用 `sts2-agent` 的 compact state 观察战斗数值；控制台只取 `status`/`message`。
- **伤害预览**：`values[].preview` 已包含玩家自身增益（如力量）；敌方易伤/减伤要从 `enemies[].powers` 判断，别重复叠加。
- **不可格挡/不受增减伤**：验证「真实血量损失」类效果时，注意 `ValueProp.Unblockable | ValueProp.Unpowered` 会绕过格挡与增减伤，预期值要按此计算。

## 窗口控制脚本（截图/点击/输入）

`scripts/win_control.py` 是一个零第三方依赖（仅 `ctypes`+`zlib`）的 Windows 窗口控制脚本，作为 `sts2-agent` 的**UI 层补充**，专门用于 **`sts2-agent` 工具无法实现的操作**：例如与**其它 mod 提供的 UI 联动**的界面交互——第三方 mod 的自定义面板/按钮/输入框、设置窗口、商店或事件里的额外控件等，`sts2-agent` 的 `available_actions` 不会覆盖这些界面。此时用它截图定位、点击、输入来完成交互。普通游戏内操作仍优先用 `sts2-agent`（数值 state 更可靠），脚本只在工具覆盖不到的 UI 层兜底。

> **求解器例外**：CombatSolver 的开关、面板显示/隐藏、全自动、出牌速度用控制台 `solver` 指令控制（见「求解器（CombatSolver）控制指令」），不要用 `win_control.py` 点击求解器面板或按钮。

按窗口标题子串（或 `--hwnd`）定位窗口。坐标默认按客户区左上角计算（`--screen` 改为屏幕绝对坐标），DPI 已做 per-monitor aware 处理。

```powershell
$S = ".opencode\skills\zi-dong-hua-ce-shi\scripts\win_control.py"

python $S list --filter 尖塔               # 列出窗口（标题过滤）
python $S info --title "Slay the Spire 2"  # 查看窗口坐标/客户区/是否前台
python $S screenshot --title "Slay the Spire 2" --out shot.png   # 截图；--method auto|print|bitblt|screen
python $S click --title "Slay the Spire 2" --x 640 --y 360 --client [--double] [--button left|right|middle]
python $S type  --title "Slay the Spire 2" --text "文本"          # 支持中文/Unicode
python $S keys  --title "Slay the Spire 2" --keys "ctrl+a"        # 按键组合，如 enter/ctrl+s/alt+f4
python $S activate --title "Slay the Spire 2"                     # 切到前台
```

要点：

- 截图 `--method auto` 会依次尝试 `PrintWindow(PW_RENDERFULLCONTENT)` → `BitBlt(窗口DC)` → 屏幕区域，自动跳过全黑结果；GPU 游戏若整窗黑屏，改用 `--screen` 方式并先 `activate`（会截取窗口矩形处的屏幕内容）。
- `click`/`type`/`keys` 默认会先激活窗口；加 `--no-activate` 可关闭。游戏无边框全屏或被遮挡时，先 `activate` 再用屏幕坐标点击。
- **何时使用脚本**：仅当 `sts2-agent` 的 `available_actions` 覆盖不到目标交互时使用（典型场景是其它 mod 注入的自定义 UI、按钮、输入框、联动面板）。可用脚本先 `screenshot` 确认控件位置，再用 `click`/`type`/`keys` 操作；操作后再用 `screenshot` 或 `sts2-agent` 的 state 复核结果。
- 截图仅用于人工/多模态复核；判定仍以 `sts2-agent` 的数值 state 为准，不要只凭截图下结论。
- 测试产生的临时图片/脚本请清理，不要留在 skill 的 `scripts/` 目录。

### 点击坐标偏差（DPI / 内容缩放）排查

**现象**：截图/坐标看似正确，`click` 却点不中目标按钮（按钮文本/状态无变化），或点击落到偏移位置。

**根因**：Windows 高 DPI（如 150%）下存在「逻辑坐标」与「物理像素」两套坐标系；Godot 游戏还可能叠加内容缩放（`content_scale`）与窗口偏移。常见误区：

- 用临时 `python -c` 读窗口几何时**没有先启用 DPI 感知**，得到的是缩放后的逻辑尺寸（例如实际物理 `2562×1440` 被读成 `1708×960`），据此换算必错。
- 其它 mod 的 UI 常见为 `CanvasLayer`，其坐标按**窗口像素**布局（`get_screen_position()` 与 `get_global_position()` 可能相同，缩放系数为 1）；而游戏内 HUD 可能受 `get_screen_transform()`（如 1.333×）缩放，两者不能套用同一换算。
- `--client` 与 `--screen` 混淆：`--client` 会再加一次客户区原点偏移。

**解决方案**：

1. **只用 `win_control.py` 读取窗口几何**（其 CLI 入口已 `SetProcessDpiAwareness(2)`），不要用未做 DPI 设置的临时脚本读 `GetWindowRect`。坐标一律理解为物理像素。
2. **优先从引擎拿控件的真实屏幕坐标**：用 Godot Explorer 读取目标节点：
   - `get_screen_position()` / `get_global_position()`：控件左上角；
   - `get_global_transform_with_canvas()`：确认是否存在缩放（单位矩阵说明按窗口像素，直接用）；
   - `get_screen_transform()`（根 Viewport）：存在内容缩放时 `物理坐标 = client_origin + 控件坐标 × 该缩放`。
   取控件中心 = 左上角 + `size/2` 作为点击点。
3. **点击点计算**：`物理点击坐标 = 客户区屏幕原点 + 控件坐标(×内容缩放)`。窗口在 (0,0) 且无缩放时，点击坐标就等于控件坐标。
4. **点击方式**：`click` 已内置「光标微抖 + 悬停延时 + 按下/抬起」，满足 Godot/SDL 需要先收到 `WM_MOUSEMOVE` 再派发按下的要求；若仍不中，适当加大等待或用 `--double` 验证是否为时序问题。
5. **点击后必须验证**：读取该按钮的 `text`/`disabled` 等属性，或用 `sts2-agent` 的 state 判断效果是否发生；未变化说明坐标仍错，重新按第 2 步定位，不要盲目重复同一坐标。
6. **禁止调用 `warp_mouse`** 等可能触发原生异常的反射方法探测坐标，实测会使游戏崩溃；用只读属性定位即可。

> 案例（第三方 mod 的 `CanvasLayer` 面板）：面板按窗口像素布局。误用未启用 DPI 的脚本得到逻辑 `1708×960`，据此算出的坐标全部点偏；改用物理窗口 `2562×1440` 且按 `get_screen_position()`（缩放=1）取中心才点中。**求解器面板/按钮不要用窗口点击**，改用控制台 `solver` 指令。

## 生成测试报告

测试完成后，在 `docs/测试报告/` 目录生成 Markdown 报告。文件名格式：

```
{测试任务名称}_{YYYY-MM-DD-HH-mm-ss}.md
```

例：`诞生终末卡牌测试_2026-12-01-11-32-00.md`。时间用 `Get-Date -Format 'yyyy-MM-dd-HH-mm-ss'` 生成。

报告**必须**包含：被测功能与测试用例说明、日期时间、测试流程、测试结果、根因分析与修复方案（仅未通过时）。模板：

```markdown
# {测试任务名称}

- 测试时间：YYYY-MM-DD HH:mm:ss
- 游戏版本 / 模组版本：vX.Y.Z / Selee X.Y.Z
- 存档：存档1（native_profile_id=1）
- 测试角色：希儿
- 测试场景：{例如 第一幕 BOSS「瀑布巨兽」}

## 一、被测功能与测试用例

被测功能：{一句话描述}

| 用例 | 前置条件 | 操作 | 预期结果 |
| --- | --- | --- | --- |
| TC1 | ... | ... | ... |
| TC2 | ... | ... | ... |

## 二、测试流程

1. {启动/切档/进入对局}
2. {控制台命令，如 fight WATERFALL_GIANT_BOSS、card ...、power ...}
3. {记录的操作前数值}
4. {act 出牌 / 操作}
5. {读取操作后数值}

关键数值对照：{操作前} → {操作后}（差值）。

## 三、测试结果

| 用例 | 实际结果 | 结论 |
| --- | --- | --- |
| TC1 | ... | 通过 / 失败 |
| TC2 | ... | 通过 / 失败 |

## 四、根因分析与修复方案

> 仅在存在失败用例时填写。

- 现象：
- 根因：
- 修复方案：
- 修复后复测结果：
```

## 完整示例：卡牌 BOSS 战测试

以验证「诞生=终末」（对所有敌人造成伤害；对量子坍缩敌人额外损失 10% 最大生命值）为例：

```powershell
# 1) 启用控制台（User 作用域，运行中即时生效）
[Environment]::SetEnvironmentVariable('STS2_ENABLE_DEBUG_ACTIONS','1','User')
# 2) 跳到 BOSS 战
Invoke-Cmd 'fight WATERFALL_GIANT_BOSS'
# 3) 往手牌塞被测卡，并给 BOSS（target=1）施加量子坍缩
Invoke-Cmd 'card SELEE-DAN_SHENG_ZHONG_MO'
Invoke-Cmd 'power SELEE-LIANG_ZI_TAN_SUO_POWER 5 1'
```

然后：

1. `get_game_state` 确认 BOSS 为 `240/240` 且带 `SELEE-LIANG_ZI_TAN_SUO_POWER`，记录卡牌 `cid`。
2. `act` `play_card`，`card_cid` 取上一步的 cid。
3. 读操作后 state：BOSS `240 → 205`（直伤约 11〔9×1.25 易伤〕+ 无格挡真伤 24〔240×10%〕= 35）。
4. 反用例：重新 `fight` 到无坍缩的新 BOSS，塞卡后出牌，预期仅掉 9 点（`240 → 231`），验证第二段效果不触发。
5. 按模板写 `docs/测试报告/诞生终末卡牌测试_{时间戳}.md`。
6. 收尾：`[Environment]::SetEnvironmentVariable('STS2_ENABLE_DEBUG_ACTIONS',$null,'User')`。
