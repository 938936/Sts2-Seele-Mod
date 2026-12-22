# Power中Owner的类型与Card中不同

**用户需求：** 在Power类中使用 `PowerCmd.Apply` 施加另一个能力时，确定正确的目标参数

**实现方案：** 在Power类中，`base.Owner` 的类型已经是 `Creature`，无需再访问 `.Creature` 属性。这与Card类中 `base.Owner.Creature` 的写法不同。

```csharp
// Card中（Owner是CardOwner类型，需要.Creature）
await PowerCmd.Apply<SomePower>(choiceContext, base.Owner.Creature, amount, base.Owner.Creature, this);

// Power中（Owner已经是Creature类型，直接使用）
await PowerCmd.Apply<SomePower>(new ThrowingPlayerChoiceContext(), base.Owner, amount, base.Owner, null);
```

**方案来源：** 构建发现问题（编译错误 `Creature未包含Creature的定义`）
