# 回合开始类能力的钩子时序：AfterEnergyReset 缺位时补丁开槽 + 离线时序验证

**用户需求：** 希儿的能力里有两类「回合开始」效果——白花领域（`AfterEnergyReset` 失去 Amount 点生命）与初醒新芽（`AfterEnergyReset` 失去 Amount 点生命）；求解器模拟必须与实机逐字段一致，不能出现「预测状态与实机不一致」的重算。

**实现方案：**

1. **先分清实机回合开始的四个时刻**（`sts2_src/src/Core/Combat/CombatManager.cs` 的 `BeginSideTurn` + `SetupPlayerTurn`）：
   `BeforeSideTurnStart` → 能量重置（`ModifyMaxEnergy`）→ **`AfterEnergyReset`** → **`BeforeHandDraw`** → 抽牌 → `AfterPlayerTurnStart` → **`AfterSideTurnStart`**。四者顺序固定，且 `AfterSideTurnStart` 在抽牌**之后**（侧级钩子）。
2. **求解器只给其中一部分开了钩子位**：`HotHookMask` 有 `BeforeHandDraw` / `AfterSideTurnStart`，但**没有 `AfterEnergyReset`**——`HotCombatEngine.TriggerAfterEnergyResetPowers` 里只写死处理一份原版白名单（`EnergyNextTurn` / `Genesis` / `LightningRod` / `Radiance` / `Spinner` / `StarNextTurn` + ArtOfWar 等遗物）。第三方能力的 `AfterEnergyReset` 只能落到 `AfterSideTurnStart`，即"抽牌后"，比实机晚两个阶段。
3. **"差半拍"在响应式能力面前就是错误**：愈合（`YuHePower`）的语义是"本回合内失去生命值时，消耗等量层数治疗"。若同一回合准备阶段里先由仁术（`BeforeHandDraw`）拿到愈合、再由白花领域在 `AfterSideTurnStart` 造成自伤，愈合会把它治疗掉 → 模拟比实机多 1 点血、少 1 层愈合，`SEARCH_REUSE_MISS` 每回合复现。
4. **从模组侧补一个钩子位（不改求解器代码）**：Harmony 后缀 `HotCombatEngine.TriggerAfterEnergyResetPowers`（该函数正好位于"能量已重置、BeforeHandDraw 未派发"的位置），在里面对玩家能力派发配方的新字段 `OnEnergyReset`；配方改为 `OnEnergyReset = LoseHpAtEnergyReset`，同时把 `AfterSideTurnStart` 从 `HookMask` 去掉。补丁用 `AccessTools`/`GetMethod(nameof + 参数类型)` 精确绑定，绑定失败只记 Warn（不阻塞安装），`VerifySeams` 里加一条名称存在性检查。
5. **改动必须在离线验证里闭环**：`tools/solver_offline_test`（仓库内，不是求解器仓库）直接加载求解器开发分支 DLL + 本 mod 的 `Selee.dll`/`Selee.SolverCompat.dll`，用 `HotCombatEngine.StepEndTurnBeforePlayerStart` + `StepStartPlayerTurn` 在合成战斗根上跑完整回合开始，断言 `hp`/`愈合` 数值；并内置"把配方改回修复前时序"的对照用例，确保用例本身能检出缺陷（修复后 `hp=49/愈合=3`，修复前 `hp=50/愈合=2`）。

**方案来源：** 问题包 `CombatSolver-1.0.9-KAISER_CRAB_BOSS-a672364faafa444cbbd01d4046a6ef75` 的 `SEARCH_REUSE_MISS`（`hp expected={39} actual={38}`、`P[8] SELEE-YU_HE_POWER expected=2 actual=3`）+ `TURN_SETUP_POWERS before/after_original` 读数；`sts2_src/src/Core/Combat/CombatManager.cs`（`SetupPlayerTurn` 钩子顺序）、`sts2_src/src/Core/Hooks/Hook.cs`（`AfterEnergyReset` 遍历监听者）；`CombatSolver-RetainRandom/src/HotKernel/Sim/HotCombatEngine.Turn.cs`（`RunPlayerTurnSetupBody` 里 `TriggerAfterEnergyResetPowers` 的位置、`AfterSideTurnStart` 在 `RunPlayerSideTurnStartAndOrbs`）；`SeleeCode/Powers/{BaiHuaLingYuPower,ChuXingXinYaPower,YuHePower,RenShuPower}.cs`。
