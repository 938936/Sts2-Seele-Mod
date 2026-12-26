# 求解器显示名跳过非原版卡导致希儿卡只显示英文 Entry

**用户需求：** 修复求解器路线显示中希儿卡牌只显示英文 ID（如 `SELEE-KAI_QI_MEN_FEI`、`SELEE-SELEE_DA_JI`）而没有中文名的问题（问题包 `CombatSolver-1.1.1-WATERFALL_GIANT_BOSS-e5b498952d8a4defad811a6cca1b4ccf`）。

**实现方案：**

1. **定位**：`current-route.txt` 与战斗日志的 `ACTION ... title=SELEE-...` 直接显示 Entry；但 `Selee/localization/zhs/cards.json` 中 `SELEE-<ENTRY>.title` 都存在，且怪物/药水/遗物显示正常。查看 CombatSolver 1.1.1 源码（提交 `9df8983c`）：
   - `SolverDisplayNames.CaptureCanonicalTitle` 对 `card.GetType().Assembly != typeof(CardModel).Assembly` 直接 `return`；
   - `SolverDisplayNames.Capture` 也只把原版卡写入 `_combatCards`；
   - `SolverDisplayNames.Card(id, level)` / `LocalizedCardTitle` 查不到就回退 `cardId` 原文。
   因此希儿卡从未进入求解器的规范显示名表。
2. **修复（内容 mod 侧 Harmony，不改求解器）**：在 `SolverCompat/SolverCompatPatches.cs` 新增补丁 16，用反射按签名找到 `SolverDisplayNames.CaptureCanonicalTitle(Dictionary<string, CardTitle>, CardModel)` 挂 Prefix：仅当 `card` 来自 `Selee.dll` 时 `names.TryAdd(card.Id.Entry, new SolverDisplayNames.CardTitle(card.Title, card.MaxUpgradeLevel))` 并跳过原方法；原版与其他模组继续走原逻辑。规范表被热身、`CanonicalCardNames`、`LocalizedCardTitle` 共用，升级后缀由 `CardTitle.Format` 处理。1.1.0 无该方法时反射返回 null，仅记 Info 跳过。
3. **验证**：`dotnet build` 成功并复制新 DLL；`tools/solver_offline_test` 新增 TC15 校验 `CaptureCanonicalTitle` 已挂兼容层 Prefix，全部用例 `RESULT: PASS`。

**方案来源：** 问题包 `current-route.txt` / 战斗日志 + CombatSolver `src/Runtime/SolverDisplayNames.cs`、`src/UI/SolverActionTextIdentity.cs` 及提交 `9df8983c` diff。
