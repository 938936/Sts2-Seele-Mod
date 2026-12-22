# 给引擎 ApplyPower 传 applier 时不要复用 ownerSlot（不安之灯不翻倍敌方 debuff，跨回合状态不一）

**用户需求：** 希儿使用求解器时出现"状态不一致导致重算"，按问题包 `CombatSolver-1.1.0-TEST_SUBJECT_BOSS-e16150ac…` 定位并修复；只用开发分支 `CombatSolver-RetainRandom` 做离线验证，不要实机测试。

**定位过程：**

1. **先看 `replan-audit.txt` 第 1 行 + 明细**：`searches=2 reused=1 state_mismatch=1`，明细两条——`relicCounters` 的 `UNSETTLING_LAMP/0/0` vs `/1/0`，以及 `P[10]` 的 `SELEE-LIANG_ZI_TAN_SUO_POWER=2` vs `=4`。`SEARCH_REUSED turn=2 validation=exact_state_text` 成功、`turn=3` MISS → 差异由第 2 回合的出牌产生。
2. **对照实机动作**：第 2 回合先打 `华胥为实`（叠加在场 → 2 层量子探索）、再打 `落英`（+1）。实机 2 层被原版遗物「不安之灯」`UnsettlingLamp` 翻倍成 4，总 5；敌人回合末量子探索 -1 → 第 3 回合 4 层。模拟 `(2+1)-1 = 2`，且灯的 `_isFinishedTriggering` 一直是 0——**灯在模拟里根本没触发**。
3. **读求解器对灯的实现**（`HotRelics.HandleBeforePowerAmountChanged`）：条件之一 `args.ActorSlot == 0`，即"施加者是玩家"。`HotHookArgs.ActorSlot` 来自 `ApplyPowerCore(ownerSlot, applierSlot, ...)`。
4. **读适配层**：`SeleeSimContext.ApplySeleePower` 调用 `HotCombatEngine.ApplyPower(..., ownerSlot, ownerSlot, defId, amount, isCardSource)` —— 把**目标槽**当成 applier 传了进去。实机 `PowerCmd.Apply(..., amount, applier: base.Owner.Creature, cardSource)` 里 applier 永远是**施加者**（玩家 0），哪怕目标是敌人。引擎自己处理原版卡也是 `ownerSlot: 3 + slot, applierSlot: 0`（`HotCombatEngine.Bytecode.cs:242`）。

**实现方案：**

- `SeleeSimContext` 新增 `ResolveApplierSlot(ownerSlot, applierSlot)`：显式值优先，否则 `ownerSlot < 3 ? ownerSlot : 0`；`ApplySeleePower` / `ApplyVanillaPower` 增加可选 `applierSlot = -1` 并改传解析结果。
- 顺带修掉两处被这个 applier 影响的地方（它们原本是"因为灯不触发才没暴露"的潜在错误）：
  - `抓步鸭鸭` 的内部 -Strength 改用 `ApplyPower` 返回的**实际增量**（`applied`）——实机 `CustomTemporaryPowerModel.BeforeApplied` 用的是被灯翻倍后的 Amount；同时 `isCardSource: false`，对应 `UnsettlingLamp.HasDoubledTemporaryPowerSource` 不给内部 debuff 二次翻倍。
  - `ZhuaBuYaYaPower` 回合末归还力量的 applier 传 `owner`（实机 `AfterSideTurnEnd` 的 `ApplyPowerFunc(..., Owner, ..., Owner, ...)`）。
- `tools/solver_offline_test` 新增 TC12：合成根里放 stateful `UNSETTLING_LAMP`（含 `relicCounters` 状态槽与 `RelicHooksByBit` 分桶）+ 手牌 `华胥为实`/`落英` + 5 层叠加，校验"2 层被翻倍成 4、两张后 5 层、灯 `Current=1`、量子探索 `ApplierSlot=0`"，并内置"applier 写回目标槽"的对照（2 层、`Current=0`，与问题包 expected 完全一致）。

**验证：** 兼容包与 `tools/solver_offline_test` 用 `mods/CombatSolver`（= 开发分支 Debug 构建，hash 一致）编译并按默认路径运行 → `RESULT: PASS`（TC12 七条断言全过，TC1–TC11 全部仍 PASS）。

**踩过的坑：**

- **不要图省事复用 `ownerSlot`**：`ApplyPower` 的两个槽位语义完全不同（owner = 目标、applier = 施加者）。凡是"读施加者"的机制都会静默偏掉：翻倍类遗物（不安之灯）、`InstancedPerApplier` 的实例归并、死亡伤害的 dealer 归属（天生崩落之客）、`AfterDamageReceived` 的 `ActorSlot`。
- **"某个原版遗物/能力没生效"要往适配层找**，不是往求解器找：灯的建模（掩码、翻倍 pass、状态机）都是完整的，只是拿不到正确的 applier。查法：在求解器源码里 grep 该钩子里判断了哪些字段（这里 `args.ActorSlot`），再沿调用链回到适配层传参。
- **对照用例要能复现问题包的 expected/actual 两侧**：把 applier 换回目标槽就能拿到 `2` / `Current=0`，说明断言真的咬住了这个缺陷，而不是碰巧过的。

**方案来源：** `SolverCompat/SeleeSimContext.cs`（`ApplySeleePower`/`ApplyVanillaPower`/`ResolveApplierSlot`）、`SolverCompat/SeleeCardRecipes.cs`（抓步鸭鸭）、`SolverCompat/SeleePowerRecipes.cs`（回合末归还力量）；实机 `sts2_src/src/Core/Commands/PowerCmd.cs`（`power.Applier = applier`）、`sts2_src/src/Core/Models/Relics/UnsettlingLamp.cs`、`sts2_lib/BaseLib-StS2/Abstracts/CustomTemporaryPowerModel.cs`；求解器 `src/HotKernel/Sim/Content/HotRelics.cs` 的 `HandleBeforePowerAmountChanged`、`src/HotKernel/Sim/HotCombatEngine.Damage.cs` 的 `ApplyPowerCore`、`src/HotKernel/Sim/HotCombatEngine.Bytecode.cs:242`；`docs/求解器适配记录.md` §4.19。
