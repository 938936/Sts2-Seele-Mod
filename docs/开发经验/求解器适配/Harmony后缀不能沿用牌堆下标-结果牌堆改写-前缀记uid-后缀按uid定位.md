# Harmony 后缀不能沿用执行前的牌堆下标（求解器结果牌堆改写）

**用户需求：** 希儿 mod 接入战斗路线求解器后，实机第 6 回合一切按计划执行完，第 7 回合仍报「预测状态与实机不一致」并要求重算（问题包 `CombatSolver-1.0.9-SLIMED_BERSERKER_NORMAL-0bdf71f1abda4024a3cfba0dcf608f1c`）。需要定位根因并修复，不能靠"重算一下就好"。

**实现方案：**

1. **先把差异按"哪些字段"分类**：`STATE_DIFF` 里 `P`（能力）、`E0`（敌人血量）、`hp` 全一致，只有 `H/D/C` 与 `Y`（`Y[0]=本回合抽到的状态牌数`）不一致，`D` 比实机多 1 张、`C` 少 1 张 → 是"某张牌该去哪"的问题，不是数值问题。
2. **用实机日志倒推"那张牌"**：`DEPLOY_STATE` 显示打出甘霖回响（共鸣时结果牌堆=手牌）后手牌 4→5、弃牌堆不变；而模拟把它当普通攻击牌丢进弃牌堆，随后被史莱姆粘液的洗牌卷进抽牌堆 → 洗牌池少一张（22 vs 23）→ 洗牌序列整体不同 → 下回合抽到的状态牌数（`Y`）也不同。
3. **根因在补丁而不是配方**：适配层用 `HotCombatEngine.ResolveMovedCardInPlay` 的**后缀**复刻"结算后改写结果牌堆"，后缀里却用 `s.PlayStart + playOffsetInPlay` 重新定位刚打出的牌。引擎在同一个方法内部（第 4 步 `Move from Play -> Result pile`）把牌移出 play 区时，会对**同一个数组上的连续区段** `[Hand|Draw|Discard|Exhaust|Play]` 做左移压实：`PlayStart = Hand + Draw + Discard + Exhaust` 随各堆数量变化，原下标此时指向紧随其后的另一张牌，甚至直接 `>= TotalCardCount`。于是 `FindByEntry(rules.Cards[下标].Entry)` 查不到配方 → 整段改写逻辑静默失效（"配了配方但永远不生效"）。
4. **修法：前缀记身份，后缀按 uid 定位**。前缀（Harmony `__state`）在引擎动手之前读 `CardDefId`，并用 `HotCombatEngine.EnsureCardUid(ref s, playIdx)` 拿实例 uid（该方法正是 `ResolveMovedCardInPlay` 开头必做的一步，提前调用不改变模拟状态）；后缀用 `HotCombatEngine.FindCardIndexByUid(in s, HotPileKind.Discard, uid)` 找到**这一张**牌，命中才调用配方的 `AfterMoveToResultPile`（牌被原版结果位置钩子送去手牌/消耗/离场时自然跳过）。
5. **配方同步收敛到"传入的真实下标"**：原先"按 entry 在弃牌堆里倒着找最后一张"在同名卡有两张时会搬错实例；改成校验 `discard[resultIdx]` 的 entry 后直接 `HotPiles.MoveCard(..., Hand, HandCount)`，手牌满则留在弃牌堆（与实机 `GetResultLocationForCardPlay` 一致）。
6. **离线闭环**：在 `tools/solver_offline_test` 里加 TC3/TC4（合成根：手牌甘霖回响 + 简并动能 2 + 星环爆发 1 + 弃牌堆/抽牌堆填充牌；TC3 额外放一张消耗堆牌还原实机堆型），直接 `HotCombatEngine.Step(... HotAction.PlayCard ...)` 断言"甘霖回响回到手牌且弃牌堆没有它"。**修复前失败、修复后通过**；顺手补上这个 harness 的盲点：它原来只调 `SeleePowerRecipes.RegisterAll()`，卡牌配方表是空的（卡牌配方类缺陷根本测不出来）。

**踩过的坑：**

- **别把"只有一个堆受影响"当理所当然**：5 个堆共用一段数组，任何 `MoveCard/RemoveCard` 都会改变后续所有 `ZoneStart`。凡是"结算后需要动某张牌"的补丁，一律"前缀记 uid → 后缀按 uid 找"，不要复用旧下标。
- **按 entry 事后搜索只能算临时手段**：同名卡多张时会指向错误实例；能用 uid 就别用 entry。
- **离线 harness 自己要覆盖被改的代码路径**：注册表没装齐（只装了能力配方）时，卡牌配方类用例会"看起来修好了其实没跑"，本次就是靠打印 `ByEntry.Count` 发现的。

**验证：** `dotnet build` + `dotnet run --project tools/solver_offline_test` → `RESULT: PASS`（TC1/TC2 回合开始时序、TC3/TC4 甘霖回响结果牌堆）；按修复后逻辑重算第 6 回合，回合末手牌 3 张、弃牌堆 23 张，与实机 `DEPLOY_STATE` 一致。

**方案来源：** 问题包 `CombatSolver-1.0.9-SLIMED_BERSERKER_NORMAL-0bdf71f1abda4024a3cfba0dcf608f1c` 的 `SEARCH_REUSE_MISS turn=7` + `STATE_DIFF`（`H/D/C` + `Y`）；`CombatSolver-RetainRandom/src/HotKernel/Sim/HotCombatEngine.CardPlay.cs`（`ResolveMovedCardInPlay` 的播放循环与第 4 步结果牌堆移动）、`HotPiles.cs`（`MoveCard/RemoveCard` 的压实语义、`ZoneStart` 定义）、`HotCombatEngine.Choices.cs`（`FindCardIndexByUid`）；`SeleeCode/Cards/GanLinHuiXiang.cs`（`GetResultLocationForCardPlay`）。
