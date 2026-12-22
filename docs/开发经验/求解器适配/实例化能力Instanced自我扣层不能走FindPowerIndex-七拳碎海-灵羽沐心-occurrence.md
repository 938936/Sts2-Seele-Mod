# 实例化能力(Instanced)的自我扣层不能走 FindPowerIndex（七拳碎海被塌成一条实例，跨回合状态不一）

**用户需求：** 希儿使用求解器时出现"状态不一致导致重算"，自动战斗太快没导出问题包，要求从求解器日志里最近的实验体战斗定位并修复；只用开发分支 `CombatSolver-RetainRandom` 做离线验证，不要实机测试。

**定位过程：**

1. **从日志直接取最近一场实验体战斗**：`%APPDATA%/SlayTheSpire2/logs/CombatSolver/<pid>-*/combat-20f5f9c7*.jsonl`（`TEST_SUBJECT_BOSS`，第 7 回合）。把每行 `ConvertFrom-Json` 后取 `.message`，搜 `SEARCH_REUSED`/`SEARCH_REUSE_MISS`/`STATE_DIFF`/`DEPLOY_STATE`。
2. **锁定第一个差异回合**：第 6 回合开始仍是 `SEARCH_REUSED ... validation=exact_state_text`，第 7 回合 `SEARCH_REUSE_MISS turn=7 reason=state_mismatch diff_count=7`；`field=P[1] expected={0:SELEE-QI_QUAN_SUI_HAI_POWER=6/0}`、`actual={0:...=1/0}`，`expected_count=7 actual_count=8`，后面 `P[2..7]` 只是整体位移。其余 `hp`/牌堆/遗物/敌人都一致。
3. **对照第 6 回合的 `DEPLOY_STATE`**：实机七拳碎海有两条实例（`Amount/AmountOnTurnStart = 2/3` 与 `6/7`），回合内只被攻击牌各扣 1 层 → 第 7 回合 `1` 与 `5`；模拟却只剩一条 `6`。
4. **读实机能力**：`QiQuanSuiHaiPower.InstanceType = PowerInstanceType.Instanced`，`AfterCardPlayedLate` 里 `PowerCmd.Decrement(this)` 只扣**拿到钩子的那一条实例**。
5. **读旧配方**：`AfterCardPlayed` 用 `FindPowerIndex(owner, def.DefId)` + `SetPowerAmount`——引擎为两条实例各派发一次钩子，但两次都扣第一条：`{2,6}` → `{1,6}` → 第二条钩子把 `1` 扣到 0 删除 → `{6}`。**总层数一样，实例条数不一样**，`ContinuationStamp` 的 `P` 字段按序比较，直接判定状态不一致。

**实现方案：**

- `SeleeSimContext` 新增 `DecrementPowerAt(ref s, rules, powerIdx)`：只扣指定实例 1 层，归零时 `RemovePowerAt` + `RecomputeActiveHookMask`（与 `SetPowerAmount` 到 0 的收尾一致）。
- `SeleePowerRecipes.cs`：七拳碎海直接 `SeleeSim.DecrementPowerAt(ref s, rules, powerIdx)`。
- 灵羽沐心同一类缺陷（`Instanced` + 每张攻击牌自扣 1 层），但它在扣层前先 `ApplySeleePower(星环能级)`，星环能级到 100 会自删并让 `s.Powers` 左移——所以先 `PowerOccurrenceAt` 记下自己的 `(Owner, DefId, Occurrence)`，发放后用 `DecrementPowerOccurrence` 重定位再扣。
- `tools/solver_offline_test` 新增 TC13：手牌一张 0 费攻击牌、玩家身上两条 `2`/`6` 实例；修复后一条攻击牌仍为两条 `1`/`5`，灵羽沐心同时验证两条各发 10 星环能级（=20）；对照用例按旧写法连续两次 `FindPowerIndex` + `SetPowerAmount` → 单条 `6`（与日志 expected 完全一致）。

**验证：** 兼容包与 `tools/solver_offline_test` 都用 `CombatSolver-RetainRandom/.godot/mono/temp/bin/Debug/CombatSolver.dll` 编译并运行 → `RESULT: PASS`（TC13 七条断言全过，TC1–TC12 全部仍 PASS）。

**踩过的坑：**

- **"按 (OwnerSlot, DefId) 重定位"只对"同 Entry 只有一条"的能力成立**：`Instanced` / `InstancedPerApplier` 可能同时有多条，`FindPowerIndex` 返回第一条而不是"自己"。这正是 `docs/开发经验/求解器适配/配方不能沿用能力数组下标-SetPowerAmount到0重排-FindPowerIndex-X10抽牌惩罚.md` 规则的反面：**先判断能力的 `InstanceType`，再决定用 `powerIdx` / occurrence / FindPowerIndex**。
- **每个实例都会收到一次钩子**：不要以为"每次出牌只触发一次，所以扣总量对就行"——实机是每个实例各自扣 1，条数会影响后续 `ModifyDamageAdditive`（每条独立加成、`Amount==1` 的最后一层额外加成）和状态指纹。
- **先改别的能力再扣自己时，索引可能失效**：灵羽沐心发放星环能级可能让 100 层的那条自删并左移数组，必须按 occurrence 重定位，不能复用钩子给的 `powerIdx`。
- **日志没导出问题包也能查**：jsonl 里 `SEARCH_REUSE_MISS` + `STATE_DIFF` + `DEPLOY_STATE` 已经包含 `expected`/`actual` 全文和逐动作能力快照，足够还原第一现场。

**方案来源：** 求解器日志 `combat-20f5f9c7e9c948cabfe94ba7a8a7c499.jsonl`（`TEST_SUBJECT_BOSS`，turn 6–7）；实机 `SeleeCode/Powers/QiQuanSuiHaiPower.cs`、`SeleeCode/Powers/LingYuMuXinPower.cs`；求解器 `src/HotKernel/Sim/HotCombatEngine.Powers.cs` 的 `DispatchHooksCore`（按 occurrence 快照派发）、`src/HotKernel/Sim/HotCombatEngine.Damage.cs` 的 `SetPowerAmount`/`RemovePowerAt`/`AddPowerInstance`、`src/HotKernel/Import/HotRootBuilder.cs:1312`（`InstanceType != None → HotPowerFlags.Instanced`）；`docs/求解器适配记录.md` §4.20。
