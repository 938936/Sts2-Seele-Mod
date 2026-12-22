# 能力效果数值应使用Amount记录以保证可叠加

**用户需求：** 创建能力牌（Power卡牌）对应的能力效果，需要支持多张同名卡牌打出后效果叠加

**实现方案：** 能力效果的数值应使用 `base.Amount`（能力层数）记录，而非 `DynamicVar`。这样当多次打出同名卡牌时，`PowerCmd.Apply` 会自动叠加 Amount 层数，效果也随之叠加。如果使用 `DynamicVar` 记录数值，再次施加时 DynamicVar 不会叠加，会导致效果丢失。

**卡牌侧：** 使用 `PowerVar<T>` 声明变量，这样卡牌描述中能正确显示数值，`OnPlay` 时以 DynamicVar 值作为 Amount 施加能力：

```csharp
// 卡牌中
protected override IEnumerable<DynamicVar> CanonicalVars => [
    new PowerVar<SomePower>(20),
];

protected override async Task OnPlay(PlayerChoiceContext choiceContext, CardPlay cardPlay)
{
    await PowerCmd.Apply<SomePower>(choiceContext, base.Owner.Creature, DynamicVars["SomePower"].BaseValue, base.Owner.Creature, this);
}

protected override void OnUpgrade()
{
    DynamicVars["SomePower"].UpgradeValueBy(10m);
}
```

**能力侧：** 移除 `CanonicalVars` 中的对应变量，效果中直接使用 `base.Amount`：

```csharp
// 能力中 - 错误：使用DynamicVar
protected override IEnumerable<DynamicVar> CanonicalVars => [
    new DynamicVar("Value", 20m),
];
// 触发效果时使用 DynamicVars["Value"].BaseValue → 再次施加时不叠加！

// 能力中 - 正确：使用Amount
// 无需声明CanonicalVars
// 触发效果时使用 base.Amount → 再次施加时Amount叠加，效果随之叠加
await PowerCmd.Apply<OtherPower>(choiceContext, base.Owner, base.Amount, base.Owner, null);
```

**本地化：** `smartDescription` 中使用 `{Amount}` 替代 `{VarName:diff()}` 显示数值。

关键点：
- 此规则适用于能力牌（Power类型卡牌）对应的可叠加能力。对于技能牌/攻击牌施加的一次性能力，仍可使用 DynamicVar
- `PowerVar<T>` 会自动以能力类名作为变量键名（如 `PowerVar<SomePower>` → 键名 `"SomePower"`）
- 卡牌升级时通过 `DynamicVars["SomePower"].UpgradeValueBy()` 增加数值，影响的是后续打出时的 Amount 值

**方案来源：** 用户提示（星环盈余卡牌开发中发现DynamicVar方案不可叠加，改为Amount方案）
