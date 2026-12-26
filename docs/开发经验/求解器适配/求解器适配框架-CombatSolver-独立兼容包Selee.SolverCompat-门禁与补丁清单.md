# 适配战斗路线求解器（CombatSolver）的实现框架

**用户需求：** 让希儿mod的角色适配“战斗路线求解器”mod，使求解器能计算希儿的战斗路线并全自动执行，且要求条件启用（未安装求解器时零影响）、不修改求解器代码。

**实现方案：** 适配层是独立 mod `Selee.SolverCompat`（源码在 `SolverCompat/`），完整实现见该目录与 `docs/测试报告/` 下的测试报告，核心框架：

1. **条件编译 + 独立兼容包**：Selee.csproj 在检测到游戏 mods / 创意工坊存在 CombatSolver.dll 时，才用 `<MSBuild>` 构建独立项目 `SolverCompat/Selee.SolverCompat.csproj`（引用 CombatSolver + `Publicize` 生成 IgnoresAccessChecksTo 特性，运行期可访问 internal 成员），产出 `Selee.SolverCompat.dll` 并按独立 mod 目录安装到 `mods/Selee.SolverCompat/`（含 `Selee.SolverCompat.json`）；`Selee.dll` 本身**不引用** CombatSolver，通过 `<Compile Remove="SolverCompat\**">` 把适配层源码排除。**为什么必须拆**：游戏 mod 加载器 `GetTypes()`、BaseLib `PostModInitPatch` 的静态字段扫描、RitsuLib 的类型发现都会在无求解器时解析 Selee.dll 的类型级元数据，任何求解器类型（delegate 签名、字段）都会让它们抛 `FileNotFoundException`，BaseLib 那条路径没有 try/catch，会直接导致“游戏启动失败”（见 `docs/开发经验/求解器适配/可选依赖模组未安装未启用必须零影响-Selee.SolverCompat-静态字段扫描-GetTypes.md`）。
2. **依赖门控的双重自检**：清单 `SolverCompat/Selee.SolverCompat.json` 把 `Selee` 与 `CombatSolver` 写成 `dependencies`，游戏按拓扑序加载依赖、缺任一就判 `MISSING_DEPENDENCY` 并跳过本包（不加载它的程序集）；两个依赖都在时游戏调用 `[ModInitializer] SolverCompatInit.Initialize()` → `CompatEntry.Install()`。`CompatEntry.VerifySeams()` 再校验所有待补丁的内部成员是否存在（用 `type.GetMethods(All).Any(m => m.Name == ...)` 做名称存在性检查——**不要用 `AccessTools.Method(type, name)`，多重重载会抛 AmbiguousMatchException**），任一缺失即静默禁用。
   > 2026-12 工坊规范规则 3 禁止运行时按路径加载 DLL/PCK，所以早期"`Selee.dll` 用 `LoadFromAssemblyPath` 加载卫星"的做法已废弃；也**不要**改用 `extra_dlls`——游戏会把该程序集放进 `mod.assemblies`，BaseLib 静态字段扫描在无求解器时同样会崩。
3. **补丁清单**（全部作用于非嵌套类，私有嵌套类方法 Harmony DMD 无法包装）：
   - 前缀 `VanillaRootGate.ValidateVanillaOnly` → Selee 感知门禁（放行 sts2/Selee/BaseLib，其余模组仍按原语义抛错）；
   - 前缀 `VanillaRootGate.CheckModelType`（CombatSolver 1.1.1+，反射可选）→ 同一放行判定；1.1.1 起 `PreRegisterPoolsAndTokens` 的 `RegisterPool` 直接调用它校验可用卡池，只补 `ValidateVanillaOnly` 会抛 `Unsupported gameplay card_pool extension`（见 `docs/开发经验/求解器适配/求解器门禁拆出CheckModelType内部方法-只补ValidateVanillaOnly失效-PreRegisterPoolsAndTokens卡池校验.md`）；
   - 前缀 `SolverDisplayNames.CaptureCanonicalTitle`（CombatSolver 1.1.1+，反射可选）→ 把 Selee 卡写入求解器规范显示名表，避免路线只显示英文 Entry（见 `docs/求解器适配记录.md` §4.22）；
   - ~~前缀 `InCombatRustKernelEligibility.AssessHostEligibility` → 希儿战斗强制走 C# HotKernel~~（CombatSolver 1.1.0 移除了 Rust 内核，该补丁已删除）；
   - 后缀 `HotRootBuilder.BuildFromLive` → 修复每回合根：给希儿的 def 写入 HookMask/元数据（init-only 属性通过 `<X>k__BackingField` 反射赋值）、预注册卡牌配方引用但未上场的能力 def（追加数组+回写 `PowerDefIdByEntry` 字典）、重建遗物钩子分桶与 ActiveHookMask；
   - 前缀 `HotCombatEngine.ExecuteCardEffects` → 按 def.Entry 分发希儿卡牌配方（替代空字节码）；
   - 前缀 `HotCombatEngine.DispatchSinglePowerHook` → 按 Entry 分发希儿能力钩子配方；
   - 前缀 `HotRelics.DispatchRelicHook` → 希儿遗物钩子；
   - 前缀 `HotKeywords.ToMask` → 自定义关键词映射为 None（原版对未知值抛异常）；
   - 后缀 `HotImportSupport.FormatLiveChoiceCardKey` → 从实机卡牌状态键过滤自定义关键词，使计划/实机指纹可匹配。
4. **能力模拟**：每个希儿能力注册 `SeleePowerRecipe`（HookMask + 钩子处理 + 叠加触发/共鸣触发监听），`AfterDamageReceived` 类必须校验 `args.TargetSlot == OwnerSlot`（见 `docs/开发经验/求解器适配/AfterDamageReceived能力必须校验TargetSlot等于OwnerSlot-受伤触发.md`）；每张卡注册 `SeleeCardRecipe`（OnPlay 效果序列 + 引用的能力/卡牌类型 + 动态目标/结果牌堆调整器）。

**方案来源：** 阅读CombatSolver v1.0.6 源码（`src/HotKernel/`、`src/Runtime/`）、BaseLib 源码（`PrefixIdPatch.cs`、`TypePrefix.cs`）、求解器独立战斗日志（`logs/CombatSolver/<pid>/combat-*.jsonl` 的 `SEARCH_REUSE_MISS`/`STATE_DIFF`/`DEPLOY_REPLAN` 字段级差异）、Godot Explorer 实时读取覆盖层按钮坐标

> 案例：见 `docs/测试报告/战斗路线求解器适配测试_*.md` 的根因分析章节（5 个根因：程序集门禁、自定义关键词崩溃、Entry 前缀不匹配、关键词指纹不一致、AfterDamageReceived 缺 TargetSlot 校验）。
