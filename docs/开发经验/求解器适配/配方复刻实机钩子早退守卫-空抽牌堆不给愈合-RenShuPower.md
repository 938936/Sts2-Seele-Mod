# 配方必须复刻实机钩子的"早退守卫"（仁术空抽牌堆不给愈合）

**用户需求：** 求解器在女王 BOSS（问题包 `CombatSolver-1.0.9-QUEEN_BOSS-bcd83c6882f5428f9763353302f963ee`）第 4 回合报「预测状态与实机不一致」并重算：`SEARCH_REUSE_MISS turn=4 reason=state_mismatch`，`STATE_DIFF` 是 `P[10] expected={0:SELEE-YU_HE_POWER=3/0[]} actual={1:MINION_POWER=1/0[]}` 起的 4 条位移（`expected_count=14 actual_count=13`）。需要定位根因并从模组侧修复。

**实现方案：**

1. **先按"多出来的是什么"定性**：差异只有一个能力实例——模拟里有 `SELEE-YU_HE_POWER=3`（愈合 3 层），实机没有；其余 3 条 `STATE_DIFF` 只是 `P` 列表整体位移。牌堆 `H/D/C/X` 全部一致，说明"牌的位置"没问题，是"某段效果整段多发生了"。
2. **回到差异产生的那一回合**：第 2/3 回合 `SEARCH_REUSED validation=exact_state_text`，所以差异来自第 3 回合 → 第 4 回合之间。第 3 回合出牌是黑暗镣铐 / 仁术 / 量子形态+，其中只有仁术（`RenShuPower`，`BeforeHandDraw`：消耗抽牌堆 1 张 + 给愈合）会在回合开始段发牌。
3. **用实机堆型判断仁术那一拍到底发生了什么**：第 3 回合开始的检查点 `DRAW count=0`、`DISCARD count=11`；第 4 回合开始是 `HAND=5 / DRAW=8 / DISCARD=0`，且 `EXHAUST` 只多了第 3 回合打出的黑暗镣铐——**仁术既没消耗牌，也没给愈合**。原因是 STS2 的洗牌发生在"回合开始抽牌"（`CardPileCmd.Draw`）里，而 `Hook.BeforeHandDraw` 在抽牌之前：`CombatManager.SetupPlayerTurn` 的顺序是 `AfterEnergyReset → BeforeHandDraw → ModifyHandDraw → CardPileCmd.Draw`。抽牌堆已抽空、弃牌堆还没洗进来的那一回合，仁术看到的抽牌堆就是空的。
4. **根因是配方漏了实机的早退守卫**：`RenShuPower.BeforeHandDraw` 第二行就是 `if (drawPile.Cards.Count == 0) return;`（在 `Flash()` / 选牌 / `PowerCmd.Apply<YuHePower>` 之前）。而配方写成了 `if (s.DrawCount > 0) { 选牌+消耗 }` 之后**无条件**给愈合（注释还写着"抽牌堆为空时愈合照常生效"），于是模拟凭空多出 3 层愈合。
5. **修法**：配方改成 `if (s.DrawCount == 0) return;`（早退，不消耗也不给愈合），选牌/消耗/翻倍逻辑保持原样。`s.DrawCount` 就是抽牌堆张数，且引擎的 `DrawCards` 同样只在抽牌时才 `ShuffleDiscardIntoDraw`，两边在 `BeforeHandDraw` 时刻看到的抽牌堆一致。
6. **离线闭环**：`tools/solver_offline_test` 新增 TC5（抽牌堆为空 + 弃牌堆 3 张 → 愈合必须 0、消耗堆必须 0、弃牌堆在随后抽牌时洗入并抽走）与 TC6（把仁术配方改回"无条件给愈合"的对照 → 愈合 3，复现问题包的 `expected`），同时给 TC1 的合成根补一张抽牌堆牌，让"抽牌堆非空时仁术照常消耗 1 张 + 给 3 层"也进入回归。

**踩过的坑：**

- **"牌堆为空"并不等于"这个效果无事可做"**：实机很多钩子的第一行就是堆空早退，而它的其它奖励（这里是愈合）也一并被跳过。配方把"选牌"写成条件分支、把"奖励"写在分支外，就会在堆空时多给奖励。
- **判断堆空要看"钩子时刻"的堆型，不是回合结束时的堆型**：弃牌堆里明明有 13 张牌，但 `BeforeHandDraw` 时刻它们还没被洗进抽牌堆。查这类问题时先对齐实机的阶段顺序（`AfterEnergyReset → BeforeHandDraw → 抽牌`），再决定配方里该看 `DrawCount` 还是 `DiscardCount`。
- **`STATE_DIFF` 的"位移"条目不用逐条解释**：`P[i]` 后面几条只是同一条多出的能力把列表顶位后的连带差异，抓住第一条"多出来的实例"即可。

**验证：** `dotnet build` + `dotnet run --project tools/solver_offline_test` → `RESULT: PASS`（TC1 抽牌堆非空：`hp=49/愈合=3/消耗堆=1`；TC5 空抽牌堆：`hp=49/愈合=0/消耗堆=0`；TC6 旧配方对照：`愈合=3`；TC2/TC3/TC4 仍 PASS）。修复后模拟第 4 回合不再产生 `SELEE-YU_HE_POWER`，`P` 字段与实机一致。

**方案来源：** 问题包 `CombatSolver-1.0.9-QUEEN_BOSS-bcd83c6882f5428f9763353302f963ee` 的 `replan-audit.txt`（`state_mismatch=1` + 4 条 `STATE_DIFF`）、`replay/current/checkpoints/000005|000007-*.json` 的 `readableDiagnostic`（第 3/4 回合堆型）、`combat/000.jsonl` 的 `SEARCH_REUSE_MISS turn=4`；`sts2_src/src/Core/Combat/CombatManager.cs`（`SetupPlayerTurn` 的 `Hook.BeforeHandDraw` 在 `CardPileCmd.Draw` 之前）；`CombatSolver-RetainRandom/src/HotKernel/Sim/HotCombatEngine.CardPlay.cs`（`DrawCards` 内 `s.DrawCount == 0 && s.DiscardCount > 0` 时才洗牌）、`HotCombatEngine.Turn.cs`（`BeforeHandDraw` 派发点）；`SeleeCode/Powers/RenShuPower.cs`、`SolverCompat/SeleePowerRecipes.cs`。
