# 默认接口实现 + 可选参数会静默吞掉"少写参数"的重载（共鸣类能力曾全套失效）

**用户需求：** 求解器在希儿对局里报「预测状态与实机不一致」并重算（问题包 `CombatSolver-1.1.0-SLIMED_BERSERKER_NORMAL-8bee48462aaa4717b39ef404f18587b1`），要求定位并修复。

**定位过程：**

1. `replan-audit.txt`：`state_mismatch=1`，`last_state_differences=field=E0.hp expected={264} actual={260}`；日志里 `SEARCH_REUSE_MISS turn=2 reason=state_mismatch diff_count=1`。**除敌人血量外 hp / `H,D,C,X` / `P` / 能量全一致** → 只差一处伤害数值。
2. 第 1 回合动作：深海的幻梦 → X-10实验+（自动打出 春风化雨 / 如晚星，谧引归途 / 开启门扉+，得到 6 层简并动能、3 层易伤，并把蝶舞拿回手牌）→ 蝶舞 → 点水惊涟。实机 `DEPLOY_STATE` 敌人 272 → 260，即蝶舞打了 **12**（4 基伤 × 简并动能 ×2 × 易伤 ×1.5）。
3. 求解器只预测掉 8——正好等于深海的幻梦的共鸣伤害（8 层），说明**模拟里蝶舞是 0 伤害**。
4. 数配方：`SeleeCode/Cards/` 88 个卡牌类、`SeleeCardRecipes` 84 条配方；缺的 4 个里 3 个是多人限定（`AiVPinDao / QingBaoJiaoYi / ShenFenHuHuan`，按约定不注册），**只有 `DieWu`（蝶舞）是漏的**。它的 `DieJia` 关键词只是监听器（别的卡触发叠加时它回手），`OnPlay` 就是一次普通单体攻击 → 没有配方 = 未知 Entry 空字节码 = 0 伤害。
5. 但只补这条配方会让偏差从 4 变成 8（模拟会变成 12 + 8 = 20，实机仍是 12）——继续查那 8 点：**深海的幻梦的共鸣伤害在实机从来没触发过**。`ShenHaiDeHuanMengPower` 写的是 `AfterGongMingTrigger(Player, CardModel)`，而接口是 `AfterGongMingTrigger(Player, CardModel, PlayerChoiceContext? choiceContext = null)`；C# 默认接口实现让它编译通过，接口派发落到默认空实现，这个两参数方法只是永远没人调用的普通重载。
6. 同类排查：v1.0.2（commit `1770460`）给 `ISeleeHook` 加 `choiceContext` 时漏改了 4 个实现——`ShenHaiDeHuanMengPower`、`FeiYangDiHen`、`HengChangShiYuanPower`、`LianLiXingPower`（配方一直按"生效"建模）。

**实现方案：**

- `SolverCompat/SeleeCardRecipes.cs`：补 `DieWu` 配方 `AttackSingle(playIdx, target, CardDamage(...), 1)`（powered，自然吃力量/简并动能/易伤；不触发叠加）。
- 上述 4 个实现补 `PlayerChoiceContext? choiceContext = null`，签名与接口完全一致。
- `tools/solver_offline_test`：TC7 用合成根（简并动能 6 + 星环爆发 3 + 深海 8 + 敌人易伤 3）打蝶舞，期望敌人 200 → 180（攻击 12 + 共鸣 8），并把蝶舞配方 `Effect` 置空做对照（→ 192，只剩共鸣 8，复现问题包的 `expected`）；TC8 用 `GetInterfaceMap` 判定"同名方法是否真正绑定到实现类"（修复前那 4 个的目标是接口默认实现）＋ 接口签名比对 + 合成坏样本自检。

**验证：** `dotnet build` + `dotnet run --project tools/solver_offline_test /p:SolverDevDll=<开发分支 CombatSolver.dll>` → `RESULT: PASS`（TC7 180/5 层/抽 1；对照 192；TC8 实现类型 11、接线异常 0、合成坏样本自检通过；TC1–TC6 仍全 PASS）。

**踩过的坑：**

- **C# 默认接口实现（DIM）让"签名不对"变成合法代码**：类里写一个同名、少一个参数的方法，编译器不会报"未实现接口"，接口映射仍指向默认空实现。给接口方法加（可选）参数后必须 grep 全部实现类。
- **可选参数不参与重载解析**：`(Player, CardModel)` 永远不会被 `AfterGongMingTrigger(owner, card, ctx)` 调起。
- **"卡牌类数量 ≠ 配方数量"是最快的漏配检查**（88 卡 / 84 配方，差的 3 个是多人限定）。
- **小差值可能是两个反向错误相抵的残值**：本例模拟少 12 攻击、多 8 共鸣 = -4。不要按差值大小猜，先把该回合每个伤害来源逐项对账。
- **`STATE_DIFF` 只有 `E*.hp`** 且差值能被"基础伤害 × 已知倍率"整除时，先查缺配方/倍率，不要从牌堆找问题。

**方案来源：** 问题包 `CombatSolver-1.1.0-SLIMED_BERSERKER_NORMAL-8bee48462aaa4717b39ef404f18587b1`（`replan-audit.txt`、`diagnostics/logs/combat/000.jsonl` 的 `DEPLOY_STATE`/`SEARCH_REUSE_MISS`、`replay/current/checkpoints/*` 的 `readableDiagnostic`）；`SeleeCode/Cards/DieWu.cs`、`SeleeCode/Powers/ShenHaiDeHuanMengPower.cs`、`SeleeCode/Patch/SeleeHook.cs`；`docs/求解器适配记录.md` §4.15。
