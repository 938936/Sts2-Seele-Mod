# 可选依赖模组：未安装/未启用时必须零影响

**用户需求：** 希儿mod对战斗路线求解器（CombatSolver）是**可选**适配——玩家没装求解器、或装了但在游戏内没勾选时，mod 必须能正常加载，绝不能报错退出。

**现象：** 三种报错（按修复进程排序）：

1. 装了求解器但游戏内未启用 → 启动日志 `Tried to load mod Selee, but it depends on mods which have not been loaded: CombatSolver`，Selee 状态 `Failed`；
2. 没装求解器 → `Exception thrown while loading mod Selee: System.Reflection.ReflectionTypeLoadException`，内部是 `Could not load file or assembly 'CombatSolver, Version=1.0.6.0'`；
3. 修掉 2 之后仍会**进不了游戏**：`Encountered error on game startup!`，异常栈 `RtFieldInfo.InitializeFieldType()` ← `BaseLib.Patches.PostModInitPatch.CheckSpecialSpireField` ← `ModelDb.InitIds`。

**根因：**

1. **清单依赖不是可选的**：`Selee.json` 的 `dependencies` 会被 `ModManager.TryLoadMod` 硬校验——只要依赖的 mod 没能进入 `Loaded` 状态（未安装、被禁用、版本不够都算），当前 mod 直接 `Failed`。可选依赖不能写进 `dependencies`。
2. **编译期条件引用 ≠ 运行期无引用**：`Selee.csproj` 只在构建机检测到 CombatSolver.dll 时才引用它，但**发布出去的 Selee.dll 是带硬引用的**。游戏加载 mod DLL 后会对它调用 `Assembly.GetTypes()`，会强加载**所有**类型定义。方法体里的求解器调用是懒解析（没问题），但类型级元数据不是：
   - **delegate 的 `Invoke` 签名**：运行时需要校验 ref struct 使用，`SeleePowerHook`/`SeleeRelicHook` 的 `ref HotHookArgs`（ref struct）→ 立即 `FileNotFoundException`；
   - **值类型字段**：字段布局需要类型大小，`SeleePowerRecipe`/`SeleeRelicRecipe` 的 `HotHookMask`（枚举）→ 同样失败。

   4 个类型失败 → `GetTypes()` 抛 `ReflectionTypeLoadException` → 整个 mod 加载失败。
3. **静态字段扫描**：即使类型定义都能加载，BaseLib 的 `PostModInitPatch.LatePostInit` 会对每个 mod 类型的**所有静态字段**取 `field.FieldType`（RitsuLib 的类型发现也会扫静态字段，只是有 try/catch 只告警）。编译器为非捕获 lambda 生成的静态缓存字段类型直接就是 `SeleePowerHook<HotHookArgs>`、`Func<HotPowerDef,string>` 等；自定义静态字典也可能是 `Dictionary<string,(HotCardKeywordMask,...)>`。本 mod 实测有 **30 个静态字段**引用 CombatSolver，BaseLib 路径无 try/catch → 异常冒到 `NGame.GameStartup` → 启动错误弹窗。

**实现方案（最终：独立兼容包 mod）**：

1. **不把求解器写成希儿本体的清单依赖**（适配层本来就是可选的）。改为：适配层自己是一个独立 mod，清单 `SolverCompat/Selee.SolverCompat.json` 声明 `dependencies: [Selee, CombatSolver]`，由游戏做门控——两个依赖都在才加载，缺任一直接 `MISSING_DEPENDENCY` 跳过。
   > 2026-12 工坊规范（规则 3）禁止 mod 在运行时按路径加载 DLL/PCK，早期"`Selee.dll` 用 `LoadFromAssemblyPath` 加载卫星"的做法会被扫描器拒绝；也**不要**改成 `Selee.json` 的 `extra_dlls`：游戏会把该程序集放进 `mod.assemblies`，BaseLib 静态字段扫描在无求解器时解析失败（实测该程序集里 29 个字段类型解析不了）→ 启动崩溃。
2. **把全部求解器相关代码放进独立项目** `SolverCompat/Selee.SolverCompat.csproj`（产出 `Selee.SolverCompat.dll` + `Selee.SolverCompat.json`）：`Selee.dll` 不再引用 CombatSolver，也不加载它；入口是 `[ModInitializer] SolverCompatInit.Initialize()` → `CompatEntry.Install()`。
   - 构建期：Selee.csproj 检测到 CombatSolver.dll 才用 `<MSBuild>` 构建该包，安装到 `mods/Selee.SolverCompat/` 并同步到 `upload/SeeleSolverCompat/content`；并始终清理旧版残留在 `mods/Selee/` 里的卫星文件。主项目 `<Compile Remove="SolverCompat\**">` 排除适配层源码。
   - `<MSBuild>` 的 `Properties` 不能拼项列表（`MSB4012`）：先把 `@(CombatSolverAssembly->'%(FullPath)')` 赋给属性再传。
   - 适配层项目用 `$(SeleeDllPath)` 的 `<HintPath>` 引用主 DLL（不要 `ProjectReference`，否则与主项目构建它的目标互相递归）；还需要 `GodotSharp.dll` 引用（公开化的 sts2/求解器类型会暴露 Godot 类型）。
3. **规则**：**主程序集里不得出现任何求解器类型**（delegate 签名、字段、含编译器生成的 lambda 缓存、基类/接口、静态字段）。求解器类型只能出现在独立的 `SolverCompat` 程序集里——它只在两个依赖都加载后才被游戏加载，无求解器的玩家根本不会加载/扫描它。
4. 适配层内部的两项加固（防止代码被搬回主程序集时复发）：hook delegate 泛型化 `SeleePowerHook<TArgs> where TArgs : allows ref struct`（C# 13，net9.0 可用，运行时支持 ref struct 实参的委托，已实测 lambda/多播/`ref` 回写正常）；`HotHookMask` 用私有 `ulong` + 同名属性（属性签名懒解析），不用字段。

**验证：**

- 离线元数据扫描（`System.Reflection.Metadata` 解码全部字段签名，统计引用 CombatSolver 的字段）：修复前 30 个静态字段，拆分后 **0**；`Selee.dll` 二进制里不再出现 `LoadFromAssemblyPath`/`AssemblyLoadContext`。
- 实机禁用求解器：正常进入主菜单、无 `Encountered error on game startup`、`Finished mod initialization for '希儿' (Selee)`，RitsuLib 针对 Selee 的静态字段 WARN 降为 0；兼容包判 `MISSING_DEPENDENCY` 后跳过。
- 实机启用求解器：`Calling initializer method of type Selee.SeleeCode.SolverCompat.SolverCompatInit` → `[Selee/SolverCompat] ... 安装成功`，`Finished mod initialization for '希儿 - 战斗路线求解器兼容包' (Selee.SolverCompat)`。
- 构建路径：无求解器构建不产出该包；有求解器构建自动产出并安装。

**方案来源：** `godot.log` 的 `ReflectionTypeLoadException` + 4 条 `FileNotFoundException`；第二轮 `BaseLib.Patches.PostModInitPatch.CheckSpecialSpireField` 栈；阅读 `sts2_src/src/Core/Modding/ModManager.cs`（依赖校验、`GetTypes()`）、BaseLib `Patches/PostModInitPatch.cs`（`LatePostInit` 遍历静态字段取 `FieldType`）；用 `System.Reflection.Metadata` 扫描 Selee.dll 字段签名定位全部 30 个命中项；最小工程验证 delegate/ref struct/值类型字段与卫星加载方案。
