# 从抽牌堆自选卡牌并自动打出

**用户需求：** 创建"打出抽牌堆的N张牌"效果，且由玩家自选要打出的牌（而非自动打出顶部的牌）

**实现方案：** 使用 `CardSelectCmd.FromCombatPile` 让玩家从抽牌堆中选择卡牌，然后用 `CardCmd.AutoPlay` 逐一自动打出选中的牌。`CardPileCmd.AutoPlayFromDrawPile` 只能自动打出指定位置的牌，不支持玩家自选。

```csharp
// 玩家自选并自动打出
var selection = await CardSelectCmd.FromCombatPile(
    prefs: new CardSelectorPrefs(base.SelectionScreenPrompt, 0, count),
    context: choiceContext,
    pile: PileType.Draw.GetPile(base.Owner),
    player: base.Owner);

foreach (var card in selection)
{
    await CardCmd.AutoPlay(choiceContext, card, null);
}

// 对比：自动打出抽牌堆顶部的牌（无玩家选择）
await CardPileCmd.AutoPlayFromDrawPile(choiceContext, base.Owner, count, CardPilePosition.Top, forceExhaust: false);
```

关键点：
- `CardSelectCmd.FromCombatPile` 可用于任何战斗牌堆（抽牌堆、弃牌堆、消耗堆、手牌），传入 `PileType.Draw.GetPile(base.Owner)` 即可选择抽牌堆
- `CardSelectorPrefs` 构造参数为 `(prompt, minSelect, maxSelect)`，min=0 表示可选可不选
- 选中后需要用 `CardCmd.AutoPlay` 自动打出，`FromCombatPile` 只负责选择不负责打出
- 需要引入命名空间 `MegaCrit.Sts2.Core.CardSelection`

**方案来源：** 查找杀戮尖塔2游戏代码（参考原版 `Wish.cs`、`SecretWeapon.cs` 从抽牌堆选牌，`Havoc.cs`、`Cascade.cs` 自动打出抽牌堆）
