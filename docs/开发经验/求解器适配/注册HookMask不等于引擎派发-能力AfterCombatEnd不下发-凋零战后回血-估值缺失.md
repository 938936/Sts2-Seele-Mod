# 注册了 HookMask 不等于引擎会派发它（能力的 AfterCombatEnd 从不下发 → 凋零战后回血不计入求解器评分）

**用户需求：** 求解器不会打出希儿卡牌「凋零，只为盛开」（1 费 Power：失去 6 HP，获得 6 愈合与 8 层「战斗结束时回复等量 HP」的能力，升级后 9 愈合 / 12 回血），要求分析原因并修复；使用开发分支 `CombatSolver-RetainRandom` 做离线验证，不要实机测试。

**定位过程：**

1. **现象是"决策不对"，不是"模拟偏差"**：没有 `STATE_DIFF`、没有 `SEARCH_REUSE_MISS`、没有 `DEPLOY_REPLAN`——模拟与实机是一致的，缺的是**估值**。
2. 按卡面拆收益/代价：打出时 `-6 HP`（而且 6 愈合是**之后**才施加的，接不住这次伤害），真正的收益是战后的 8/12 点回血。→ 只要求解器不知道这 8 点，这张牌就是纯亏 6 血，自然永远不进路线。
3. 读配方：`SeleePowerRecipes` 给 `DiaoLingZhiWeiShengKaiPower` 注册的是 `HookMask.AfterCombatEnd` + `Hook`——看起来完全正确，但 `Hook` 只在引擎派发该掩码时才被调用。
4. 在求解器源码 grep `HotHookMask.AfterCombatEnd`：消费方**只有** `HotRelics.HandleAfterCombatEnd`（遍历遗物、只清逐战斗状态，不回血）；原版战后回血走的是 **relic-only** 的 `PostCombatRelicHealProfile` / `RankedPostCombatRelicHeal`（每根静态、只认 Burning Blood / Black Blood / Meat on the Bone）。**能力侧的 `AfterCombatEnd` 没有任何派发通道 → 配方里的 `Hook` 是死代码。**
5. 也不能把回血塞进 `AfterCardPlayed`：战斗还没结束就回血会污染跨回合 `ContinuationStamp` 的 `hp` 字段，直接换来 `SEARCH_REUSE_MISS` 与部署漂移。

**实现方案：**

- 新增补丁 13 `HotCombatEngine.CheckWinCondition`（胜利判定的唯一收尾入口；`KillCreature` 只标 `TerminalOutcome=Victory`，`IsInProgress` 仍为真）：
  - Prefix：`__state = HotCombatEngine.IsInProgress(in s)` —— 只有"此前战斗仍在进行"的那一次调用才是胜利转换，用作一次性闩锁（`CheckWinCondition` 清掉 `IsInProgress` 后只会早退，`HotPotions`、`WorldlineReplay.Matches` 的重复调用不会二次回血）。
  - Postfix：`TerminalOutcome == Victory` 且玩家存活 → `SeleeSim.DispatchCombatVictoryPowers`，对注册了 `OnCombatVictory` 的希儿能力 `HealCreature(ref s, 0, Amount)`。
- `SeleePowerRecipe` 新增 `OnCombatVictory` 回调位，`DiaoLingZhiWeiShengKaiPower` 的配方从死掉的 `Hook` 换成它（`HookMask` 仍登记 `AfterCombatEnd`，只是不再指望引擎派发）。
- 为什么写进状态 HP 而不是像遗物那样进 profile：遗物回血量每根静态可知，能力的回血量只存在于**真的打出过这张牌的分支**。写进状态 HP 才能做到"没打出的路线一点不加"；`HealCreature` 自带生命上限截断，与求解器自己的单调战后回血口径 `min(heal, maxHp - hp)` 数学等价，不会高估。
- `tools/solver_offline_test` 新增 TC10（打出 → 击杀最后一个敌人 → `CheckWinCondition` 全链路）：TC10a 8 层 → 44→52、重判仍 52；TC10b 升级 12 层 → 44→56；TC10c 未打出该牌的分支 → 仍 50（证明不是静态加成）；TC10d 预置 20 层、70/80 → 80（上限截断）。

**验证：** 兼容包按开发分支求解器（`-p:CombatSolverDllPath=<CombatSolver-RetainRandom Release dll>`）编译通过；`tools/solver_offline_test` 用 `/p:SolverDevDll=<同一份 dev DLL>` 运行 → `RESULT: PASS`（TC10 十条断言全过，TC1–TC9 全部仍 PASS）。最后再用默认（已安装 1.1.0）DLL 重编译兼容包并把产物同步到 mods/工坊目录，保证发布产物与玩家实际求解器一致。

**踩过的坑：**

- **"配方注册了 HookMask" ≠ "引擎会派发它"**：落地前先在求解器源码里 grep 该掩码的消费方，确认是 `DispatchHooks` 通用派发，还是只有某个内容域的 `switch`。`AfterCombatEnd` 属于后者（只有遗物），`AfterEnergyReset` 也是（见 `docs/开发经验/求解器适配/回合开始能力钩子时序-AfterEnergyReset缺位-补丁开槽-离线时序验证.md`），这类钩子只能靠自己补丁开槽。
- **战后收益必须落在胜利结算**：提前到战斗内会破坏进行中的状态指纹；落在 `CheckWinCondition` 只影响终局评分，不参与任何进行中的 `ContinuationStamp`。
- **不要为了省事把能力回血塞进遗物 profile**：`PostCombatRelicHealProfile` 是每根静态的，会把"没打出这张牌"的路线也加上血 = 高估价值，违反"近似必须低估"的原则。
- **症状要分流**：有 `STATE_DIFF` 的是"模拟偏差"（去查配方/钩子时序）；完全没差异却"不打出某张牌"的是"估值缺失"（对着卡面逐项对账求解器是否知道这项收益/代价）。
- 编译兼容包时留意 MSBuild 的增量判定：只改 `-p:CombatSolverDllPath` 不会触发重编译（项目仍判 up-to-date），换求解器引用必须 `-t:Rebuild`。

**方案来源：** `SeleeCode/Powers/DiaoLingZhiWeiShengKaiPower.cs`（`AfterCombatEnd` → `CreatureCmd.Heal`）、`SeleeCode/Cards/DiaoLingZhiWeiShengKai.cs`（`HpLoss`/`YuHePower`/`DiaoLingZhiWeiShengKaiPower` 与升级值）；求解器 `src/HotKernel/Sim/HotCombatEngine.cs` 的 `CheckWinCondition`/`ComputePostCombatRelicHeal`/`HotRelics.HandleAfterCombatEnd`、`src/HotKernel/Rules/HotHookMask.cs`、`src/Search/ActEndingBossPolicy.cs` 的 `PostCombatRelicHealProfile`；`docs/求解器适配记录.md` §4.17 与 §3.2 补丁 13。
