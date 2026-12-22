# 临时属性包装器（CustomTemporaryPowerModel）的施加顺序与Artifact优先级

**用户需求：** 让「抓步鸭鸭」的临时力量削减（`ZhuaBuYaYaPower`）在战斗路线求解器的模拟里与实机完全一致。

**实现方案：** 关键是记住实机 `PowerCmd.Apply` 的结算顺序：`Hook.ModifyPowerAmountReceived`（Artifact 等接收方修正，可把 amount 改成 0）**先于** `power.BeforeApplied(...)`。而 BaseLib 的 `CustomTemporaryPowerModelWrapper<TModel,TPower>`（临时力量/敏捷/集中）正是在 `BeforeApplied` 里用**已修正后的 amount** 施加内部属性（`InvertInternalPowerAmount = true` 时施加 `-amount`），`AfterSideTurnEnd` 再按 `Amount` 归还并移除自己。由此可得三条结论：

1. **一次施加只消耗一层 Artifact**：被 Artifact 吸收时内部属性改动也一并跳过（`BeforeApplied(0)` 里的 `PowerCmd.Apply(..., 0, ...)` 直接 return）。所以复刻"临时属性削减"时**不能**拆成「先扣基础属性、再挂临时壳」两次独立施加——那会消耗两层 Artifact，并把后续本该被吸收的 debuff 放进来（`落英` 的量子探索就是这样落地的，导致下一回合敌人伤害少算 25%、预测格挡偏高）。
2. **包装器的 `Type` 是翻转后的类型**（`InvertInternalPowerAmount` 时 Buff↔Debuff），所以「临时力量下降」的包装器在实机里是 **Debuff**，会被 Artifact 吸收。
3. **归还量要累计**：同一回合多次施加时，`AfterSideTurnEnd` 归还的是包装器的累计 `Amount`，复刻用的自定义字段必须写 `Amount` 而不是单次卡面值。

正确写法（先挂壳、成功后再扣属性）：

```csharp
// 先应用临时力量"壳"：Artifact 只在这里结算一次；被吸收时 applied == 0
int applied = ApplyToEnemy(ref s, ref cold, rules, scratch, targetEnemySlot, typeof(ZhuaBuYaYaPower), strengthLoss);
if (applied <= 0)
    return;
ApplyVanilla(ref s, ref cold, rules, scratch, targetSlot, HotPowerId.StrengthPower, -strengthLoss);
// Aux0 记录"累计的临时力量"，敌人回合结束一次性归还
s.Powers[idx].Aux0 = s.Powers[idx].Amount;
```

另外，实机 `ZhuaBuYaYa.OnPlay` 把「愈合 + 力量削减」整体写在 `if (Target.Monster?.IntendsToAttack == true)` 里——复刻时两个效果必须放进同一分支，不要只条件化其中一个。

**方案来源：** 查找杀戮尖塔2游戏代码（`src/Core/Commands/PowerCmd.cs` 的 `Apply` 中 `ModifyPowerAmountReceived` 早于 `BeforeApplied`）+ 查找BaseLib库代码（`Abstracts/CustomTemporaryPowerModel.cs` 的 `BeforeApplied` / `AfterSideTurnEnd` / `InvertInternalPowerAmount`），并由问题包 `CombatSolver-1.0.6-AEONGLASS_BOSS` 的 `STATE_DIFF field=block expected={10} actual={3}`（差值 7 = `26 - floor(26*0.75)`）反推定位。
