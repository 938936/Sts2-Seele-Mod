# 求解器配方不能沿用能力数组下标（SetPowerAmount 到 0 会重排，X-10实验抽牌惩罚漏抵消）

**用户需求：** 求解器在希儿对局里报「预测状态与实机不一致」并重算（问题包 `CombatSolver-1.1.0-QUEEN_BOSS-ae463f4ec5624d659297d86d531af941`，女王 BOSS，A10），要求定位并修复；不要实机测试。

**定位过程：**

1. `replan-audit.txt`：`state_mismatch=1`，`last_state_differences` 全是牌堆字段——`field=H[4] expected={<missing>} actual={SELEE-LIANG_ZI_HUA…}`、`D[0..5]` 顺序整体错位（`expected_count=4/6`、`actual_count=5/5`）。**`hp` / `P` / `C` / `X` 全一致 → 只差"模拟少抽 1 张"。**
2. 用 `replay/current/replay-state/000004-*.json`（turn 3）与 `000006-*.json`（turn 4）的 `exactContinuationState` 把「量子叠加」的账算一遍：turn 3 起 5 层 → 打出 3 张叠加牌（幻蝶涟漪 / 春风化雨 / 纠缠护盾，`DEPLOY_STATE` 的 `LIANG_ZI_DIE_JIA_POWER` 5→4→3→2 一一对应）→ 回合末 `-1`（`AfterSideTurnEnd`）→ turn 4 `BeforeHandDraw` 用最后 1 层抵消 X-10 的抽牌惩罚 → 抽满 5 张 → `量子形态` +3（`AfterSideTurnStart`）= `P` 里的 3 层。实机抽 5 张，模拟抽 4 张 = **"已抵消"的标志丢了，惩罚照扣**。
3. 读 `SolverCompat/SeleePowerRecipes.cs` 的 X-10 分支：`BeforeHandDraw` 里 `s.Powers[powerIdx].Aux0 = 0` → `SetPowerAmount(量子叠加, dieJia - amount)` → **再用同一个 `powerIdx`** 写 `Aux0 = 1`。
4. 关键前提：量子叠加是战斗开始由遗物施加的，在 `s.Powers` 里排在 X-10 之前（`replay-state` 的 `P` 首位就是它）。而 `HotCombatEngine.SetPowerAmount(…, 0)` 走 `RemovePowerAt`，会把这条能力删掉并**左移压实**数组 → 旧 `powerIdx` 指向 X-10 之后的那条能力（本例正好是量子形态），X-10 自己的 `Aux0` 仍是 0 → 同一回合的 `ModifyHandDraw` 照常 `-Amount`。
5. 为什么前面几回合都正常：turn 2 / turn 3 扣完还剩 1~2 层（不触发移除分支），索引没失效，所以都是 `SEARCH_REUSED validation=exact_state_text`；**只有"恰好扣到 0"的那一回合才炸**。

**实现方案：**

- `SeleePowerRecipes.cs`：X-10 配方改为「先记身份、后重新定位」——进钩子时取 `ownerSlot`，扣完叠加用 `HotCombatEngine.FindPowerIndex(in s, ownerSlot, def.DefId)` 找自己再写 `Aux0 = 1`；`ModifyHandDraw` 分支同样按 `(0, def.DefId)` 定位后再读 `Aux0/Amount`，不再依赖可能失效的 `powerIdx`。
- `tools/solver_offline_test`：新增 TC9（合成根：量子叠加 2 / 量子形态 3 / X-10 1，叠加放在能力表索引 0 复刻实机顺序；`StepEndTurnBeforePlayerStart` → `StepStartPlayerTurn`）。修复后手牌 5 / 抽牌堆 1 / 叠层被补回 3；把配方换回旧写法（`LegacyX10BeforeHandDrawStaleIndex`）的对照 → 手牌 4 / 抽牌堆 2，与问题包的 `H[4]`+`D[*]` 形态一致。

**验证：** `dotnet build` + `dotnet run --project tools/solver_offline_test` → `RESULT: PASS`（TC9 两组断言全过、对照组结果不同；TC1–TC8 全部仍 PASS）。

**踩过的坑：**

- **钩子回调里的 `powerIdx` 只是"进入钩子那一刻"有效**：引擎 `DispatchHooksCore` 先快照 `(OwnerSlot, PowerDefId, Occurrence)`，派发前才 `FindPowerOccurrenceIndex` 算出 live index 传进来；钩子内部任何 `SetPowerAmount(…, 0)` / `RemovePower` / 让某能力掉到 0 的操作都会让数组左移，旧下标立刻变成别的能力（排序在前的、索引更小的那些最容易受影响）。
- **"先加能力再写自己"通常安全（追加到末尾不移动已有项），"先删/扣零别的能力再写自己"一定危险**——修法就是改完后用 `FindPowerIndex(OwnerSlot, DefId)` 重定位，不要复用钩子给的 `powerIdx`。
- **偶发性要按"数值边界"解释**：同一段逻辑前几回合全对、某回合突然错，先找"这个回合刚好走到 0 / 刚好等于阈值"的分支，而不是怀疑求解器随机性。
- **`STATE_DIFF` 只有牌堆、`P` 完全一致时，先怀疑"某个开关/标志位"而不是"层数算错"**：层数最终被 `AfterSideTurnStart` 的 +N 抹平，只有"当回合抽牌数"留下了痕迹。

**方案来源：** 问题包 `CombatSolver-1.1.0-QUEEN_BOSS-ae463f4ec5624d659297d86d531af941`（`replan-audit.txt`、`replay/current/replay-state/*.json` 的 `exactContinuationState`、`diagnostics/logs/combat/000.jsonl` 的 `DEPLOY_STATE`/`SEARCH_REUSE_MISS`/`STATE_DIFF`）；`SeleeCode/Powers/X10ShiYanPower.cs`；求解器 `src/HotKernel/Sim/HotCombatEngine.Damage.cs` 的 `SetPowerAmount`/`RemovePowerAt`、`HotCombatEngine.Powers.cs` 的 `DispatchHooksCore`；`docs/求解器适配记录.md` §4.16。
