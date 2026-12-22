# 卡牌的ExtraHoverTips根据设计文档的"能力提示"列添加

**用户需求：** 卡牌悬浮时需要显示对应能力的说明提示

**实现方案：** 重载 `ExtraHoverTips` 属性，使用 `HoverTipFactory.FromPower<T>()` 为卡牌添加能力提示。需引入命名空间 `MegaCrit.Sts2.Core.HoverTips`。

基于设计文档开发卡牌时，HoverTips应根据设计文档的**"能力提示"列**添加，而非为所有施加的能力都添加提示。例如"开启门扉"施加了虚弱和易伤，但"能力提示"列为"虚弱、易伤"，两者一致；而"坍缩攻击"虽涉及量子叠加能力，但"能力提示"列为空，因此无需添加量子叠加的HoverTip。

```csharp
protected override IEnumerable<IHoverTip> ExtraHoverTips => [HoverTipFactory.FromPower<LiangZiDieJiaPower>()];
```

其他 `HoverTipFactory` 常用方法：
- `HoverTipFactory.FromKeyword(CardKeyword.Exhaust)` — 关键字提示
- `HoverTipFactory.FromCard<Shiv>()` — 生成卡牌提示
- `HoverTipFactory.Static(StaticHoverTip.Block)` — 静态提示（格挡、召唤等）
- `base.EnergyHoverTip` — 能量图标提示

**方案来源：** 用户提示
