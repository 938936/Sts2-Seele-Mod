---
name: qiu-jie-qi-shi-pei
description: 让内容mod（卡牌/能力/遗物/药水/角色）适配"战斗路线求解器"（CombatSolver），使求解器能计算该mod内容的战斗路线并全自动执行；也用于排查求解器模拟与实机不一致、部署漂移、构建/安装失败等问题。当用户要求适配求解器、完善求解器对某张卡/能力的建模、修复求解器计算错误、或分析求解器日志/问题包时触发。Triggers on keywords: 求解器适配, CombatSolver, 路线求解器, 求解器建模, 求解器不一致, 求解器日志, 问题包.
---

# 战斗路线求解器适配

本 skill 面向**内容mod作者**（当前案例：希儿mod），描述如何在不修改求解器代码的前提下，让"战斗路线求解器"（CombatSolver）正确模拟本mod的卡牌/能力/遗物，并由求解器全自动完成战斗；同时给出问题定位与经验记录方法。

对齐版本：CombatSolver v1.0.6（HotKernel v2）+ 游戏 v0.114.0。求解器升级后本 skill 的接口清单可能变化——以 `docs/求解器适配记录.md` §7 的维护清单为准。

## 目录

1. [核心原则](#核心原则)
2. [前置认知：求解器架构与适配边界](#前置认知求解器架构与适配边界)
3. [适配工作流](#适配工作流)
4. [代码路径与说明](#代码路径与说明)
5. [问题定位方法](#问题定位方法)
6. [适配经验记录方法](#适配经验记录方法)
7. [参考资料](#参考资料)

## 核心原则

1. **不修改求解器代码**：其仓库与部署文件零改动。所有适配从内容mod侧用 Harmony 补丁完成（经 Krafs.Publicizer 获得编译期 internal 访问 + 运行期 IgnoresAccessChecksTo）。
2. **条件启用**：构建期检测求解器 DLL（本地 mods 目录 + Steam 创意工坊目录都要检测），存在才编译适配层；运行期再检测求解器程序集是否加载、内部接口签名是否齐全，任一不满足即**静默禁用**——未安装求解器的用户零影响。
3. **正确性准绳 = 模拟终局状态与实机逐字段一致**（`ContinuationStamp` 比对），不是胜率手感。配方有偏差时实机会以「预测状态与实机不一致」暂停暴露。
4. **对原版行为零改动**：所有配方按 Entry 查找，未命中即放行原实现；补丁只拦截本mod内容。
5. **高精度适配**：任何卡牌/能力/遗物/药水都优先参照原版等价卡牌的实现方式建模（本地化检索 → 原版卡 → 求解器同款原语），**不能因为"没时间/没要求"就停留在近似**。只有在确认不存在原版等价物、且无法用现有原语精确表达时，才允许使用近似，并在 `SeleeCardRecipes.cs` 头部注释与 `docs/求解器适配记录.md` §6 显式记录（近似必须低估价值，不得高估）。
6. **引用官方文档前先验证版本**：求解器 `docs/third-party/` 描述的是旧架构（46 张 `XxxMirrors.Registry`），v1.0.x 已删除，**不要按旧文档写注册代码**。
7. **不依赖/不调用其它第三方 mod；第三方兼容问题只诊断不修复**：`Selee.SolverCompat` 只允许依赖 Selee、BaseLib、sts2 与 CombatSolver，**不得引用、反射调用、探测或依赖其它第三方 mod**（包括 Loadout 等工具/作弊/内容 mod）的成员，也不得为其编写兼容补丁。若问题根因是其它第三方 mod 的改动或兼容性问题（例如 Loadout tilde-key `infinite_energy` 让实机能量恒为 999），默认**只展示根因分析与证据**（指出具体第三方 mod/开关/日志字段），**不修改代码、不增加适配**；由用户关闭/移除该第三方 mod 或另行处理。

## 前置认知：求解器架构与适配边界

运行链：主线程捕获战斗根（`CombatRootSnapshot.Capture` → `HotRootBuilder.BuildFromLive`）→ 冻结 `HotRules`（每根的定义表 + 字节码 + 钩子分桶）+ 纯值 `CombatHotState` → 后台 `HotSearchCoordinator` 束搜索 → `SolverController` 部署 → `ContinuationStamp` 跨回合校验。

| 机制 | 要点（寻找注入缝的依据） |
| --- | --- |
| 门禁 | `VanillaRootGate.ValidateVanillaOnly` 要求战斗根内所有模型来自 sts2.dll；1.1.1 起 `HotRootBuilder.PreRegisterPoolsAndTokens` 还会直调 `VanillaRootGate.CheckModelType(Type, string)` 校验可用卡池（`scope=card_pool`）；外来模型抛 `IncompatibleGameplayModException` → 覆盖层「求解器暂未适配此内容性 Mod」。两个入口都要替换（补丁 1 + 1b）。（CombatSolver ≤1.0.9 另有 Rust 内核资格检查，本mod内容会使其自动失格回退 C# HotKernel；1.1.0 起 Rust 内核已整体移除，不存在该检查。） |
| 定义导入 | 卡牌/能力**数值**从实机 CardModel/PowerModel 动态提取（费用/伤害/格挡/变量/关键词/目标）；**效果**查静态目录（原版卡→字节码，原版能力→HookMask）。未知 Entry 导入为**静默无效**（不崩溃）：卡牌空字节码、能力 HookMask=None。 |
| 效果执行 | `HotCombatEngine.ExecuteCardEffects` 是卡牌效果的唯一漏斗（字节码/自定义卡都经它）。 |
| 能力钩子 | `HotCombatEngine.DispatchSinglePowerHook` 是能力钩子的唯一漏斗（按 def.HookMask 过滤后）。 |
| 回合阶段 | 玩家回合开始/结束分白名单波与"其余"波；未知能力走"其余"波（`DispatchAfterSideTurnStartRemaining` / `AfterTurnEnd`）。 |
| 状态指纹 | `ContinuationStamp` 全字段序列化（卡牌状态键含关键词/变量/费用/私有计数）。跨回合 `SEARCH_REUSED validation=exact_state_text` 或 `SEARCH_REUSE_MISS`（附 `STATE_DIFF` 字段级差异）。部署时 `FindCardForDeployment` 用 `FormatLiveChoiceCardKey` 按状态键找实机手牌。 |
| 路线缓存 | `SolvedRouteCache` 持久化到 `user://combat-solver-routes/`，键含模组程序集 MVID——**适配层每次重建后旧缓存自动失效**。 |

## 适配工作流

### 3.1 从零建立适配层（新mod接入时）

1. **检测求解器 DLL（顺序：显式覆盖 → 本地 mods → Steam 创意工坊）**：本项目完整实现见 `Selee.csproj` 的 `CombatSolver` 注释段：
   1. `$(CombatSolverDllPath)` 显式覆盖（local.props 或 `/p:` 传入）；
   2. 本地 mods 目录手动安装：`$(ModsPath)求解器v1.0.6\CombatSolver.dll`、`$(ModsPath)CombatSolver\CombatSolver.dll`；
   3. **Steam 创意工坊订阅**（STS2 的 appid 为 2868840）：`<steamapps>/workshop/content/2868840/<publishedId>/CombatSolver.dll`——用 `$(SteamLibraryPath)/workshop/content/2868840/*/CombatSolver.dll` 通配一层发布项目录，并回退 `$(Sts2Path)/../workshop/content/2868840/*/CombatSolver.dll`（多库 Steam 安装时游戏与创意工坊内容可能在不同盘）。
   **只查 mods 目录是不够的**——创意工坊订阅是玩家最主流的安装方式。
2. **适配代码放进独立 mod**（本项目：`SolverCompat/Selee.SolverCompat.csproj` → `Selee.SolverCompat.dll` + `Selee.SolverCompat.json`）：
   - 主 `Selee.dll` **不引用** CombatSolver，也不加载适配层；只有 `SolverCompat` 项目引用 + `Publicize`。
   - 适配层清单把 `Selee` 与 `CombatSolver` 写成 `dependencies`（**这里可以**，因为它是独立 mod，门控正是我们要的）；`[ModInitializer] SolverCompatInit.Initialize()` → `CompatEntry.Install()`。
   - 主项目检测到求解器时用 `<MSBuild>`（`AfterTargets="Build"`）构建该包，安装到 `mods/Selee.SolverCompat/` 并同步 `upload/SeeleSolverCompat/content`；主项目用 `<Compile Remove="SolverCompat\**">` 排除适配层源码。
   - 适配层项目用 `$(SeleeDllPath)` 的 `<HintPath>` 引用主 DLL（不要 `ProjectReference`，否则递归构建）；额外引用 `GodotSharp.dll`。
   - `<MSBuild>` 的 `Properties` 不能拼项列表（`MSB4012`）：先把 `@(CombatSolverAssembly->'%(FullPath)')` 赋给属性再传。
3. **运行期自检**：`CompatEntry.VerifySeams()` 用 `type.GetMethods(All).Any(m => m.Name == ...)` 做名称存在性检查（**不要用 `AccessTools.Method(type, name)`**，多重重载抛 `AmbiguousMatchException`），任一缺失 → 记录缺失清单并静默禁用。
4. **安装补丁**：独立 Harmony 实例 `"{ModId}.SolverCompat"`；`Apply()` 逐项 patch，异常捕获后整层禁用并记日志。
5. **内容注册**：卡牌/能力/遗物配方注册（见 3.2）。
6. **保持"未安装/未启用 = 零影响"**（本项目踩过的完整坑见 `docs/求解器适配记录.md` §4.10 / `docs/开发经验/求解器适配/可选依赖模组未安装未启用必须零影响-Selee.SolverCompat-静态字段扫描-GetTypes.md`）：
   - **希儿本体**（`Selee.json`）**不要**把求解器写进 `dependencies`——StS2 的依赖是硬校验，未安装或游戏内禁用都会让本体直接 `Failed`。兼容包作为独立 mod 才写依赖。
   - **主程序集里不得出现任何求解器类型**：delegate 签名、字段（含编译器为 lambda 生成的静态缓存）、基类/接口、静态字段都不行。BaseLib `PostModInitPatch.LatePostInit` 会遍历每个 mod 类型的**所有静态字段**取 `FieldType`（没有 try/catch），mod 加载器会 `GetTypes()`；任何一个求解器类型都会让无求解器玩家**游戏启动失败**。
   - **不要运行时加载 DLL**：2026-12 工坊规范规则 3 禁止 `Assembly.LoadFrom`/`LoadFromAssemblyPath`/`LoadResourcePack`（扫描器直接拒绝）；也不要改成 `extra_dlls`——那样程序集会被放进 `mod.assemblies`，同样触发上面的静态字段扫描（实测 29 个字段解析失败）。
   - 适配层内部仍建议加固：hook delegate 泛型化（`where T : allows ref struct`）、求解器值类型不做字段（`ulong` + 属性）。
   - 自检方法：离线 `System.Reflection.Metadata` 扫描主 DLL 全部字段签名，统计引用 CombatSolver 的数量，必须为 0；再 `Assembly.LoadFrom(Selee.dll)` + `GetTypes()`（探测目录不放 CombatSolver.dll）验证；最后 `strings`/二进制搜索确认主 DLL 没有 `LoadFromAssemblyPath`。

### 3.2 新增一张卡/一个能力的适配步骤

1. **读真实实现**：读本mod卡牌源码（`SeleeCode/Cards/*.cs`）与能力源码，列出 OnPlay 的**有序**命令序列与钩子重写。
2. **定配方键**：按 `SeleeSim.EntryOf(type)` 注册（**注意 BaseLib 会给 Entry 加根命名空间前缀**，如 `SELEE-SELEE_DA_JI`；直接抄 `EntryOf`，不要手写 Slugify）。
3. **参照原版等价卡写效果**（标准流程，见 §3.3）：先在原版找等价卡并复用求解器对它的处理与原语，再按真实顺序实现（原语速查见 §4.4）。卡牌配方结构 `SeleeCardRecipe { Effect, ReferencedPowers, ReferencedCards, CanHealPlayer, SetupWeight, DynamicTargetType, AfterMoveToResultPile }`。找不到等价物才退化为近似并记录。
4. **能力配方**（`SeleePowerRecipes`）：`SeleePowerRecipe { HookMask, Hook, OnEnergyReset, OnCombatVictory, OnDieJiaTrigger, OnGongMingTrigger, CanHealPlayer, SetupWeight }`。HookMask 决定引擎是否分发；未注册的钩子位可由适配层事件（叠加/共鸣）或补丁自行派发（`AfterEnergyReset` → 补丁 12，`AfterCombatEnd` → 补丁 13）。**注册了掩码不等于引擎会派发它**：落地前先在求解器源码 grep 该掩码的消费方。能力同样优先参照原版等价能力（`HotCombatEngine.Powers.cs` 的 `HandleXxx`）。
5. **根修复**（`HotRulesRepair.RepairRoot`，在 `BuildFromLive` 后缀里）会自动完成：写入 def 钩子掩码/元数据（init-only 属性走 `<X>k__BackingField` 反射）、预注册配方引用但未上场的能力/卡牌 def（追加数组+回写 `PowerDefIdByEntry`）、重建遗物钩子分桶、重算 `ActiveHookMask`。
6. **自检语义边界**：能力钩子处理开头必须校验**事件主体是否是自己**（`args.TargetSlot == 实例 OwnerSlot`；伤害来源看 `args.ActorSlot`；回合侧看 `s.CurrentSide`）。全局广播钩子缺校验 = 模拟偏差的头号来源。

### 3.3 参照原版卡牌建模（标准流程，所有内容适用）

**这是所有适配的默认做法，不是"用户要求提高精度"时才做的可选项。** 任何卡牌/能力/遗物/药水在写配方前，都必须先找原版等价物并复用求解器对它的处理；找不到等价物才退化为近似（且必须记录为近似）。

1. **本地化检索参照卡**：在 `sts2_src/localization/zhs/cards.json` 按效果中文描述搜索 → 得到原版卡 Entry（如 许愿 WISH / 护驾 GUARDS / 扯碎 TEAR_ASUNDER / 取回 FETCH / 全息影像 HOLOGRAM / 分离 SUNDER / 狠揍 BEAT_DOWN / 暴走 RAMPAGE）。
2. **定位求解器对参照卡的处理**：在 `CombatSolver/src/HotKernel/Sim/HotCombatEngine.Cards.Core.cs` 的 `ExecuteCoreCustomCard` switch 中找对应 case（或 `Sim/Content/HotRegentNecro.cs` 等域分发；能力钩子看 `HotCombatEngine.Powers.cs` 的 `HandleXxx`）。
3. **复用同一原语**（见 §4.4），不要重新发明轮子——求解器对原版卡的处理经过实机校验，复用可继承其正确性。
4. **对照真实卡逐行核对**：按参照卡原实现核对结算顺序、条件、目标、层数变化（卡面文字不可靠，以代码为准）。
5. **记录**：参照关系与验证结果写入 `docs/求解器适配记录.md` §6.1 表格。

示例映射（已落地）：

| 需求 | 参照原版卡 | 原语 |
| --- | --- | --- |
| 抽牌堆选牌+自动打出 | 许愿 WISH + 横祸 CATASTROPHE/倾泻 CASCADE | `RequestChoiceExcluding(DrawPile)` + `AutoPlayCard` |
| 手牌变形 | 护驾 GUARDS / 下去 BEGONE | ChoiceGroup + 复刻 `TransformCardAt`（RemoveCard+AddGeneratedFixedCard） |
| 弃牌堆选牌回抽牌堆 | 全息影像 HOLOGRAM / 清淤 DREDGE | 弃牌堆多选 + `HotCostModifiers` 费率修饰 + `HotRng` 随机位插入 |
| 受伤次数计数 | 扯碎 TEAR_ASUNDER | `s.HistoryUnblockedHitsReceived` |
| 本回合首次打出 | 取回 FETCH | 借 `HotCardFlags.FetchPlayedThisTurn` 旗标（读→打→设，回合末自动清） |
| 击杀判定/重放 | 分离 SUNDER / 狠揍 BEAT_DOWN | 存活快照差 + `AutoPlayCard(selfIdx)` |
| 战斗内成长 | 暴走 RAMPAGE | `Var0Delta`/`Var1Delta` 逐实例成长（参与指纹） |

## 代码路径与说明

### 4.1 适配层

**主程序集 `Selee.dll`（必装，无 CombatSolver 引用、不加载适配层）**

| 文件 | 职责 |
| --- | --- |
| `SeleeCode/MainFile.cs` | 初始化 Harmony；不含任何求解器相关逻辑 |

**独立兼容包 `Selee.SolverCompat`（可选，由清单依赖门控）**

| 文件 | 职责 |
| --- | --- |
| `SolverCompat/Selee.SolverCompat.json` | 清单：id `Selee.SolverCompat`，`dependencies: [Selee, CombatSolver]`，`has_pck: false` |
| `SolverCompat/SolverCompatInit.cs` | `[ModInitializer]` 入口：依赖都在时调用 `CompatEntry.Install()` |
| `SolverCompat/CompatEntry.cs` | 入口：`VerifySeams` 自检、注册配方、安装补丁、安装/禁用日志 |
| `SolverCompat/SolverCompatGate.cs` | Selee 感知门禁（替换 `VanillaRootGate.ValidateVanillaOnly`，并以 `IsAllowedModelType` 供 `CheckModelType` 补丁复用）；`HasSeleeContent` 供 Rust 资格补丁用（`SeleeAssembly = typeof(MainFile).Assembly`） |
| `SolverCompat/SolverCompatPatches.cs` | 16 个 Harmony 补丁 + `HotRulesAccess`（backing-field 反射）+ `HotRulesRepair`（每根修复） |
| `SolverCompat/SeleeSimContext.cs` | 共享模拟上下文：`EntryOf`、能力查/改/移除、叠加/共鸣事件派发、数值读取、`ApplyEntryUpgradeKeywords` |
| `SolverCompat/SeleeCardRecipes.cs` | 全部卡牌配方（按 Entry 分发） |
| `SolverCompat/SeleePowerRecipes.cs` | 全部能力配方 + `SeleePowerRuntimeVar`（运行时变量桥） |
| `SolverCompat/SeleeRelicRecipes.cs` | 遗物钩子配方 |
| `SolverCompat/Selee.SolverCompat.csproj` | 独立兼容包项目（引用 Selee/sts2/CombatSolver + Publicize） |

### 4.2 补丁清单（当前 16 个）

| # | 目标 | 作用 |
| --- | --- | --- |
| 1 | `VanillaRootGate.ValidateVanillaOnly` 前缀 | Selee 感知门禁（放行 sts2/Selee/BaseLib，其他模组仍按原语义报错） |
| 1b | `VanillaRootGate.CheckModelType(Type, string)` 前缀（1.1.1+，反射可选） | 同一放行判定；1.1.1 起 `PreRegisterPoolsAndTokens` 直调它校验卡池，只补 1 会抛 `Unsupported gameplay card_pool extension`（见适配记录 §4.21） |
| 16 | `SolverDisplayNames.CaptureCanonicalTitle` 前缀（1.1.1+，反射可选） | 把 Selee 卡写入规范显示名表；求解器跳过非原版卡导致路线只显示英文 Entry（见适配记录 §4.22） |
| 2 | `HotRootBuilder.BuildFromLive` 后缀 | 每回合根修复（def 元数据/预注册/遗物分桶/ActiveHookMask） |
| 3 | `HotCombatEngine.ExecuteCardEffects` 前缀 | 按 Entry 分发卡牌配方，跳过空字节码 |
| 4 | `HotCombatEngine.DispatchSinglePowerHook` 前缀 | 按 Entry 分发能力钩子配方 |
| 5 | `HotRelics.DispatchRelicHook` 前缀 | 遗物钩子 |
| 6 | `HotCombatEngine.GetEffectiveCardTargetType` 前缀 | 动态目标类型 |
| 7 | `HotCombatEngine.ResolveMovedCardInPlay` 前缀记录身份 + 后缀 | 结果牌堆调整 |
| 8 | `HotKeywords.ToMask` 前缀 | 自定义 [CustomEnum] 关键词映射为 None（原版对未知值抛异常） |
| 9 | `HotImportSupport.FormatLiveChoiceCardKey` 后缀 | 过滤实机状态键中的自定义关键词 token，对齐指纹 |
| 10 | `HotImportSupport.IsSemanticVar` 前缀 | 运行时可变能力变量排除出 def 变量表（经 `HotPower.Aux0/Aux1` 桥接，防每回合重搜） |
| 11 | `HotCombatEngine.UpgradeCard` 后缀 | OnUpgrade 关键词变化同步（如落英+ 获得保留），防升级后状态键分叉 |
| 12 | `HotCombatEngine.TriggerAfterEnergyResetPowers` 后缀 | 派发 `AfterEnergyReset` 类能力（白花领域/初醒新芽），时序=能量重置后、抽牌前 |
| 13 | `HotCombatEngine.CheckWinCondition` 前缀（胜利转换闩锁）+ 后缀 | 派发 `AfterCombatEnd` 类能力（凋零，只为盛开的战后回血）。引擎**只对遗物**派发该钩子，能力侧没有任何通道，不补这一刀战后回血永远不计入路线评分（见适配记录 §4.17） |
| 14 | `HotCombatEngine.GetInitialCardFlags` 后缀 | 给**模拟内生成**的希儿 X 费卡补回 `CostsX`/`HasStarCostX`（引擎只按原版 `HotCustomCardId` 表判定），否则状态键 `costsX` 槽与实机不同 → 回合准备/续用比对失败 + 计划按 0 费结算（见适配记录 §4.18） |

> **CombatSolver 1.1.0**：移除了 Rust 战斗内核（整套 `InCombatRustKernel*` 文件删除），原来的「`InCombatRustKernelEligibility.AssessHostEligibility` 前缀让本mod战斗强制走 C# HotKernel」补丁已删除；现在只有 C# HotKernel。兼容包按 1.1.0 编译，清单 `CombatSolver` 的 `min_version` = `1.1.0`。
>
> **版本漂移必须软失败**：`CompatEntry.Install()` 用 `catch (TypeLoadException/FileNotFoundException/FileLoadException/MissingMemberException/BadImageFormatException)` 包住 `VerifySeams/RegisterContent/Apply`，求解器换版本时只打一条 Warn 并禁用适配，绝不让 mod 初始化抛异常（`typeof(已删除类型)` 会在方法 JIT 时抛 `TypeLoadException`，方法体内的 try/catch 来不及生效）。

> 选缝纪律：补丁目标必须在**非嵌套类**上；私有嵌套类（如 `HotRootBuilder+BuilderContext`）的 Harmony DMD 无法包装（报 `Unexpected null in ...Patch1`）。

### 4.3 求解器源码参考（`CombatSolver/src/`）

| 路径 | 用途 |
| --- | --- |
| `HotKernel/Import/HotRootBuilder.cs` | `BuildFromLive`、`EnsureCanonicalCardDef`/`EnsureCardDefForLiveInstance`（变体与 Var0/Var1 差值）、`ExtractSemanticVars`、`ExtractCardScalars`（Var0Index=Damage/Var1Index=Block 或回填） |
| `HotKernel/Import/HotImportSupport.cs` | `FormatLiveChoiceCardKey`、`IsSemanticVar`、语义变量过滤 |
| `HotKernel/Import/HotContinuationStamp.cs` | `AppendChoiceCardKey`（状态键格式，含 keywords/vars/private 段） |
| `HotKernel/Import/VanillaRootGate.cs` | 原版门禁逻辑（门禁替换的基准） |
| `HotKernel/Sim/HotCombatEngine.Cards.Core.cs` | `ExecuteCoreCustomCard` 大 switch——**每张原版卡的参考实现**；`EvaluateCalcVar`（计算变量公式） |
| `HotKernel/Sim/HotCombatEngine.CardPlay.cs` | `ExecutePlayCard`/`AutoPlayCard`/`ResolveMovedCardInPlay`/`MoveCardToHandOrDiscard` |
| `HotKernel/Sim/HotCombatEngine.Bytecode.cs` | `ExecuteCardEffects`、`ResolveOpAmount`、`HotCardOpKind` 语义 |
| `HotKernel/Sim/HotCombatEngine.Powers.cs` | `DispatchHooksCore`/`DispatchSinglePowerHook`、各 `HandleXxx` 钩子处理 |
| `HotKernel/Sim/HotCombatEngine.Damage.cs` | `ApplyPower`/`DealDamageInternal`/`HistoryUnblockedHitsReceived` 自增 |
| `HotKernel/Sim/HotPiles.cs` | `MoveCard`/`RemoveCard`/`ZoneStart`（**MoveCard 不支持负偏移**，随机位用 `HotRng.NextInt(Shuffle, n+1)`） |
| `HotKernel/Sim/HotCostModifiers.cs` | 费用修饰（`AddEnergyModifierExact`/`AddTempStarCost`） |
| `HotKernel/Sim/Content/HotRegentNecro.cs` | GUARDS/BEGONE/FETCH/WISH/HOLOGRAM/DREDGE 等参照实现、`TransformCardAt` |
| `HotKernel/Sim/Content/HotMonsters.cs` | 怪物机器（力量/召唤等，无需适配但排查偏差时对照） |
| `HotKernel/Rules/HotCatalog.Cards.cs` / `HotCatalog.Powers.cs` | 原版目录（`CompileCardBytecode` switch、HookMask 表） |
| `HotKernel/Rules/HotDefinitions.cs` | `HotCardDef`/`HotPowerDef`/`HotHookMask` 字段（init-only） |
| `Runtime/SolverController.cs` | `RequestSearch`（搜索原因）、`FindCardForDeployment`（部署匹配）、失败消息格式化 |
| `Runtime/SolvedRouteCache.cs` | 路线缓存（键含 MVID） |

### 4.4 常用原语速查（`HotCombatEngine` internal static，publicizer 可直接调用）

- **攻击**：`ExecuteSingleTargetAttack` / `ExecuteAllEnemiesAttack` / `ExecuteRandomEnemiesAttack(cardIdx, dmg, hits, powered)`；直接伤害 `DealDamageInternal(dealerSlot, targetSlot, dmg, isPoweredAttack, isUnblockable, cardIdx, cardDefId)`
- **格挡/治疗/能量**：`GainBlockInternal(targetSlot, amount, isCardBlock, ...)` / `HealCreature` / `GainEnergy(ref s, rules, n)`
- **抽牌/弃牌**：`DrawCards(ref s, ref cold, rules, scratch, n, fromHandDraw)` / `ExhaustCard(idx, causedByEthereal)` / `DiscardHandSnapshot`
- **能力**：`ApplyPower(ref s, ref cold, rules, scratch, ownerSlot, applierSlot, powerDefId, amount, isCardSource)` / `ApplyPowerById(HotPowerId, ...)` / `SetPowerAmount` / `RemovePowerAt` / `FindPowerIndex` / `GetPowerAmount`
- **选牌**：`TrySelectMandatorySingleCard(pile, choiceKind, sourceDefId, filter, out idx)`（单选/必选）；`RequestChoiceExcluding(kind, sourceDefId, min, max, excludedUids, out sel)`（多选/可选，配 `scratch.BeginChoiceGroup(Unordered|Optional|MultiPick)` / `EndChoiceGroup()`）
- **自动打出**：`AutoPlayCard(cardIdx, targetEnemySlot=-1, forceExhaust=false)`（任意牌堆、含已在打出牌；免费，对应 `CardCmd.AutoPlay`）
- **变形**：`HotPiles.RemoveCard(idx)` + `AddGeneratedFixedCard(defId, pile, offset, upgraded, createdByPlayer)`（复刻 `TransformCardAt`）
- **给牌**：`AddGeneratedFixedCard(defId, HotPileKind.Draw|Hand|Discard, dstOffset, upgraded, createdByPlayer)`；随机位 `HotRng.NextInt(ref s.Rng[(int)HotRngStream.Shuffle], DrawCount+1)`
- **计数**：`s.HistoryUnblockedHitsReceived`（玩家未格挡伤害事件数）、`s.HistoryEtherealPlays`、`s.Counters[(int)HotCounterSlot.X]`
- **本回合旗标**：`HotCardFlags.FetchPlayedThisTurn`（回合末自动清、参与指纹）
- **数值**：`GetNamedVarInt(in card, def, name, fallback)` / `GetNamedVarDecimal`（含 Var0/Var1 差值）；`def.GetDamage/GetBlock/GetHits/GetMagic(upgradeLevel, varDelta)`
- **成长**：`s.Cards[idx].Var0Delta/Var1Delta += inc`（Var0Index=Damage，Var1Index=Block 或回填的第二个数值变量；均入指纹）
- **费用**：`HotCostModifiers.AddEnergyModifierExact(card, ref cold, 0, isAbsolute: true, expiration: (int)LocalCostModifierExpiration.WhenPlayed, isReduceOnly: false)` / `AddTempStarCost(card, ref cold, 0, clearsWhenTurnEnds: false, clearsWhenCardIsPlayed: true)`
- **战后结算**：`CheckWinCondition(ref s, rules)` 是胜利判定的唯一收尾入口（`KillCreature` 只标 `TerminalOutcome=Victory`，`IsInProgress` 仍为真）。能力的 `AfterCombatEnd` 只能在这里派发（补丁 13，`HealCreature(ref s, 0, n)` 自带生命上限截断）；`IsInProgress(in s)` 可作"这一次才是胜利转换"的一次性闩锁。

## 问题定位方法

### 5.1 日志位置与开关

- **求解器日志（核心证据）**：`%APPDATA%/SlayTheSpire2/logs/CombatSolver/<pid>-*/combat-*.jsonl`（godot.log 基本无求解器运行期输出；jsonl 按战斗落盘，战斗结束/定时刷新）。
- **开关**：`%APPDATA%/SlayTheSpire2/combat_solver_settings.json` 中 `enableDetailedDiagnosticLogs=true`、`retainAllCombatLogs=true`（**游戏启动时读取，改后需重启**）。
- **适配层日志**：godot.log 中 `[Selee/SolverCompat]` 前缀（安装成功/失败、`VerifySeams` 缺失接口清单、`stage=rootRepair exception=`、`ApplySeleePower 失败` 等）。
- **游戏日志**：godot.log（自定义关键词崩溃等未捕获异常会在这里出现）。

### 5.2 关键日志标记（按症状检索）

| 标记 | 含义 |
| --- | --- |
| `SEARCH_SETUP_FAILURE` / `SEARCH_FAILURE` | 搜索初始化/执行失败（附异常；含门禁类型与消息） |
| `COMBAT_ROOT_CAPTURE cards=N powers=N` | 根捕获成功与规模 |
| `RUST_KERNEL_INCOMBAT_EXCLUDED code=...` | （仅 CombatSolver ≤1.0.9）Rust 内核失格原因；1.1.0 起 Rust 内核已移除，不会再出现 |
| `SEARCH_REUSE_MISS turn=N reason=state_mismatch/... diff_count=N field=...` | **跨回合预测与实机不一致**（首要排查点） |
| `STATE_DIFF index=N field=... expected={...} actual={...}` | 字段级差异（P[n]=能力表、hp=血量、卡片状态键等） |
| `DEPLOY_REPLAN turn=N reason=card_missing/potion_missing/card_unplayable/...` | 部署漂移（附当前手牌状态键） |
| `FULL_AUTO_PAUSED reason=consecutive_drift_replans` | 连续 3 次部署漂移后全自动暂停 |
| `COMPLETE_ROUTE_RECALCULATION_WORSENED ... previous_projected_battle_hp_lost → current` | 重算后战损上升（`stopFullAutoOnWorseRecalculation` 会暂停） |
| `SEARCH_REUSED from_turn=N turn=M validation=exact_state_text` | 路线跨回合复用成功（模拟正确的信号） |

### 5.3 问题包分析

求解器自带问题包：游戏内「设置 > 反馈 > 导出问题包」（桌面 `CombatSolver-BugReports`）或「上传问题包」。包内含完整路线、逐检查点状态、日志与一份自动分类（如 `预计战损 11 → 0` = 玩家手打更好）。**带问题包基本都能定位**；只有文字描述通常不够。

#### 5.3.1 包结构

目录名 `CombatSolver-<solverVersion>-<ENCOUNTER_ID>-<reportId>`（`report.json.reportId` 前 32 位）。一份完整包的稳定结构：

```
CombatSolver-1.0.6-TERROR_EEL_ELITE-<id>/
├── README.txt              导出说明（归档语义：每场只留最近 6 个检查点、不含 Godot 全局日志）
├── report.json             身份 + 筛选元数据：modVersion/gameVersion、遭遇/角色/ascension/floor、
│                           controlMode（solver_only | manual_plus_solver）、classification 计数与 issues
├── diagnostics/
│   ├── release_info.json   游戏 commit / version / branch / main_assembly_hash（对齐游戏版本）
│   ├── environment.json    OS / .NET / **loadedAssemblies 清单**（确认 CombatSolver、BaseLib、Selee 各自版本）
│   ├── settings.json       导出瞬间的求解器设置快照
│   ├── combat-state.json   导出瞬间的实机战斗状态：round/side、`exactContinuationState`（= ContinuationStamp
│   │                       StateText 全文）、`readableDiagnostic`（人类可读的 HAND/DRAW/DISCARD/EXHAUST/ENEMY 清单）
│   ├── current-route.txt   当前路线文本（= 覆盖层显示内容，首行是 RESULT 全指标：final_hp/projected_battle_hp_lost/…）
│   ├── replan-audit.txt    第 1 行 `searches=… reused=… <各 replan cause>=…`，
│   │                       第 2 行起是 `last_state_differences=` 的字段级明细
│   └── logs/
│       ├── index.json        日志分片范围/字节数/是否截断/写盘错误（先看这里判断日志是否完整）
│       ├── history.json      最近若干场战斗的摘要（更早的场次只留摘要，不含明细）
│       ├── combat/000.jsonl  ★ 本场战斗逐事件日志，一行一条，**分析主战场**
│       └── process/000.jsonl 进程级日志（INIT/设置加载/COMBAT_LOG_BEGIN|END/预热）
└── replay/
    ├── manifest.json       采集清单：checkpointLimitPerCombat、artifactId、diagnosticOnly、captureErrors
    ├── checkpoint.json     检查点索引 + 每个检查点的 effectivePolicy（药水/遗物/成长预算等）快照
    └── current/
        ├── session.json         会话元数据：controlMode、lastSolverDeployedTurn、各类 artifact 字节数
        ├── last-route.txt       同 diagnostics/current-route.txt
        ├── replan-audit.txt     同 diagnostics/replan-audit.txt
        ├── checkpoints/NNNNNN-<label>.json  ★ 每检查点：round/playerTurn、`exactContinuationState`、
        │                                    `readableDiagnostic`、runRng、players、settings
        ├── replay-state/NNNNNN-*.json      ★ 完整 CombatHotState 快照（含 history[] / route / resultSummary）
        ├── native-state/NNNNNN-*.bin       原生 NetFullCombatState 二进制（求解器侧独立对账用）
        ├── run-state/NNNNNN-*.save         该检查点的跑局存档
        ├── pre-combat/in-memory-current_run.save  战前内存跑局快照
        └── recording/{origin.json, origin.save, events.jsonl}
                                           战前原点存档 + **已记录的每个原生动作**
                                           （events.jsonl 每行 `Kind=GameAction` + `Description`
                                            如 `PlayCardAction card: CARD.SELEE-RU_XI_YU_JING_RUN_BU_CHUO (55460202) index: 12`）
```

**检查点 label** 常见值：`combat_start`、`search_request_AutoTurnStart`、`search_reused`、`export_clicked`。**只保留最近 6 个**（`manifest.checkpointLimitPerCombat`），早期回合的完整状态可能已被覆盖。

#### 5.3.2 分析流程（按此顺序，5 分钟定位）

1. **`report.json`**：确认 `modVersion`/`gameVersion`/`encounterId`/`controlMode`。`controlMode=manual_plus_solver` 表示本场曾手操 → 后续偏差可能是手动干扰（`ReplanCause.ManualDivergence`），不是适配 bug。
2. **`replan-audit.txt` 第 1 行速览**：`reused=N` 与 `=M` 各 replan cause。判断是「预测量 vs 实机不一致」（state_mismatch / continuation_missing）、「部署漂移」（deployment_drift）还是「计划打完」（plan_exhausted）。有 `last_state_differences=field=...` 就直接跳到第 4 步。
3. **`combat-state.json` → `readableDiagnostic`**：一眼拿到导出瞬间实机的 HAND/DRAW/DISCARD/EXHAUST/ENEMY/PLAYER 全量清单（含能力层数）。**这是"实机到底什么样"的最快来源**，比解析 `exactContinuationState` 高效得多。
4. **`diagnostics/logs/combat/000.jsonl`** 按标记检索（见 §5.2 表格）。优先顺序：
   - `SEARCH_REUSE_MISS` + 紧随其后的 `STATE_DIFF` → 一致性问题第一现场（含 `expected`/`actual` 全文）；
   - `DEPLOY_REPLAN` → 部署漂移（附当前手牌状态键）；
   - `ACTION turn=N kind=PlayCard card_id=...` → **求解器计划并执行的逐动作序列**（判断是"计划就错"还是"执行漂移"）；
   - `TURN_OUTCOME turn=N hp_lost=...` → 每回合实际扣血（对比 `RESULT` 里的 `projected_battle_hp_lost`）；
   - `COMBAT_ROOT_CAPTURE` / `START round=N` → 每次搜索的根快照（`cards=`/`powers=` 规模 + HAND/DRAW/EXHAUST 全文）。
5. **定位"第一次出现差异的回合"**：找出最后一条 `SEARCH_REUSED ... validation=exact_state_text` 成功回合 T，则差异发生在 **T → T+1** 之间（本次案例：T=3 成功、T=4 MISS → 差异由第 3 回合的动作产生）。把 `ACTION turn=T` 的动作列表与对应卡牌源码逐条比对。
6. **字段归属判定（§5.4）+ 源码对照**：本mod内容字段 → 查配方；原版内容字段 → 求解器侧。修完按 §5.6 复测。

**若 `replan-audit.txt` 没有明细**（例如只有计数、或报告被重建）：直接从 `checkpoints/` 里挑相邻两个 `search_request_AutoTurnStart` 检查点，diff 它们的 `exactContinuationState` —— 该字段就是 `ContinuationStamp.StateText` 原文，等价于 `STATE_DIFF` 的输入。

#### 5.3.3 `STATE_DIFF` 字段名速查

`ContinuationStamp` 语法：`turn=…;hp=…;…;H=…;D=…;C=…;X=…;P=…;R=…`（字段间 `;`，牌堆项间 `,`，卡牌键内部用 `|` 与 `[]` 嵌套）。`field=X[3]` 表示「第 X 字段的第 4 项」。

| 字段 | 含义                        | 备注 |
| --- |---------------------------| --- |
| `turn` `hp` `max_hp` `block` `energy` `stars` `gold` | 玩家标量                      | 最容易读出"哪回合开始不一致" |
| `osty` `pets` | 奥斯提 / 宠物                  | `combat_id/hp/max_hp` |
| `E<n>` | 敌人 n                      | 子字段 `combat_id/monster/slot/hp/max_hp/block/move`（求解器会自动拆成 `E0.hp` 之类） |
| `AI<n>` `MS<n>` | 敌人 AI 序列 / 怪物状态           | 怪物机器偏差看这里 |
| **`H` `D` `C` `X`** | **手牌 / 抽牌堆 / 弃牌堆 / 消耗堆**  | **★ 有序序列**——顺序不同也算不一致 |
| `P` | 能力表                       | `owner:ENTRY=Amount/vars[...]`，按 Creature 顺序 |
| `Y` `FlameHp` `AttackStarts` `O` `potions` | 特定机制（愚者/最亮火焰/攻击计数/充能球/药水） | — |
| `relicCounters` `mirrorRelics` | 遗物计数器 / 追踪遗物              | — |
| `melodies` `showOff` `arrows` `impaled` `fool_powers` | 愚者相关机制                    | — |
| `R` `non_combat_generation` | RNG 流状态                   | 每次洗牌/随机选择都会变 |
| `max_hand_size` `combat_rules` | 规则                        | — |

**判读口诀（牌堆字段 `H/D/C/X`）**：

- `expected_count != actual_count` → **内容/数量**问题（多抽/少抽/多消耗）。
- `expected_count == actual_count` 但多项不同 → 先做**多重集比较**（把两侧项排序后比较）。排序后相同 = **纯顺序问题**（本次「如细雨」案例：批量搬运顺序反了）；排序后不同 = 内容问题。
- 卡牌状态键 `+N/False:cost/…[vars]/keywords=[…]`：`+N` 是升级次数，变量段是 `Damage=/Block=/…`，自定义关键词会被补丁 10 过滤成 `baselib=-`。

#### 5.3.4 陷阱

- **不要只看 `report.json.classification`**：本次包里 `classification.stateMismatchReplans=0`、`issues=[]`、`replan-audit` 第 1 行也是 `state_mismatch=0`，但日志里**确实存在** `SEARCH_REUSE_MISS turn=4 reason=state_mismatch`，且 `replan-audit` 第 2 行有 4 条 `STATE_DIFF` 明细。计数是求解器内部累加值，手动重算/会话重建会重置部分计数器 → **判定"发生了什么"必须以 jsonl 事件为准**，计数只当参考。
- **`combat/000.jsonl` 一行是一条记录**，但 `Message` 字段内部含 `\r\n` 多行块（`START`/`PLAYER`/`HAND`/`DRAW`/…）。直接 `Select-String` 会看到被"折行"的假象，值也是转义后的；**先 `ConvertFrom-Json` 再取 `.Message`** 才准确。推荐用一条 PowerShell 一次性铺平：`Get-Content $f | %{ $j=$_|ConvertFrom-Json; $j.Time.ToString()+" ["+$j.Level+"] "+$j.Message }`。
- **中文卡名在 jsonl 里可能是乱码**（编码），一律以 `card_id`（Entry，如 `SELEE-RU_XI_YU_JING_RUN_BU_CHUO`）为准。
- **`ACTION turn=N` 是计划路线，不是已发生的动作**：`RESULT` 之后紧跟的整段 `TURN_OUTCOME`/`ACTION` 是把推算出的完整路线打印出来。要判断"实机真打了什么"，看 `DEPLOY_ACTION`/`DEPLOY_STATE`（含手牌/抽牌/弃牌/消耗/能量快照）。
- **日志可能被截断**：先看 `diagnostics/logs/index.json` 的 `combat.recordingError`/`lastError`、`current.error`、`detailScope`（`current_or_most_recent_combat`）与 `previousCombatScope`（`summary_only`）—— 更早的战斗只有摘要，别去 `000.jsonl` 里找。
- **`native-state/*.bin` 不用解析**：它是原生 `NetFullCombatState` 序列化，供求解器侧复现；模组侧对账用 `replay-state/*.json`（纯 JSON 的 `CombatHotState`）已经足够。
- **`replay/` 与 `diagnostics/` 的 route/audit 是同一份内容的两个副本**，任选其一即可。

### 5.4 判定：原版机制 vs 适配偏差

1. **直通原则**：补丁只拦截本mod Entry，未命中即放行原实现——原版机制（怪物机器、力量加成、伤害管线）若出问题，先怀疑求解器/游戏侧，而不是适配层。
2. **看 `STATE_DIFF` 的字段归属**：差异出现在本mod卡/能力/遗物字段 → 查配方；出现在原版内容字段（如原版怪力量） → 求解器侧。
3. **对照真实卡实现**：把本mod卡源码与配方逐行比对（结算顺序、条件、目标、层数变化）；对能力核对钩子条件（TargetSlot/ActorSlot/Side/OwnerSlot）。

### 5.5 常见症状 → 根因 → 修复

| 症状 | 根因 | 修复 |
| --- | --- | --- |
| 「求解器暂未适配此内容性 Mod：X」 | `VanillaRootGate` 硬拒绝（1.1.1 起还可能来自 `PreRegisterPoolsAndTokens` 直调 `CheckModelType` 的卡池校验） | 补丁 1 + 1b（Selee 感知门禁） |
| `ArgumentOutOfRangeException: Unsupported CardKeyword value` | 自定义 [CustomEnum] 关键词越界 | 补丁 9（ToMask → None） |
| 路线全是"直接结束"/「未找到生还路线」，日志一切正常 | 卡牌 Entry 前缀不匹配（BaseLib `PrefixIdPatch` 加 `SELEE-`）→ 配方全部未命中 | 用 `SeleeSim.EntryOf` 统一注册/查找（`docs/开发经验/工程与排错/BaseLib自定义模型Entry增加根命名空间前缀-PrefixIdPatch-EntryOf.md`） |
| 正常出牌但效果缺失 | 配方未注册/Effect 为空、能力未预注册 def | 检查注册表与 `PreRegisterReferencedPowers`（根修复日志） |
| `DEPLOY_REPLAN reason=card_missing`「找不到计划中的手牌状态」 | 计划/实机卡牌状态键不一致：自定义关键词 token、升级后关键词变化（落英+ 保留） | 补丁 9（关键词 token 过滤）/ 补丁 11（UpgradeCard 同步） |
| 「预测状态与实机不一致」暂停 + `STATE_DIFF` 缺能力/HP 偏差 | 能力钩子缺主体校验或结算错误（典型：AfterDamageReceived 缺 TargetSlot） | 补丁/配方修正（`docs/开发经验/求解器适配/AfterDamageReceived能力必须校验TargetSlot等于OwnerSlot-受伤触发.md`） |
| 模拟**多**一个 `SELEE-YU_HE_POWER`（实机没有），`P` 字段后续条目整体位移若干条 | 配方漏了实机钩子的"堆空早退"：仁术 `drawPile.Cards.Count == 0 → return`；STS2 洗牌发生在回合开始抽牌里，抽牌堆抽空、弃牌堆未洗的那一回合仁术整段空过 | 配方加 `if (s.DrawCount == 0) return;`（适配记录 §4.14 / `docs/开发经验/求解器适配/配方复刻实机钩子早退守卫-空抽牌堆不给愈合-RenShuPower.md`） |
| `STATE_DIFF` 只有 `energy`：`expected={3} actual={999}`（或实际能量每回合恒为 999、出牌不减少） | 第三方 mod 修改了实机规则（典型：Loadout tilde-key `infinite_energy` 回合开始/重置恢复 999，且跳过 `LoseEnergy`/`LoseStars`）；不属于本mod适配范围 | **默认只展示根因不修复**：在回复中给出证据（问题包字段/日志/第三方 mod 开关），不引用、不探测、不调用、不适配第三方 mod；建议用户关闭/移除该第三方 mod 或另行处理 |
| 路线/覆盖层里希儿卡牌只显示英文 Entry（如 `SELEE-KAI_QI_MEN_FEI`），其他名称正常 | 求解器 1.1.1 `SolverDisplayNames.CaptureCanonicalTitle` 跳过非 `sts2.dll` 卡牌，规范显示名表没有希儿卡，回退 `cardId` | 补丁 16（Prefix 写入 Selee 卡 `CardTitle`），见适配记录 §4.22 |
| `P` 字段里某个希儿能力**条数不同**（如 `expected` 一条 `七拳碎海=6`、`actual` 两条 `1`+`5`，后续条目整体位移） | `Instanced` 能力的自我扣层走了 `FindPowerIndex`（永远扣第一条）：引擎每个实例派发一次钩子，两条 `{2,6}` 被扣成 `{6}`，总层数相同但实例结构不同 | 用钩子给的 `powerIdx` 调 `SeleeSim.DecrementPowerAt`；若扣层前先改过能力数组（如灵羽沐心先加星环能级），先记 `PowerOccurrenceAt` 再用 `DecrementPowerOccurrence` 重定位（适配记录 §4.20 / `docs/开发经验/求解器适配/实例化能力Instanced自我扣层不能走FindPowerIndex-七拳碎海-灵羽沐心-occurrence.md` / 离线 TC13） |
| 每回合都重搜 + 重算战损上升暂停 | 能力运行时变量进入 def 变量表 → 指纹每回合必不同 | 补丁 10（IsSemanticVar 排除 + `SeleePowerRuntimeVar`/Aux 桥接） |
| `STATE_DIFF` 只有 `E*.hp`（其余 hp/牌堆/能力表全一致），差值只有几点 | 某个伤害来源建模错了：卡牌漏配方（模拟 0 伤害）或**实机钩子因接口签名不对而静默失效、配方仍按卡面建模**（C# 默认接口实现陷阱）；两个反向错误可能相抵成小差值 | 数"卡牌类数量 vs 配方数量"找漏配；逐项对账该回合每个伤害来源；`ISeleeHook` 实现类用离线 TC8 校验签名（适配记录 §4.15 / `docs/开发经验/求解器适配/默认接口实现+可选参数吞掉重载-共鸣类能力失效-GetInterfaceMap.md`） |
| 部署时找不到普通手牌（非状态键） | 升级改变关键词/费用未同步到 hot 卡 | 补丁 11；核对费用/关键词的 OnUpgrade |
| `TURN_SETUP_STATE_MISMATCH` / `STATE_DIFF` 里某张牌**只有 `costsX` 槽不同**（实机 `True:0`、模拟 `False:0`），且该牌是**本场被生成出来的**希儿 X 费卡（微光萌新/绽放/盛开不凋零，常见来源：远古遗物「选择悖论」/药水/变形） | `HotCombatEngine.GetInitialCardFlags` 只按原版 `HotCustomCardId` 表判定 `CostsX`，mod 卡是 `None`；实机导入的牌有它（`HotRootBuilder` 自己写位），模拟内生成的牌丢位 → 比对失败重算，且计划把它当 0 费白板（X=0） | 补丁 14（`GetInitialCardFlags` 后缀按 Entry 回填 `CostsX`/`HasStarCostX`；表在 `BuildFromLive` 后缀主线程预计算，新增 X 费卡要把类型加进 `SeleeSim.EnergyXCostCardTypes`）（适配记录 §4.18 / 离线 TC11） |
| 求解器**就是不打某张牌**，但没有任何 `STATE_DIFF`/`SEARCH_REUSE_MISS`/部署漂移（模拟一致、只是估值不对） | 该卡的某段收益没有注入缝：引擎不派发对应钩子（`AfterCombatEnd` 只对遗物派发），或原版等价物走的是每根静态的 profile（遗物 `PostCombatRelicHealProfile`） | 对着卡面逐项列"收益/代价"确认求解器是否知道；按需新增派发补丁（如补丁 13 在 `CheckWinCondition` 派发战后回血），并用离线用例证明"没打出该牌的分支不加成"（适配记录 §4.17 / TC10） |
| 适配层未生效（无 `[Selee/SolverCompat] 安装成功`） | 求解器未加载/`VerifySeams` 版本不匹配 | 查 godot.log 缺失接口清单，更新补丁目标或升级兼容层 |
| `stage=rootRepair exception=` | 根修复抛错（def 表结构变化） | 对照 HotPowerDef/HotCardDef 字段与字典类型，修 `HotRulesRepair` |
| 未装求解器时兼容包报 `MISSING_DEPENDENCY`（预期，本体不受影响）；若**本体**出现 `ReflectionTypeLoadException: Could not load ... CombatSolver` 或启动时 `Encountered error on game startup!`（栈里有 `BaseLib.Patches.PostModInitPatch.CheckSpecialSpireField`） | 主程序集里混入了求解器类型（delegate 签名 ref struct / 字段/静态字段），mod 加载器的 `GetTypes()` 和 BaseLib 的静态字段扫描会立即解析 | 把全部求解器代码拆进独立兼容包 `Selee.SolverCompat`，主 DLL 零引用且不加载它（§4.10 / `docs/开发经验/求解器适配/可选依赖模组未安装未启用必须零影响-Selee.SolverCompat-静态字段扫描-GetTypes.md`） |

### 5.6 实机验证手段

- **读求解器路线（首选）**：Godot Explorer 遍历 `/root/Game/CombatSolverOverlay/Panel/Layout/ContentColumns/PrimaryColumn/ContentAndActions/Body` 下的 Label/RichTextLabel `text` —— 路线行直接显示求解器模拟的计划（如「X-10实验 → 选 急救训练、行如刀割」「夏花摇曳 → 选 防御+、坍缩攻击+ / 不选」「急救训练 ×2」），可验证配方是否被搜索看见、选牌分支是否生效。
- **按钮坐标**：覆盖层为 CanvasLayer，按窗口像素布局但游戏视口 1920×1080 到物理窗口（如 2562×1440）有 1.3334 内容缩放：读控件 `get_screen_position()` + `size/2` 后 ×1.3334 得物理点击坐标；`@Button@N` 实例名每次重启变化，须动态遍历 `CombatActions` 子节点。按钮：全自动(76,635)+、冻结路线、执行本回合(356,635)+、重新计算(500,635)+（视口坐标，+为尺寸换算）。机器锁屏时合成输入被吞——直接改 `autoEnableFullAuto` 设置后重启。
- **全自动对比**：开启全自动部署后，对比求解器「预计 X HP」与实际扣血；`SEARCH_REUSED validation=exact_state_text` 出现即跨回合模拟一致。
- **console 搭场景**（`sts2-agent` + 控制台 HTTP）：`fight <ENCOUNTER_ID>`、`card <ID> [DECK|DRAW|DISCARD]`、`power <POWER_ID> <amount> <target>`、`energy/damage/block/godmode`。注意：**开局固有牌（Innate）才能进入初始搜索**；中途加牌需点「重新计算」按钮触发新搜索（或打到 plan_exhausted/回合边界）。
- **注意 godmode 副作用**：会注入 STRENGTH/BUFFER/REGEN 999999999，战斗会被瞬间打穿——验证配方时优先用普通场次或只加血不改伤害。

## 适配经验记录方法

记录分三处，各司其职（避免重复）：

1. **通用编码模式 → `docs/开发经验/` 新增独立文档**：按 `kai-fa-jing-yan-ji-lu` skill 的流程（用户需求/实现方案/方案来源 三段式，按用途放入子目录、文件名带检索关键词，如 `求解器适配/`、`工程与排错/`）。目录结构即索引，不维护目录编号/链接列表。已有条目直接在该子目录按关键词检索（适配框架、BaseLib Entry 前缀、AfterDamageReceived 主体校验、可选依赖模组零影响、离线时序验证、牌堆/能力下标与 HookMask 派发等）。发现新的通用模式（新原语用法、新陷阱）时新增独立文档，必要时更新 `docs/开发经验/README.md` 的目录结构说明。
2. **求解器专属内容建模 → `docs/求解器适配记录.md`**：
   - 完善/新增卡牌建模 → 更新 §6.1「完善建模的卡牌」表格（参照原版卡 / 建模方式 / 验证方式）；
   - 架构、补丁清单、根因分析、维护注意事项 → 更新对应章节（§2/§3/§4/§7）；
   - 求解器版本升级迁移 → 更新 §7 维护清单与 §2 架构表。
3. **实机验证结论 → `docs/测试报告/{任务名}_{YYYY-MM-DD-HH-mm-ss}.md`**：按 `zi-dong-hua-ce-shi` skill 的模板（被测功能/用例表/流程/结果/根因分析）。求解器相关内容注明：路线行证据、世界线数、预测战损 vs 实际扣血。

**何时记录**：发现新根因、新增/复用原语、新增近似（仅在无原版等价物时允许；必须写进 `SeleeCardRecipes.cs` 头部注释与适配记录 §6，近似必须低估价值）、求解器接口变化导致迁移、测试出现不一致并修复后。

## 参考资料

| 资料 | 路径 |
| --- | --- |
| 适配开发记录（架构/补丁/根因/维护） | `docs/求解器适配记录.md` |
| 开发经验（按用途分子目录：`求解器适配/`、`工程与排错/` 等） | `docs/开发经验/`（说明见 `docs/开发经验/README.md`） |
| 自动化测试报告 | `docs/测试报告/战斗路线求解器适配测试_*.md` |
| 适配层代码（独立 mod `Selee.SolverCompat`） | `SolverCompat/` |
| 求解器源码（只读参考） | `%USERPROFILE%\Documents\sts_mods\CombatSolver\`（重点 `src/HotKernel/`、`src/Runtime/`） |
| 原版卡牌参照实现 | `%USERPROFILE%\Documents\sts_mods\sts2_src\src\Core\Models\Cards\` |
| 原版中文名检索 | `%USERPROFILE%\Documents\sts_mods\sts2_src\localization\zhs\cards.json` |
| 求解器设置/日志 | `%APPDATA%\SlayTheSpire2\combat_solver_settings.json`、`%APPDATA%\SlayTheSpire2\logs\CombatSolver\` |
| 卡牌开发 skill | `.opencode/skills/ka-pai-kai-fa/SKILL.md` |
| 能力开发 skill | `.opencode/skills/neng-li-kai-fa/SKILL.md` |
| 遗物开发 skill | `.opencode/skills/yi-wu-kai-fa/SKILL.md` |
| 自动化测试 skill | `.opencode/skills/zi-dong-hua-ce-shi/SKILL.md` |
| 经验记录 skill | `.opencode/skills/kai-fa-jing-yan-ji-lu/SKILL.md` |

> 维护提示：求解器升级时先跑 `VerifySeams` 清单与 `docs/求解器适配记录.md` §7；所有原语签名以实际求解器源码为准，引用前先 grep 确认。
