# 卡牌条件发光（ShouldGlowGoldInternal）

**用户需求：** 当玩家拥有特定能力时，卡牌在手牌中金色高亮显示，提示玩家该卡牌可触发额外效果

**实现方案：** 重载 `ShouldGlowGoldInternal` 属性，返回 true 时卡牌在手牌中会发出金色光芒。常用于条件触发效果的卡牌，帮助玩家识别何时能触发额外效果。

```csharp
protected override bool ShouldGlowGoldInternal =>
    base.Owner != null && base.Owner.Creature.HasPower<LiangZiDieJiaPower>();
```

注意需要做空值检查（`base.Owner != null`），因为在某些上下文（如卡牌预览）中 `Owner` 可能为 null。

**方案来源：** 查找杀戮尖塔2游戏代码（参考 `Dismantle.cs`、`BubbleBubble.cs` 等卡牌的 `ShouldGlowGoldInternal` 实现）
