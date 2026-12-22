# CreatureCmd.GainBlock的重载选择

**用户需求：** 在卡牌中需要根据条件动态计算格挡值后调用 `CreatureCmd.GainBlock`

**实现方案：** `CreatureCmd.GainBlock` 有两个重载：

| 重载 | 签名 | 适用场景 |
|------|------|----------|
| BlockVar版 | `GainBlock(Creature, BlockVar, CardPlay?)` | 直接使用卡牌的BlockVar（标准格挡） |
| decimal版 | `GainBlock(Creature, decimal, ValueProp, CardPlay?)` | 需要动态计算格挡值时 |

当需要动态修改格挡值（如叠加效果额外增加格挡）时，应使用第二个重载，传入 `ValueProp.Move` 作为属性参数：

```csharp
decimal block = base.DynamicVars.Block.BaseValue;
// ... 动态修改 block ...
await CreatureCmd.GainBlock(base.Owner.Creature, block, ValueProp.Move, cardPlay);
```

**方案来源：** 构建发现问题（编译错误 `无法从decimal转换为BlockVar`）
