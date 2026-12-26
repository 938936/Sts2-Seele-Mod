# 求解器门禁拆出 CheckModelType 后只补 ValidateVanillaOnly 会整体失效

**用户需求：** 定位并修复「求解器暂未适配此内容性 Mod：Selee，无法求解」的失效（问题包 `CombatSolver-1.1.1-WATERFALL_GIANT_BOSS-76ec7c1a2a7548a6b6b2ae6d6904b498`）。

**实现方案：**

1. **现象与证据**：覆盖层提示「求解器暂未适配此内容性 Mod：Selee」，`Selee.SolverCompat` 已加载且 godot.log 显示安装成功；战斗日志 `SEARCH_SETUP_FAILURE` / `BUG_REPORT_CHECKPOINT_FAILURE`：
   ```
   IncompatibleGameplayModException: Unsupported gameplay card_pool extension Selee.SeleeCode.Cards.AnChao from mod Selee.
     at VanillaRootGate.CheckModelType(Type type, String scope)
     at HotRootBuilder.BuilderContext.<PreRegisterPoolsAndTokens>g__RegisterPool|35_0(...)
     at HotRootBuilder.BuildFromLive_Patch1(CombatState state)
   ```
   `BuildFromLive_Patch1` 说明根修复后缀已生效，但门禁异常来自更早的卡池预注册。
2. **根因**：CombatSolver 1.1.1（提交 `65d234d2`）把逐模型检查抽成 `internal static VanillaRootGate.CheckModelType(Type, string)`，并在 `PreRegisterPoolsAndTokens` 的 `RegisterPool` 中直接调用它校验可用随机卡池候选（`scope="card_pool"`）。适配层只给公共入口 `ValidateVanillaOnly` 挂了 Prefix，直调 `CheckModelType` 的路径未被拦截 → 任何希儿卡进入卡池即抛异常，求解器在搜索开始前失败。
3. **修复模式**：在 `SolverCompatGate` 抽 `IsAllowedModelType(Type)`（放行 sts2/Selee/BaseLib），再用反射按签名 `(Type, string)` 找到 `VanillaRootGate.CheckModelType` 挂 Prefix：允许程序集返回 `false` 跳过原方法，其他模组返回 `true` 交给原方法照常抛 `IncompatibleGameplayModException`。反射找不到（1.1.0）时只记 Info 跳过，保持旧版本可用。
4. **验证**：`tools/solver_offline_test` 新增 TC14：`CheckModelType(typeof(AnChao), "card_pool")` 不抛；外来程序集类型仍抛。`dotnet build` + 离线测试 `RESULT: PASS`。

**方案来源：** 问题包日志栈帧 + CombatSolver 源码 `src/HotKernel/Import/VanillaRootGate.cs` / `HotRootBuilder.cs`（`PreRegisterPoolsAndTokens` 的 `RegisterPool`）与提交 `65d234d2` 的 diff。通用教训：**Harmony 只补公共入口不够**——求解器把逻辑抽成内部 helper 并被其他路径直接调用时，要 grep 该 helper 的全部调用点，补 helper 本身（或同时补入口与 helper）。
